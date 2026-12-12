#if NETCOREAPP
#nullable disable
#endif
using System;
using System.Collections.Generic;
using System.Text;

namespace EEHOffline
{
    // ===========================================================================
    // FlagsFile: the strict reader of <game>/eeh_flags.json (Phase 5, BUILD_PROMPT 7.7, ISS-005).
    //
    // PURE: System only. No UnityEngine, no IO, no reflection, no static state. The launcher's
    // tests compile this same file (a linked Compile item) to prove that what the launcher writes
    // parses to the same map here, so keep it free of anything net35-only or Unity-only, and keep
    // its syntax at C# 7.3 (the helper's language version).
    //
    // Format: exactly one flat JSON object { "<key>": true|false, ... }.
    //   * A leading UTF-8 BOM (U+FEFF) and JSON whitespace (space, tab, CR, LF) are accepted.
    //   * Strings decode the standard escapes \" \\ \/ \b \f \n \r \t \uXXXX.
    //   * Keys compare ordinally (case matters). On a duplicate key the LAST one wins.
    //   * A key whose value is valid JSON but not a bool (string, number, null, object, array)
    //     is left out of Values and listed in NonBool (the caller logs it and ignores it).
    //   * Anything else is MALFORMED and the whole file counts as absent: empty or whitespace-only
    //     text, a top level that is not an object, a trailing comma, text after the closing brace,
    //     a non-JSON literal such as True, an unclosed string, a bad escape, a raw control
    //     character inside a string, nesting deeper than MaxDepth. Error then says why, and Values
    //     and NonBool are empty.
    // Unknown keys are NOT filtered here: this reader knows no catalogue (Flags does that).
    // ===========================================================================
    public sealed class FlagsFile
    {
        public const int MaxDepth = 32;

        // U+FEFF, written as an escape so no editor can strip an invisible character from the source.
        private const char ByteOrderMark = '\uFEFF';

        // Bool values by key, ordinal. Empty when Error is set.
        public readonly Dictionary<string, bool> Values = new Dictionary<string, bool>(StringComparer.Ordinal);

        // Keys whose (last) value was valid JSON but not a bool, in first-seen order. Empty when Error is set.
        public readonly List<string> NonBool = new List<string>();

        // Null for a well-formed file; otherwise a short reason ("empty file", "trailing comma or missing key at 12", ...).
        public string Error;

        public bool Ok { get { return Error == null; } }

        private readonly string _text;
        private int _pos;

        private FlagsFile(string text)
        {
            _text = text ?? "";
        }

        // Never throws: every failure becomes Error.
        public static FlagsFile Parse(string text)
        {
            var file = new FlagsFile(text);
            try { file.ReadDocument(); }
            catch (FormatException ex) { file.Fail(ex.Message); }
            catch (Exception ex) { file.Fail("unexpected " + ex.GetType().Name); }
            return file;
        }


        private void Fail(string why)
        {
            Error = why;
            Values.Clear();
            NonBool.Clear();
        }

        private void ReadDocument()
        {
            if (_text.Length > 0 && _text[0] == ByteOrderMark) _pos = 1;
            SkipSpace();
            if (_pos >= _text.Length) throw Bad("empty file");
            if (Peek() != '{') throw Bad("the top level is not an object");
            _pos++;
            SkipSpace();
            if (Peek() == '}') _pos++;
            else ReadMembers();
            SkipSpace();
            if (_pos != _text.Length) throw Bad("text after the closing brace at " + _pos);
        }

        private void ReadMembers()
        {
            while (true)
            {
                SkipSpace();
                if (Peek() != '"') throw Bad("trailing comma or missing key at " + _pos);
                string key = ReadString();
                SkipSpace();
                Expect(':');
                SkipSpace();
                ReadValueOf(key);
                SkipSpace();
                char c = Next();
                if (c == ',') continue;
                if (c == '}') return;
                throw Bad("expected ',' or '}' at " + (_pos - 1));
            }
        }

        private void ReadValueOf(string key)
        {
            if (Match("true")) { SetBool(key, true); return; }
            if (Match("false")) { SetBool(key, false); return; }
            SkipValue(1);
            Values.Remove(key);
            if (!NonBool.Contains(key)) NonBool.Add(key);
        }

        private void SetBool(string key, bool value)
        {
            Values[key] = value;
            NonBool.Remove(key);
        }

        // Skips one JSON value of any kind (validating it), depth counted from the top object.
        private void SkipValue(int depth)
        {
            if (depth > MaxDepth) throw Bad("nested deeper than " + MaxDepth);
            char c = Peek();
            if (c == '"') { ReadString(); return; }
            if (c == '{') { SkipObject(depth); return; }
            if (c == '[') { SkipArray(depth); return; }
            if (Match("true") || Match("false") || Match("null")) return;
            if (c == '-' || IsDigit(c)) { SkipNumber(); return; }
            throw Bad("unexpected character at " + _pos);
        }

