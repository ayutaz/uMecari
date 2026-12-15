#nullable enable
using System;

namespace UMecari
{
    /// <summary>Base class of all uMecari exceptions.</summary>
    public class MecariException : Exception
    {
        public MecariException(string message) : base(message) { }
        public MecariException(string message, Exception? inner) : base(message, inner) { }
    }

    /// <summary>Native status codes of C ABI v1 (same numeric values as absl::StatusCode).</summary>
    public enum MecariStatusCode
    {
        Ok = 0,
        Cancelled = 1,
        Unknown = 2,
        InvalidArgument = 3,
        NotFound = 5,
        ResourceExhausted = 8,
        FailedPrecondition = 9,
        OutOfRange = 11,
        Unimplemented = 12,
        Internal = 13,
    }

    /// <summary>Native library missing, failed to load, ABI mismatch, or a native call failed.</summary>
    public class MecariNativeException : MecariException
    {
        public MecariNativeException(string message, MecariStatusCode status = MecariStatusCode.Unknown, Exception? inner = null)
            : base(message, inner) { Status = status; }
        public MecariStatusCode Status { get; }
    }

    /// <summary>Model not found, download failure, hash mismatch, or rejected by the loader.</summary>
    public class MecariModelException : MecariException
    {
        public MecariModelException(string message, MecariModelErrorKind kind = MecariModelErrorKind.LoadFailed, Exception? inner = null)
            : base(message, inner) { Kind = kind; }
        public MecariModelErrorKind Kind { get; }
    }

    public enum MecariModelErrorKind
    {
        NotFound = 0,
        DownloadFailed = 1,
        IntegrityMismatch = 2,
        LoadFailed = 3,
        TooLarge = 4,
        Busy = 5,
    }

    /// <summary>Analysis failed (e.g. invalid UTF-8 input reported by the native library).</summary>
    public class MecariAnalysisException : MecariException
    {
        public MecariAnalysisException(string message, MecariStatusCode status = MecariStatusCode.Unknown, Exception? inner = null)
            : base(message, inner) { Status = status; }
        public MecariStatusCode Status { get; }
    }
}
