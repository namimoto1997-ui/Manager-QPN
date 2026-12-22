using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace DoiSach.Engine
{
    /// <summary>3 dữ liệu lấy từ phiếu QPN (quy tắc mục 4): Model (+ Item), Ngày phát sinh, Tên lỗi.</summary>
    public sealed class QpnData
    {
        public string ModelRaw;    // ô Model trên phiếu, vd A185F
        public string BaseModel;   // A185
        public string Item;        // Front (theo bảng Model–Item)
        public string PartName;    // ô Part name, vd BRACKET- FRONT
        public string OccurDate;   // dd/mm/yyyy
        public string Loi;         // Thừa Nhựa (đã bỏ số lượng)
        public bool LoiFromQpn;    // Tên lỗi đã đọc từ QPN, không phải dự phòng từ bìa / tên file
        public string SymptomText; // nguyên văn cả khối Symptom trên phiếu (AI chép)
        public string Source;      // "QPN (chữ)", "QPN (AI đọc ảnh)", "bìa / tên file"
        public string Model => string.IsNullOrEmpty(BaseModel) ? null : (string.IsNullOrEmpty(Item) ? BaseModel : BaseModel + " " + Item);
    }

    /// <summary>AI đọc 4 ô trên ảnh phiếu QPN (Model, Part name, Occur Date, Symptom). Null = không trả lời.</summary>
    public interface IAiQpn { string ReadQpnFields(byte[] image, string mime); }

    /// <summary>Bảng Model–Item của Gia (10/12/2026).</summary>
    public static class ModelItemTable
    {
        public static readonly List<KeyValuePair<string, string>> Default = new List<KeyValuePair<string, string>>
        {
            P("DX935", "KEY MODULE"), P("A165", "Rear"), P("A165", "Front"), P("A165", "Deco Cam"), P("A175", "Rear"),
            P("A185", "Rear"), P("A185", "Front"), P("DX710", "Deco front"), P("A253", "Front"), P("A176", "Front"),
            P("DX930", "Deco front"), P("DX840", "Deco front"), P("F976", "Deco front"), P("A576", "Front"),
            P("X946", "Bracket"), P("A566", "Front"), P("DX730", "Front"), P("A276", "Front"), P("A276", "Rear"), P("S948", "Bracket"),
        };
        static KeyValuePair<string, string> P(string m, string i) => new KeyValuePair<string, string>(m, i);

        /// <summary>Đọc file CSV "Model,Item" (dòng trùng bỏ qua). Lỗi → null.</summary>
        public static List<KeyValuePair<string, string>> LoadCsv(string path)
        {
            try
            {
                var l = new List<KeyValuePair<string, string>>();
                foreach (var raw in File.ReadAllLines(path))
                {
                    var p = raw.Split(',');
                    if (p.Length < 2) continue;
                    var m = p[0].Trim().Trim('"'); var it = p[1].Trim().Trim('"');
                    if (m.Length == 0 || it.Length == 0 || m.Equals("Model", StringComparison.OrdinalIgnoreCase)) continue;
                    if (!l.Any(x => x.Key.Equals(m, StringComparison.OrdinalIgnoreCase) && x.Value.Equals(it, StringComparison.OrdinalIgnoreCase))) l.Add(P(m, it));
                }
                return l.Count > 0 ? l : null;
            }
            catch { return null; }
        }

        static readonly Regex ModelTok = new Regex(@"(?<![A-Z0-9])([A-Z]{1,3})\s?(\d{2,4})([A-Z]{0,3})(?![A-Z0-9])");

        /// <summary>"A185F" → "A185"; "DX935" → "DX935". Null nếu không thấy mã model.</summary>
        public static string BaseModel(string raw) => BaseModel(raw, true);

        /// <summary>1.1.1: stripSm = bỏ tiền tố "SM-"/"SM" trước khi tra bảng (SM-A185F → A185). Bật/tắt ở quy-tac.json.</summary>
        public static string BaseModel(string raw, bool stripSm)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;
            var up = Txt.Up(raw);
            if (stripSm) up = Regex.Replace(up, @"^SM(?=[\s\-]*[A-Z]{1,3}\s?\d)", "");
            var m = ModelTok.Match(up);
            return m.Success ? m.Groups[1].Value + m.Groups[2].Value : null;
        }

        /// <summary>Chọn Item cho model: 1 Item thì lấy luôn; nhiều Item thì đối chiếu chữ trong <paramref name="hint"/> (Part name / bìa).</summary>
        public static string PickItem(string baseModel, string hint, IList<KeyValuePair<string, string>> table, out bool inTable)
        {
            var items = (table ?? Default).Where(x => x.Key.Equals(baseModel ?? "", StringComparison.OrdinalIgnoreCase)).Select(x => x.Value).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            inTable = items.Count > 0;
            if (items.Count == 0) return null;
            if (items.Count == 1) return items[0];
            if (string.IsNullOrWhiteSpace(hint)) return null;
            var words = new HashSet<string>(Regex.Split(Txt.Up(hint), @"[^\p{L}\p{N}]+").Where(w => w.Length > 0));
            return items.Where(it => Txt.Up(it).Split(' ').All(words.Contains)).OrderByDescending(it => it.Length).FirstOrDefault();
        }
    }

    /// <summary>Quy tắc 15: sửa chính tả theo TỪ ĐIỂN CỐ ĐỊNH (không dùng AI). Mỗi dòng "sai => đúng".</summary>
    public static class SpellDict
    {
        public static readonly List<KeyValuePair<string, string>> Default = new List<KeyValuePair<string, string>>
        {
            new KeyValuePair<string, string>("Poin", "Point"),
            new KeyValuePair<string, string>("poin", "point"),
            new KeyValuePair<string, string>("sản xất", "sản xuất"),
            new KeyValuePair<string, string>("Sản xất", "Sản xuất"),
            new KeyValuePair<string, string>("phtas", "phát"),
        };

        public const string FileHeader = "# Từ điển sửa chính tả (quy tắc 15). Mỗi dòng: chữ sai => chữ đúng. Chỉ thay nguyên từ, phân biệt hoa thường.\n";

        public static string ToText(IEnumerable<KeyValuePair<string, string>> d) => FileHeader + string.Join("\n", d.Select(x => x.Key + " => " + x.Value)) + "\n";

        public static List<KeyValuePair<string, string>> Parse(string text)
        {
            var l = new List<KeyValuePair<string, string>>();
            foreach (var raw in (text ?? "").Replace("\r", "").Split('\n'))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                var i = line.IndexOf("=>", StringComparison.Ordinal);
                if (i <= 0) continue;
                var a = line.Substring(0, i).Trim(); var b = line.Substring(i + 2).Trim();
                if (a.Length > 0 && b.Length > 0 && a != b) l.Add(new KeyValuePair<string, string>(Txt.Norm(a), Txt.Norm(b)));
            }
            return l;
        }

        /// <summary>Thay nguyên từ (không dính chữ cái 2 bên).</summary>
        public static string Apply(string s, IEnumerable<KeyValuePair<string, string>> d, Dictionary<string, int> count = null)
        {
            if (string.IsNullOrEmpty(s)) return s;
            foreach (var kv in d)
            {
                var rx = new Regex(@"(?<![\p{L}\p{N}])" + Regex.Escape(kv.Key) + @"(?![\p{L}\p{N}])");
                var n = 0;
                s = rx.Replace(s, m => { n++; return kv.Value; });
                if (n > 0 && count != null) count[kv.Key + "\" → \"" + kv.Value] = (count.TryGetValue(kv.Key + "\" → \"" + kv.Value, out var c) ? c : 0) + n;
            }
            return s;
        }
    }

    /// <summary>Đọc dữ liệu QPN từ chữ (phiếu dạng chữ/bảng trên slide, hoặc câu trả lời của AI đọc ảnh).</summary>
    public static class QpnParse
    {
        static readonly Regex DateRx = new Regex(@"(?<!\d)(\d{1,2})\s*[./\-]\s*(\d{1,2})\s*[./\-]\s*(\d{4}|\d{2})(?!\d)");

        public static string NormDate(string s)
        {
            if (s == null) return null;
            var m = DateRx.Match(s);
            if (!m.Success) return null;
            int d = int.Parse(m.Groups[1].Value), mo = int.Parse(m.Groups[2].Value), y = int.Parse(m.Groups[3].Value);
            if (y < 100) y += 2000;
            if (d < 1 || d > 31 || mo < 1 || mo > 12 || y < 2000 || y > 2100) return null;
            return d.ToString("00") + "/" + mo.ToString("00") + "/" + y;
        }

        static string After(string text, string labelRx, int maxLines = 3)
        {
            var lines = text.Replace("\r", "\n").Replace("\v", "\n").Split('\n').Select(x => x.Trim()).ToList();
            for (int i = 0; i < lines.Count; i++)
            {
                var m = Regex.Match(lines[i], labelRx, RegexOptions.IgnoreCase);
                if (!m.Success) continue;
                var rest = lines[i].Substring(m.Index + m.Length).Trim().TrimStart(':', '：', '-', ']', ' ').Trim();
                if (rest.Length > 0) return rest;
                for (int k = i + 1; k < lines.Count && k <= i + maxLines; k++)
                    if (lines[k].Length > 0 && !lines[k].StartsWith("[")) return lines[k];
            }
            return null;
        }

        /// <summary>
        /// Câu trả lời AI: Model / Part name / Occur Date / SymptomText (nguyên văn cả khối Symptom) / Symptom (list tên lỗi).
        /// Tên lỗi lấy list đầy đủ nhất: Symptom bị cắt cụt thì cứu bằng SymptomText.
        /// </summary>
        public static QpnData FromAiReply(string reply) => FromAiReply(reply, null);

        public static QpnData FromAiReply(string reply, QuyTac rules)
        {
            rules = rules ?? QuyTac.Default;
            if (string.IsNullOrWhiteSpace(reply)) return null;
            var t = Txt.Norm(OllamaChat.StripThink(reply));
            var q = new QpnData();
            q.ModelRaw = After(t, @"^\W*model\b", 0);
            q.PartName = After(t, @"^\W*part\s*name\b", 0);
            q.OccurDate = NormDate(After(t, @"^\W*occur\s*date\b", 0));
            q.SymptomText = Section(t, @"symptom\s*text");
            var sym = Section(t, @"symptom(?!\s*text)");
            if (sym != null && Regex.IsMatch(sym.Trim(), @"^(không|khong|none|n/?a|-)$", RegexOptions.IgnoreCase)) sym = null;
            if (q.SymptomText != null && Regex.IsMatch(q.SymptomText.Trim(), @"^(không|khong|none|n/?a|-)$", RegexOptions.IgnoreCase)) q.SymptomText = null;
            var loiSym = sym != null ? Normalizer.ParseSymptom(sym, false, rules) : null;
            var loiText = q.SymptomText != null ? Normalizer.ParseSymptom(q.SymptomText, false, rules) : null;
            q.Loi = FullerDefect(loiSym, loiText, rules);
            q.BaseModel = ModelItemTable.BaseModel(q.ModelRaw, rules.StripSmPrefix);
            if (q.PartName != null && Regex.IsMatch(q.PartName, @"^(không|khong|none|n/?a|-)$", RegexOptions.IgnoreCase)) q.PartName = null;
            return q.BaseModel == null && q.OccurDate == null && q.Loi == null ? null : q;
        }

        /// <summary>Chọn list tên lỗi đầy đủ hơn (nhiều mục hơn; hòa thì dài hơn). List chỉ còn tên nhóm lỗi coi như bị cắt.</summary>
        public static string FullerDefect(string a, string b, QuyTac rules)
        {
            rules = rules ?? QuyTac.Default;
            bool Useless(string x) => x == null || rules.IsDefectGroup(x) || Txt.Low(x) == "ngoại quan";
            if (Useless(a)) return Useless(b) ? a : b;
            if (Useless(b)) return a;
            int ca = a.Split(',').Length, cb = b.Split(',').Length;
            if (cb != ca) return cb > ca ? b : a;
            return b.Length > a.Length ? b : a;
        }

        /// <summary>Chữ sau nhãn "SymptomText:" tới nhãn kế tiếp (nhiều dòng).</summary>
        static string Section(string text, string labelRx)
        {
            var m = Regex.Match(text, @"(?im)^\W*" + labelRx + @"\b\s*[:：]?\s*");
            if (!m.Success) return null;
            var rest = text.Substring(m.Index + m.Length);
            var next = Regex.Match(rest, @"(?im)^\W*(model|part\s*name|occur\s*date|symptom\s*text|symptom)\b\s*[:：]");
            if (next.Success) rest = rest.Substring(0, next.Index);
            rest = rest.Trim();
            return rest.Length > 0 ? rest : null;
        }

        /// <summary>Phiếu QPN là chữ/bảng thật trên slide. Null nếu không phải phiếu QPN.</summary>
        public static QpnData FromSlideText(string text) => FromSlideText(text, null);

        public static QpnData FromSlideText(string text, QuyTac rules)
        {
            rules = rules ?? QuyTac.Default;
            if (string.IsNullOrWhiteSpace(text)) return null;
            var t = Txt.Norm(text);
            if (!Regex.IsMatch(t, @"symptom|occur\s*date|quality\s+problem\s+notice", RegexOptions.IgnoreCase)) return null;
            var q = new QpnData();
            var mi = Regex.Match(t, @"\bmodel\b", RegexOptions.IgnoreCase);
            if (mi.Success)
            {
                var tail = t.Substring(mi.Index + mi.Length);
                var mm = Regex.Match(Txt.Up(tail.Length > 200 ? tail.Substring(0, 200) : tail), @"(?<![A-Z0-9])[A-Z]{1,3}\s?\d{2,4}[A-Z]{0,3}(?![A-Z0-9])");
                if (mm.Success) { q.ModelRaw = mm.Value; q.BaseModel = ModelItemTable.BaseModel(mm.Value, rules.StripSmPrefix); }
            }
            var od = Regex.Match(t, @"occur\s*date", RegexOptions.IgnoreCase);
            if (od.Success) q.OccurDate = NormDate(t.Substring(od.Index, Math.Min(160, t.Length - od.Index)));
            q.PartName = After(t, @"part\s*name", 2);
            q.Loi = Normalizer.ParseSymptom(t, true, rules);
            return q.BaseModel == null && q.OccurDate == null && q.Loi == null ? null : q;
        }
    }
}
