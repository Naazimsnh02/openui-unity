// JavaScript (ECMAScript) value semantics for the OpenUI Lang runtime. Every JS coercion the
// reference implementation relies on lives here, so the rest of the port can stay 1:1 with
// lang-core. Second reference: swift-lang/Sources/OpenUILang/JSCoercion.swift @ d347e54.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Text;

namespace OpenUI.Lang
{
    /// <summary>A JavaScript TypeError raised by a coercion (e.g. <c>String({toString: 1})</c>).</summary>
    public sealed class EcmaTypeError : Exception
    {
        public EcmaTypeError(string message) : base(message) { }
    }

    public static class Ecma
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        // ─── typeof ──────────────────────────────────────────────────────────

        /// <summary>JavaScript <c>typeof</c> for the value model (null reads "object", as in JS).</summary>
        public static string TypeOf(object v)
        {
            switch (v)
            {
                case null: return "object";
                case string _: return "string";
                case bool _: return "boolean";
                case double _:
                case int _:
                case long _:
                case float _:
                    return "number";
                default: return "object";
            }
        }

        public static bool IsNumber(object v) => v is double || v is int || v is long || v is float;

        /// <summary>A numeric value as double; only valid when <see cref="IsNumber"/>.</summary>
        public static double AsDouble(object v)
        {
            switch (v)
            {
                case double d: return d;
                case int i: return i;
                case long l: return l;
                case float f: return f;
                default: return double.NaN;
            }
        }

        // ─── ToBoolean ───────────────────────────────────────────────────────

        public static bool ToBoolean(object v)
        {
            switch (v)
            {
                case null: return false;
                case bool b: return b;
                case string s: return s.Length > 0;
                default:
                    if (IsNumber(v))
                    {
                        var d = AsDouble(v);
                        return d != 0 && !double.IsNaN(d);
                    }
                    return true;
            }
        }

        // ─── ToNumber ────────────────────────────────────────────────────────

        /// <summary>JavaScript <c>Number(v)</c>. null reads 0 (JS undefined would be NaN; the value model has no undefined).</summary>
        public static double ToNumber(object v)
        {
            switch (v)
            {
                case null: return 0;
                case bool b: return b ? 1 : 0;
                case string s: return StringToNumber(s);
                default:
                    if (IsNumber(v)) return AsDouble(v);
                    return StringToNumber(ToJsString(v));
            }
        }

        public static bool IsJsWhitespace(char c)
        {
            switch (c)
            {
                case '\t': case '\n': case '\v': case '\f': case '\r': case ' ':
                case '\u00A0': case '\u1680': case '\u2028': case '\u2029':
                case '\u202F': case '\u205F': case '\u3000': case '\uFEFF':
                    return true;
                default:
                    return c >= '\u2000' && c <= '\u200A';
            }
        }

        private static string TrimJs(string s)
        {
            int a = 0, b = s.Length;
            while (a < b && IsJsWhitespace(s[a])) a++;
            while (b > a && IsJsWhitespace(s[b - 1])) b--;
            return s.Substring(a, b - a);
        }

        /// <summary>StringToNumber: <c>Number("  12 ")</c> is 12, <c>Number("")</c> 0, <c>Number("12px")</c> NaN.</summary>
        public static double StringToNumber(string s)
        {
            var t = TrimJs(s);
            if (t.Length == 0) return 0;
            if (t == "Infinity" || t == "+Infinity") return double.PositiveInfinity;
            if (t == "-Infinity") return double.NegativeInfinity;
            if (t.Length > 2 && t[0] == '0')
            {
                int radix = 0;
                switch (t[1])
                {
                    case 'x': case 'X': radix = 16; break;
                    case 'o': case 'O': radix = 8; break;
                    case 'b': case 'B': radix = 2; break;
                }
                if (radix > 0)
                {
                    double n = 0;
                    for (int i = 2; i < t.Length; i++)
                    {
                        int d = HexDigit(t[i]);
                        if (d < 0 || d >= radix) return double.NaN;
                        n = n * radix + d;
                    }
                    return n;
                }
            }
            if (DecimalLiteralLength(t, 0) != t.Length) return double.NaN;
            return ParseDecimal(t);
        }

