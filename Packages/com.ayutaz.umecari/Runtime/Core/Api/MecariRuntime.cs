#nullable enable
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace UMecari
{
    /// <summary>
    /// Process-wide registry of live analyzers (weak references, so it never keeps an analyzer
    /// alive). The Unity layer calls <see cref="ShutdownAll"/> before domain reload, on exiting
    /// play mode and on quit so native engines are not leaked across reloads.
    /// </summary>
    /// <remarks>
    /// Every <see cref="ShutdownAll"/> starts a new <em>shutdown generation</em>. Analyzer
    /// creation remembers the generation it started in; an analyzer whose creation finishes
    /// after a later <see cref="ShutdownAll"/> (for example one still loading on a worker thread
    /// while play mode exits) is disposed at once and its creation throws
    /// <see cref="OperationCanceledException"/>, so no engine outlives a shutdown.
    /// </remarks>
    public static class MecariRuntime
    {
        private static readonly object Gate = new object();
        private static readonly List<WeakReference<MecariAnalyzer>> Live = new List<WeakReference<MecariAnalyzer>>();
        private static long _shutdownGeneration;

        /// <summary>Number of analyzers that are neither disposed nor collected.</summary>
        public static int LiveAnalyzerCount
        {
            get
            {
                lock (Gate)
                {
                    Prune();
                    return Live.Count;
                }
            }
        }

        /// <summary>
        /// Disposes every live analyzer. Exceptions from individual analyzers are swallowed.
        /// Analyzers whose creation started before this call and finishes after it are disposed
        /// as soon as they are created, and their creation throws <see cref="OperationCanceledException"/>.
        /// </summary>
        public static void ShutdownAll()
        {
            List<MecariAnalyzer> snapshot;
            lock (Gate)
            {
                Interlocked.Increment(ref _shutdownGeneration);
                snapshot = new List<MecariAnalyzer>(Live.Count);
                foreach (var w in Live)
                {
                    if (w.TryGetTarget(out var a)) snapshot.Add(a);
                }
                Live.Clear();
            }
            foreach (var a in snapshot)
            {
                try { a.Dispose(); }
                catch (Exception)
                {
                    // Best effort during shutdown.
                }
            }
        }

        /// <summary>Number of <see cref="ShutdownAll"/> calls so far. Captured when analyzer creation starts.</summary>
        internal static long ShutdownGeneration => Interlocked.Read(ref _shutdownGeneration);

        /// <summary>Throws when <see cref="ShutdownAll"/> ran after <paramref name="generation"/> was captured.</summary>
        internal static void ThrowIfShutdownSince(long generation)
        {
            if (ShutdownGeneration != generation) throw ShutdownDuringCreation();
        }

        internal static OperationCanceledException ShutdownDuringCreation() =>
            new OperationCanceledException(
                "MecariRuntime.ShutdownAll() ran while the analyzer was being created (domain reload, exiting play mode or quit); the analyzer was disposed.");

        /// <summary>
        /// Registers <paramref name="analyzer"/> unless <see cref="ShutdownAll"/> ran after
        /// <paramref name="generation"/> was captured. Atomic with respect to <see cref="ShutdownAll"/>.
        /// </summary>
        /// <returns>False when a shutdown happened since <paramref name="generation"/>; the caller must dispose the analyzer.</returns>
        internal static bool TryRegister(MecariAnalyzer analyzer, long generation)
        {
            lock (Gate)
            {
                if (Interlocked.Read(ref _shutdownGeneration) != generation) return false;
                if (Live.Count >= 64) Prune();
                Live.Add(new WeakReference<MecariAnalyzer>(analyzer));
                return true;
            }
        }

        internal static void Unregister(MecariAnalyzer analyzer)
        {
            lock (Gate)
            {
                for (int i = Live.Count - 1; i >= 0; i--)
                {
                    if (!Live[i].TryGetTarget(out var a) || ReferenceEquals(a, analyzer)) Live.RemoveAt(i);
                }
            }
        }

        private static void Prune()
        {
            for (int i = Live.Count - 1; i >= 0; i--)
            {
                if (!Live[i].TryGetTarget(out var a) || a.IsDisposed) Live.RemoveAt(i);
            }
        }
    }

    /// <summary>
    /// Runs the work behind the Core <c>*Async</c> APIs. On threaded platforms this is
    /// <see cref="Task.Run(Func{Task})"/>. In WebGL players (<c>UNITY_WEBGL &amp;&amp; !UNITY_EDITOR</c>,
    /// no threads) the work runs inline on the calling thread and an already-completed task is
    /// returned (<see cref="Task.FromResult{TResult}"/> / <see cref="Task.FromException{TResult}(Exception)"/> /
    /// <see cref="Task.FromCanceled{TResult}(CancellationToken)"/>), so the task always completes.
    /// Exceptions never escape synchronously; they are carried by the returned task, as with
    /// <c>Task.Run</c>.
    /// </summary>
    internal static class MecariTaskRunner
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        private const bool PlatformRunsInline = true;
#else
        private const bool PlatformRunsInline = false;
#endif

        private static int _forceInline;

        /// <summary>Test hook: run inline on every platform (exercises the WebGL path in plain .NET).</summary>
        internal static bool ForceInline
        {
            get => Volatile.Read(ref _forceInline) != 0;
            set => Volatile.Write(ref _forceInline, value ? 1 : 0);
        }

        /// <summary>True when work runs on the calling thread (WebGL players, or <see cref="ForceInline"/>).</summary>
        internal static bool RunsInline => PlatformRunsInline || ForceInline;

        public static Task<T> Run<T>(Func<T> func, CancellationToken cancellationToken)
        {
            if (func == null) throw new ArgumentNullException(nameof(func));
            return RunsInline ? RunInline(func, cancellationToken) : Task.Run(func, cancellationToken);
        }

        public static Task Run(Action action, CancellationToken cancellationToken)
        {
            if (action == null) throw new ArgumentNullException(nameof(action));
            if (!RunsInline) return Task.Run(action, cancellationToken);
            return RunInline<bool>(() =>
            {
                action();
                return true;
            }, cancellationToken);
        }

        public static Task<T> RunAsync<T>(Func<Task<T>> func, CancellationToken cancellationToken)
        {
            if (func == null) throw new ArgumentNullException(nameof(func));
            if (!RunsInline) return Task.Run(func, cancellationToken);
            if (cancellationToken.IsCancellationRequested) return Task.FromCanceled<T>(cancellationToken);
            try
            {
                return func() ?? Task.FromException<T>(new InvalidOperationException("The async delegate returned a null task."));
            }
            catch (OperationCanceledException e) when (IsOwnCancellation(e, cancellationToken))
            {
                return Task.FromCanceled<T>(cancellationToken);
            }
            catch (Exception e)
            {
                return Task.FromException<T>(e);
            }
        }

        /// <summary>
        /// The inline path, with <c>Task.Run</c> semantics: an already-cancelled token gives a
        /// cancelled task without running <paramref name="func"/>; an
        /// <see cref="OperationCanceledException"/> for <paramref name="cancellationToken"/> gives a
        /// cancelled task; any other exception gives a faulted task.
        /// </summary>
        internal static Task<T> RunInline<T>(Func<T> func, CancellationToken cancellationToken)
        {
            if (func == null) throw new ArgumentNullException(nameof(func));
            if (cancellationToken.IsCancellationRequested) return Task.FromCanceled<T>(cancellationToken);
            try
            {
                return Task.FromResult(func());
            }
            catch (OperationCanceledException e) when (IsOwnCancellation(e, cancellationToken))
            {
                return Task.FromCanceled<T>(cancellationToken);
            }
            catch (Exception e)
            {
                return Task.FromException<T>(e);
            }
        }

        private static bool IsOwnCancellation(OperationCanceledException e, CancellationToken cancellationToken) =>
            cancellationToken.IsCancellationRequested && e.CancellationToken == cancellationToken;
    }
}
