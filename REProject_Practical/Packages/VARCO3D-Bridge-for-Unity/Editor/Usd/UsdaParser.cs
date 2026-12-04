// ============================================================================
// USDA (text USD) parser for the subset the VARCO3D exporter writes.
//
// Reads a whole layer from a UTF-8 byte buffer into UsdLayer / UsdPrim /
// UsdAttribute. Supported:
//   - layer and prim metadata (values kept as string / double / List<object>;
//     dictionaries such as customLayerData are skipped)
//   - def / over / class prims, nested
//   - attributes with default values, .timeSamples and .connect
//   - relationships (rel), list-op prefixes (prepend / append / add / delete)
// Skipped (recorded in UsdLayer.CompositionArcs so the importer can reject
// the file): references, payload, inherits, specializes, variantSets,
// subLayers.
//
// Performance: VARCO3D meshes are written with each array on one line, and
// a 500k-triangle asset is a ~116 MB file. Numeric arrays are therefore read
// straight from the bytes into typed buffers (no per-element strings or
// boxing), and numbers use a small hand-written parser instead of
// double.Parse on substrings.
//
// No UnityEngine dependency.
// ============================================================================

using System;
using System.Collections.Generic;
using System.Text;

namespace NCAI.VARCO3D.Bridge.Usd
{
    internal sealed class UsdaParser
    {
        private static readonly HashSet<string> CompositionKeys = new HashSet<string>
        {
            "references", "payload", "inherits", "specializes", "variantSets", "variants", "subLayers",
        };

        private static readonly HashSet<string> ListOps = new HashSet<string>
        {
            "prepend", "append", "add", "delete", "reorder",
        };

        private readonly byte[] _s;
        private readonly int _end;
        private int _p;
        private UsdLayer _layer;

        private UsdaParser(byte[] buffer, int length)
        {
            _s = buffer;
            _end = length;
        }

        public static UsdLayer Parse(byte[] buffer) => Parse(buffer, buffer.Length);

        public static UsdLayer Parse(byte[] buffer, int length)
        {
            var parser = new UsdaParser(buffer, length);
            return parser.ParseLayer();
        }

        /// <summary>True when the buffer starts with the "#usda" magic.</summary>
        public static bool IsUsda(byte[] buffer, int length)
            => length >= 5 && buffer[0] == '#' && buffer[1] == 'u' && buffer[2] == 's' && buffer[3] == 'd' && buffer[4] == 'a';

        // ----------------------------------------------------------------
        // Layer / prims
        // ----------------------------------------------------------------

        private UsdLayer ParseLayer()
        {
            if (!IsUsda(_s, _end))
                throw new UsdParseException("not a USDA file (missing '#usda' header)");

            _layer = new UsdLayer();
            SkipWs(); // the header line is a comment as far as the grammar goes

            if (Peek() == '(')
                ParseMetadata(_layer.Metadata, isLayer: true);

            while (true)
            {
                SkipWs();
                if (_p >= _end) break;
                UsdPrim prim = ParsePrim(null);
                if (prim != null) _layer.RootPrims.Add(prim);
            }
            return _layer;
        }

        private UsdPrim ParsePrim(UsdPrim parent)
        {
            string specifier = ReadIdentifier();
            if (specifier != "def" && specifier != "over" && specifier != "class")
                throw Error($"expected 'def', 'over' or 'class', found '{specifier}'");

            SkipWs();
            string typeName = "";
            if (Peek() != '"' && Peek() != '\'')
                typeName = ReadIdentifier();

            SkipWs();
            string name = ReadString();

            var prim = new UsdPrim
            {
                Specifier = specifier,
                TypeName = typeName,
                Name = name,
                Parent = parent,
                Path = parent == null ? "/" + name : parent.Path + "/" + name,
            };

            SkipWs();
            if (Peek() == '(')
                ParseMetadata(prim.Metadata, isLayer: false);

            SkipWs();
            Expect('{');
            while (true)
            {
                SkipWs();
                if (_p >= _end) throw Error($"unterminated prim '{prim.Path}'");
                if (Peek() == '}') { _p++; break; }

                string word = PeekIdentifier();
                switch (word)
                {
                    case "def":
                    case "over":
                    case "class":
                        prim.Children.Add(ParsePrim(prim));
                        break;
                    case "variantSet":
                        _layer.CompositionArcs.Add("variantSet");
                        ReadIdentifier();
                        SkipWs(); ReadString();
                        SkipWs(); Expect('=');
                        SkipWs(); SkipBalanced('{', '}');
                        break;
                    case "reorder":
                        // "reorder nameChildren = [...]" — ordering only.
                        ReadIdentifier();
                        SkipWs(); ReadIdentifier();
                        SkipWs(); Expect('=');
                        SkipWs(); ParseGenericValue();
                        break;
                    default:
                        ParseProperty(prim);
                        break;
                }
                SkipWs();
                if (Peek() == ';') _p++;
            }
            return prim;
        }