        private static int HexDigit(char c)
        {
            if (c >= '0' && c <= '9') return c - '0';
            if (c >= 'a' && c <= 'f') return c - 'a' + 10;
            if (c >= 'A' && c <= 'F') return c - 'A' + 10;
            return -1;
        }

        /// <summary>Length of the longest prefix matching <c>[+-]?(digits[.digits?]|.digits)([eE][+-]?digits)?</c>, or 0.</summary>
        public static int DecimalLiteralLength(string s, int start)
        {
            int i = start, n = s.Length;
            if (i < n && (s[i] == '+' || s[i] == '-')) i++;
            int intStart = i;
            while (i < n && s[i] >= '0' && s[i] <= '9') i++;
            bool digits = i > intStart;
            if (i < n && s[i] == '.')
            {
                int j = i + 1, fracStart = j;
                while (j < n && s[j] >= '0' && s[j] <= '9') j++;
                if (digits || j > fracStart)
                {
                    digits = true;
                    i = j;
                }
            }
            if (!digits) return 0;
            if (i < n && (s[i] == 'e' || s[i] == 'E'))
            {
                int j = i + 1;
                if (j < n && (s[j] == '+' || s[j] == '-')) j++;
                int expStart = j;
                while (j < n && s[j] >= '0' && s[j] <= '9') j++;
                if (j > expStart) i = j;
            }
            return i - start;
        }

        /// <summary>Parses a validated decimal literal (see <see cref="DecimalLiteralLength"/>).</summary>
        private static double ParseDecimal(string literal)
        {
            // "5." and ".5" are valid JS; normalize for the BCL parser.
            var s = literal;
            int e = s.IndexOfAny(new[] { 'e', 'E' });
            string mant = e < 0 ? s : s.Substring(0, e);
            string exp = e < 0 ? "" : s.Substring(e);
            if (mant.EndsWith(".", StringComparison.Ordinal)) mant = mant.Substring(0, mant.Length - 1);
            if (mant.StartsWith(".", StringComparison.Ordinal)) mant = "0" + mant;
            else if (mant.StartsWith("-.", StringComparison.Ordinal)) mant = "-0" + mant.Substring(1);
            else if (mant.StartsWith("+.", StringComparison.Ordinal)) mant = "0" + mant.Substring(1);
            // Parse the magnitude and apply the sign ourselves: Mono drops the sign of zero ("-0" -> 0).
            bool negative = mant.StartsWith("-", StringComparison.Ordinal);
            if (negative || mant.StartsWith("+", StringComparison.Ordinal)) mant = mant.Substring(1);
            double magnitude;
            // Huge exponents: Mono throws OverflowException where CoreCLR returns Infinity.
            try
            {
                magnitude = double.Parse(mant + exp, NumberStyles.Float, Inv);
            }
            catch (OverflowException)
            {
                magnitude = double.PositiveInfinity;
            }
            return negative ? -magnitude : magnitude;
        }

        /// <summary>JavaScript <c>parseFloat(s)</c>: the longest numeric prefix after leading whitespace.</summary>
        public static double ParseFloat(string s)
        {
            if (s == null) return double.NaN;
            int i = 0;
            while (i < s.Length && IsJsWhitespace(s[i])) i++;
            int j = i;
            double sign = 1;
            if (j < s.Length && (s[j] == '+' || s[j] == '-'))
            {
                if (s[j] == '-') sign = -1;
                j++;
            }
            if (string.CompareOrdinal(s, j, "Infinity", 0, 8) == 0) return sign * double.PositiveInfinity;
            int n = DecimalLiteralLength(s, i);
            if (n == 0) return double.NaN;
            return ParseDecimal(s.Substring(i, n));
        }

