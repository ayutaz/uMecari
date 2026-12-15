#nullable enable
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using UMecari.Json;

namespace UMecari.Tests.Json
{
    [TestFixture]
    public sealed class MecariJsonReaderTests
    {
        private static string ReadSingleString(string jsonLiteral)
        {
            var r = new MecariJsonReader(jsonLiteral);
            Assert.That(r.Read(), Is.True);
            Assert.That(r.TokenType, Is.EqualTo(MecariJsonToken.String));
            string s = r.GetString();
            Assert.That(r.Read(), Is.False);
            return s;
        }

        [Test]
        public void TokenSequence()
        {
            var r = new MecariJsonReader(" { \"a\" : [1, true, false, null, \"x\"], \"b\": {} } ");
            var seen = new List<MecariJsonToken>();
            while (r.Read()) seen.Add(r.TokenType);
            Assert.That(seen, Is.EqualTo(new[]
            {
                MecariJsonToken.StartObject, MecariJsonToken.PropertyName, MecariJsonToken.StartArray,
                MecariJsonToken.Number, MecariJsonToken.True, MecariJsonToken.False, MecariJsonToken.Null,
                MecariJsonToken.String, MecariJsonToken.EndArray, MecariJsonToken.PropertyName,
                MecariJsonToken.StartObject, MecariJsonToken.EndObject, MecariJsonToken.EndObject,
            }));
        }

        [Test]
        public void Skip_NestedUnknownValues()
        {
            var r = new MecariJsonReader("{\"u\":{\"x\":[1,{\"y\":[[],{}]},\"]}\"]},\"v\":[[[]]],\"w\":3,\"k\":\"ok\"}");
            r.ReadExpect(MecariJsonToken.StartObject);
            string? k = null;
            while (r.Read() && r.TokenType == MecariJsonToken.PropertyName)
            {
                if (r.ValueEquals("k")) { r.Read(); k = r.GetString(); }
                else r.Skip();
            }
            Assert.That(r.TokenType, Is.EqualTo(MecariJsonToken.EndObject));
            Assert.That(k, Is.EqualTo("ok"));
            Assert.That(r.Read(), Is.False);
        }

        [Test]
        public void SimpleEscapes()
        {
            Assert.That(ReadSingleString("\"a\\\"b\\\\c\\/d\\be\\ff\\ng\\rh\\ti\""), Is.EqualTo("a\"b\\c/d\be\ff\ng\rh\ti"));
        }

        [Test]
        public void UnicodeEscapes()
        {
            Assert.That(ReadSingleString("\"\\u0041\\u00e9\\u65E5\""), Is.EqualTo("Aé日"));
            Assert.That(ReadSingleString("\"\\u0000x\\u001f\""), Is.EqualTo("\0x\u001f"));
            Assert.That(ReadSingleString("\"\\ud83d\\ude00\""), Is.EqualTo("😀"));
        }

        [Test]
        public void RawUtf8()
        {
            Assert.That(ReadSingleString("\"東京都😀e\u0301\""), Is.EqualTo("東京都😀e\u0301"));
        }

        [Test]
        public void UnescapedString_ValueEquals()
        {
            var r = new MecariJsonReader("{\"pron\":1,\"p\\u0072on\":2}");
            r.Read(); r.Read();
            Assert.That(r.ValueEquals("pron"), Is.True);
            Assert.That(r.ValueEquals("pro"), Is.False);
            r.Read(); r.Read();
            Assert.That(r.ValueEquals("pron"), Is.True, "escaped property name");
        }

        [TestCase("0", 0L)]
        [TestCase("-12", -12L)]
        [TestCase("9223372036854775807", long.MaxValue)]
        [TestCase("-9223372036854775808", long.MinValue)]
        public void Integers(string json, long expected)
        {
            var r = new MecariJsonReader(json);
            r.Read();
            Assert.That(r.GetInt64(), Is.EqualTo(expected));
        }