        // ----------------------------------------------------------------
        // Properties
        // ----------------------------------------------------------------

        private void ParseProperty(UsdPrim prim)
        {
            string word = ReadIdentifier();
            string listOp = null;
            if (ListOps.Contains(word))
            {
                listOp = word;
                SkipWs();
                word = ReadIdentifier();
            }

            bool uniform = false;
            while (word == "custom" || word == "uniform" || word == "varying" || word == "config")
            {
                if (word == "uniform") uniform = true;
                SkipWs();
                word = ReadIdentifier();
            }

            if (word == "rel")
            {
                ParseRelationship(prim, listOp);
                return;
            }

            string typeName = word;
            SkipWs();
            bool isArray = false;
            if (Peek() == '[')
            {
                _p++;
                SkipWs();
                Expect(']');
                isArray = true;
                SkipWs();
            }

            string fullName = ReadIdentifier();
            string baseName = fullName;
            string suffix = null;
            if (fullName.EndsWith(".connect", StringComparison.Ordinal))
            {
                suffix = "connect";
                baseName = fullName.Substring(0, fullName.Length - ".connect".Length);
            }
            else if (fullName.EndsWith(".timeSamples", StringComparison.Ordinal))
            {
                suffix = "timeSamples";
                baseName = fullName.Substring(0, fullName.Length - ".timeSamples".Length);
            }
            else if (fullName.EndsWith(".spline", StringComparison.Ordinal))
            {
                suffix = "spline";
                baseName = fullName.Substring(0, fullName.Length - ".spline".Length);
            }

            if (!prim.Attributes.TryGetValue(baseName, out UsdAttribute attr))
            {
                attr = new UsdAttribute { Name = baseName };
                prim.Attributes[baseName] = attr;
            }
            attr.TypeName = typeName;
            attr.IsArray = isArray;
            attr.IsUniform |= uniform;
            attr.Kind = UsdAttribute.KindOf(typeName);

            SkipWs();
            if (Peek() == '=')
            {
                _p++;
                SkipWs();
                switch (suffix)
                {
                    case "connect":
                        if (attr.Connections == null) attr.Connections = new List<string>();
                        ReadPathList(attr.Connections);
                        break;
                    case "timeSamples":
                        ParseTimeSamples(attr);
                        break;
                    case "spline":
                        SkipBalanced('{', '}');
                        break;
                    default:
                        attr.Default = ParseTypedValue(attr.Kind, isArray);
                        attr.HasDefault = true;
                        break;
                }
            }

            SkipWs();
            if (Peek() == '(')
                ParseMetadata(attr.Metadata, isLayer: false);
        }

        private void ParseRelationship(UsdPrim prim, string listOp)
        {
            SkipWs();
            string name = ReadIdentifier();
            if (!prim.Relationships.TryGetValue(name, out List<string> targets))
            {
                targets = new List<string>();
                prim.Relationships[name] = targets;
            }

            SkipWs();
            if (Peek() == '=')
            {
                _p++;
                SkipWs();
                var parsed = new List<string>();
                ReadPathList(parsed);
                if (listOp == "delete")
                    targets.RemoveAll(parsed.Contains);
                else
                    targets.AddRange(parsed);
            }

            SkipWs();
            if (Peek() == '(')
            {
                var ignored = new Dictionary<string, object>();
                ParseMetadata(ignored, isLayer: false);
            }
        }

