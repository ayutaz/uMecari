#nullable enable
using System;
using System.Collections.Generic;

namespace UMecari
{
    /// <summary>
    /// Process-wide registry of live analyzers (weak references, so it never keeps an analyzer
    /// alive). The Unity layer calls <see cref="ShutdownAll"/> before domain reload and on quit
    /// so native engines are not leaked across reloads.
    /// </summary>
    public static class MecariRuntime
    {
        private static readonly object Gate = new object();
        private static readonly List<WeakReference<MecariAnalyzer>> Live = new List<WeakReference<MecariAnalyzer>>();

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

        /// <summary>Disposes every live analyzer. Exceptions from individual analyzers are swallowed.</summary>
        public static void ShutdownAll()
        {
            List<MecariAnalyzer> snapshot;
            lock (Gate)
            {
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

        internal static void Register(MecariAnalyzer analyzer)
        {
            lock (Gate)
            {
                if (Live.Count >= 64) Prune();
                Live.Add(new WeakReference<MecariAnalyzer>(analyzer));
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
}