        [TestCase("9223372036854775808")]
        [TestCase("-9223372036854775809")]
        [TestCase("99999999999999999999")]
        [TestCase("1.5")]
        [TestCase("1e3")]
        public void Integers_Rejected(string json)
        {
            var r = new MecariJsonReader(json);
            r.Read();
            Assert.Throws<MecariJsonException>(() => r.GetInt64());
        }

        [Test]
        public void Int32_Overflow()
        {
            var r = new MecariJsonReader("2147483648");
            r.Read();
            Assert.Throws<MecariJsonException>(() => r.GetInt32());
        }

        [TestCase("-1.25e2", -125.0)]
        [TestCase("2.5E-1", 0.25)]
        [TestCase("3", 3.0)]
        public void Doubles(string json, double expected)
        {
            var r = new MecariJsonReader(json);
            r.Read();
            Assert.That(r.GetDouble(), Is.EqualTo(expected));
        }

        [TestCase("[1,]")]
        [TestCase("{\"a\":1,}")]
        [TestCase("[,1]")]
        [TestCase("{,}")]
        [TestCase("\"abc")]
        [TestCase("\"a\nb\"")]
        [TestCase("\"a\u0001b\"")]
        [TestCase("{} x")]
        [TestCase("1 2")]
        [TestCase("{\"a\" 1}")]
        [TestCase("{1:2}")]
        [TestCase("[1 2]")]
        [TestCase("tru")]
        [TestCase("nul")]
        [TestCase("01")]
        [TestCase("-")]
        [TestCase("1.")]
        [TestCase("1e")]
        [TestCase("\"\\x\"")]
        [TestCase("\"\\u12G4\"")]
        [TestCase("\"\\u12\"")]
        [TestCase("[")]
        [TestCase("{\"a\":")]
        [TestCase("")]
        [TestCase("   ")]
        [TestCase("]")]
        public void Malformed_Throws(string json)
        {
            Assert.Throws<MecariJsonException>(() =>
            {
                var r = new MecariJsonReader(json);
                while (r.Read())
                {
                    if (r.TokenType == MecariJsonToken.String) r.GetString();
                }
            });
        }

        [Test]
        public void DepthLimit()
        {
            string ok = new string('[', 256) + new string(']', 256);
            Assert.DoesNotThrow(() => MecariJsonReader.ParseValue(ok));
            string deep = new string('[', 257) + new string(']', 257);
            Assert.Throws<MecariJsonException>(() => MecariJsonReader.ParseValue(deep));
        }

        [Test]
        public void ParseValue_Dom()
        {
            var v = MecariJsonReader.ParseValue("{\"a\":[1,-2.5,\"s\",true,null],\"b\":{\"c\":false}}");
            var d = (Dictionary<string, object?>)v!;
            var a = (List<object?>)d["a"]!;
            Assert.That(a[0], Is.EqualTo(1L));
            Assert.That(a[1], Is.EqualTo(-2.5));
            Assert.That(a[2], Is.EqualTo("s"));
            Assert.That(a[3], Is.EqualTo(true));
            Assert.That(a[4], Is.Null);
            Assert.That(((Dictionary<string, object?>)d["b"]!)["c"], Is.EqualTo(false));
        }

        [Test]
        public void TypeMismatch_Throws()
        {
            var r = new MecariJsonReader("[1]");
            r.Read(); r.Read();
            Assert.Throws<MecariJsonException>(() => r.GetString());
            Assert.Throws<MecariJsonException>(() => r.GetBoolean());
        }

        [Test]
        public void LargeDocument()
        {
            var sb = new StringBuilder("[");
            for (int i = 0; i < 10000; i++) { if (i > 0) sb.Append(','); sb.Append("{\"i\":").Append(i).Append(",\"s\":\"日本\\n\"}"); }
            sb.Append(']');
            var list = (List<object?>)MecariJsonReader.ParseValue(sb.ToString())!;
            Assert.That(list.Count, Is.EqualTo(10000));
            Assert.That(((Dictionary<string, object?>)list[9999]!)["s"], Is.EqualTo("日本\n"));
        }
    }
}
