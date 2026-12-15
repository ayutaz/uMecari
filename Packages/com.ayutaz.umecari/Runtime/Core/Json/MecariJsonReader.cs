#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace UMecari.Json
{
    /// <summary>Token kinds produced by <see cref="MecariJsonReader"/>.</summary>
    public enum MecariJsonToken
    {
        None = 0,
        StartObject,
        EndObject,
        StartArray,
        EndArray,
        PropertyName,
        String,
        Number,
        True,
        False,
        Null,
    }

    /// <summary>Malformed JSON.</summary>
    public sealed class MecariJsonException : FormatException
    {
        public MecariJsonException(string message, int position)
            : base($"{message} (at character {position})") { Position = position; }

        /// <summary>UTF-16 index in the JSON text where the error was detected.</summary>
        public int Position { get; }
    }

    /// <summary>
    /// Minimal forward-only JSON pull reader over a string (RFC 8259). No reflection, no
    /// dynamic code: safe under IL2CPP / AOT and managed code stripping.
    /// Strings without escapes are returned as a single substring; numbers are parsed
    /// without allocations when they are integers.
    /// </summary>
    public sealed class MecariJsonReader
    {
        private const int MaxDepth = 256;

        private readonly string _json;
        private int _pos;
        private MecariJsonToken _token;
        private int _valueStart;   // for strings: index after the opening quote; numbers: first char
        private int _valueEnd;     // for strings: index of closing quote; numbers: index after last char
        private bool _valueHasEscapes;
        // Container stack: true = object, false = array.
        private readonly Stack<bool> _stack = new Stack<bool>();
        private bool _expectValueOrEnd;   // just after '[' or '{'
        private bool _afterPropertyName;
        private bool _done;
        private StringBuilder? _sb;

        public MecariJsonReader(string json)
        {
            _json = json ?? throw new ArgumentNullException(nameof(json));
        }

        public MecariJsonToken TokenType => _token;

        /// <summary>Current nesting depth (number of open containers).</summary>
        public int Depth => _stack.Count;

        /// <summary>Character position of the reader.</summary>
        public int Position => _pos;

        /// <summary>Advances to the next token. Returns false at the end of the document.</summary>
        public bool Read()
        {
            SkipWhitespace();
            if (_done)
            {
                if (_pos < _json.Length) throw Error("Unexpected data after the JSON document");
                _token = MecariJsonToken.None;
                return false;
            }
            if (_pos >= _json.Length) throw Error("Unexpected end of JSON");

            bool inObject = _stack.Count > 0 && _stack.Peek();

            // Handle separators / container ends.
            if (_afterPropertyName)
            {
                if (_json[_pos] != ':') throw Error("Expected ':'");
                _pos++;
                SkipWhitespace();
                _afterPropertyName = false;
                return ReadValue();
            }

            char c = _json[_pos];
            if (_stack.Count > 0)
            {
                if (c == (inObject ? '}' : ']'))
                {
                    _pos++;
                    _stack.Pop();
                    _token = inObject ? MecariJsonToken.EndObject : MecariJsonToken.EndArray;
                    _expectValueOrEnd = false;
                    if (_stack.Count == 0) _done = true;
                    return true;
                }
                if (!_expectValueOrEnd)
                {
                    if (c != ',') throw Error(inObject ? "Expected ',' or '}'" : "Expected ',' or ']'");
                    _pos++;
                    SkipWhitespace();
                    if (_pos >= _json.Length) throw Error("Unexpected end of JSON");
                }
                _expectValueOrEnd = false;
                if (inObject)
                {
                    if (_json[_pos] != '"') throw Error("Expected property name");
                    ScanString();
                    _token = MecariJsonToken.PropertyName;
                    _afterPropertyName = true;
                    return true;
                }
            }
            return ReadValue();
        }

        private bool ReadValue()
        {
            if (_pos >= _json.Length) throw Error("Unexpected end of JSON");
            char c = _json[_pos];
            switch (c)
            {
                case '{':
                case '[':
                    if (_stack.Count >= MaxDepth) throw Error("JSON nesting too deep");
                    _pos++;
                    _stack.Push(c == '{');
                    _expectValueOrEnd = true;
                    _token = c == '{' ? MecariJsonToken.StartObject : MecariJsonToken.StartArray;
                    // An empty container closes on the next Read; a trailing comma is rejected there.
                    SkipWhitespace();
                    return true;
                case '"':
                    ScanString();
                    _token = MecariJsonToken.String;
                    break;
                case 't': ExpectLiteral("true"); _token = MecariJsonToken.True; break;
                case 'f': ExpectLiteral("false"); _token = MecariJsonToken.False; break;
                case 'n': ExpectLiteral("null"); _token = MecariJsonToken.Null; break;
                default:
                    if (c == '-' || (c >= '0' && c <= '9')) { ScanNumber(); _token = MecariJsonToken.Number; break; }
                    throw Error($"Unexpected character '{c}'");
            }
            if (_stack.Count == 0) _done = true;
            return true;
        }

        /// <summary>Returns the current string or property name (escapes decoded).</summary>
        public string GetString()
        {
            if (_token != MecariJsonToken.String && _token != MecariJsonToken.PropertyName)
                throw Error($"Expected a string but found {_token}");
            if (!_valueHasEscapes) return _json.Substring(_valueStart, _valueEnd - _valueStart);
            return DecodeEscapedString();
        }

        /// <summary>Compares the current property name / string with <paramref name="s"/> without allocating (when unescaped).</summary>
        public bool ValueEquals(string s)
        {
            if (_token != MecariJsonToken.String && _token != MecariJsonToken.PropertyName) return false;
            if (_valueHasEscapes) return GetString() == s;
            int len = _valueEnd - _valueStart;
            return len == s.Length && string.CompareOrdinal(_json, _valueStart, s, 0, len) == 0;
        }

        /// <summary>Returns the current string, or null when the token is JSON null.</summary>
        public string? GetStringOrNull()
        {
            if (_token == MecariJsonToken.Null) return null;
            return GetString();
        }

        public bool GetBoolean()
        {
            if (_token == MecariJsonToken.True) return true;
            if (_token == MecariJsonToken.False) return false;
            throw Error($"Expected a boolean but found {_token}");
        }

        /// <summary>Returns the current number as a 64-bit integer (rejects fractions / exponents / overflow).</summary>
        public long GetInt64()
        {
            if (_token != MecariJsonToken.Number) throw Error($"Expected a number but found {_token}");
            int i = _valueStart;
            bool neg = false;
            if (_json[i] == '-') { neg = true; i++; }
            ulong acc = 0;
            for (; i < _valueEnd; i++)
            {
                char c = _json[i];
                if (c < '0' || c > '9') throw Error("Expected an integer");
                ulong next = acc * 10 + (ulong)(c - '0');
                if (acc > (ulong.MaxValue / 10) || next < acc || next > (neg ? (ulong)long.MaxValue + 1 : long.MaxValue))
                    throw Error("Integer out of range");
                acc = next;
            }
            return neg ? (long)(0 - acc) : (long)acc;
        }

        public int GetInt32()
        {
            long v = GetInt64();
            if (v < int.MinValue || v > int.MaxValue) throw Error("Integer out of range");
            return (int)v;
        }

        public double GetDouble()
        {
            if (_token != MecariJsonToken.Number) throw Error($"Expected a number but found {_token}");
            return double.Parse(_json.Substring(_valueStart, _valueEnd - _valueStart), NumberStyles.Float, CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Skips the current value. On a property name skips its value; on a start token skips the
        /// whole container; on a primitive does nothing.
        /// </summary>
        public void Skip()
        {
            if (_token == MecariJsonToken.PropertyName) Read();
            if (_token == MecariJsonToken.StartObject || _token == MecariJsonToken.StartArray)
            {
                int depth = _stack.Count;
                while (Read())
                {
                    if ((_token == MecariJsonToken.EndObject || _token == MecariJsonToken.EndArray) && _stack.Count == depth - 1) return;
                }
                throw Error("Unexpected end of JSON");
            }
        }

        /// <summary>Reads the next token and requires it to be <paramref name="expected"/>.</summary>
        public void ReadExpect(MecariJsonToken expected)
        {
            if (!Read() || _token != expected) throw Error($"Expected {expected} but found {_token}");
        }

        public MecariJsonException Error(string message) => new MecariJsonException(message, _pos);

        private void SkipWhitespace()
        {
            while (_pos < _json.Length)
            {
                char c = _json[_pos];
                if (c == ' ' || c == '\t' || c == '\n' || c == '\r') _pos++;
                else break;
            }
        }

        private void ExpectLiteral(string lit)
        {
            if (_pos + lit.Length > _json.Length || string.CompareOrdinal(_json, _pos, lit, 0, lit.Length) != 0)
                throw Error("Invalid literal");
            _pos += lit.Length;
        }

        private void ScanNumber()
        {
            int start = _pos;
            if (_json[_pos] == '-') _pos++;
            if (_pos >= _json.Length) throw Error("Invalid number");
            if (_json[_pos] == '0') _pos++;
            else if (_json[_pos] >= '1' && _json[_pos] <= '9') { while (_pos < _json.Length && IsDigit(_json[_pos])) _pos++; }
            else throw Error("Invalid number");
            if (_pos < _json.Length && _json[_pos] == '.')
            {
                _pos++;
                if (_pos >= _json.Length || !IsDigit(_json[_pos])) throw Error("Invalid number");
                while (_pos < _json.Length && IsDigit(_json[_pos])) _pos++;
            }
            if (_pos < _json.Length && (_json[_pos] == 'e' || _json[_pos] == 'E'))
            {
                _pos++;
                if (_pos < _json.Length && (_json[_pos] == '+' || _json[_pos] == '-')) _pos++;
                if (_pos >= _json.Length || !IsDigit(_json[_pos])) throw Error("Invalid number");
                while (_pos < _json.Length && IsDigit(_json[_pos])) _pos++;
            }
            _valueStart = start;
            _valueEnd = _pos;
        }

        private static bool IsDigit(char c) => c >= '0' && c <= '9';

        private void ScanString()
        {
            // _json[_pos] == '"'
            _pos++;
            int start = _pos;
            bool esc = false;
            while (true)
            {
                if (_pos >= _json.Length) throw Error("Unterminated string");
                char c = _json[_pos];
                if (c == '"') break;
                if (c == '\\')
                {
                    esc = true;
                    _pos++;
                    if (_pos >= _json.Length) throw Error("Unterminated string");
                    char e = _json[_pos];
                    if (e == 'u')
                    {
                        if (_pos + 4 >= _json.Length) throw Error("Invalid \\u escape");
                        for (int k = 1; k <= 4; k++)
                        {
                            if (HexValue(_json[_pos + k]) < 0) throw Error("Invalid \\u escape");
                        }
                        _pos += 4;
                    }
                    else if (e != '"' && e != '\\' && e != '/' && e != 'b' && e != 'f' && e != 'n' && e != 'r' && e != 't')
                    {
                        throw Error($"Invalid escape '\\{e}'");
                    }
                }
                else if (c < 0x20)
                {
                    throw Error("Unescaped control character in string");
                }
                _pos++;
            }
            _valueStart = start;
            _valueEnd = _pos;
            _valueHasEscapes = esc;
            _pos++; // closing quote
        }

        private string DecodeEscapedString()
        {
            var sb = _sb ??= new StringBuilder();
            sb.Clear();
            int i = _valueStart;
            while (i < _valueEnd)
            {
                char c = _json[i];
                if (c != '\\') { sb.Append(c); i++; continue; }
                char e = _json[i + 1];
                i += 2;
                switch (e)
                {
                    case '"': sb.Append('"'); break;
                    case '\\': sb.Append('\\'); break;
                    case '/': sb.Append('/'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'u':
                        int v = (HexValue(_json[i]) << 12) | (HexValue(_json[i + 1]) << 8) | (HexValue(_json[i + 2]) << 4) | HexValue(_json[i + 3]);
                        sb.Append((char)v); // surrogate pairs written as two \u escapes combine naturally
                        i += 4;
                        break;
                }
            }
            return sb.ToString();
        }

        private static int HexValue(char c)
        {
            if (c >= '0' && c <= '9') return c - '0';
            if (c >= 'a' && c <= 'f') return c - 'a' + 10;
            if (c >= 'A' && c <= 'F') return c - 'A' + 10;
            return -1;
        }

        /// <summary>
        /// Parses a whole JSON document into plain objects:
        /// object = <see cref="Dictionary{TKey,TValue}"/> (string → object?), array = <see cref="List{T}"/> of object?,
        /// string, long (integers), double (other numbers), bool, or null. Intended for small
        /// documents (build info); the analysis parser uses the streaming API.
        /// </summary>
        public static object? ParseValue(string json)
        {
            var r = new MecariJsonReader(json);
            if (!r.Read()) throw r.Error("Empty JSON");
            var v = r.ReadCurrentValue();
            if (r.Read()) throw r.Error("Unexpected data after the JSON document");
            return v;
        }

        private object? ReadCurrentValue()
        {
            switch (_token)
            {
                case MecariJsonToken.StartObject:
                    {
                        var d = new Dictionary<string, object?>(StringComparer.Ordinal);
                        while (Read() && _token != MecariJsonToken.EndObject)
                        {
                            string key = GetString();
                            Read();
                            d[key] = ReadCurrentValue();
                        }
                        return d;
                    }
                case MecariJsonToken.StartArray:
                    {
                        var l = new List<object?>();
                        while (Read() && _token != MecariJsonToken.EndArray) l.Add(ReadCurrentValue());
                        return l;
                    }
                case MecariJsonToken.String: return GetString();
                case MecariJsonToken.True: return true;
                case MecariJsonToken.False: return false;
                case MecariJsonToken.Null: return null;
                case MecariJsonToken.Number:
                    {
                        string s = _json.Substring(_valueStart, _valueEnd - _valueStart);
                        if (s.IndexOfAny(new[] { '.', 'e', 'E' }) < 0 && long.TryParse(s, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long l)) return l;
                        return double.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);
                    }
                default:
                    throw Error($"Unexpected token {_token}");
            }
        }
    }
}