        private void SkipObject(int depth)
        {
            _pos++;
            SkipSpace();
            if (Peek() == '}') { _pos++; return; }
            while (true)
            {
                SkipSpace();
                if (Peek() != '"') throw Bad("trailing comma or missing key at " + _pos);
                ReadString();
                SkipSpace();
                Expect(':');
                SkipSpace();
                SkipValue(depth + 1);
                SkipSpace();
                char c = Next();
                if (c == ',') continue;
                if (c == '}') return;
                throw Bad("expected ',' or '}' at " + (_pos - 1));
            }
        }

        private void SkipArray(int depth)
        {
            _pos++;
            SkipSpace();
            if (Peek() == ']') { _pos++; return; }
            while (true)
            {
                SkipSpace();
                SkipValue(depth + 1);
                SkipSpace();
                char c = Next();
                if (c == ',') continue;
                if (c == ']') return;
                throw Bad("expected ',' or ']' at " + (_pos - 1));
            }
        }

        // JSON number: -? (0 | [1-9][0-9]*) (. [0-9]+)? ([eE] [+-]? [0-9]+)?
        private void SkipNumber()
        {
            if (Peek() == '-') _pos++;
            if (Peek() == '0') _pos++;
            else if (IsDigit(Peek())) SkipDigits();
            else throw Bad("bad number at " + _pos);
            if (Peek() == '.')
            {
                _pos++;
                if (!IsDigit(Peek())) throw Bad("bad number at " + _pos);
                SkipDigits();
            }
            if (Peek() == 'e' || Peek() == 'E')
            {
                _pos++;
                if (Peek() == '+' || Peek() == '-') _pos++;
                if (!IsDigit(Peek())) throw Bad("bad number at " + _pos);
                SkipDigits();
            }
        }

        private void SkipDigits()
        {
            while (IsDigit(Peek())) _pos++;
        }

        private string ReadString()
        {
            Expect('"');
            var sb = new StringBuilder();
            while (true)
            {
                if (_pos >= _text.Length) throw Bad("unclosed string");
                char c = _text[_pos++];
                if (c == '"') return sb.ToString();
                if (c < ' ') throw Bad("control character in a string at " + (_pos - 1));
                if (c != '\\') { sb.Append(c); continue; }
                if (_pos >= _text.Length) throw Bad("unclosed string");
                sb.Append(ReadEscape(_text[_pos++]));
            }
        }

        private char ReadEscape(char e)
        {
            switch (e)
            {
                case '"': return '"';
                case '\\': return '\\';
                case '/': return '/';
                case 'b': return '\b';
                case 'f': return '\f';
                case 'n': return '\n';
                case 'r': return '\r';
                case 't': return '\t';
                case 'u': return ReadHex4();
                default: throw Bad("bad escape \\" + e + " at " + (_pos - 2));
            }
        }

        private char ReadHex4()
        {
            if (_pos + 4 > _text.Length) throw Bad("short \\u escape at " + _pos);
            int v = 0;
            for (int i = 0; i < 4; i++)
            {
                char h = _text[_pos++];
                int d = h >= '0' && h <= '9' ? h - '0'
                      : h >= 'a' && h <= 'f' ? h - 'a' + 10
                      : h >= 'A' && h <= 'F' ? h - 'A' + 10 : -1;
                if (d < 0) throw Bad("bad \\u escape at " + (_pos - 1));
                v = (v << 4) | d;
            }
            return (char)v;
        }

        private bool Match(string literal)
        {
            if (_pos + literal.Length > _text.Length) return false;
            if (string.CompareOrdinal(_text, _pos, literal, 0, literal.Length) != 0) return false;
            _pos += literal.Length;
            return true;
        }

        private void Expect(char c)
        {
            if (Next() != c) throw Bad("expected '" + c + "' at " + (_pos - 1));
        }

        private void SkipSpace()
        {
            while (_pos < _text.Length)
            {
                char c = _text[_pos];
                if (c != ' ' && c != '\t' && c != '\r' && c != '\n') return;
                _pos++;
            }
        }

        // '\0' at the end of the text (a raw NUL elsewhere is invalid JSON anyway and fails later).
        private char Peek()
        {
            return _pos < _text.Length ? _text[_pos] : '\0';
        }

        private char Next()
        {
            if (_pos >= _text.Length) throw Bad("unexpected end of file");
            return _text[_pos++];
        }

        private static bool IsDigit(char c)
        {
            return c >= '0' && c <= '9';
        }

        private static FormatException Bad(string why)
        {
            return new FormatException(why);
        }
    }
}