        /// <summary>lang-core builtins.ts <c>toNumber</c>: the DSL's coercion, where text that is not a number is 0.</summary>
        public static double DslToNumber(object v)
        {
            switch (v)
            {
                case string s:
                {
                    var n = StringToNumber(s);
                    return double.IsNaN(n) ? 0 : n;
                }
                case bool b: return b ? 1 : 0;
                default:
                    return IsNumber(v) ? AsDouble(v) : 0;
            }
        }

        // ─── ToString ────────────────────────────────────────────────────────

        /// <summary>JavaScript <c>String(v)</c>. Arrays join with ","; other objects read "[object Object]".</summary>
        public static string ToJsString(object v)
        {
            switch (v)
            {
                case null: return "null";
                case string s: return s;
                case bool b: return b ? "true" : "false";
                case OuiList list:
                {
                    var sb = new StringBuilder();
                    AppendJoined(sb, list, 0);
                    return sb.ToString();
                }
                case OuiObject o when o.ContainsKey("toString"):
                    // Data cannot be callable: JS ToPrimitive finds no usable toString and throws.
                    throw new EcmaTypeError("Cannot convert object to primitive value");
                default:
                    if (IsNumber(v)) return NumberToString(AsDouble(v));
                    return "[object Object]";
            }
        }

        private static void AppendJoined(StringBuilder sb, OuiList list, int depth)
        {
            if (depth > 64) return; // cyclic or absurdly deep; JS would throw or recurse
            for (int i = 0; i < list.Count; i++)
            {
                if (i > 0) sb.Append(',');
                var item = list[i];
                if (item == null) continue;
                if (item is OuiList inner) AppendJoined(sb, inner, depth + 1);
                else sb.Append(ToJsString(item));
            }
        }

        /// <summary>
        /// <c>Number.prototype.toString()</c>: the shortest decimal that round-trips, in fixed notation
        /// for 1e-7 &lt; |n| &lt; 1e21 and exponent notation otherwise.
        /// </summary>
        public static string NumberToString(double n)
        {
            if (double.IsNaN(n)) return "NaN";
            if (double.IsPositiveInfinity(n)) return "Infinity";
            if (double.IsNegativeInfinity(n)) return "-Infinity";
            if (n == 0) return "0";
            bool negative = n < 0;
            double a = negative ? -n : n;

            // Fast path: integers below 2^53 print exactly.
            if (a < 9007199254740992.0 && Math.Floor(a) == a)
                return (negative ? "-" : "") + ((long)a).ToString(Inv);

            ShortestDigits(a, out var digits, out var pointPos);
            int k = digits.Length;
            int nPos = pointPos; // value = 0.d1d2...dk * 10^nPos
            var sb = new StringBuilder();
            if (negative) sb.Append('-');
            if (k <= nPos && nPos <= 21)
            {
                sb.Append(digits);
                sb.Append('0', nPos - k);
            }
            else if (0 < nPos && nPos <= 21)
            {
                sb.Append(digits, 0, nPos);
                sb.Append('.');
                sb.Append(digits, nPos, k - nPos);
            }
            else if (-6 < nPos && nPos <= 0)
            {
                sb.Append("0.");
                sb.Append('0', -nPos);
                sb.Append(digits);
            }
            else
            {
                int e = nPos - 1;
                sb.Append(digits[0]);
                if (k > 1)
                {
                    sb.Append('.');
                    sb.Append(digits, 1, k - 1);
                }
                sb.Append('e');
                sb.Append(e >= 0 ? '+' : '-');
                sb.Append(Math.Abs(e).ToString(Inv));
            }
            return sb.ToString();
        }

