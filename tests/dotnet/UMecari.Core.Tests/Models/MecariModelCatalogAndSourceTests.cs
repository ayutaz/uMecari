#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using UMecari;

namespace UMecari.Core.Tests.Models
{
    [TestFixture]
    public class MecariModelCatalogTests
    {
        [Test]
        public void Catalog_MatchesOfficialRelease()
        {
            Assert.That(MecariModelCatalog.Release, Is.EqualTo("models-20261212"));
            Assert.That(MecariModelCatalog.All.Count, Is.EqualTo(5));
            Assert.That(MecariModelCatalog.Required.Select(s => s.Model),
                Is.EqualTo(new[] { MecariModel.Readings, MecariModel.ReadingsPitch, MecariModel.Prons, MecariModel.PronsPitch }));

            var pp = MecariModelCatalog.Get(MecariModel.PronsPitch);
            Assert.That(pp.Name, Is.EqualTo("prons_pitch"));
            Assert.That(pp.FileName, Is.EqualTo("mecari_prons_pitch.bin.xz"));
            Assert.That(pp.SizeBytes, Is.EqualTo(25876900));
            Assert.That(pp.Sha256, Is.EqualTo("43c1a804539430e2551fcabe7b6f5ee8f5de0052d3d44602797afbee0a3f27f3"));
            Assert.That(pp.Url, Is.EqualTo("https://github.com/google/mecari/releases/download/models-20261212/mecari_prons_pitch.bin.xz"));
            Assert.That(pp.PronType, Is.EqualTo(MecariPronType.Prons));
            Assert.That(pp.HasPitchAccent, Is.True);

            var t = MecariModelCatalog.Get(MecariModel.Tenji);
            Assert.That(t.IsRequired, Is.False);
            Assert.That(t.PronType, Is.EqualTo(MecariPronType.Tenji));
            Assert.That(MecariModelCatalog.Get(MecariModel.Readings).SizeBytes, Is.EqualTo(14992092));
            Assert.That(MecariModelCatalog.Get(MecariModel.ReadingsPitch).Sha256, Is.EqualTo("dfc832f0590f326f6d24915411004bd76af33cee17eac738635e97c1dd1bbfb8"));
            Assert.That(MecariModelCatalog.Get(MecariModel.Prons).Sha256, Is.EqualTo("c013b553e07ad08162434b6b8ae463d26247989891f819c89e9ad13f37e5bad5"));

            foreach (var s in MecariModelCatalog.All)
            {
                Assert.That(MecariModelCatalog.Get(s.Model), Is.SameAs(s));
                Assert.That(s.Url, Does.StartWith(MecariModelCatalog.BaseUrl));
                Assert.That(s.Release, Is.EqualTo(MecariModelCatalog.Release));
            }
        }

        [TestCase("prons_pitch", MecariModel.PronsPitch)]
        [TestCase("PronsPitch", MecariModel.PronsPitch)]
        [TestCase("prons-pitch", MecariModel.PronsPitch)]
        [TestCase("mecari_prons_pitch.bin.xz", MecariModel.PronsPitch)]
        [TestCase("mecari_readings.bin", MecariModel.Readings)]
        [TestCase(" TENJI ", MecariModel.Tenji)]
        [TestCase("readings_pitch", MecariModel.ReadingsPitch)]
        public void TryParseName_Accepts(string name, MecariModel expected)
        {
            Assert.That(MecariModelCatalog.TryParseName(name, out var m), Is.True);
            Assert.That(m, Is.EqualTo(expected));
        }

        [TestCase("")]
        [TestCase("pitch")]
        [TestCase("mecari_pron_aligner.bin")]
        public void TryParseName_Rejects(string name)
        {
            Assert.That(MecariModelCatalog.TryParseName(name, out _), Is.False);
        }

        [Test]
        public void TryGetByFileName_And_WithUrl()
        {
            Assert.That(MecariModelCatalog.TryGetByFileName("some/dir/mecari_prons.bin.xz", out var s), Is.True);
            Assert.That(s.Model, Is.EqualTo(MecariModel.Prons));
            var mirror = s.WithUrl("https://mirror.example/mecari_prons.bin.xz");
            Assert.That(mirror.Url, Is.EqualTo("https://mirror.example/mecari_prons.bin.xz"));
            Assert.That(mirror.Sha256, Is.EqualTo(s.Sha256));
            Assert.That(mirror.SizeBytes, Is.EqualTo(s.SizeBytes));
        }

        [Test]
        public void Spec_RejectsBadInput()
        {
            string sha = new string('A', 64);
            var ok = new MecariModelSpec(MecariModel.Prons, "x", "x.bin", sha, 1, "u", "r", MecariPronType.Prons, false, true);
            Assert.That(ok.Sha256, Is.EqualTo(new string('a', 64)));
            Assert.Throws<ArgumentException>(() => new MecariModelSpec(MecariModel.Prons, "x", "../x.bin", sha, 1, "u", "r", MecariPronType.Prons, false, true));
            Assert.Throws<ArgumentException>(() => new MecariModelSpec(MecariModel.Prons, "x", "x.bin", "abc", 1, "u", "r", MecariPronType.Prons, false, true));
            Assert.Throws<ArgumentOutOfRangeException>(() => new MecariModelSpec(MecariModel.Prons, "x", "x.bin", sha, 0, "u", "r", MecariPronType.Prons, false, true));
            Assert.Throws<ArgumentException>(() => new MecariModelSpec(MecariModel.Prons, "x", "x.bin", sha, 1, "u", "a/b", MecariPronType.Prons, false, true));
        }

