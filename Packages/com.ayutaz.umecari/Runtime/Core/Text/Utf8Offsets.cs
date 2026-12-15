#nullable enable
using System;

namespace UMecari.Text
{
    /// <summary>
    /// Maps UTF-8 byte offsets of a string to UTF-16 code unit indices (C# string indices)
    /// and back. Built once per string in O(n); lookups are O(1).
    /// </summary>
    /// <remarks>
    /// The byte layout is exactly what <see cref="System.Text.Encoding.UTF8"/> produces for
    /// the string, which is what uMecari sends to the native library:
    /// <list type="bullet">
    /// <item>U+0000..U+007F = 1 byte, U+0080..U+07FF = 2 bytes, other BMP = 3 bytes.</item>
    /// <item>A valid surrogate pair (one supplementary code point, e.g. most emoji) = 4 bytes
    /// and 2 UTF-16 code units. Offsets that fall between the two units are not representable.</item>
    /// <item>A lone (unpaired) surrogate is encoded by .NET as U+FFFD (3 bytes) and maps to one
    /// UTF-16 code unit; see <see cref="HasLoneSurrogates"/>.</item>
    /// </list>
    /// Combining marks are separate code points and therefore get their own offsets.
    /// </remarks>
    public sealed class Utf8Offsets
    {
        // null when the string is pure ASCII (identity mapping).
        private readonly int[]? _byteToUtf16; // length Utf8Length + 1, -1 inside a code point
        private readonly int[]? _utf16ToByte; // length Utf16Length + 1, -1 between surrogate halves

        private Utf8Offsets(int utf16Length, int utf8Length, int[]? byteToUtf16, int[]? utf16ToByte, bool hasLoneSurrogates)
        {
            Utf16Length = utf16Length;
            Utf8Length = utf8Length;
            _byteToUtf16 = byteToUtf16;
            _utf16ToByte = utf16ToByte;
            HasLoneSurrogates = hasLoneSurrogates;
        }

        /// <summary>Length of the string in UTF-16 code units.</summary>
        public int Utf16Length { get; }

        /// <summary>Length of the string in UTF-8 bytes.</summary>
        public int Utf8Length { get; }

        /// <summary>
        /// True when the string contains unpaired surrogates. They are sent to the native
        /// library as U+FFFD, so native surfaces differ from the C# slice for those characters.
        /// </summary>
        public bool HasLoneSurrogates { get; }

        /// <summary>True when the mapping is the identity (pure ASCII text).</summary>
        public bool IsAscii => _byteToUtf16 == null;

        /// <summary>Builds the offset map of <paramref name="text"/>.</summary>
        public static Utf8Offsets Build(string text)
        {
            if (text == null) throw new ArgumentNullException(nameof(text));
            int n = text.Length;
            int byteCount = 0;
            bool ascii = true;
            bool lone = false;
            for (int i = 0; i < n; i++)
            {
                char c = text[i];
                if (c < 0x80) { byteCount += 1; continue; }
                ascii = false;
                if (c < 0x800) { byteCount += 2; }
                else if (char.IsHighSurrogate(c) && i + 1 < n && char.IsLowSurrogate(text[i + 1])) { byteCount += 4; i++; }
                else
                {
                    if (char.IsSurrogate(c)) lone = true;
                    byteCount += 3;
                }
            }
            if (ascii) return new Utf8Offsets(n, n, null, null, false);

            var b2u = new int[byteCount + 1];
            var u2b = new int[n + 1];
            int pos = 0;
            for (int i = 0; i < n; i++)
            {
                char c = text[i];
                int len;
                bool pair = false;
                if (c < 0x80) len = 1;
                else if (c < 0x800) len = 2;
                else if (char.IsHighSurrogate(c) && i + 1 < n && char.IsLowSurrogate(text[i + 1])) { len = 4; pair = true; }
                else len = 3;

                b2u[pos] = i;
                for (int k = 1; k < len; k++) b2u[pos + k] = -1;
                u2b[i] = pos;
                if (pair)
                {
                    u2b[i + 1] = -1;
                    i++;
                }
                pos += len;
            }
            b2u[byteCount] = n;
            u2b[n] = byteCount;
            return new Utf8Offsets(n, byteCount, b2u, u2b, lone);
        }

        /// <summary>
        /// Converts a UTF-8 byte offset to a UTF-16 index. Returns false when the offset is
        /// out of range or not on a code point boundary.
        /// </summary>
        public bool TryToUtf16(long byteOffset, out int utf16Index)
        {
            utf16Index = -1;
            if (byteOffset < 0 || byteOffset > Utf8Length) return false;
            if (_byteToUtf16 == null) { utf16Index = (int)byteOffset; return true; }
            int v = _byteToUtf16[(int)byteOffset];
            if (v < 0) return false;
            utf16Index = v;
            return true;
        }

        /// <summary>Converts a UTF-8 byte offset to a UTF-16 index; throws when invalid.</summary>
        public int ToUtf16(long byteOffset)
        {
            if (!TryToUtf16(byteOffset, out int idx))
                throw new ArgumentOutOfRangeException(nameof(byteOffset), byteOffset,
                    $"UTF-8 offset {byteOffset} is out of range [0,{Utf8Length}] or not on a code point boundary.");
            return idx;
        }

        /// <summary>
        /// Converts a UTF-16 index to a UTF-8 byte offset. Returns false when out of range or
        /// between the two halves of a surrogate pair.
        /// </summary>
        public bool TryToUtf8(int utf16Index, out int byteOffset)
        {
            byteOffset = -1;
            if (utf16Index < 0 || utf16Index > Utf16Length) return false;
            if (_utf16ToByte == null) { byteOffset = utf16Index; return true; }
            int v = _utf16ToByte[utf16Index];
            if (v < 0) return false;
            byteOffset = v;
            return true;
        }

        /// <summary>Converts a UTF-16 index to a UTF-8 byte offset; throws when invalid.</summary>
        public int ToUtf8(int utf16Index)
        {
            if (!TryToUtf8(utf16Index, out int b))
                throw new ArgumentOutOfRangeException(nameof(utf16Index), utf16Index,
                    $"UTF-16 index {utf16Index} is out of range [0,{Utf16Length}] or inside a surrogate pair.");
            return b;
        }

        /// <summary>
        /// Converts UTF-8 offsets to Unicode code point offsets (as used by Python bindings):
        /// counts code points in <paramref name="text"/> before UTF-16 index <paramref name="utf16Index"/>.
        /// </summary>
        public static int CodePointIndex(string text, int utf16Index)
        {
            if (text == null) throw new ArgumentNullException(nameof(text));
            if (utf16Index < 0 || utf16Index > text.Length) throw new ArgumentOutOfRangeException(nameof(utf16Index));
            int cp = 0;
            for (int i = 0; i < utf16Index; i++)
            {
                if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]) && i + 1 < utf16Index) i++;
                cp++;
            }
            return cp;
        }
    }
}