        /// <summary>
        /// Shortest round-tripping significant digits (no trailing zeros) and the decimal point
        /// position, closest to <paramref name="a"/> on ties (ECMA-262 Number::toString step 5).
        /// Exact BigInteger arithmetic: the BCL's double parsing and formatting are not correctly
        /// rounded on every runtime (Mono), so they are not used here.
        /// </summary>
        private static void ShortestDigits(double a, out string digits, out int pointPos)
        {
            long bits = BitConverter.DoubleToInt64Bits(a);
            int expField = (int)((bits >> 52) & 0x7FF);
            long frac = bits & 0xFFFFFFFFFFFFFL;
            long m = expField == 0 ? frac : frac | (1L << 52);
            int e = expField == 0 ? -1074 : expField - 1075; // a = m * 2^e
            // Work in units of 2^(e-2): a = 4m, rounding interval [4m - lowGap, 4m + 2].
            int e2 = e - 2;
            var center = new BigInteger(m) * 4;
            var high = center + 2;
            var low = center - (frac == 0 && expField > 1 ? 1 : 2);
            bool inclusive = (m & 1) == 0; // round-half-even reads boundary values back as a

            // k = floor(log10(a)), corrected exactly.
            int k = (int)Math.Floor(Math.Log10(a));
            if (CompareScaled(BigInteger.One, k, center, e2) > 0) k--;
            else if (CompareScaled(BigInteger.One, k + 1, center, e2) <= 0) k++;

            for (int p = 1; p <= 17; p++)
            {
                int q = k - p + 1; // candidate = d * 10^q with p digits
                var d = RoundHalfEven(center, e2, q);
                var lo = BigInteger.Pow(10, p - 1);
                var hi = lo * 10;
                BigInteger best = BigInteger.MinusOne;
                int bestQ = q;
                for (int delta = -1; delta <= 1; delta++)
                {
                    var c = d + delta;
                    int cq = q;
                    if (c == hi) { c = lo; cq = q + 1; } // rounding carried into a new digit
                    if (c < lo || c >= hi) continue;
                    int cl = CompareScaled(c, cq, low, e2), ch = CompareScaled(c, cq, high, e2);
                    bool within = inclusive ? cl >= 0 && ch <= 0 : cl > 0 && ch < 0;
                    if (!within) continue;
                    if (best.Sign < 0) { best = c; bestQ = cq; continue; }
                    int cmp = BigInteger.Abs(ScaledDiff(c, cq, center, e2)).CompareTo(BigInteger.Abs(ScaledDiff(best, bestQ, center, e2)));
                    if (cmp < 0 || (cmp == 0 && c.IsEven)) { best = c; bestQ = cq; }
                }
                if (best.Sign < 0) continue;
                var str = best.ToString(Inv);
                digits = str.TrimEnd('0');
                if (digits.Length == 0) digits = "0";
                pointPos = bestQ + p;
                return;
            }
            // Unreachable for finite doubles (17 digits always round-trip).
            var r = a.ToString("E16", Inv);
            int ePos = r.IndexOf('E');
            digits = r.Substring(0, ePos).Replace(".", "").TrimEnd('0');
            pointPos = int.Parse(r.Substring(ePos + 1), NumberStyles.AllowLeadingSign, Inv) + 1;
        }

        /// <summary>Compares d * 10^q with v * 2^e2 exactly.</summary>
        private static int CompareScaled(BigInteger d, int q, BigInteger v, int e2) => ScaledDiff(d, q, v, e2).Sign;

        /// <summary>d * 10^q - v * 2^e2, scaled by a positive common factor.</summary>
        private static BigInteger ScaledDiff(BigInteger d, int q, BigInteger v, int e2)
        {
            var left = d;
            var right = v;
            if (q >= 0) left *= BigInteger.Pow(10, q); else right *= BigInteger.Pow(10, -q);
            if (e2 >= 0) right <<= e2; else left <<= -e2;
            return left - right;
        }

        /// <summary>round-half-even(v * 2^e2 / 10^q).</summary>
        private static BigInteger RoundHalfEven(BigInteger v, int e2, int q)
        {
            var num = v;
            var den = BigInteger.One;
            if (e2 >= 0) num <<= e2; else den <<= -e2;
            if (q >= 0) den *= BigInteger.Pow(10, q); else num *= BigInteger.Pow(10, -q);
            var quot = BigInteger.DivRem(num, den, out var rem);
            int c = (rem * 2).CompareTo(den);
            if (c > 0 || (c == 0 && !quot.IsEven)) quot += 1;
            return quot;
        }

