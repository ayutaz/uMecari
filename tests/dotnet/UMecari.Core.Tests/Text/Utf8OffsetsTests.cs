#nullable enable
using System;
using System.Text;
using NUnit.Framework;
using UMecari.Text;

namespace UMecari.Tests.Text
{
    [TestFixture]
    public sealed class Utf8OffsetsTests
    {
        private static void AssertMatchesEncoder(string s)
        {
            var map = Utf8Offsets.Build(s);
            Assert.That(map.Utf16Length, Is.EqualTo(s.Length));
            Assert.That(map.Utf8Length, Is.EqualTo(Encoding.UTF8.GetByteCount(s)));
            // Every UTF-16 boundary that is not inside a surrogate pair round-trips.
            for (int i = 0; i <= s.Length; i++)
            {
                bool inside = i > 0 && i < s.Length && char.IsHighSurrogate(s[i - 1]) && char.IsLowSurrogate(s[i]);
                Assert.That(map.TryToUtf8(i, out int b), Is.EqualTo(!inside), $"index {i}");
                if (inside) continue;
                Assert.That(b, Is.EqualTo(Encoding.UTF8.GetByteCount(s.Substring(0, i))), $"index {i}");
                Assert.That(map.ToUtf16(b), Is.EqualTo(i));
            }
        }

        [Test]
        public void Ascii_IsIdentity()
        {
            var map = Utf8Offsets.Build("hello world");
            Assert.That(map.IsAscii, Is.True);
            Assert.That(map.Utf8Length, Is.EqualTo(11));
            for (int i = 0; i <= 11; i++)
            {
                Assert.That(map.ToUtf16(i), Is.EqualTo(i));
                Assert.That(map.ToUtf8(i), Is.EqualTo(i));
            }
        }

        [Test]
        public void Empty()
        {
            var map = Utf8Offsets.Build("");
            Assert.That(map.Utf8Length, Is.EqualTo(0));
            Assert.That(map.ToUtf16(0), Is.EqualTo(0));
            Assert.That(map.TryToUtf16(1, out _), Is.False);
        }

        [TestCase("é")]          // 2 bytes
        [TestCase("aéb")]
        [TestCase("日本語")]       // 3 bytes
        [TestCase("😀")]          // 4 bytes, surrogate pair
        [TestCase("a😀b😀c")]
        [TestCase("👨‍👩‍👧")]   // ZWJ sequence
        [TestCase("éx")]    // combining acute
        [TestCase("が")]    // combining voiced mark
        [TestCase("a\r\nb")]
        [TestCase("\0x\0")]
        public void MatchesUtf8Encoder(string s) => AssertMatchesEncoder(s);

        [Test]
        public void MultiByte_Offsets()
        {
            var map = Utf8Offsets.Build("aé日😀");
            Assert.That(map.Utf8Length, Is.EqualTo(1 + 2 + 3 + 4));
            Assert.That(map.ToUtf16(0), Is.EqualTo(0));
            Assert.That(map.ToUtf16(1), Is.EqualTo(1));
            Assert.That(map.ToUtf16(3), Is.EqualTo(2));
            Assert.That(map.ToUtf16(6), Is.EqualTo(3));
            Assert.That(map.ToUtf16(10), Is.EqualTo(5));
            Assert.That(map.IsAscii, Is.False);
        }

        [Test]
        public void MidCodePoint_And_OutOfRange_AreRejected()
        {
            var map = Utf8Offsets.Build("日😀");
            Assert.That(map.TryToUtf16(1, out _), Is.False);
            Assert.That(map.TryToUtf16(2, out _), Is.False);
            Assert.That(map.TryToUtf16(4, out _), Is.False);
            Assert.That(map.TryToUtf16(6, out _), Is.False);
            Assert.That(map.TryToUtf16(-1, out _), Is.False);
            Assert.That(map.TryToUtf16(8, out _), Is.False);
            Assert.That(map.TryToUtf16(7, out int end), Is.True);
            Assert.That(end, Is.EqualTo(3));
            Assert.Throws<ArgumentOutOfRangeException>(() => map.ToUtf16(1));
            Assert.Throws<ArgumentOutOfRangeException>(() => map.ToUtf16(100));
            Assert.That(map.TryToUtf8(2, out _), Is.False, "between surrogate halves");
            Assert.Throws<ArgumentOutOfRangeException>(() => map.ToUtf8(2));
            Assert.Throws<ArgumentOutOfRangeException>(() => map.ToUtf8(4));
        }

        [Test]
        public void AsciiMap_OutOfRange()
        {
            var map = Utf8Offsets.Build("abc");
            Assert.That(map.TryToUtf16(4, out _), Is.False);
            Assert.That(map.TryToUtf8(-1, out _), Is.False);
        }

        [Test]
        public void LoneSurrogates_CountAsThreeBytes()
        {
            string s = "a\uD800b\uDC00";
            var map = Utf8Offsets.Build(s);
            Assert.That(map.HasLoneSurrogates, Is.True);
            Assert.That(map.Utf8Length, Is.EqualTo(Encoding.UTF8.GetByteCount(s)));
            Assert.That(map.Utf8Length, Is.EqualTo(1 + 3 + 1 + 3));
            Assert.That(map.ToUtf16(4), Is.EqualTo(2));
            Assert.That(map.ToUtf16(8), Is.EqualTo(4));
            Assert.That(Utf8Offsets.Build("😀").HasLoneSurrogates, Is.False);
        }

        [Test]
        public void CodePointIndex_CountsPairsOnce()
        {
            string s = "a😀b";
            Assert.That(Utf8Offsets.CodePointIndex(s, 0), Is.EqualTo(0));
            Assert.That(Utf8Offsets.CodePointIndex(s, 1), Is.EqualTo(1));
            Assert.That(Utf8Offsets.CodePointIndex(s, 3), Is.EqualTo(2));
            Assert.That(Utf8Offsets.CodePointIndex(s, 4), Is.EqualTo(3));
            Assert.That(Utf8Offsets.CodePointIndex("é", 2), Is.EqualTo(2));
            Assert.Throws<ArgumentOutOfRangeException>(() => Utf8Offsets.CodePointIndex(s, 5));
        }

        [Test]
        public void Null_Throws()
        {
            Assert.Throws<ArgumentNullException>(() => Utf8Offsets.Build(null!));
        }
    }
}
