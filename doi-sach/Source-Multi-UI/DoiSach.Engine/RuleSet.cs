using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace DoiSach.Engine
{
    public sealed class KeywordRule { public string Keyword = ""; public int Section; }
    public sealed class LabelRule { public int Section; public string Keyword = ""; public string Text = ""; }
    public sealed class ReplaceRule { public string Find = ""; public string Replace = ""; }

    /// <summary>All rules the engine follows. Saved as %APPDATA%\DoiSachAddin\rules.json. Defaults = what was done by hand on the Q8 SUB file.</summary>
    public sealed class RuleSet
    {
        public const int CurrentVersion = 2;
        public int Version = CurrentVersion;
        /// <summary>Checked in order: first keyword found in the (upper-cased) slide title decides the section.</summary>
        public List<KeywordRule> SectionKeywords = new List<KeywordRule>();
        public Dictionary<int, string> SectionTitles = new Dictionary<int, string>();
        public List<LabelRule> Labels = new List<LabelRule>();
        public List<ReplaceRule> Replacements = new List<ReplaceRule>();
        public List<ReplaceRule> FontReplacements = new List<ReplaceRule>();

        public string TitleFont = "Times New Roman";
        public double TitleSize = 16;
        public string TitleColor = "000000";
        public string CoverFont = "Times New Roman";
        public double CoverSize = 24;
        public string CoverLine1 = "ĐỐI SÁCH CẢI TIẾN MODEL {model}";
        public string CoverLine2 = "LỖI {loi}";
        public string BodyFont = "Times New Roman";
        /// <summary>0 = keep the body font size as it is.</summary>
        public double BodySize = 0;
        public double LabelSize = 10;
        public string LabelColor = "FFFFFF";
        public string ProductionLine = "{n}. Lỗi {loi} (Công đoạn {congdoan}, Áp dụng cải tiến ngày {ngay})";
        public double ProductionLineSize = 12;
        public string BeforeText = "Trước cải tiến";
        public string AfterText = "Sau cải tiến";
        public string BeforeColor = "FF0000";
        public string AfterColor = "0000FF";
        public double TagSize = 11;
        /// <summary>"right" = beside the image row (2-row layout), "above" = above the group, "inside" = top-left corner of the first image. Falls back to "inside" when there is no free space.</summary>
        public string TagPlacement = "right";
        public double TagGapCm = 0.5;

        /// <summary>Tiêu đề riêng cho slide Hiện trạng / Nguyên nhân khi để 2 slide riêng. Rỗng = giữ chữ, chỉ định dạng.</summary>
        public string StatusTitle = "";
        public string CauseTitle = "";
        public bool MergeStatusCause = false; // Gia 08/12: để riêng 2 slide Hiện trạng / Nguyên nhân
        public bool FixCover = true;
        public bool CoverCenterBetweenLines = true; // Gia 08/12
        public bool DefectNameFromQpn = true; // Gia 08/12: tên lỗi lấy từ phiếu QPN trên slide Hiện trạng
        public bool RenumberTitles = true;
        public bool FixLabels = true;
        public bool ProductionFirstLine = true;
        public bool AddBeforeAfterTags = true;

        public static RuleSet CreateDefault()
        {
            var r = new RuleSet();
            void K(string k, int s) => r.SectionKeywords.Add(new KeywordRule { Keyword = k, Section = s });
            K("HIỆU QUẢ", 5);
            K("TẠM THỜI", 2);
            K("KIỂM TRA", 4);
            K("SẢN XUẤT", 3);
            K("ĐỐI SÁCH CẢI TIẾN", 3);
            K("CẢI TIẾN CÔNG ĐOẠN", 3);
            K("HIỆN TRẠNG", 1);
            K("NGUYÊN NHÂN", 1);
            K("KIỂM SOÁT", 4);
            r.SectionTitles[1] = "1. PHÂN TÍCH HIỆN TRẠNG & NGUYÊN NHÂN";
            r.SectionTitles[2] = "2. PHƯƠNG PHÁP XỬ LÝ TẠM THỜI";
            r.SectionTitles[3] = "3. CẢI TIẾN TRONG SẢN XUẤT";
            r.SectionTitles[4] = "4. CẢI TIẾN TRONG KIỂM TRA";
            r.SectionTitles[5] = "5. HIỆU QUẢ CẢI TIẾN VÀ ĐỐI SÁCH LÂU DÀI";
            void L(int s, string k, string t) => r.Labels.Add(new LabelRule { Section = s, Keyword = k, Text = t });
            L(1, "HIỆN TRẠNG", "Hiện trạng");
            L(1, "NGUYÊN NHÂN", "Nguyên nhân");
            L(2, "", "Xử lý tạm thời");
            L(3, "", "Cải tiến trong sản xuất");
            L(4, "", "Cải tiến trong kiểm tra");
            L(5, "HIỆU QUẢ", "Hiệu quả cải tiến");
            L(5, "LÂU DÀI", "Đối sách lâu dài");
            L(5, "QUẢN LÍ", "Đối sách lâu dài");
            L(5, "QUẢN LÝ", "Đối sách lâu dài");
            r.Replacements.Add(new ReplaceRule { Find = "Poin quản", Replace = "Point quản" });
            r.Replacements.Add(new ReplaceRule { Find = "poin quản", Replace = "point quản" });
            r.Replacements.Add(new ReplaceRule { Find = "ngày  ", Replace = "ngày " });
            r.FontReplacements.Add(new ReplaceRule { Find = "Times", Replace = "Times New Roman" });
            return r;
        }

        /// <summary>Mẫu 7 mục Gia chốt 08/12 (app "Chuẩn hóa Đối sách"): 1 Trang tiêu đề, 2 Hiện trạng (ảnh QPN), 3 Nguyên nhân,
        /// 4 Phương pháp xử lý tạm thời, 5 Nội dung cải tiến, 6 Đối sách kiểm soát, 7 Hiệu quả cải tiến. Trang tiêu đề không có số.</summary>
        public static RuleSet CreateDefault7()
        {
            var r = CreateDefault();
            r.SectionKeywords.Add(new KeywordRule { Keyword = "NỘI DUNG CẢI TIẾN", Section = 3 });
            r.StatusTitle = "1. HIỆN TRẠNG";
            r.CauseTitle = "2. NGUYÊN NHÂN";
            r.SectionTitles[1] = "1. HIỆN TRẠNG & NGUYÊN NHÂN";
            r.SectionTitles[2] = "3. PHƯƠNG PHÁP XỬ LÝ TẠM THỜI";
            r.SectionTitles[3] = "4. NỘI DUNG CẢI TIẾN";
            r.SectionTitles[4] = "5. ĐỐI SÁCH KIỂM SOÁT";
            r.SectionTitles[5] = "6. HIỆU QUẢ CẢI TIẾN";
            r.MergeStatusCause = false;
            return r;
        }

        /// <summary>Mục 1..7 của mẫu 7 mục từ (section 1..5 của engine, slide Hiện trạng/Nguyên nhân). Bìa = 1.</summary>
        public static int MucOf(int section, bool status, bool cause, bool cover = false)
        {
            if (cover) return 1;
            switch (section) { case 1: return status || !cause ? 2 : 3; case 2: return 4; case 3: return 5; case 4: return 6; case 5: return 7; default: return 0; }
        }

        public static readonly string[] MucNames = { "", "Trang tiêu đề", "Hiện trạng", "Nguyên nhân", "Phương pháp xử lý tạm thời", "Nội dung cải tiến", "Đối sách kiểm soát", "Hiệu quả cải tiến" };

        public RuleSet Clone() => FromJson(ToJson());

        // ------------------------------------------------------------------ JSON
        public Dictionary<string, object> ToDict()
        {
            var d = new Dictionary<string, object>();
            d["version"] = (double)Version;
            d["sectionKeywords"] = SectionKeywords.Select(k => (object)new Dictionary<string, object> { ["keyword"] = k.Keyword, ["section"] = (double)k.Section }).ToList();
            var t = new Dictionary<string, object>();
            foreach (var kv in SectionTitles.OrderBy(x => x.Key)) t[kv.Key.ToString(CultureInfo.InvariantCulture)] = kv.Value;
            d["sectionTitles"] = t;
            d["labels"] = Labels.Select(l => (object)new Dictionary<string, object> { ["section"] = (double)l.Section, ["keyword"] = l.Keyword, ["text"] = l.Text }).ToList();
            d["replacements"] = Replacements.Select(x => (object)new Dictionary<string, object> { ["find"] = x.Find, ["replace"] = x.Replace }).ToList();
            d["fontReplacements"] = FontReplacements.Select(x => (object)new Dictionary<string, object> { ["find"] = x.Find, ["replace"] = x.Replace }).ToList();
            foreach (var f in Scalars) d[f.Key] = f.Get(this);
            return d;
        }

        public string ToJson() => MiniJson.Serialize(ToDict());

        public static RuleSet FromJson(string json)
        {
            object o;
            try { o = MiniJson.Parse(json); }
            catch (Exception e) { throw new RuleError("File quy tắc không phải JSON hợp lệ: " + e.Message); }
            var d = o as Dictionary<string, object>;
            if (d == null) throw new RuleError("File quy tắc phải là một đối tượng JSON.");
            return FromDict(d);
        }

        public static RuleSet FromDict(Dictionary<string, object> d)
        {
            var r = CreateDefault();
            foreach (var key in d.Keys)
                if (!Known.Contains(key)) throw new RuleError("Trường không hợp lệ trong quy tắc: '" + key + "'.");
            if (d.TryGetValue("sectionKeywords", out var sk))
            {
                r.SectionKeywords = ListOf(sk, "sectionKeywords").Select(x =>
                {
                    var m = ObjOf(x, "sectionKeywords", "keyword", "section");
                    return new KeywordRule { Keyword = Str(m, "keyword", true), Section = Sec(m, "section") };
                }).ToList();
            }
            if (d.TryGetValue("sectionTitles", out var st))
            {
                var m = st as Dictionary<string, object> ?? throw new RuleError("sectionTitles phải là đối tượng {\"1\": \"...\"}.");
                r.SectionTitles = new Dictionary<int, string>();
                foreach (var kv in m)
                {
                    if (!int.TryParse(kv.Key, out var s) || s < 1 || s > 5) throw new RuleError("Số mục trong sectionTitles phải từ 1 đến 5.");
                    r.SectionTitles[s] = kv.Value as string ?? throw new RuleError("Tiêu đề mục " + s + " phải là chữ.");
                }
            }
            if (d.TryGetValue("labels", out var lb))
                r.Labels = ListOf(lb, "labels").Select(x =>
                {
                    var m = ObjOf(x, "labels", "section", "keyword", "text");
                    return new LabelRule { Section = Sec(m, "section"), Keyword = Str(m, "keyword", false), Text = Str(m, "text", true) };
                }).ToList();
            if (d.TryGetValue("replacements", out var rp)) r.Replacements = Pairs(rp, "replacements");
            if (d.TryGetValue("fontReplacements", out var fr)) r.FontReplacements = Pairs(fr, "fontReplacements");
            foreach (var f in Scalars)
                if (d.TryGetValue(f.Key, out var v)) f.Set(r, v);
            int ver = d.TryGetValue("version", out var vo) && vo is double dv ? (int)dv : 1;
            if (ver < 2) { r.MergeStatusCause = false; r.CoverCenterBetweenLines = true; } // bản 1.0.4: Gia chốt mặc định mới
            r.Version = CurrentVersion;
            r.Validate();
            return r;
        }

        /// <summary>Throws <see cref="RuleError"/> with a Vietnamese message when the rules are unusable.</summary>
        public void Validate()
        {
            if (SectionKeywords.Count == 0) throw new RuleError("Cần ít nhất 1 từ khóa nhận diện mục.");
            foreach (var k in SectionKeywords)
            {
                if (string.IsNullOrWhiteSpace(k.Keyword)) throw new RuleError("Có từ khóa nhận diện mục bị trống.");
                if (k.Section < 1 || k.Section > 5) throw new RuleError("Từ khóa '" + k.Keyword + "': số mục phải từ 1 đến 5.");
            }
            foreach (var l in Labels)
            {
                if (l.Section < 1 || l.Section > 5) throw new RuleError("Nhãn '" + l.Text + "': số mục phải từ 1 đến 5.");
                if (string.IsNullOrWhiteSpace(l.Text)) throw new RuleError("Có nhãn tròn bị trống chữ.");
            }
            foreach (var p in Replacements.Concat(FontReplacements))
                if (string.IsNullOrEmpty(p.Find)) throw new RuleError("Có cặp thay thế bị trống phần 'tìm'.");
            foreach (var s in SectionTitles)
                if (string.IsNullOrWhiteSpace(s.Value)) throw new RuleError("Tiêu đề mục " + s.Key + " bị trống.");
            foreach (var c in new[] { TitleColor, LabelColor, BeforeColor, AfterColor })
                if (!IsHexColor(c)) throw new RuleError("Màu '" + c + "' không đúng dạng RRGGBB (ví dụ FF0000).");
            Size(TitleSize, "Cỡ chữ tiêu đề", false); Size(CoverSize, "Cỡ chữ bìa", false); Size(BodySize, "Cỡ chữ thân bài", true);
            Size(LabelSize, "Cỡ chữ nhãn tròn", false); Size(TagSize, "Cỡ chữ nhãn Trước/Sau", false); Size(ProductionLineSize, "Cỡ chữ dòng đầu cải tiến", false);
            if (TagPlacement != "right" && TagPlacement != "above" && TagPlacement != "inside") throw new RuleError("Vị trí nhãn Trước/Sau chỉ được 'right' (bên phải hàng ảnh), 'above' (bên trên) hoặc 'inside' (góc trên trái ảnh).");
            if (TagGapCm < 0 || TagGapCm > 5) throw new RuleError("Khoảng cách nhãn Trước/Sau phải từ 0 đến 5 cm.");
            foreach (var f in new[] { TitleFont, CoverFont, BodyFont })
                if (string.IsNullOrWhiteSpace(f) || f.Length > 64) throw new RuleError("Tên font không hợp lệ.");
        }

        static void Size(double v, string name, bool zeroOk)
        {
            if (double.IsNaN(v) || v > 96 || v < 0 || (!zeroOk && v < 4)) throw new RuleError(name + " phải từ 4 đến 96 pt" + (zeroOk ? " (0 = giữ nguyên)." : "."));
        }

        public static bool IsHexColor(string c) => c != null && Regex.IsMatch(c, "^[0-9A-Fa-f]{6}$");

        // ------------------------------------------------------------------ scalar field table (shared with the feedback/proposal code)
        public sealed class Field
        {
            public string Key; public string Kind; public string Label;
            public Func<RuleSet, object> Get; public Action<RuleSet, object> Set;
        }

        public static readonly List<Field> Scalars = BuildScalars();

        static List<Field> BuildScalars()
        {
            var l = new List<Field>();
            void S(string k, string label, Func<RuleSet, string> g, Action<RuleSet, string> s) =>
                l.Add(new Field { Key = k, Kind = "string", Label = label, Get = r => g(r), Set = (r, v) => s(r, v as string ?? throw new RuleError("'" + k + "' phải là chữ.")) });
            void N(string k, string label, Func<RuleSet, double> g, Action<RuleSet, double> s) =>
                l.Add(new Field { Key = k, Kind = "number", Label = label, Get = r => g(r), Set = (r, v) => s(r, v is double d ? d : throw new RuleError("'" + k + "' phải là số.")) });
            void B(string k, string label, Func<RuleSet, bool> g, Action<RuleSet, bool> s) =>
                l.Add(new Field { Key = k, Kind = "bool", Label = label, Get = r => g(r), Set = (r, v) => s(r, v is bool b ? b : throw new RuleError("'" + k + "' phải là true/false.")) });
            S("titleFont", "Font tiêu đề mục", r => r.TitleFont, (r, v) => r.TitleFont = v);
            N("titleSize", "Cỡ chữ tiêu đề mục", r => r.TitleSize, (r, v) => r.TitleSize = v);
            S("titleColor", "Màu tiêu đề mục", r => r.TitleColor, (r, v) => r.TitleColor = v.ToUpperInvariant());
            S("coverFont", "Font bìa", r => r.CoverFont, (r, v) => r.CoverFont = v);
            N("coverSize", "Cỡ chữ bìa", r => r.CoverSize, (r, v) => r.CoverSize = v);
            S("coverLine1", "Dòng 1 bìa", r => r.CoverLine1, (r, v) => r.CoverLine1 = v);
            S("coverLine2", "Dòng 2 bìa", r => r.CoverLine2, (r, v) => r.CoverLine2 = v);
            S("bodyFont", "Font thân bài", r => r.BodyFont, (r, v) => r.BodyFont = v);
            N("bodySize", "Cỡ chữ thân bài (0 = giữ nguyên)", r => r.BodySize, (r, v) => r.BodySize = v);
            N("labelSize", "Cỡ chữ nhãn tròn", r => r.LabelSize, (r, v) => r.LabelSize = v);
            S("labelColor", "Màu chữ nhãn tròn", r => r.LabelColor, (r, v) => r.LabelColor = v.ToUpperInvariant());
            S("productionLine", "Mẫu dòng đầu slide cải tiến", r => r.ProductionLine, (r, v) => r.ProductionLine = v);
            N("productionLineSize", "Cỡ chữ dòng đầu slide cải tiến", r => r.ProductionLineSize, (r, v) => r.ProductionLineSize = v);
            S("beforeText", "Chữ nhãn Trước", r => r.BeforeText, (r, v) => r.BeforeText = v);
            S("afterText", "Chữ nhãn Sau", r => r.AfterText, (r, v) => r.AfterText = v);
            S("beforeColor", "Màu nhãn Trước", r => r.BeforeColor, (r, v) => r.BeforeColor = v.ToUpperInvariant());
            S("afterColor", "Màu nhãn Sau", r => r.AfterColor, (r, v) => r.AfterColor = v.ToUpperInvariant());
            N("tagSize", "Cỡ chữ nhãn Trước/Sau", r => r.TagSize, (r, v) => r.TagSize = v);
            S("tagPlacement", "Vị trí nhãn Trước/Sau (right/above/inside)", r => r.TagPlacement, (r, v) => r.TagPlacement = v);
            N("tagGapCm", "Khoảng cách nhãn Trước/Sau (cm)", r => r.TagGapCm, (r, v) => r.TagGapCm = v);
            S("statusTitle", "Tiêu đề slide Hiện trạng (để riêng, rỗng = giữ chữ)", r => r.StatusTitle, (r, v) => r.StatusTitle = v);
            S("causeTitle", "Tiêu đề slide Nguyên nhân (để riêng, rỗng = giữ chữ)", r => r.CauseTitle, (r, v) => r.CauseTitle = v);
            B("mergeStatusCause", "Gộp slide Hiện trạng + Nguyên nhân", r => r.MergeStatusCause, (r, v) => r.MergeStatusCause = v);
            B("fixCover", "Sửa tiêu đề bìa", r => r.FixCover, (r, v) => r.FixCover = v);
            B("defectNameFromQpn", "Tên lỗi (bìa + dòng đầu slide cải tiến) lấy từ phiếu QPN trên slide Hiện trạng", r => r.DefectNameFromQpn, (r, v) => r.DefectNameFromQpn = v);
            B("coverCenterBetweenLines", "Bìa: căn chữ tiêu đề vào giữa 2 đường kẻ trên và dưới", r => r.CoverCenterBetweenLines, (r, v) => r.CoverCenterBetweenLines = v);
            B("renumberTitles", "Đặt lại tiêu đề + số mục", r => r.RenumberTitles, (r, v) => r.RenumberTitles = v);
            B("fixLabels", "Sửa chữ nhãn tròn", r => r.FixLabels, (r, v) => r.FixLabels = v);
            B("productionFirstLine", "Thêm dòng đầu slide cải tiến", r => r.ProductionFirstLine, (r, v) => r.ProductionFirstLine = v);
            B("addBeforeAfterTags", "Thêm nhãn Trước/Sau", r => r.AddBeforeAfterTags, (r, v) => r.AddBeforeAfterTags = v);
            return l;
        }

        static readonly HashSet<string> Known = new HashSet<string>(
            new[] { "version", "sectionKeywords", "sectionTitles", "labels", "replacements", "fontReplacements" }.Concat(BuildScalars().Select(f => f.Key)));

        static List<object> ListOf(object o, string name) => o as List<object> ?? throw new RuleError("'" + name + "' phải là danh sách.");

        static Dictionary<string, object> ObjOf(object o, string name, params string[] allowed)
        {
            var m = o as Dictionary<string, object> ?? throw new RuleError("Mỗi phần tử của '" + name + "' phải là đối tượng.");
            foreach (var k in m.Keys) if (!allowed.Contains(k)) throw new RuleError("Trường '" + k + "' không hợp lệ trong '" + name + "'.");
            return m;
        }

        static string Str(Dictionary<string, object> m, string k, bool required)
        {
            if (!m.TryGetValue(k, out var v) || v == null) { if (required) throw new RuleError("Thiếu '" + k + "'."); return ""; }
            return v as string ?? throw new RuleError("'" + k + "' phải là chữ.");
        }

        static int Sec(Dictionary<string, object> m, string k)
        {
            if (!m.TryGetValue(k, out var v)) throw new RuleError("Thiếu '" + k + "'.");
            if (v is double d && d == Math.Floor(d) && d >= 1 && d <= 5) return (int)d;
            if (v is string s && int.TryParse(s, out var i) && i >= 1 && i <= 5) return i;
            throw new RuleError("'" + k + "' phải là số mục 1–5.");
        }

        static List<ReplaceRule> Pairs(object o, string name) =>
            ListOf(o, name).Select(x => { var m = ObjOf(x, name, "find", "replace"); return new ReplaceRule { Find = Str(m, "find", true), Replace = Str(m, "replace", false) }; }).ToList();
    }

    public sealed class RuleError : Exception { public RuleError(string m) : base(m) { } }

    /// <summary>rules.json on disk + backups for undo.</summary>
    public sealed class RuleStore
    {
        public string Dir { get; }
        public string FilePath { get; }
        public string BackupDir { get; }
        /// <summary>True when this store points at the shared rules file (UNC) rather than the local %APPDATA% copy.</summary>
        public bool IsShared { get; private set; }

        public RuleStore(string dir) { Dir = dir; FilePath = Path.Combine(dir, "rules.json"); BackupDir = Path.Combine(dir, "rules-backup"); }

        /// <summary>Store for an explicit rules file (shared file). Backups go to &lt;folder of file&gt;\backup.</summary>
        public RuleStore(string rulesFile, bool shared)
        {
            FilePath = Full(rulesFile); Dir = Path.GetDirectoryName(FilePath);
            BackupDir = Path.Combine(Dir, "backup"); IsShared = shared;
        }

        static string Full(string p) => p.StartsWith(@"\\", StringComparison.Ordinal) ? p : Path.GetFullPath(p);

        public const string SuggestedSharedPath = @"\\192.168.103.20\work\_quy-tac\rules.json";

        /// <summary>Pick the rules store: shared file when set and its folder is reachable (checked with a timeout so a dead
        /// network share never freezes PowerPoint), else the local store with a short warning. Never throws.</summary>
        public static RuleStore Resolve(string sharedPath, string localDir, out string warning, Func<string, bool> folderReachable = null, int timeoutMs = 4000)
        {
            warning = null;
            if (string.IsNullOrWhiteSpace(sharedPath)) return new RuleStore(localDir);
            try
            {
                var full = Full(sharedPath.Trim());
                if (!full.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("phải là file .json");
                var dir = Path.GetDirectoryName(full);
                var check = folderReachable ?? Directory.Exists;
                var t = System.Threading.Tasks.Task.Run(() => check(dir));
                if (t.Wait(timeoutMs) && t.Result) return new RuleStore(full, true);
                warning = "Không mở được file quy tắc dùng chung (" + sharedPath.Trim() + ") — đang dùng quy tắc trên máy này.";
            }
            catch (Exception e)
            {
                warning = "File quy tắc dùng chung không hợp lệ (" + e.Message + ") — đang dùng quy tắc trên máy này.";
            }
            return new RuleStore(localDir);
        }

        public static string DefaultDir() =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DoiSachAddin");

        /// <summary>Load rules; missing file → defaults. Broken file → defaults + warning (never crash the add-in).</summary>
        public RuleSet Load(out string warning)
        {
            warning = null;
            if (!File.Exists(FilePath)) return RuleSet.CreateDefault();
            try { return RuleSet.FromJson(File.ReadAllText(FilePath, Encoding.UTF8)); }
            catch (RuleError e) { warning = "rules.json lỗi, đang dùng quy tắc mặc định: " + e.Message; return RuleSet.CreateDefault(); }
        }

        public RuleSet Load() => Load(out _);

        /// <summary>Validate, back up the previous rules.json, then write atomically.</summary>
        public void Save(RuleSet r)
        {
            r.Validate();
            Directory.CreateDirectory(Dir);
            if (File.Exists(FilePath))
            {
                Directory.CreateDirectory(BackupDir);
                var name = "rules-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture) + ".json";
                File.Copy(FilePath, Path.Combine(BackupDir, name), true);
                // keep the 30 newest backups
                foreach (var old in Directory.GetFiles(BackupDir, "rules-*.json").OrderByDescending(x => x, StringComparer.Ordinal).Skip(30))
                    try { File.Delete(old); } catch { }
            }
            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, r.ToJson(), new UTF8Encoding(false));
            if (File.Exists(FilePath)) File.Delete(FilePath);
            File.Move(tmp, FilePath);
        }

        public bool CanUndo => Directory.Exists(BackupDir) && Directory.GetFiles(BackupDir, "rules-*.json").Length > 0;

        /// <summary>Restore the newest backup (and consume it). Returns false when there is nothing to undo.</summary>
        public bool Undo()
        {
            if (!CanUndo) return false;
            var last = Directory.GetFiles(BackupDir, "rules-*.json").OrderByDescending(x => x, StringComparer.Ordinal).First();
            RuleSet.FromJson(File.ReadAllText(last, Encoding.UTF8)); // must still be valid
            var tmp = FilePath + ".tmp";
            File.Copy(last, tmp, true);
            if (File.Exists(FilePath)) File.Delete(FilePath);
            File.Move(tmp, FilePath);
            File.Delete(last);
            return true;
        }

        public void ResetToDefault() => Save(RuleSet.CreateDefault());

        public void Export(string path) => File.WriteAllText(path, Load().ToJson(), new UTF8Encoding(false));

        public RuleSet Import(string path)
        {
            var r = RuleSet.FromJson(File.ReadAllText(path, Encoding.UTF8));
            Save(r);
            return r;
        }
    }
}