        // ─── Equality ────────────────────────────────────────────────────────

        private static int LooseType(object v)
        {
            if (v == null) return 0;
            if (v is bool) return 1;
            if (IsNumber(v)) return 2;
            if (v is string) return 3;
            return 4;
        }

        /// <summary>JavaScript <c>==</c>. Objects compare by identity.</summary>
        public static bool LooseEquals(object a, object b)
        {
            for (int guard = 0; guard < 8; guard++)
            {
                if (a == null || b == null) return a == null && b == null;
                int ta = LooseType(a), tb = LooseType(b);
                if (ta == tb)
                {
                    switch (ta)
                    {
                        case 1: return (bool)a == (bool)b;
                        case 2: return AsDouble(a) == AsDouble(b);
                        case 3: return string.Equals((string)a, (string)b, StringComparison.Ordinal);
                        default: return ReferenceEquals(a, b);
                    }
                }
                if (ta == 1) { a = ToNumber(a); continue; }
                if (tb == 1) { b = ToNumber(b); continue; }
                if ((ta == 2 && tb == 3) || (ta == 3 && tb == 2)) return ToNumber(a) == ToNumber(b);
                if (ta == 4 && (tb == 2 || tb == 3)) { a = ToJsString(a); continue; }
                if (tb == 4 && (ta == 2 || ta == 3)) { b = ToJsString(b); continue; }
                return false;
            }
            return false;
        }

        /// <summary>JavaScript <c>===</c>.</summary>
        public static bool StrictEquals(object a, object b)
        {
            if (a == null || b == null) return a == null && b == null;
            if (IsNumber(a) && IsNumber(b)) return AsDouble(a) == AsDouble(b);
            if (a is string sa && b is string sb) return string.Equals(sa, sb, StringComparison.Ordinal);
            if (a is bool ba && b is bool bb) return ba == bb;
            return ReferenceEquals(a, b);
        }

        /// <summary>SameValueZero (<c>Array.prototype.includes</c>): like === but NaN equals NaN.</summary>
        public static bool SameValueZero(object a, object b)
        {
            if (IsNumber(a) && IsNumber(b))
            {
                double x = AsDouble(a), y = AsDouble(b);
                return x == y || (double.IsNaN(x) && double.IsNaN(y));
            }
            return StrictEquals(a, b);
        }

        /// <summary><c>Object.is</c>.</summary>
        public static bool ObjectIs(object a, object b)
        {
            if (IsNumber(a) && IsNumber(b))
            {
                double x = AsDouble(a), y = AsDouble(b);
                if (double.IsNaN(x) && double.IsNaN(y)) return true;
                if (x == 0 && y == 0) return IsNegativeZero(x) == IsNegativeZero(y);
                return x == y;
            }
            return StrictEquals(a, b);
        }

        public static bool IsNegativeZero(double d) => d == 0 && BitConverter.DoubleToInt64Bits(d) < 0;

        // ─── Math ────────────────────────────────────────────────────────────

        /// <summary>JavaScript <c>Math.round</c>: ties round toward +Infinity.</summary>
        public static double MathRound(double x)
        {
            if (double.IsNaN(x) || double.IsInfinity(x)) return x;
            if (x == 0) return x;
            if (x > 0 && x < 0.5) return 0;
            if (x < 0 && x >= -0.5) return -0.0;
            double r = Math.Floor(x);
            if (x - r >= 0.5) r += 1;
            return r;
        }

        /// <summary>JavaScript <c>%</c> (truncated remainder, sign of the dividend).</summary>
        public static double Remainder(double a, double b) => a % b;

        // ─── Collation ───────────────────────────────────────────────────────

