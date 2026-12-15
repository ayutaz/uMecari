#nullable enable
using System;
using System.Runtime.InteropServices;

namespace UMecari.Benchmarks
{
    /// <summary>
    /// macOS: QoS user-interactive for the calling thread, so the scheduler prefers performance
    /// cores (Apple Silicon E-cores are roughly 2x slower). No-op elsewhere. Thread-pool threads
    /// used by AnalyzeBatchAsync keep their default QoS.
    /// </summary>
    internal static class Qos
    {
        private const int QOS_CLASS_USER_INTERACTIVE = 0x21;

        [DllImport("/usr/lib/libSystem.dylib")]
        private static extern int pthread_set_qos_class_self_np(int qosClass, int relativePriority);

        public static void PreferPerformanceCores()
        {
            if (!RuntimeInformation.IsOSPlatform(OSPlatform.OSX)) return;
            try { pthread_set_qos_class_self_np(QOS_CLASS_USER_INTERACTIVE, 0); }
            catch (Exception) { }
        }
    }
}
