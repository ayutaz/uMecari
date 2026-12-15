#nullable enable
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace UMecari
{
    /// <summary>
    /// Helpers to obtain model bytes from places other than the download cache (a file shipped
    /// with the app, a stream from an asset system such as Addressables, StreamingAssets, ...)
    /// and to validate them against a <see cref="MecariModelSpec"/>.
    /// </summary>
    public static class MecariModelSource
    {
        /// <summary>Default upper bound for model bytes read without a spec (256 MiB).</summary>
        public const long DefaultMaxBytes = 256L * 1024 * 1024;

        /// <summary>Reads a model file. Validates size and SHA256 when <paramref name="spec"/> is given.</summary>
        public static byte[] LoadBytes(string path, MecariModelSpec? spec = null)
        {
            if (path is null) throw new ArgumentNullException(nameof(path));
            if (!File.Exists(path)) throw new MecariModelException($"Model file not found: {path}", MecariModelErrorKind.NotFound);
            long len = new FileInfo(path).Length;
            CheckSizeBeforeRead(len, spec, DefaultMaxBytes, path);
            byte[] bytes = File.ReadAllBytes(path);
            if (spec != null) Validate(bytes, spec, path);
            return bytes;
        }

        /// <summary>
        /// Async variant of <see cref="LoadBytes"/> (reads and hashes off the calling thread). In
        /// WebGL players (no threads) it runs <see cref="LoadBytes"/> inline and returns a completed task.
        /// </summary>
        public static Task<byte[]> LoadBytesAsync(string path, MecariModelSpec? spec = null, CancellationToken cancellationToken = default)
        {
            if (path is null) throw new ArgumentNullException(nameof(path));
            if (MecariTaskRunner.RunsInline)
            {
                // No thread pool: read synchronously (same size / SHA256 checks as the async path).
                return MecariTaskRunner.Run(() => LoadBytes(path, spec), cancellationToken);
            }
            return MecariTaskRunner.RunAsync(async () =>
            {
                if (!File.Exists(path)) throw new MecariModelException($"Model file not found: {path}", MecariModelErrorKind.NotFound);
                using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, useAsync: true);
                return await ReadAllAsync(fs, spec, DefaultMaxBytes, cancellationToken, path).ConfigureAwait(false);
            }, cancellationToken);
        }

        /// <summary>
        /// Reads the rest of <paramref name="stream"/>. Validates size and SHA256 when
        /// <paramref name="spec"/> is given; otherwise refuses more than <paramref name="maxBytes"/>.
        /// The stream is not disposed.
        /// </summary>
        public static byte[] ReadAll(Stream stream, MecariModelSpec? spec = null, long maxBytes = DefaultMaxBytes)
        {
            if (stream is null) throw new ArgumentNullException(nameof(stream));
            long limit = EffectiveLimit(spec, maxBytes);
            if (stream.CanSeek) CheckSizeBeforeRead(stream.Length - stream.Position, spec, maxBytes, null);
            using var ms = stream.CanSeek ? new MemoryStream(checked((int)(stream.Length - stream.Position))) : new MemoryStream();
            var buffer = new byte[1 << 16];
            int n;
            while ((n = stream.Read(buffer, 0, buffer.Length)) > 0)
            {
                if (ms.Length + n > limit) throw Overflow(spec, null, limit);
                ms.Write(buffer, 0, n);
            }
            byte[] bytes = ms.ToArray();
            if (spec != null) Validate(bytes, spec, null);
            return bytes;
        }

        /// <summary>Async variant of <see cref="ReadAll"/>.</summary>
        public static Task<byte[]> ReadAllAsync(Stream stream, MecariModelSpec? spec = null, long maxBytes = DefaultMaxBytes, CancellationToken cancellationToken = default) =>
            ReadAllAsync(stream, spec, maxBytes, cancellationToken, null);

        private static async Task<byte[]> ReadAllAsync(Stream stream, MecariModelSpec? spec, long maxBytes, CancellationToken ct, string? origin)
        {
            if (stream is null) throw new ArgumentNullException(nameof(stream));
            long limit = EffectiveLimit(spec, maxBytes);
            if (stream.CanSeek) CheckSizeBeforeRead(stream.Length - stream.Position, spec, maxBytes, origin);
            using var ms = stream.CanSeek ? new MemoryStream(checked((int)(stream.Length - stream.Position))) : new MemoryStream();
            var buffer = new byte[1 << 16];
            int n;
            while ((n = await stream.ReadAsync(buffer, 0, buffer.Length, ct).ConfigureAwait(false)) > 0)
            {
                if (ms.Length + n > limit) throw Overflow(spec, origin, limit);
                ms.Write(buffer, 0, n);
            }
            byte[] bytes = ms.ToArray();
            if (spec != null) Validate(bytes, spec, origin);
            return bytes;
        }

        /// <summary>Throws <see cref="MecariModelErrorKind.IntegrityMismatch"/> unless size and SHA256 match <paramref name="spec"/>.</summary>
        public static void Validate(ReadOnlySpan<byte> bytes, MecariModelSpec spec) => Validate(bytes, spec, null);

        private static void Validate(ReadOnlySpan<byte> bytes, MecariModelSpec spec, string? origin)
        {
            if (spec is null) throw new ArgumentNullException(nameof(spec));
            string where = origin is null ? "" : $" ({origin})";
            if (bytes.Length != spec.SizeBytes)
            {
                throw new MecariModelException(
                    $"Model bytes{where} have {bytes.Length} bytes, expected {spec.SizeBytes} for {spec.Name}", MecariModelErrorKind.IntegrityMismatch);
            }
            string hash = MecariModelManager.ComputeSha256(bytes);
            if (hash != spec.Sha256)
            {
                throw new MecariModelException(
                    $"Model bytes{where} have SHA256 {hash}, expected {spec.Sha256} for {spec.Name}", MecariModelErrorKind.IntegrityMismatch);
            }
        }

        /// <summary>True when size and SHA256 match <paramref name="spec"/>.</summary>
        public static bool Matches(ReadOnlySpan<byte> bytes, MecariModelSpec spec)
        {
            if (spec is null) throw new ArgumentNullException(nameof(spec));
            return bytes.Length == spec.SizeBytes && MecariModelManager.ComputeSha256(bytes) == spec.Sha256;
        }

        /// <summary>
        /// Identifies official model bytes (size pre-filter, then SHA256). Useful to label bytes
        /// that came from an asset system with their catalog name.
        /// </summary>
        public static bool TryIdentify(ReadOnlySpan<byte> bytes, out MecariModelSpec spec)
        {
            spec = null!;
            string? hash = null;
            foreach (var s in MecariModelCatalog.All)
            {
                if (s.SizeBytes != bytes.Length) continue;
                hash ??= MecariModelManager.ComputeSha256(bytes);
                if (hash == s.Sha256)
                {
                    spec = s;
                    return true;
                }
            }
            return false;
        }

        private static long EffectiveLimit(MecariModelSpec? spec, long maxBytes)
        {
            if (spec != null) return spec.SizeBytes;
            if (maxBytes <= 0) throw new ArgumentOutOfRangeException(nameof(maxBytes));
            return Math.Min(maxBytes, int.MaxValue - 64);
        }

        private static void CheckSizeBeforeRead(long length, MecariModelSpec? spec, long maxBytes, string? origin)
        {
            if (spec != null)
            {
                if (length != spec.SizeBytes)
                {
                    string where = origin is null ? "Model bytes" : origin;
                    throw new MecariModelException(
                        $"{where} has {length} bytes, expected {spec.SizeBytes} for {spec.Name}", MecariModelErrorKind.IntegrityMismatch);
                }
                return;
            }
            long limit = EffectiveLimit(null, maxBytes);
            if (length > limit) throw TooLarge(origin, limit);
        }

        private static MecariModelException Overflow(MecariModelSpec? spec, string? origin, long limit) =>
            spec != null
                ? new MecariModelException($"{origin ?? "Model stream"} is longer than {spec.SizeBytes} bytes expected for {spec.Name}", MecariModelErrorKind.IntegrityMismatch)
                : TooLarge(origin, limit);

        private static MecariModelException TooLarge(string? origin, long limit) =>
            new MecariModelException($"{origin ?? "Model stream"} exceeds {limit} bytes", MecariModelErrorKind.TooLarge);
    }
}
