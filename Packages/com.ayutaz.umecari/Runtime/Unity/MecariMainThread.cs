#nullable enable
using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace UMecari.Unity
{
    /// <summary>
    /// Minimal main-thread dispatcher. Captures Unity's <see cref="SynchronizationContext"/> and the
    /// main thread id at startup (<see cref="RuntimeInitializeLoadType.SubsystemRegistration"/>, and
    /// on editor load) and runs work there. Used by the UnityWebRequest based helpers, because
    /// <c>UnityWebRequest</c> and most <c>Application</c> APIs may only be used on the main thread.
    /// <para>
    /// Never block the main thread on a task that needs this dispatcher (<c>.Result</c>,
    /// <c>.Wait()</c>, <c>GetAwaiter().GetResult()</c>): that deadlocks. Await it instead.
    /// </para>
    /// </summary>
    public static class MecariMainThread
    {
        private static SynchronizationContext? s_context;
        private static int s_threadId = -1;

        /// <summary>
        /// Argument for <c>ConfigureAwait</c> in the Unity glue. <c>false</c> on threaded platforms.
        /// In WebGL players it is <c>true</c>: when a task completes asynchronously on the main thread
        /// (UnityWebRequest), the BCL does not inline a <c>ConfigureAwait(false)</c> continuation under
        /// a non-default <see cref="SynchronizationContext"/> and queues it to the ThreadPool instead,
        /// which never runs on WebGL (no threads), so the await never resumes. Continuing on the
        /// captured UnitySynchronizationContext resumes on the next player-loop tick.
        /// </summary>
#if UNITY_WEBGL && !UNITY_EDITOR
        internal const bool ContinueOnCapturedContext = true;
#else
        internal const bool ContinueOnCapturedContext = false;
#endif

        /// <summary>True once the main-thread context has been captured.</summary>
        public static bool IsInitialized => s_context != null;

        /// <summary>True when called on Unity's main thread.</summary>
        public static bool IsMainThread => s_threadId >= 0 && Thread.CurrentThread.ManagedThreadId == s_threadId;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void CaptureAtStartup() => Capture();

#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
        private static void CaptureInEditor() => Capture();
#endif

        /// <summary>
        /// Captures the current context as the main-thread context. Called automatically; call it
        /// yourself from the main thread only in unusual hosts (e.g. custom test runners).
        /// </summary>
        public static void Capture()
        {
            var ctx = SynchronizationContext.Current;
            if (ctx == null) return;
            s_context = ctx;
            s_threadId = Thread.CurrentThread.ManagedThreadId;
        }

        private static SynchronizationContext RequireContext()
        {
            var ctx = s_context;
            if (ctx != null) return ctx;
            // Lazily capture when first used from the main thread before startup hooks ran.
            Capture();
            return s_context ?? throw new InvalidOperationException(
                "uMecari: Unity main-thread context is not available yet. Call from the main thread or after scene load.");
        }

        /// <summary>Queues <paramref name="action"/> on the main thread.</summary>
        public static void Post(Action action)
        {
            if (action is null) throw new ArgumentNullException(nameof(action));
            RequireContext().Post(_ => action(), null);
        }

        /// <summary>
        /// Runs <paramref name="func"/> on the main thread and returns its result. Runs inline when
        /// already on the main thread. Continuations inside <paramref name="func"/> that await
        /// without <c>ConfigureAwait(false)</c> stay on the main thread.
        /// </summary>
        public static Task<T> RunAsync<T>(Func<Task<T>> func)
        {
            if (func is null) throw new ArgumentNullException(nameof(func));
            if (IsMainThread && SynchronizationContext.Current != null) return func();

            var ctx = RequireContext();
            var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            ctx.Post(_ =>
            {
                Task<T> task;
                try
                {
                    task = func();
                }
                catch (Exception ex)
                {
                    tcs.TrySetException(ex);
                    return;
                }
                task.ContinueWith(t =>
                {
                    if (t.IsCanceled) tcs.TrySetCanceled();
                    else if (t.IsFaulted) tcs.TrySetException(t.Exception!.InnerExceptions);
                    else tcs.TrySetResult(t.Result);
                }, TaskContinuationOptions.ExecuteSynchronously);
            }, null);
            return tcs.Task;
        }

        /// <summary>Runs <paramref name="func"/> on the main thread.</summary>
        public static Task RunAsync(Func<Task> func)
        {
            if (func is null) throw new ArgumentNullException(nameof(func));
            return RunAsync<bool>(async () =>
            {
                await func();
                return true;
            });
        }

        /// <summary>Runs a synchronous function on the main thread.</summary>
        public static Task<T> RunAsync<T>(Func<T> func)
        {
            if (func is null) throw new ArgumentNullException(nameof(func));
            return RunAsync(() => Task.FromResult(func()));
        }

        /// <summary>Resumes on the main thread on the next frame (or later). Must be awaited from the main thread.</summary>
        internal static async Task NextFrameAsync()
        {
            // UnitySynchronizationContext executes posted continuations once per player loop.
            await Task.Yield();
        }
    }
}