        /// <summary>&lt;path&gt;, [&lt;a&gt;, &lt;b&gt;] or None.</summary>
        private void ReadPathList(List<string> into)
        {
            if (Peek() == '<')
            {
                into.Add(ReadPath());
                return;
            }
            if (Peek() == '[')
            {
                _p++;
                while (true)
                {
                    SkipWs();
                    char c = Peek();
                    if (c == ']') { _p++; return; }
                    if (c == ',') { _p++; continue; }
                    into.Add(ReadPath());
                }
            }
            string word = ReadIdentifier();
            if (word != "None") throw Error($"expected a path, found '{word}'");
        }

        private void ParseTimeSamples(UsdAttribute attr)
        {
            attr.SampleTimes = new List<double>();
            attr.SampleValues = new List<object>();
            Expect('{');
            while (true)
            {
                SkipWs();
                char c = Peek();
                if (c == '}') { _p++; return; }
                if (c == ',') { _p++; continue; }

                double time = ReadDouble();
                SkipWs();
                Expect(':');
                SkipWs();
                attr.SampleTimes.Add(time);
                attr.SampleValues.Add(ParseTypedValue(attr.Kind, attr.IsArray));
            }
        }

        // ----------------------------------------------------------------
        // Values
        // ----------------------------------------------------------------

        private object ParseTypedValue(UsdValueKind kind, bool isArray)
        {
            if (IsIdentStart(Peek()))
            {
                // None (blocked), or a bare bool / special number for scalars.
                int save = _p;
                string word = ReadIdentifier();
                if (word == "None") return null;
                _p = save;
            }

            switch (kind)
            {
                case UsdValueKind.Float:
                    return ReadNumbers(new FloatBuffer());
                case UsdValueKind.Double:
                    return ReadNumbers(new DoubleBuffer());
                case UsdValueKind.Int:
                    return ReadNumbers(new IntBuffer());
                case UsdValueKind.String:
                    if (isArray)
                    {
                        var list = new List<string>();
                        Expect('[');
                        while (true)
                        {
                            SkipWs();
                            char c = Peek();
                            if (c == ']') { _p++; break; }
                            if (c == ',') { _p++; continue; }
                            list.Add(ReadStringLike());
                        }
                        return list.ToArray();
                    }
                    return ReadStringLike();
                default:
                    return ParseGenericValue();
            }
        }

        /// <summary>
        /// Numeric scalar, tuple or array, flattened into <paramref name="buf"/>.
        /// Parentheses and commas inside an array are structure only.
        /// </summary>
        private object ReadNumbers(INumberBuffer buf)
        {
            char first = Peek();
            if (first != '[' && first != '(')
            {
                buf.Add(this);
                return buf.ToArray();
            }

            char close = first == '[' ? ']' : ')';
            int depth = 0;
            _p++;
            while (true)
            {
                // Hot loop: one iteration per number or punctuation byte.
                if (_p >= _end) throw Error("unterminated array");
                byte b = _s[_p];
                switch (b)
                {
                    case (byte)' ': case (byte)'\t': case (byte)'\r': case (byte)'\n': case (byte)',':
                        _p++;
                        continue;
                    case (byte)'(':
                        depth++;
                        _p++;
                        continue;
                    case (byte)')':
                        if (close == ')' && depth == 0) { _p++; return buf.ToArray(); }
                        depth--;
                        _p++;
                        continue;
                    case (byte)']':
                        if (close == ']') { _p++; return buf.ToArray(); }
                        throw Error("unexpected ']'");
                    case (byte)'#':
                        SkipWs();
                        continue;
                    default:
                        buf.Add(this);
                        continue;
                }
            }
        }