        /// <summary>
        /// Deterministic <c>String.prototype.localeCompare</c> approximating the CLDR root collation
        /// (ICU): primary (base letters, with expansions such as \u00E6 = "ae" and \u00DF = "ss";
        /// whitespace and punctuation &lt; digits &lt; letters), then secondary (accents, in DUCET
        /// order), then tertiary (lower case before upper case), then code units. Returns -1, 0 or 1.
        /// Identical on every runtime (no CultureInfo).
        /// </summary>
        public static int LocaleCompare(string a, string b)
        {
            a = a ?? "";
            b = b ?? "";
            if (string.Equals(a, b, StringComparison.Ordinal)) return 0;
            var da = Decompose(a);
            var db = Decompose(b);
            int c = ComparePrimary(da, db);
            if (c != 0) return c;
            c = CompareSecondary(da, db);
            if (c != 0) return c;
            c = CompareTertiary(da, db);
            if (c != 0) return c;
            c = string.CompareOrdinal(a, b);
            return c < 0 ? -1 : (c > 0 ? 1 : 0);
        }

        private struct CollChar
        {
            public char Base;     // the base character, lower-cased
            public string Marks;  // secondary weights of the combining marks after it
            public int Tertiary;  // 0 lower, 1 lower expansion, 2 upper, 3 upper expansion
        }

        // Secondary weights of combining marks, in DUCET order (acute < grave < breve < circumflex ...).
        private const string SecondaryOrder =
            "\u0301\u0300\u0306\u0302\u030C\u030A\u0308\u030B\u0303\u0307\u0338\u0327\u0328\u0304";

        private static char SecondaryWeight(char mark)
        {
            int i = SecondaryOrder.IndexOf(mark);
            return i >= 0 ? (char)(0x100 + i) : (char)(0x200 + mark);
        }

        /// <summary>Letters that sort as a sequence (expansions) or as a base letter with a stroke.</summary>
        private static string Expansion(char c, out bool stroke)
        {
            stroke = false;
            switch (c)
            {
                case '\u00E6': return "ae";
                case '\u00C6': return "AE";
                case '\u0153': return "oe";
                case '\u0152': return "OE";
                case '\u00DF': return "ss";
                case '\u1E9E': return "SS";
                case '\u00F8': stroke = true; return "o";
                case '\u00D8': stroke = true; return "O";
                case '\u0111': stroke = true; return "d";
                case '\u0110': stroke = true; return "D";
                case '\u0142': stroke = true; return "l";
                case '\u0141': stroke = true; return "L";
                default: return null;
            }
        }

        private static List<CollChar> Decompose(string s)
        {
            string d;
            try { d = s.Normalize(NormalizationForm.FormD); }
            catch (ArgumentException) { d = s; }
            var list = new List<CollChar>(d.Length);
            for (int i = 0; i < d.Length; i++)
            {
                char ch = d[i];
                var cat = CharUnicodeInfo.GetUnicodeCategory(ch);
                if ((cat == UnicodeCategory.NonSpacingMark || cat == UnicodeCategory.EnclosingMark ||
                     cat == UnicodeCategory.SpacingCombiningMark) && list.Count > 0)
                {
                    var last = list[list.Count - 1];
                    last.Marks += SecondaryWeight(ch);
                    list[list.Count - 1] = last;
                    continue;
                }
                var exp = Expansion(ch, out bool stroke);
                if (exp == null)
                {
                    list.Add(new CollChar { Base = char.ToLowerInvariant(ch), Marks = "", Tertiary = char.IsUpper(ch) ? 2 : 0 });
                    continue;
                }
                for (int j = 0; j < exp.Length; j++)
                {
                    bool upper = char.IsUpper(exp[j]);
                    list.Add(new CollChar
                    {
                        Base = char.ToLowerInvariant(exp[j]),
                        Marks = stroke ? SecondaryWeight('\u0338').ToString() : "",
                        Tertiary = stroke ? (upper ? 2 : 0) : (upper ? 3 : 1),
                    });
                }
            }
            return list;
        }

        private static int PrimaryGroup(char c)
        {
            if (char.IsWhiteSpace(c)) return 0;
            if (char.IsLetter(c)) return 3;
            if (char.IsDigit(c)) return 2;
            return 1; // punctuation and symbols
        }

        // CLDR root order of the ASCII punctuation and symbols.
        private const string PunctuationOrder = "_-,;:!?.'\"()[]{}@*/\\&#%`^+<=>|~$";

