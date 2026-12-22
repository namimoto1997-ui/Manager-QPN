using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace DoiSach.Engine
{
    /// <summary>Small JSON reader/writer (no external dependency so the add-in runs on .NET Framework without extra DLLs).
    /// Objects → Dictionary&lt;string,object&gt; (ordered by insertion), arrays → List&lt;object&gt;, numbers → double.</summary>
    public static class MiniJson
    {
        public sealed class JsonException : Exception { public JsonException(string m) : base(m) { } }

        public static object Parse(string text)
        {
            if (text == null) throw new JsonException("JSON rỗng");
            int i = 0;
            var v = ReadValue(text, ref i);
            SkipWs(text, ref i);
            if (i != text.Length) throw new JsonException("Thừa ký tự sau JSON ở vị trí " + i);
            return v;
        }

        static void SkipWs(string s, ref int i) { while (i < s.Length && char.IsWhiteSpace(s[i])) i++; }

        static object ReadValue(string s, ref int i)
        {
            SkipWs(s, ref i);
            if (i >= s.Length) throw new JsonException("JSON kết thúc đột ngột");
            char c = s[i];
            if (c == '{') return ReadObject(s, ref i);
            if (c == '[') return ReadArray(s, ref i);
            if (c == '"') return ReadString(s, ref i);
            if (c == 't' && Match(s, ref i, "true")) return true;
            if (c == 'f' && Match(s, ref i, "false")) return false;
            if (c == 'n' && Match(s, ref i, "null")) return null;
            if (c == '-' || char.IsDigit(c)) return ReadNumber(s, ref i);
            throw new JsonException("Ký tự không hợp lệ '" + c + "' ở vị trí " + i);
        }

        static bool Match(string s, ref int i, string word)
        {
            if (string.CompareOrdinal(s, i, word, 0, word.Length) == 0) { i += word.Length; return true; }
            throw new JsonException("Giá trị không hợp lệ ở vị trí " + i);
        }

        static Dictionary<string, object> ReadObject(string s, ref int i)
        {
            var d = new Dictionary<string, object>();
            i++; SkipWs(s, ref i);
            if (i < s.Length && s[i] == '}') { i++; return d; }
            while (true)
            {
                SkipWs(s, ref i);
                if (i >= s.Length || s[i] != '"') throw new JsonException("Thiếu tên trường ở vị trí " + i);
                var k = ReadString(s, ref i);
                SkipWs(s, ref i);
                if (i >= s.Length || s[i] != ':') throw new JsonException("Thiếu ':' ở vị trí " + i);
                i++;
                d[k] = ReadValue(s, ref i);
                SkipWs(s, ref i);
                if (i < s.Length && s[i] == ',') { i++; continue; }
                if (i < s.Length && s[i] == '}') { i++; return d; }
                throw new JsonException("Thiếu ',' hoặc '}' ở vị trí " + i);
            }
        }

        static List<object> ReadArray(string s, ref int i)
        {
            var l = new List<object>();
            i++; SkipWs(s, ref i);
            if (i < s.Length && s[i] == ']') { i++; return l; }
            while (true)
            {
                l.Add(ReadValue(s, ref i));
                SkipWs(s, ref i);
                if (i < s.Length && s[i] == ',') { i++; continue; }
                if (i < s.Length && s[i] == ']') { i++; return l; }
                throw new JsonException("Thiếu ',' hoặc ']' ở vị trí " + i);
            }
        }

        static string ReadString(string s, ref int i)
        {
            var sb = new StringBuilder();
            i++;
            while (i < s.Length)
            {
                char c = s[i++];
                if (c == '"') return sb.ToString();
                if (c == '\\')
                {
                    if (i >= s.Length) break;
                    char e = s[i++];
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
                            if (i + 4 > s.Length) throw new JsonException("Mã \\u không hợp lệ");
                            sb.Append((char)int.Parse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                            i += 4; break;
                        default: throw new JsonException("Ký tự thoát không hợp lệ \\" + e);
                    }
                }
                else sb.Append(c);
            }
            throw new JsonException("Chuỗi chưa đóng ngoặc kép");
        }

        static double ReadNumber(string s, ref int i)
        {
            int st = i;
            if (s[i] == '-') i++;
            while (i < s.Length && (char.IsDigit(s[i]) || s[i] == '.' || s[i] == 'e' || s[i] == 'E' || s[i] == '+' || s[i] == '-')) i++;
            double d;
            if (!double.TryParse(s.Substring(st, i - st), NumberStyles.Float, CultureInfo.InvariantCulture, out d))
                throw new JsonException("Số không hợp lệ ở vị trí " + st);
            return d;
        }

        // ------------------------------------------------------------ writer
        public static string Serialize(object v, bool indent = true)
        {
            var sb = new StringBuilder();
            Write(sb, v, indent, 0);
            return sb.ToString();
        }

        static void Nl(StringBuilder sb, bool indent, int lvl) { if (indent) { sb.Append('\n'); sb.Append(' ', lvl * 2); } }

        static void Write(StringBuilder sb, object v, bool indent, int lvl)
        {
            switch (v)
            {
                case null: sb.Append("null"); break;
                case string s: WriteString(sb, s); break;
                case bool b: sb.Append(b ? "true" : "false"); break;
                case double d: sb.Append(d.ToString("R", CultureInfo.InvariantCulture)); break;
                case float f: sb.Append(((double)f).ToString("R", CultureInfo.InvariantCulture)); break;
                case int n: sb.Append(n.ToString(CultureInfo.InvariantCulture)); break;
                case long n: sb.Append(n.ToString(CultureInfo.InvariantCulture)); break;
                case IDictionary<string, object> d:
                    sb.Append('{');
                    bool first = true;
                    foreach (var kv in d)
                    {
                        if (!first) sb.Append(',');
                        first = false;
                        Nl(sb, indent, lvl + 1);
                        WriteString(sb, kv.Key); sb.Append(indent ? ": " : ":");
                        Write(sb, kv.Value, indent, lvl + 1);
                    }
                    if (!first) Nl(sb, indent, lvl);
                    sb.Append('}');
                    break;
                case System.Collections.IEnumerable e:
                    sb.Append('[');
                    bool f1 = true;
                    foreach (var x in e)
                    {
                        if (!f1) sb.Append(',');
                        f1 = false;
                        Nl(sb, indent, lvl + 1);
                        Write(sb, x, indent, lvl + 1);
                    }
                    if (!f1) Nl(sb, indent, lvl);
                    sb.Append(']');
                    break;
                default: WriteString(sb, Convert.ToString(v, CultureInfo.InvariantCulture)); break;
            }
        }

        static void WriteString(StringBuilder sb, string s)
        {
            sb.Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }

        /// <summary>Extract the first top-level JSON object from a model reply (strips ```json fences / prose).</summary>
        public static string ExtractObject(string reply)
        {
            if (string.IsNullOrEmpty(reply)) return null;
            int start = reply.IndexOf('{');
            if (start < 0) return null;
            int depth = 0; bool inStr = false;
            for (int i = start; i < reply.Length; i++)
            {
                char c = reply[i];
                if (inStr)
                {
                    if (c == '\\') { i++; continue; }
                    if (c == '"') inStr = false;
                    continue;
                }
                if (c == '"') inStr = true;
                else if (c == '{') depth++;
                else if (c == '}') { depth--; if (depth == 0) return reply.Substring(start, i - start + 1); }
            }
            return null;
        }
    }
}