        /// <summary>Untyped value (metadata): string, double, List&lt;object&gt; or null.</summary>
        private object ParseGenericValue()
        {
            SkipWs();
            char c = Peek();
            switch (c)
            {
                case '"':
                case '\'':
                    return ReadString();
                case '@':
                    return ReadAsset();
                case '<':
                    return ReadPath();
                case '[':
                case '(':
                {
                    char close = c == '[' ? ']' : ')';
                    _p++;
                    var list = new List<object>();
                    while (true)
                    {
                        SkipWs();
                        char d = Peek();
                        if (d == close) { _p++; return list; }
                        if (d == ',') { _p++; continue; }
                        list.Add(ParseGenericValue());
                    }
                }
                case '{':
                    SkipBalanced('{', '}');
                    return null;
                default:
                    if (IsNumberStart(c)) return ReadDouble();
                    string word = ReadIdentifier();
                    if (word == "None") return null;
                    if (word == "inf") return double.PositiveInfinity;
                    if (word == "nan") return double.NaN;
                    return word;
            }
        }

        private void ParseMetadata(Dictionary<string, object> into, bool isLayer)
        {
            Expect('(');
            while (true)
            {
                SkipWs();
                char c = Peek();
                if (c == ')') { _p++; return; }
                if (c == ';' || c == ',') { _p++; continue; }
                if (c == '"' || c == '\'')
                {
                    into["doc"] = ReadString();
                    continue;
                }

                string key = ReadIdentifier();
                if (ListOps.Contains(key))
                {
                    SkipWs();
                    key = ReadIdentifier();
                }
                if (CompositionKeys.Contains(key))
                    _layer.CompositionArcs.Add(key);

                SkipWs();
                if (Peek() == '=')
                {
                    _p++;
                    into[key] = ParseGenericValue();
                }
                else
                {
                    into[key] = null;
                }
            }
        }

        // ----------------------------------------------------------------
        // Tokens
        // ----------------------------------------------------------------

        private char Peek() => _p < _end ? (char)_s[_p] : '\0';

        private void Expect(char c)
        {
            if (Peek() != c)
                throw Error($"expected '{c}', found '{Describe(Peek())}'");
            _p++;
        }

        /// <summary>Whitespace and # comments (the "#usda" header included).</summary>
        private void SkipWs()
        {
            while (_p < _end)
            {
                byte b = _s[_p];
                if (b == ' ' || b == '\t' || b == '\r' || b == '\n')
                {
                    _p++;
                }
                else if (b == '#')
                {
                    while (_p < _end && _s[_p] != '\n') _p++;
                }
                else
                {
                    break;
                }
            }
        }