        private static int PunctuationRank(char c)
        {
            int i = PunctuationOrder.IndexOf(c);
            return i >= 0 ? i : PunctuationOrder.Length + c;
        }

        private static int ComparePrimary(List<CollChar> a, List<CollChar> b)
        {
            int n = Math.Min(a.Count, b.Count);
            for (int i = 0; i < n; i++)
            {
                char x = a[i].Base, y = b[i].Base;
                if (x == y) continue;
                int gx = PrimaryGroup(x), gy = PrimaryGroup(y);
                if (gx != gy) return gx < gy ? -1 : 1;
                if (gx == 1)
                {
                    int px = PunctuationRank(x), py = PunctuationRank(y);
                    if (px != py) return px < py ? -1 : 1;
                }
                return x < y ? -1 : 1;
            }
            return a.Count == b.Count ? 0 : (a.Count < b.Count ? -1 : 1);
        }

        private static int CompareSecondary(List<CollChar> a, List<CollChar> b)
        {
            for (int i = 0; i < a.Count && i < b.Count; i++)
            {
                int c = string.CompareOrdinal(a[i].Marks, b[i].Marks);
                if (c != 0) return c < 0 ? -1 : 1;
            }
            return 0;
        }

        private static int CompareTertiary(List<CollChar> a, List<CollChar> b)
        {
            for (int i = 0; i < a.Count && i < b.Count; i++)
            {
                if (a[i].Tertiary != b[i].Tertiary) return a[i].Tertiary < b[i].Tertiary ? -1 : 1;
            }
            return 0;
        }

        // ─── Arrays ──────────────────────────────────────────────────────────

        /// <summary>
        /// V8's <c>Array.prototype.sort</c> for fewer than 64 items (one TimSort run:
        /// CountAndMakeRun, then BinaryInsertionSort), else a stable merge sort. Matches V8 even for
        /// inconsistent comparators. A NaN comparator result reads as 0.
        /// </summary>
        public static List<object> Sort(IList<object> items, Func<object, object, double> compare)
        {
            var a = new List<object>(items);
            int n = a.Count;
            if (n < 2) return a;
            double Cmp(object x, object y)
            {
                var r = compare(x, y);
                return double.IsNaN(r) ? 0 : r;
            }
            if (n < 64)
            {
                int run = 2;
                bool descending = Cmp(a[1], a[0]) < 0;
                while (run < n)
                {
                    var order = Cmp(a[run], a[run - 1]);
                    if (descending ? order >= 0 : order < 0) break;
                    run++;
                }
                if (descending) a.Reverse(0, run);
                for (int start = run; start < n; start++)
                {
                    var pivot = a[start];
                    int left = 0, right = start;
                    while (left < right)
                    {
                        int mid = left + ((right - left) >> 1);
                        if (Cmp(pivot, a[mid]) < 0) right = mid;
                        else left = mid + 1;
                    }
                    a.RemoveAt(start);
                    a.Insert(left, pivot);
                }
                return a;
            }
            var src = a.ToArray();
            var dst = new object[n];
            for (int width = 1; width < n; width *= 2)
            {
                for (int lo = 0; lo < n; lo += 2 * width)
                {
                    int mid = Math.Min(lo + width, n), hi = Math.Min(lo + 2 * width, n);
                    int i = lo, j = mid, k = lo;
                    while (i < mid && j < hi)
                    {
                        if (Cmp(src[i], src[j]) <= 0) dst[k++] = src[i++];
                        else dst[k++] = src[j++];
                    }
                    while (i < mid) dst[k++] = src[i++];
                    while (j < hi) dst[k++] = src[j++];
                }
                var t = src;
                src = dst;
                dst = t;
            }
            return new List<object>(src);
        }

        /// <summary><c>String.prototype.includes</c> on UTF-16 code units.</summary>
        public static bool Includes(string haystack, string needle) =>
            haystack.IndexOf(needle, StringComparison.Ordinal) >= 0;
    }
}
