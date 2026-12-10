// MpJson.cs — a small JSON reader and writer for the online menus' server messages (Docs/MULTIPLAYER.md).
// Pure C#, no Unity: Assets/Scripts/Online/Net/ builds in the NetCheck tool too. Menu-time only (a message allocates
// its objects); the race's own packets never go through here.
//  * Parse(text): object = Dictionary<string, object> / List<object> / string / double / bool / null; throws
//    FormatException on bad JSON.
//  * Str / Num / Bool / Arr / Obj read a field with a fallback, so a missing or wrongly typed field never throws.
//  * W: a writer for flat objects: new MpJson.W().Add("name", n).Add("country", c).Done().
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace F2Online
{
    public static class MpJson
    {
        public static object Parse(string text)
        {
            if (text == null) throw new FormatException("no text");
            int i = 0;
            object v = Value(text, ref i, 0);
            Space(text, ref i);
            if (i != text.Length) throw new FormatException("text after the value at " + i);
            return v;
        }

        // Parse, or null when the text is not JSON
        public static object TryParse(string text)
        {
            try { return Parse(text); } catch (FormatException) { return null; }
        }

        public static Dictionary<string, object> Obj(object o) { return o as Dictionary<string, object>; }

        // an object field, or null
        public static Dictionary<string, object> Obj(object o, string key)
        {
            var d = o as Dictionary<string, object>; object v;
            if (d == null || !d.TryGetValue(key, out v)) return null;
            return v as Dictionary<string, object>;
        }

        // a whole-number field (true/false read as 1/0, as the server's flags are)
        public static int Int(object o, string key, int fallback = 0)
        {
            var d = o as Dictionary<string, object>; object v;
            if (d != null && d.TryGetValue(key, out v) && v is bool b) return b ? 1 : 0;
            double n = Num(o, key, double.NaN);
            return double.IsNaN(n) ? fallback : (int)Math.Round(n);
        }

        public static string Str(object o, string key, string fallback = "")
        {
            var d = o as Dictionary<string, object>; object v;
            if (d == null || !d.TryGetValue(key, out v) || v == null) return fallback;
            if (v is string s) return s;
            if (v is double n) return n.ToString("R", CultureInfo.InvariantCulture);
            if (v is bool b) return b ? "true" : "false";
            return fallback;
        }

        public static double Num(object o, string key, double fallback = 0)
        {
            var d = o as Dictionary<string, object>; object v;
            if (d == null || !d.TryGetValue(key, out v) || v == null) return fallback;
            if (v is double n) return n;
            double p;
            if (v is string s && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out p)) return p;
            return fallback;
        }

        public static bool Bool(object o, string key, bool fallback = false)
        {
            var d = o as Dictionary<string, object>; object v;
            if (d == null || !d.TryGetValue(key, out v) || v == null) return fallback;
            if (v is bool b) return b;
            return fallback;
        }

        public static List<object> Arr(object o, string key)
        {
            var d = o as Dictionary<string, object>; object v;
            if (d == null || !d.TryGetValue(key, out v)) return null;
            return v as List<object>;
        }

        // the strings of an array field (non-strings left out); never null
        public static string[] Strs(object o, string key)
        {
            var a = Arr(o, key);
            if (a == null) return new string[0];
            var r = new List<string>(a.Count);
            foreach (var x in a) if (x is string s) r.Add(s);
            return r.ToArray();
        }

        // ---- reader ----
        const int MaxDepth = 32;

        static void Space(string t, ref int i)
        {
            while (i < t.Length && (t[i] == ' ' || t[i] == '\t' || t[i] == '\n' || t[i] == '\r')) i++;
        }

        static object Value(string t, ref int i, int depth)
        {
            if (depth > MaxDepth) throw new FormatException("too deep");
            Space(t, ref i);
            if (i >= t.Length) throw new FormatException("ends early");
            char c = t[i];
            if (c == '{')
            {
                var d = new Dictionary<string, object>();
                i++; Space(t, ref i);
                if (i < t.Length && t[i] == '}') { i++; return d; }
                while (true)
                {
                    Space(t, ref i);
                    if (i >= t.Length || t[i] != '"') throw new FormatException("key expected at " + i);
                    string k = ReadString(t, ref i);
                    Space(t, ref i);
                    if (i >= t.Length || t[i] != ':') throw new FormatException(": expected at " + i);
                    i++;
                    d[k] = Value(t, ref i, depth + 1);
                    Space(t, ref i);
                    if (i < t.Length && t[i] == ',') { i++; continue; }
                    if (i < t.Length && t[i] == '}') { i++; return d; }
                    throw new FormatException(", or } expected at " + i);
                }
            }
            if (c == '[')
            {
                var a = new List<object>();
                i++; Space(t, ref i);
                if (i < t.Length && t[i] == ']') { i++; return a; }
                while (true)
                {
                    a.Add(Value(t, ref i, depth + 1));
                    Space(t, ref i);
                    if (i < t.Length && t[i] == ',') { i++; continue; }
                    if (i < t.Length && t[i] == ']') { i++; return a; }
                    throw new FormatException(", or ] expected at " + i);
                }
            }
            if (c == '"') return ReadString(t, ref i);
            if (Word(t, ref i, "true")) return true;
            if (Word(t, ref i, "false")) return false;
            if (Word(t, ref i, "null")) return null;
            if (c == '-' || (c >= '0' && c <= '9'))
            {
                int s = i;
                i++;
                while (i < t.Length && ((t[i] >= '0' && t[i] <= '9') || t[i] == '.' || t[i] == 'e' || t[i] == 'E' || t[i] == '+' || t[i] == '-')) i++;
                double n;
                if (!double.TryParse(t.Substring(s, i - s), NumberStyles.Float, CultureInfo.InvariantCulture, out n))
                    throw new FormatException("bad number at " + s);
                return n;
            }
            throw new FormatException("unexpected '" + c + "' at " + i);
        }

        static bool Word(string t, ref int i, string w)
        {
            if (string.CompareOrdinal(t, i, w, 0, w.Length) != 0) return false;
            i += w.Length;
            return true;
        }

        static string ReadString(string t, ref int i)
        {
            i++;                                   // the opening quote
            var sb = new StringBuilder();
            while (true)
            {
                if (i >= t.Length) throw new FormatException("string not closed");
                char c = t[i++];
                if (c == '"') return sb.ToString();
                if (c != '\\') { sb.Append(c); continue; }
                if (i >= t.Length) throw new FormatException("string not closed");
                char e = t[i++];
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
                        if (i + 4 > t.Length) throw new FormatException("bad \\u escape");
                        int code;
                        if (!int.TryParse(t.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code))
                            throw new FormatException("bad \\u escape");
                        sb.Append((char)code); i += 4; break;
                    default: throw new FormatException("bad escape \\" + e);
                }
            }
        }

        // ---- writer ----
        public static void Quote(StringBuilder sb, string s)
        {
            sb.Append('"');
            if (s != null)
                foreach (char c in s)
                {
                    if (c == '"') sb.Append("\\\"");
                    else if (c == '\\') sb.Append("\\\\");
                    else if (c < 0x20 || c == 0x2028 || c == 0x2029) sb.Append("\\u").Append(((int)c).ToString("x4"));
                    else sb.Append(c);
                }
            sb.Append('"');
        }

        public static string Quote(string s) { var sb = new StringBuilder(); Quote(sb, s); return sb.ToString(); }

        public class W
        {
            readonly StringBuilder sb = new StringBuilder("{");
            bool first = true;
            void Key(string k) { if (!first) sb.Append(','); first = false; Quote(sb, k); sb.Append(':'); }
            public W Add(string k, string v) { Key(k); if (v == null) sb.Append("null"); else Quote(sb, v); return this; }
            public W Add(string k, bool v) { Key(k); sb.Append(v ? "true" : "false"); return this; }
            public W Add(string k, long v) { Key(k); sb.Append(v.ToString(CultureInfo.InvariantCulture)); return this; }
            public W Add(string k, double v) { Key(k); sb.Append(v.ToString("R", CultureInfo.InvariantCulture)); return this; }
            public string Done() { sb.Append('}'); return sb.ToString(); }
        }
    }
}
