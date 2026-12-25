#nullable enable
using System;
using System.IO;
using NUnit.Framework;
using UMecari.Interop;

namespace UMecari.Tests.Interop
{
    /// <summary>
    /// Locates the native library and models for native tests. Tests that need them call
    /// <see cref="RequireNative"/> / <see cref="RequireModel"/>, which Assert.Ignore when the
    /// environment variables UMECARI_NATIVE_LIB and UMECARI_TEST_MODEL_DIR are not set.
    /// </summary>
    internal static class NativeTestEnv
    {
        public const string LibEnv = "UMECARI_NATIVE_LIB";
        public const string ModelDirEnv = "UMECARI_TEST_MODEL_DIR";

        /// <summary>When "1", missing native prerequisites fail the test instead of ignoring it (CI).</summary>
        public const string RequireEnv = "UMECARI_REQUIRE_NATIVE";

        /// <summary>Model that CI always provides; missing it fails under UMECARI_REQUIRE_NATIVE=1.</summary>
        public const string RequiredModel = "prons_pitch";

        public static bool NativeRequired => Environment.GetEnvironmentVariable(RequireEnv) == "1";

        /// <summary>Assert.Fail when UMECARI_REQUIRE_NATIVE=1 and the prerequisite is not <paramref name="optional"/>; otherwise Assert.Ignore.</summary>
        public static void Skip(string reason, bool optional = false)
        {
            if (Environment.GetEnvironmentVariable("UMECARI_REQUIRE_ALL_MODELS") == "1" ||
                (NativeRequired && !optional)) Assert.Fail($"{RequireEnv}=1 but native prerequisites are missing: {reason}");
            Assert.Ignore(reason);
        }

        public static string? LibPath => Environment.GetEnvironmentVariable(LibEnv);
        public static string? ModelDir => Environment.GetEnvironmentVariable(ModelDirEnv);

        public static NativeBackend RequireNative()
        {
            string? lib = LibPath;
            if (string.IsNullOrEmpty(lib) || string.IsNullOrEmpty(ModelDir))
                Skip($"Native tests need {LibEnv} and {ModelDirEnv}.");
            if (!File.Exists(lib))
                Skip($"{LibEnv}='{lib}' does not exist.");
            var backend = NativeBackend.Shared;
            backend.EnsureLoaded();
            return backend;
        }

        /// <summary>Path of mecari_&lt;name&gt;.bin.xz in UMECARI_TEST_MODEL_DIR (ignores the test when missing).</summary>
        public static string RequireModel(string name)
        {
            RequireNative();
            string path = Path.Combine(ModelDir!, "mecari_" + name + ".bin.xz");
            if (!File.Exists(path)) Skip($"Model '{path}' not found.", optional: name != RequiredModel);
            return path;
        }

        private static readonly object CacheGate = new object();
        private static readonly System.Collections.Generic.Dictionary<string, byte[]> Cache = new System.Collections.Generic.Dictionary<string, byte[]>();

        public static byte[] ModelBytes(string name)
        {
            string path = RequireModel(name);
            lock (CacheGate)
            {
                if (!Cache.TryGetValue(path, out var b))
                {
                    b = File.ReadAllBytes(path);
                    Cache[path] = b;
                }
                return b;
            }
        }
    }
}