        [Test]
        public void DownloadProgress_Fraction()
        {
            Assert.That(new MecariDownloadProgress(MecariModel.Prons, 50, 200).Fraction, Is.EqualTo(0.25));
            Assert.That(new MecariDownloadProgress(MecariModel.Prons, 50, null).Fraction, Is.Null);
            Assert.That(new MecariDownloadProgress(MecariModel.Prons, 500, 200).Fraction, Is.EqualTo(1.0));
        }
    }

    [TestFixture]
    public class MecariModelSourceTests
    {
        private string _dir = "";

        [SetUp] public void SetUp() => _dir = ModelTestUtil.NewTempDir();
        [TearDown] public void TearDown() => ModelTestUtil.TryDeleteDir(_dir);

        [Test]
        public async Task LoadBytes_FromFile_ValidatesSpec()
        {
            var content = ModelTestUtil.FakeBytes(5000);
            var spec = ModelTestUtil.FakeSpec(MecariModel.Prons, content);
            string path = Path.Combine(_dir, "m.bin");
            File.WriteAllBytes(path, content);

            Assert.That(MecariModelSource.LoadBytes(path), Is.EqualTo(content));
            Assert.That(MecariModelSource.LoadBytes(path, spec), Is.EqualTo(content));
            Assert.That(await MecariModelSource.LoadBytesAsync(path, spec), Is.EqualTo(content));

            var other = ModelTestUtil.FakeSpec(MecariModel.Prons, ModelTestUtil.FakeBytes(5000, seed: 7));
            var ex = Assert.Throws<MecariModelException>(() => MecariModelSource.LoadBytes(path, other));
            Assert.That(ex!.Kind, Is.EqualTo(MecariModelErrorKind.IntegrityMismatch));
            var ex2 = Assert.ThrowsAsync<MecariModelException>(() => MecariModelSource.LoadBytesAsync(path, other));
            Assert.That(ex2!.Kind, Is.EqualTo(MecariModelErrorKind.IntegrityMismatch));

            var missing = Assert.Throws<MecariModelException>(() => MecariModelSource.LoadBytes(Path.Combine(_dir, "nope.bin")));
            Assert.That(missing!.Kind, Is.EqualTo(MecariModelErrorKind.NotFound));
        }

        [Test]
        public async Task ReadAll_FromStream_SeekableAndNot()
        {
            var content = ModelTestUtil.FakeBytes(200_000);
            var spec = ModelTestUtil.FakeSpec(MecariModel.Prons, content);
            Assert.That(MecariModelSource.ReadAll(new MemoryStream(content), spec), Is.EqualTo(content));
            Assert.That(await MecariModelSource.ReadAllAsync(new NonSeekableStream(content), spec), Is.EqualTo(content));
            Assert.That(MecariModelSource.ReadAll(new NonSeekableStream(content)), Is.EqualTo(content));

            var tooLarge = Assert.Throws<MecariModelException>(() => MecariModelSource.ReadAll(new NonSeekableStream(content), null, maxBytes: 1000));
            Assert.That(tooLarge!.Kind, Is.EqualTo(MecariModelErrorKind.TooLarge));

            var bad = new byte[content.Length];
            var mismatch = Assert.Throws<MecariModelException>(() => MecariModelSource.ReadAll(new NonSeekableStream(bad), spec));
            Assert.That(mismatch!.Kind, Is.EqualTo(MecariModelErrorKind.IntegrityMismatch));
            var longer = Assert.Throws<MecariModelException>(() => MecariModelSource.ReadAll(new NonSeekableStream(new byte[content.Length + 1]), spec));
            Assert.That(longer!.Kind, Is.EqualTo(MecariModelErrorKind.IntegrityMismatch));
        }

        [Test]
        public void Validate_Matches_TryIdentify()
        {
            var content = ModelTestUtil.FakeBytes(1234);
            var spec = ModelTestUtil.FakeSpec(MecariModel.Prons, content);
            Assert.DoesNotThrow(() => MecariModelSource.Validate(content, spec));
            Assert.That(MecariModelSource.Matches(content, spec), Is.True);
            Assert.That(MecariModelSource.Matches(new byte[1234], spec), Is.False);
            Assert.That(MecariModelSource.TryIdentify(content, out _), Is.False);
        }

        private sealed class NonSeekableStream : Stream
        {
            private readonly MemoryStream _inner;
            public NonSeekableStream(byte[] data) { _inner = new MemoryStream(data); }
            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => throw new NotSupportedException();
            public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
            public override void Flush() { }
            public override int Read(byte[] buffer, int offset, int count) => _inner.Read(buffer, offset, Math.Min(count, 7777));
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        }
    }
}