        private static bool IsIdentStart(char c) => c == '_' || (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z');

        private static bool IsIdentChar(char c)
            => IsIdentStart(c) || (c >= '0' && c <= '9') || c == ':' || c == '.';

        private static bool IsNumberStart(char c) => (c >= '0' && c <= '9') || c == '-' || c == '+' || c == '.';

        private string PeekIdentifier()
        {
            int save = _p;
            string word = IsIdentStart(Peek()) ? ReadIdentifier() : "";
            _p = save;
            return word;
        }

        private string ReadIdentifier()
        {
            if (!IsIdentStart(Peek()))
                throw Error($"expected an identifier, found '{Describe(Peek())}'");
            int start = _p;
            while (_p < _end && IsIdentChar((char)_s[_p])) _p++;
            return Encoding.ASCII.GetString(_s, start, _p - start);
        }

        /// <summary>"string", 'string', """multi-line""" or '''multi-line'''.</summary>
        private string ReadString()
        {
            char q = Peek();
            if (q != '"' && q != '\'')
                throw Error($"expected a string, found '{Describe(q)}'");

            bool triple = _p + 2 < _end && _s[_p + 1] == q && _s[_p + 2] == q;
            _p += triple ? 3 : 1;

            var sb = new StringBuilder();
            int runStart = _p;
            while (true)
            {
                if (_p >= _end) throw Error("unterminated string");
                byte b = _s[_p];
                if (b == q && (!triple || (_p + 2 < _end && _s[_p + 1] == q && _s[_p + 2] == q)))
                {
                    sb.Append(Encoding.UTF8.GetString(_s, runStart, _p - runStart));
                    _p += triple ? 3 : 1;
                    return sb.ToString();
                }
                if (b == '\\' && _p + 1 < _end)
                {
                    sb.Append(Encoding.UTF8.GetString(_s, runStart, _p - runStart));
                    char e = (char)_s[_p + 1];
                    sb.Append(e == 'n' ? '\n' : e == 't' ? '\t' : e == 'r' ? '\r' : e);
                    _p += 2;
                    runStart = _p;
                    continue;
                }
                if (!triple && b == '\n') throw Error("newline in string");
                _p++;
            }
        }

        /// <summary>@path@ or @@@path@@@.</summary>
        private string ReadAsset()
        {
            Expect('@');
            bool triple = _p + 1 < _end && _s[_p] == '@' && _s[_p + 1] == '@';
            if (triple) _p += 2;
            int start = _p;
            while (true)
            {
                if (_p >= _end) throw Error("unterminated asset path");
                if (_s[_p] == '@' && (!triple || (_p + 2 < _end && _s[_p + 1] == '@' && _s[_p + 2] == '@')))
                {
                    string value = Encoding.UTF8.GetString(_s, start, _p - start);
                    _p += triple ? 3 : 1;
                    return value;
                }
                _p++;
            }
        }

        private string ReadPath()
        {
            Expect('<');
            int start = _p;
            while (_p < _end && _s[_p] != '>') _p++;
            if (_p >= _end) throw Error("unterminated path");
            string value = Encoding.UTF8.GetString(_s, start, _p - start);
            _p++;
            return value;
        }

        /// <summary>String, token (quoted) or asset path — the element of a string-kind array.</summary>
        private string ReadStringLike()
        {
            char c = Peek();
            if (c == '@') return ReadAsset();
            if (c == '"' || c == '\'') return ReadString();
            return ReadIdentifier();
        }

        /// <summary>Skip a balanced {...} / [...] block, honouring strings and comments.</summary>
        private void SkipBalanced(char open, char close)
        {
            Expect(open);
            int depth = 1;
            while (depth > 0)
            {
                if (_p >= _end) throw Error($"unterminated '{open}'");
                char c = (char)_s[_p];
                if (c == '"' || c == '\'') { ReadString(); continue; }
                if (c == '@') { ReadAsset(); continue; }
                if (c == '#') { SkipWs(); continue; }
                if (c == open) depth++;
                else if (c == close) depth--;
                _p++;
            }
        }

        // ----------------------------------------------------------------
        // Numbers
        // ----------------------------------------------------------------

        private static readonly double[] Pow10 = BuildPow10();

        private static double[] BuildPow10()
        {
            var t = new double[309];
            t[0] = 1;
            for (int i = 1; i < t.Length; i++) t[i] = t[i - 1] * 10;
            return t;
        }

        /// <summary>
        /// Decimal / exponent number, inf, nan, true / false. Up to 19
        /// significant digits are used (beyond float / double precision anyway).
        /// </summary>
        internal double ReadDouble()
        {
            bool neg = false;
            char c = Peek();
            if (c == '-') { neg = true; _p++; }
            else if (c == '+') { _p++; }

            if (_p < _end && IsIdentStart((char)_s[_p]))
            {
                string word = ReadIdentifier();
                switch (word)
                {
                    case "inf": case "infinity": case "Inf": return neg ? double.NegativeInfinity : double.PositiveInfinity;
                    case "nan": case "NaN": return double.NaN;
                    case "true": return 1;
                    case "false": return 0;
                    default: throw Error($"expected a number, found '{word}'");
                }
            }

            ulong mantissa = 0;
            int significant = 0;
            int exp10 = 0;
            bool any = false;

            while (_p < _end)
            {
                uint d = (uint)(_s[_p] - '0');
                if (d > 9) break;
                if (significant < 19)
                {
                    mantissa = mantissa * 10 + d;
                    if (mantissa != 0) significant++;
                }
                else
                {
                    exp10++;
                }
                any = true;
                _p++;
            }

            if (_p < _end && _s[_p] == '.')
            {
                _p++;
                while (_p < _end)
                {
                    uint d = (uint)(_s[_p] - '0');
                    if (d > 9) break;
                    if (significant < 19)
                    {
                        mantissa = mantissa * 10 + d;
                        if (mantissa != 0) significant++;
                        exp10--;
                    }
                    any = true;
                    _p++;
                }
            }

            if (!any) throw Error($"expected a number, found '{Describe(Peek())}'");

            if (_p < _end && (_s[_p] == 'e' || _s[_p] == 'E'))
            {
                _p++;
                bool expNeg = false;
                if (_p < _end && (_s[_p] == '-' || _s[_p] == '+')) { expNeg = _s[_p] == '-'; _p++; }
                int e = 0;
                bool expDigits = false;
                while (_p < _end)
                {
                    uint d = (uint)(_s[_p] - '0');
                    if (d > 9) break;
                    if (e < 10000) e = e * 10 + (int)d;
                    expDigits = true;
                    _p++;
                }
                if (!expDigits) throw Error("malformed exponent");
                exp10 += expNeg ? -e : e;
            }

            double v = mantissa;
            if (exp10 > 0) v = exp10 < Pow10.Length ? v * Pow10[exp10] : double.PositiveInfinity;
            else if (exp10 < 0)
            {
                int k = -exp10;
                // Two steps keep subnormal-range exponents from overflowing the table.
                v = k < Pow10.Length ? v / Pow10[k] : v / Pow10[308] / Pow10[Math.Min(k - 308, 308)];
            }
            return neg ? -v : v;
        }

        internal int ReadInt()
        {
            bool neg = false;
            char c = Peek();
            if (c == '-') { neg = true; _p++; }
            else if (c == '+') { _p++; }

            if (_p < _end && IsIdentStart((char)_s[_p]))
            {
                string word = ReadIdentifier();
                if (word == "true") return 1;
                if (word == "false") return 0;
                throw Error($"expected an integer, found '{word}'");
            }

            long v = 0;
            bool any = false;
            while (_p < _end)
            {
                uint d = (uint)(_s[_p] - '0');
                if (d > 9) break;
                v = v * 10 + d;
                any = true;
                _p++;
            }
            if (!any) throw Error($"expected an integer, found '{Describe(Peek())}'");
            // A float in an int array (should not happen): truncate.
            if (_p < _end && _s[_p] == '.')
            {
                _p++;
                while (_p < _end && (uint)(_s[_p] - '0') <= 9) _p++;
            }
            return (int)(neg ? -v : v);
        }

        // ----------------------------------------------------------------
        // Diagnostics
        // ----------------------------------------------------------------

        private static string Describe(char c) => c == '\0' ? "end of file" : c.ToString();

        private UsdParseException Error(string message)
        {
            int line = 1;
            int limit = Math.Min(_p, _end);
            for (int i = 0; i < limit; i++)
                if (_s[i] == '\n') line++;
            return new UsdParseException($"USDA line {line}: {message}");
        }

        // ----------------------------------------------------------------
        // Growable typed buffers
        // ----------------------------------------------------------------

        private interface INumberBuffer
        {
            void Add(UsdaParser p);
            object ToArray();
        }

        private sealed class FloatBuffer : INumberBuffer
        {
            private float[] _a = new float[16];
            private int _n;

            public void Add(UsdaParser p)
            {
                if (_n == _a.Length) Array.Resize(ref _a, _a.Length * 2);
                _a[_n++] = (float)p.ReadDouble();
            }

            public object ToArray()
            {
                var r = new float[_n];
                Array.Copy(_a, r, _n);
                return r;
            }
        }

        private sealed class DoubleBuffer : INumberBuffer
        {
            private double[] _a = new double[16];
            private int _n;

            public void Add(UsdaParser p)
            {
                if (_n == _a.Length) Array.Resize(ref _a, _a.Length * 2);
                _a[_n++] = p.ReadDouble();
            }

            public object ToArray()
            {
                var r = new double[_n];
                Array.Copy(_a, r, _n);
                return r;
            }
        }

        private sealed class IntBuffer : INumberBuffer
        {
            private int[] _a = new int[16];
            private int _n;

            public void Add(UsdaParser p)
            {
                if (_n == _a.Length) Array.Resize(ref _a, _a.Length * 2);
                _a[_n++] = p.ReadInt();
            }

            public object ToArray()
            {
                var r = new int[_n];
                Array.Copy(_a, r, _n);
                return r;
            }
        }
    }
}
