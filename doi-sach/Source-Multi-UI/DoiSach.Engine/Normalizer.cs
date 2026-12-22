using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace DoiSach.Engine
{
    public sealed class ProductionInfo { public string Loi; public string CongDoan; public string Ngay; }

    /// <summary>Optional AI help. Every call may return null / throw — the engine then falls back to rules.</summary>
    public interface IAiAssist
    {
        /// <summary>Fill (lỗi, công đoạn, ngày) from the production slide text. Null = no answer.</summary>
        ProductionInfo ExtractProductionInfo(string slideText, string coverText, int index);
        /// <summary>Section 1..5 of a slide whose title matched no keyword. Null = unknown.</summary>
        int? ClassifySlide(string slideText);
        /// <summary>Read the [Symptom] lines from a picture of a Quality Problem Notice. Null = no answer / no vision.</summary>
        string ReadQpnSymptom(byte[] image, string mime);
        string LastError { get; }
    }

    /// <summary>Một slide của file SAU chuẩn hóa và mục (1..7, mẫu 7 mục) của nó.</summary>
    public sealed class SlideMuc
    {
        public int OutIndex, OrigIndex, Muc, RuleMuc; public bool ByAi, ByUser; public string Part, Title;
    }

    /// <summary>AI xếp slide thẳng vào mục 2..7 của mẫu 7 mục (app Chuẩn hóa Đối sách). Null = không trả lời.</summary>
    public interface IAiMuc { int? ClassifyMuc(string slideText); }

    /// <summary>AI xếp hàng loạt nhiều slide vào mục 2..7 trong 1 lần gọi. Key = OrigIndex, Value = muc (2..7).</summary>
    public interface IAiMucBatch { Dictionary<int, int> ClassifyMucs(IList<KeyValuePair<int, string>> slides); }

    public sealed class NormalizeResult
    {
        public List<SlideMuc> Slides = new List<SlideMuc>();
        public bool NotDoiSach;
        public string NotDoiSachReason;
        public int SlidesBefore, SlidesAfter;
        /// <summary>1.1.0: tên file chuẩn (CTMS)_mqis_… theo dữ liệu QPN; null nếu thiếu dữ liệu.</summary>
        public string SuggestedFileName;
        public QpnData Qpn;
        public bool CoverUpdated;
        public List<string> Changes = new List<string>();
        public List<string> Warnings = new List<string>();
        public List<string> AiFilled = new List<string>();
        public List<string> AiErrors = new List<string>();

        public string Summary()
        {
            var sb = new System.Text.StringBuilder();
            if (NotDoiSach) { sb.AppendLine("Không chuẩn hóa: " + NotDoiSachReason); return sb.ToString(); }
            sb.AppendLine("Số slide: " + SlidesBefore + " → " + SlidesAfter);
            sb.AppendLine();
            sb.AppendLine("Đã sửa:");
            foreach (var c in Changes) sb.AppendLine("- " + c);
            if (Changes.Count == 0) sb.AppendLine("- (không có gì cần sửa)");
            if (AiFilled.Count > 0) { sb.AppendLine(); sb.AppendLine("Do AI điền (anh kiểm tra lại):"); foreach (var c in AiFilled) sb.AppendLine("- " + c); }
            if (Warnings.Count > 0) { sb.AppendLine(); sb.AppendLine("Chưa làm được / cần anh xem:"); foreach (var c in Warnings) sb.AppendLine("- " + c); }
            if (AiErrors.Count > 0) { sb.AppendLine(); sb.AppendLine("AI lỗi, đã dùng quy tắc thay:"); foreach (var c in AiErrors.Distinct()) sb.AppendLine("- " + c); }
            return sb.ToString();
        }
    }

    public sealed class Normalizer
    {
        readonly RuleSet R;
        readonly IAiAssist Ai;
        PptxPackage Pkg;
        NormalizeResult Res;
        long SlideW, SlideH;

        sealed class SlideInfo
        {
            public string Part; public XDocument Doc; public int Index; // 1-based original
            public int Section; public Shape Title; public bool Status, Cause, ByAi, ByUser; public int RuleMuc;
            public string TitleText => Title?.Text ?? "";
        }

        public Normalizer(RuleSet rules, IAiAssist ai = null) { R = rules ?? RuleSet.CreateDefault(); Ai = ai; }

        /// <summary>Slide gốc (1-based) → mục 2..7 do người dùng chọn lại. Thắng cả AI lẫn quy tắc.</summary>
        public Dictionary<int, int> MucOverride = new Dictionary<int, int>();
        /// <summary>true (app): khi có AI thì AI xếp mọi slide vào 7 mục, quy tắc chỉ dự phòng khi AI không trả lời / tắt.</summary>
        public bool AiClassifyAll;

        public static string OutputPathFor(string input)
        {
            var dir = Path.GetDirectoryName(Path.GetFullPath(input));
            var name = Path.GetFileNameWithoutExtension(input);
            var p = Path.Combine(dir, name + "_theo-mau.pptx");
            for (int i = 2; File.Exists(p); i++) p = Path.Combine(dir, name + "_theo-mau (" + i + ").pptx");
            return p;
        }

        public NormalizeResult Run(string inPath, string outPath)
        {
            Res = new NormalizeResult();
            var fname = Path.GetFileName(inPath);
            if (fname.StartsWith("~$")) { Res.NotDoiSach = true; Res.NotDoiSachReason = "file khóa tạm của PowerPoint (~$), không phải báo cáo."; return Res; }
            if (!inPath.EndsWith(".pptx", StringComparison.OrdinalIgnoreCase)) { Res.NotDoiSach = true; Res.NotDoiSachReason = "chỉ hỗ trợ file .pptx (file .ppt cũ hãy Lưu thành .pptx trước)."; return Res; }
            if (Path.GetFullPath(inPath) == Path.GetFullPath(outPath)) throw new InvalidOperationException("Không được ghi đè file gốc.");
            Pkg = PptxPackage.Open(inPath);
            (SlideW, SlideH) = Pkg.SlideSize();
            var parts = Pkg.SlideParts();
            Res.SlidesBefore = parts.Count;
            var slides = parts.Select((p, i) => new SlideInfo { Part = p, Doc = Pkg.Xml(p), Index = i + 1 }).Where(s => s.Doc != null).ToList();
            if (slides.Count <= 1 || (slides.Count <= 2 && slides.Any(s => Txt.Has(Shape.TopLevel(s.Doc).Select(x => x.Text).DefaultIfEmpty("").Aggregate((a, b) => a + " " + b), "QUALITY PROBLEM NOTICE")) && !slides.Any(s => Txt.Has(AllText(s.Doc), "TẠM THỜI"))))
            {
                Res.NotDoiSach = true;
                Res.NotDoiSachReason = slides.Count <= 1 ? "file chỉ có " + slides.Count + " slide (phiếu QPN?), không phải file đối sách." : "file là phiếu Quality Problem Notice, không phải file đối sách.";
                return Res;
            }

            Classify(slides);
            var cover = slides[0];
            string coverText = AllText(cover.Doc);
            string model, loi;
            ParseCover(cover, fname, out model, out loi);
            string qpnLoi = R.DefectNameFromQpn ? QpnDefects(slides, loi) : null;
            if (qpnLoi != null) loi = Txt.Up(qpnLoi);
            if (R.FixCover) FixCover(cover, model, loi);
            if (R.CoverCenterBetweenLines) CenterCoverBetweenLines(cover);

            var section1Merged = MergeStatusCause(slides);
            slides = slides.Where(s => Pkg.Exists(s.Part)).ToList();

            foreach (var s in slides.Skip(1))
            {
                if (s.Section == 0) { Res.Warnings.Add("Slide " + s.Index + ": không nhận ra thuộc mục nào (tiêu đề \"" + Short(s.TitleText) + "\"), giữ nguyên."); continue; }
                if (R.RenumberTitles) FixTitle(s, section1Merged);
                if (R.FixLabels) FixLabels(s);
            }

            var prod = slides.Where(s => s.Section == 3).ToList();
            string ngay = FindDate(slides.Where(s => s.Section == 5).Concat(prod));
            for (int i = 0; i < prod.Count; i++)
            {
                if (R.ProductionFirstLine) ProductionLine(prod[i], i + 1, loi, ngay, coverText, prod.Count, qpnLoi != null);
                if (R.AddBeforeAfterTags) Tags(prod[i]);
            }

            for (int sec = 1; sec <= 5; sec++)
                if (!slides.Any(s => s.Section == sec))
                    Res.Warnings.Add("Không thấy mục " + sec + (R.SectionTitles.TryGetValue(sec, out var t) ? " (" + t + ")" : "") + " — anh tự thêm nếu cần.");

            GlobalFixes(slides);
            var outParts = Pkg.SlideParts();
            Res.SlidesAfter = outParts.Count;
            for (int i = 0; i < outParts.Count; i++)
            {
                var s = slides.FirstOrDefault(x => x.Part == outParts[i]);
                if (s == null) continue;
                Res.Slides.Add(new SlideMuc { OutIndex = i + 1, OrigIndex = s.Index, Part = s.Part, Title = Short(s.Title?.Text ?? ""), ByAi = s.ByAi, ByUser = s.ByUser,
                    Muc = RuleSet.MucOf(s.Section, s.Status, s.Cause, s.Index == 1), RuleMuc = s.RuleMuc });
            }
            Pkg.Save(outPath);
            return Res;
        }

        static string Short(string s) { s = (s ?? "").Replace("\n", " "); return s.Length > 60 ? s.Substring(0, 60) + "…" : s; }
        static string AllText(XDocument d) => string.Join("\n", d.Descendants(Ns.A + "p").Select(p => string.Concat(p.Descendants(Ns.A + "t").Select(t => t.Value))));
        static double ToCm(long emu) => emu / Shape.Emu;

        // ------------------------------------------------------------------ classification
        Shape FindTitle(XDocument doc)
        {
            var cands = Shape.TopLevel(doc).Where(s => s.Kind == "sp" && s.HasGeom && s.Y < Shape.Cm(2.6) && s.Cx > Shape.Cm(8) && s.Text.Length > 0 && s.Text.Length < 160).ToList();
            return cands.FirstOrDefault(c => R.SectionKeywords.Any(k => Txt.Has(c.Text, k.Keyword))) ?? cands.OrderBy(c => c.Y).FirstOrDefault();
        }

        int SectionOf(string title)
        {
            foreach (var k in R.SectionKeywords) if (Txt.Has(title, k.Keyword)) return k.Section;
            return 0;
        }

        void Classify(List<SlideInfo> slides)
        {
            foreach (var s in slides)
            {
                s.Title = FindTitle(s.Doc);
                if (s.Index == 1) continue; // cover
                s.Section = SectionOf(s.TitleText);
                if (s.Section == 1) SetStatusCause(s);
                s.RuleMuc = RuleSet.MucOf(s.Section, s.Status, s.Cause);
                if (MucOverride != null && MucOverride.TryGetValue(s.Index, out var um) && um >= 2 && um <= 7)
                {
                    SetMuc(s, um); s.ByUser = true;
                    Res.Changes.Add("Slide " + s.Index + ": anh chọn mục " + um + " (" + RuleSet.MucNames[um] + ").");
                    continue;
                }
                if (AiClassifyAll && Ai is IAiMuc am)
                {
                    try
                    {
                        var m = am.ClassifyMuc(Short(s.TitleText) + "\n" + Trunc(AllText(s.Doc), 1500));
                        if (m.HasValue && m.Value >= 2 && m.Value <= 7)
                        {
                            SetMuc(s, m.Value); s.ByAi = true;
                            Res.AiFilled.Add("Slide " + s.Index + ": AI xếp vào mục " + m.Value + " (" + RuleSet.MucNames[m.Value] + ")" +
                                (s.RuleMuc != 0 && s.RuleMuc != m.Value ? " — quy tắc xếp mục " + s.RuleMuc : "") + ".");
                            continue;
                        }
                        if (Ai.LastError != null) Res.AiErrors.Add(Ai.LastError);
                    }
                    catch (Exception e) { Res.AiErrors.Add(e.Message); }
                    continue; // AI không trả lời → giữ kết quả quy tắc
                }
                if (s.Section == 0 && Ai != null)
                {
                    try
                    {
                        var sec = Ai.ClassifySlide(Short(s.TitleText) + "\n" + Trunc(AllText(s.Doc), 1500));
                        if (sec.HasValue && sec.Value >= 1 && sec.Value <= 5)
                        {
                            s.Section = sec.Value; s.ByAi = true;
                            Res.AiFilled.Add("Slide " + s.Index + ": AI xếp vào mục " + sec.Value + " (tiêu đề không khớp từ khóa).");
                        }
                        else if (Ai.LastError != null) Res.AiErrors.Add(Ai.LastError);
                    }
                    catch (Exception e) { Res.AiErrors.Add(e.Message); }
                }
                if (s.Section == 1) SetStatusCause(s);
            }
        }

        static void SetStatusCause(SlideInfo s)
        {
            s.Status = Txt.Has(s.TitleText, "HIỆN TRẠNG");
            s.Cause = Txt.Has(s.TitleText, "NGUYÊN NHÂN");
            if (!s.Status && !s.Cause) s.Status = s.Cause = true;
        }

        static void SetMuc(SlideInfo s, int muc)
        {
            s.Status = s.Cause = false;
            switch (muc)
            {
                case 2: s.Section = 1; s.Status = true; break;
                case 3: s.Section = 1; s.Cause = true; break;
                default: s.Section = muc - 2; break;
            }
        }

        static string Trunc(string s, int n) => s.Length > n ? s.Substring(0, n) : s;

        // ------------------------------------------------------------------ tên lỗi từ phiếu QPN
        static readonly Regex SymptomHead = new Regex(@"\[?\s*SYMPTOM\b[^\]\n]*\]?|\[\s*HIỆN TƯỢNG LỖI\s*\]", RegexOptions.IgnoreCase);
        static readonly Regex SymptomEnd = new Regex(@"\[\s*-?\s*(CAUSE|ACTION|NGUYÊN NHÂN|SORTING)|^\s*-?\s*\[?\s*(CAUSE|ACTION)\b", RegexOptions.IgnoreCase);

        // Gia 08/12: chỉ lấy TÊN lỗi, bỏ số lượng / đơn vị / tỷ lệ / số thứ tự.
        static readonly Regex PieceSplit = new Regex(@";|(?<!\d),|,(?!\d)");                     // "Xước, Cong" but not "0,5%"
        const string Unit = @"(?:e\.?a|pcs?|pc|cái|chiếc|%|ppm)";
        static readonly Regex QtyLabel = new Regex(@"^\s*(sl|s\.l|số\s*lượng|so\s*luong|q'?ty|tổng|total|tỷ\s*lệ|tỉ\s*lệ|rate|ng\s*rate)\b\s*[:：=\-]?\s*[\d(]", RegexOptions.IgnoreCase);
        static readonly Regex QtyParen = new Regex(@"\s*[\(\[][^\)\]]*\d[^\)\]]*[\)\]]");
        static readonly Regex QtyUnit = new Regex(@"(?:\s*[:：=\-–]\s*|\s+[x×]\s*|\s*)\d+(?:[\.,/]\d+)*\s*" + Unit + @"(?![\p{L}\d])(?:\s*/\s*\d+(?:[\.,]\d+)*\s*" + Unit + @"?(?![\p{L}\d]))?", RegexOptions.IgnoreCase);
        static readonly Regex QtyTail = new Regex(@"(?:\s*[:：=\-–]\s*|\s+[x×]?\s*)\d+(?:[\.,/]\d+)*\s*$");
        static readonly Regex QtyHead = new Regex(@"^\s*\d+(?:[\.,]\d+)?\s*(?:[\.\)]\s*|" + Unit + @"\s+|[x×]\s*)(?=\p{L})", RegexOptions.IgnoreCase);

        /// <summary>"Xước 12 EA" / "Cong: 3pcs" / "Lệch tape (5)" / "Vập - 2 ea" / "1. Xước" / "0.5%" → tên lỗi trần (rỗng nếu chỉ là số).</summary>
        public static string StripQty(string piece)
        {
            if (piece == null) return "";
            var s = piece.Trim();
            for (int k = 0; k < 4; k++)
            {
                var before = s;
                s = QtyParen.Replace(s, "");
                s = QtyHead.Replace(s, "");
                s = QtyUnit.Replace(s, "");
                s = QtyTail.Replace(s, "");
                s = s.Trim().TrimEnd(':', '：', ',', '.', ';', '-', '–', '=', '/').Trim();
                if (s == before) break;
            }
            if (!s.Any(char.IsLetter)) return "";
            var low = s.ToLowerInvariant();
            if (low == "ea" || low == "pcs" || low == "pc" || low == "ng" || low == "ok") return "";
            return s;
        }

        /// <summary>Defect names from the [Symptom - Hiện tượng lỗi] block: one per line, quantities and bullets removed. Null when nothing usable.</summary>
        public static string ParseSymptom(string text, bool needHeader) => ParseSymptom(text, needHeader, null);

        /// <summary>1.1.1: làm sạch tên lỗi theo quy-tac.json (bỏ nhóm lỗi, bỏ "Lỗi" lặp, bỏ ":", bỏ số lượng từng mục).</summary>
        public static string ParseSymptom(string text, bool needHeader, QuyTac rules)
        {
            rules = rules ?? QuyTac.Default;
            if (string.IsNullOrWhiteSpace(text)) return null;
            var t = Txt.Norm(text).Replace("\r", "\n").Replace("\v", "\n");
            var hm = SymptomHead.Match(t);
            if (hm.Success) t = t.Substring(hm.Index + hm.Length);
            else if (needHeader) return null;
            var names = new List<string>();
            foreach (var raw in t.Split('\n'))
            {
                var line = raw.Trim();
                if (SymptomEnd.IsMatch(line)) break;
                foreach (var piece0 in PieceSplit.Split(line))
                {
                    if (piece0.Trim().Length == 0) continue;
                    var piece = piece0.Trim().TrimStart('-', '*', '+', '•', '–', '·', ' ', '\t');
                    if (Regex.IsMatch(piece, @"[:：]\s*$")) continue;                                  // group header like "Lỗi ngoại quan :"
                    if (QtyLabel.IsMatch(piece)) continue;                                              // "SL: 12", "Tỷ lệ: 0.5%"
                    piece = rules.CleanDefectPiece(piece);                                              // bỏ nhóm lỗi / "Lỗi" lặp / ":" / số lượng
                    if (piece.Length == 0) continue;
                    var up = Txt.Up(piece);
                    if (up == "KHÔNG CÓ" || up.StartsWith("SYMPTOM") || up.StartsWith("HIỆN TƯỢNG") || up.StartsWith("[")) continue;
                    if (piece.Length > 40 || !piece.Any(char.IsLetter)) return null; // a sentence, not a defect name → don't trust it
                    if (!names.Any(x => Txt.Up(x) == up)) names.Add(piece);
                }
            }
            if (names.Count == 0 || names.Count > 8) return null;
            return string.Join(", ", names);
        }

        string QpnDefects(List<SlideInfo> slides, string coverLoi)
        {
            var status = slides.Where(s => s.Section == 1 && s.Status).ToList();
            if (status.Count == 0) status = slides.Where(s => s.Section == 1).ToList();
            if (status.Count == 0) { Res.Warnings.Add("Tên lỗi: không thấy slide Hiện trạng để đọc phiếu QPN, dùng tên lỗi trên bìa / tên file."); return null; }
            // 1) QPN as real text / table on the slide → rules
            foreach (var s in status)
            {
                var v = ParseSymptom(AllText(s.Doc), true);
                if (v != null) { Res.Changes.Add("Tên lỗi lấy từ QPN (quy tắc): \"" + v + "\""); return v; }
            }
            // 2) QPN as a picture → AI vision
            var pics = new List<(Shape shp, SlideInfo sl)>();
            foreach (var s in status)
                foreach (var el in s.Doc.Descendants(Ns.P + "pic"))
                {
                    var sh = Shape.From(el);
                    if (sh.HasGeom && sh.Cx > Shape.Cm(3) && sh.Cy > Shape.Cm(2)) pics.Add((sh, s));
                }
            if (pics.Count == 0) { Res.Warnings.Add("Tên lỗi: slide Hiện trạng không có phiếu QPN dạng chữ hay ảnh, dùng tên lỗi trên bìa / tên file."); return null; }
            if (Ai == null)
            {
                Res.Warnings.Add("Tên lỗi: phiếu QPN là ảnh chụp, cần bật AI có đọc ảnh (vd Ollama qwen2.5vl) mới đọc được — đang dùng tên lỗi trên bìa / tên file.");
                return null;
            }
            foreach (var (sh, sl) in pics.OrderByDescending(x => x.shp.Area).Take(2))
            {
                var rid = (string)sh.El.Descendants(Ns.A + "blip").FirstOrDefault()?.Attribute(Ns.R + "embed");
                if (rid == null) continue;
                var rel = Pkg.Rels(sl.Part)?.Root.Elements(Ns.Rel + "Relationship").FirstOrDefault(x => (string)x.Attribute("Id") == rid);
                if (rel == null || (string)rel.Attribute("TargetMode") == "External") continue;
                var part = PptxPackage.Resolve(sl.Part, (string)rel.Attribute("Target"));
                var bytes = Pkg.Raw(part);
                if (bytes == null) continue;
                var ext = Path.GetExtension(part).ToLowerInvariant();
                var mime = ext == ".png" ? "image/png" : (ext == ".jpg" || ext == ".jpeg") ? "image/jpeg" : "image/" + ext.TrimStart('.');
                string reply;
                try { reply = Ai.ReadQpnSymptom(bytes, mime); }
                catch (Exception e) { Res.AiErrors.Add(e.Message); break; }
                if (reply == null) { if (Ai.LastError != null) { Res.AiErrors.Add(Ai.LastError); break; } continue; }
                var v = ParseSymptom(reply, false);
                if (v != null)
                {
                    Res.AiFilled.Add("Tên lỗi lấy từ QPN (AI đọc ảnh): \"" + v + "\"" + (coverLoi != null && Txt.Up(coverLoi) != Txt.Up(v) ? " — bìa cũ ghi \"" + coverLoi + "\"" : ""));
                    return v;
                }
            }
            Res.Warnings.Add("Tên lỗi: AI không đọc được mục Symptom trong ảnh QPN, dùng tên lỗi trên bìa / tên file.");
            return null;
        }

        // ------------------------------------------------------------------ cover
        void ParseCover(SlideInfo cover, string fileName, out string model, out string loi)
        {
            model = null; loi = null;
            var main = MainCoverShape(cover);
            var up = main != null ? string.Join("\n", main.Text.Split('\n').Select(Txt.Up).Where(x => x.Length > 0)) : "";
            var m = Regex.Match(up, @"MODEL\s*:?\s*([^\n,]+?)\s*(?=\n|,|$| LỖI)");
            if (m.Success) model = m.Groups[1].Value.Trim();
            if (model == null)
            {
                m = Regex.Match(up, @"ĐỐI SÁCH (?:CẢI TIẾN|KIỂM SOÁT)(?:\s*,\s*KIỂM SOÁT)?\s+(?!LỖI)([^\n]+?)\s*(?=\n|LỖI|$)");
                if (m.Success) model = m.Groups[1].Value.Trim();
            }
            m = Regex.Match(up, @"LỖI\s+([^\n]+?)\s*(?=\n|MODEL|$)");
            if (m.Success) loi = m.Groups[1].Value.Trim().TrimEnd(',', '.');
            var fn = Txt.Up(Path.GetFileNameWithoutExtension(fileName).Replace('_', ' '));
            if (model == null) { m = Regex.Match(fn, @"MODEL\s+(.+?)\s+LỖI"); if (m.Success) model = m.Groups[1].Value.Trim(); }
            if (loi == null) { m = Regex.Match(fn, @"LỖI\s+(.+?)\s+(?:NGÀY|\(|$)"); if (m.Success) loi = m.Groups[1].Value.Trim(); }
        }

        Shape MainCoverShape(SlideInfo cover) =>
            Shape.TopLevel(cover.Doc).Where(s => s.Kind == "sp" && Txt.Has(s.Text, "ĐỐI SÁCH")).OrderByDescending(s => s.Area).FirstOrDefault();

        void FixCover(SlideInfo cover, string model, string loi)
        {
            var main = MainCoverShape(cover);
            if (main == null) { Res.Warnings.Add("Bìa: không tìm thấy khung tiêu đề có chữ \"ĐỐI SÁCH\", giữ nguyên."); return; }
            if (string.IsNullOrEmpty(model) || string.IsNullOrEmpty(loi))
            {
                Res.Warnings.Add("Bìa: không tách được " + (string.IsNullOrEmpty(model) ? "tên model" : "tên lỗi") + " từ bìa / tên file, giữ nguyên tiêu đề bìa.");
                return;
            }
            var l1 = R.CoverLine1.Replace("{model}", model).Replace("{loi}", loi);
            var l2 = R.CoverLine2.Replace("{model}", model).Replace("{loi}", loi);
            var cur = main.Text.Split('\n').Select(Txt.Up).Where(x => x.Length > 0).ToList();
            bool sameText = cur.Count == 2 && cur[0] == Txt.Up(l1) && cur[1] == Txt.Up(l2);
            var sizes = main.El.Descendants(Ns.A + "rPr").Select(r => (string)r.Attribute("sz")).Distinct().ToList();
            bool sameSize = sizes.Count == 1 && sizes[0] == ((int)(R.CoverSize * 100)).ToString();
            if (sameText && sameSize) return;
            var before = Short(main.Text);
            RunProps.ReplaceText(main.El, new[] { l1, l2 }, R.CoverFont, R.CoverSize, true, null);
            Res.Changes.Add("Bìa: \"" + before + "\" → \"" + l1 + " / " + l2 + "\" (" + RunProps.Pt(R.CoverSize) + " pt đậm)");
        }

        void CenterCoverBetweenLines(SlideInfo cover)
        {
            var main = MainCoverShape(cover);
            if (main == null || !main.HasGeom) { Res.Warnings.Add("Bìa: không tìm thấy khung tiêu đề để căn giữa 2 đường kẻ."); return; }
            bool IsLine(Shape x)
            {
                if (!x.HasGeom || x == main || x.El == main.El) return false;
                bool lineGeom = x.Kind == "cxnSp" || (x.Kind == "sp" && x.El.Descendants(Ns.A + "prstGeom").Any(g => ((string)g.Attribute("prst") ?? "").StartsWith("line")));
                bool thin = x.Cx > 0 && x.Cy <= Math.Max(Shape.Cm(0.15), x.Cx / 40);
                bool overlap = x.X < main.Right && x.Right > main.X;
                return (lineGeom || (x.Kind == "sp" && thin && string.IsNullOrWhiteSpace(x.Text))) && thin && overlap;
            }
            var pool = new List<Shape>(Shape.TopLevel(cover.Doc));
            try
            {
                string Rel(string part, string type) => Pkg.Rels(part)?.Root.Elements(Ns.Rel + "Relationship")
                    .Where(x => ((string)x.Attribute("Type") ?? "").EndsWith("/" + type)).Select(x => PptxPackage.Resolve(part, (string)x.Attribute("Target"))).FirstOrDefault();
                bool showMaster = (string)cover.Doc.Root.Attribute("showMasterSp") != "0";
                var lay = Rel(cover.Part, "slideLayout");
                var layDoc = lay == null ? null : Pkg.Xml(lay);
                if (layDoc != null)
                {
                    pool.AddRange(Shape.TopLevel(layDoc).Where(x => !x.El.Descendants(Ns.P + "ph").Any()));
                    showMaster = showMaster && (string)layDoc.Root.Attribute("showMasterSp") != "0";
                    var mas = Rel(lay, "slideMaster");
                    var masDoc = mas == null ? null : Pkg.Xml(mas);
                    if (showMaster && masDoc != null) pool.AddRange(Shape.TopLevel(masDoc).Where(x => !x.El.Descendants(Ns.P + "ph").Any()));
                }
            }
            catch { }
            var lines = pool.Where(IsLine).ToList();
            long mid = main.Y + main.Cy / 2;
            var above = lines.Where(l => l.Y + l.Cy / 2 <= mid).OrderByDescending(l => l.Y).FirstOrDefault();
            var below = lines.Where(l => l.Y + l.Cy / 2 > mid).OrderBy(l => l.Y).FirstOrDefault();
            if (above == null || below == null) { Res.Warnings.Add("Bìa: không thấy đủ 2 đường kẻ trên/dưới khung tiêu đề, giữ nguyên vị trí."); return; }
            long top = above.Y + above.Cy, bottom = below.Y;
            if (bottom - top < Shape.Cm(0.5)) { Res.Warnings.Add("Bìa: 2 đường kẻ quá sát nhau, giữ nguyên vị trí."); return; }
            long cy = Math.Min(main.Cy, bottom - top);
            long y = top + (bottom - top - cy) / 2;
            var bodyPr = main.El.Element(Ns.P + "txBody")?.Element(Ns.A + "bodyPr");
            bool anchorOk = bodyPr != null && (string)bodyPr.Attribute("anchor") == "ctr";
            if (Math.Abs(y - main.Y) < 3600 && cy == main.Cy && anchorOk) return;
            main.SetGeom(main.X, y, main.Cx, cy);
            if (bodyPr != null) bodyPr.SetAttributeValue("anchor", "ctr");
            Res.Changes.Add("Bìa: căn khung tiêu đề vào giữa 2 đường kẻ (chữ căn giữa theo chiều dọc)");
        }

        // ------------------------------------------------------------------ merge 1. hiện trạng + nguyên nhân
        bool MergeStatusCause(List<SlideInfo> slides)
        {
            var s1 = slides.Where(s => s.Section == 1).ToList();
            if (s1.Count == 1) return true;
            if (s1.Count == 0) return false;
            var h = s1.FirstOrDefault(s => s.Status && !s.Cause);
            var n = h == null ? null : slides.FirstOrDefault(s => s.Index == h.Index + 1 && s.Section == 1 && s.Cause && !s.Status);
            if (h == null || n == null)
            {
                Res.Warnings.Add("Mục 1 có " + s1.Count + " slide nhưng không phải cặp Hiện trạng → Nguyên nhân liền nhau, giữ nguyên.");
                return false;
            }
            if (!R.MergeStatusCause) return false;

            long top = Shape.Cm(1.8), bottomMargin = Shape.Cm(0.8), gap = Shape.Cm(0.4);
            long usable = SlideH - top - bottomMargin;

            // --- shapes of N (nguyên nhân) to move
            var nShapes = Shape.TopLevel(n.Doc).Where(s => s.El != n.Title?.El).ToList();
            var nLabels = nShapes.Where(IsLabel).ToList();
            var nLines = nShapes.Where(IsVLine).ToList();
            var nContent = nShapes.Where(s => !nLabels.Contains(s) && !nLines.Contains(s) && s.HasGeom).ToList();
            if (nContent.Count == 0) { Res.Warnings.Add("Slide nguyên nhân không có nội dung để gộp, giữ nguyên."); return false; }
            var nb = Bbox(nContent);
            long nNeed = Math.Min(nb.h, (long)(usable * 0.6));
            long topBand = usable - nNeed - gap;

            // --- scale H content into the top band
            var hShapes = Shape.TopLevel(h.Doc).Where(s => s.El != h.Title?.El).ToList();
            var hLabels = hShapes.Where(IsLabel).ToList();
            var hLines = hShapes.Where(IsVLine).ToList();
            var hContent = hShapes.Where(s => !hLabels.Contains(s) && !hLines.Contains(s) && s.HasGeom).ToList();
            if (hContent.Count > 0)
            {
                var hb = Bbox(hContent);
                double sc = Math.Min(1.0, (double)topBand / Math.Max(1, hb.h));
                foreach (var s in hContent)
                    s.SetGeom(hb.x + (long)((s.X - hb.x) * sc), top + (long)((s.Y - hb.y) * sc), (long)(s.Cx * sc), (long)(s.Cy * sc));
            }
            foreach (var l in hLabels) l.SetGeom(l.X, top + topBand / 2 - l.Cy / 2, l.Cx, l.Cy);
            foreach (var l in hLines) l.SetGeom(l.X, top, l.Cx, topBand);

            // --- copy N shapes into H (with their image relationships)
            long nTop = top + topBand + gap;
            double s2 = Math.Min(1.0, (double)nNeed / Math.Max(1, nb.h));
            var tree = Shape.SpTree(h.Doc);
            var copied = CopyShapes(n, h, nShapes.Select(s => s.El).ToList());
            var map = nShapes.Zip(copied, (a, b) => new { src = a, dst = Shape.From(b) }).ToList();
            foreach (var m in map)
            {
                var s = m.dst; var src = m.src;
                if (!s.HasGeom) continue;
                if (nLabels.Contains(src)) s.SetGeom(s.X, nTop + nNeed / 2 - s.Cy / 2, s.Cx, s.Cy);
                else if (nLines.Contains(src)) s.SetGeom(s.X, nTop, s.Cx, nNeed);
                else s.SetGeom(nb.x + (long)((s.X - nb.x) * s2), nTop + (long)((s.Y - nb.y) * s2), (long)(s.Cx * s2), (long)(s.Cy * s2));
            }
            if (s2 < 0.999)
                foreach (var m in map.Where(m => !nLabels.Contains(m.src) && !nLines.Contains(m.src)))
                    foreach (var rp in m.dst.El.Descendants().Where(e => e.Name == Ns.A + "rPr" || e.Name == Ns.A + "endParaRPr" || e.Name == Ns.A + "defRPr"))
                    {
                        var sz = (int?)rp.Attribute("sz");
                        if (sz.HasValue) rp.SetAttributeValue("sz", Math.Max(800, (int)Math.Round(sz.Value * s2 / 50.0) * 50));
                    }
            if (s2 < 0.999) Res.Warnings.Add("Phần nguyên nhân dài nên khung + cỡ chữ bị thu nhỏ còn " + Math.Round(s2 * 100) + "% (tối thiểu 8 pt), anh kiểm tra lại.");
            Pkg.DeleteSlide(n.Part);
            h.Cause = true;
            Res.Changes.Add("Gộp slide " + h.Index + " (Hiện trạng) + slide " + n.Index + " (Nguyên nhân) thành 1 slide: hiện trạng ở trên, nguyên nhân ở dưới.");
            return true;
        }

        static (long x, long y, long w, long h) Bbox(IEnumerable<Shape> shapes)
        {
            var l = shapes.Where(s => s.HasGeom).ToList();
            long x = l.Min(s => s.X), y = l.Min(s => s.Y), r = l.Max(s => s.Right), b = l.Max(s => s.Bottom);
            return (x, y, r - x, b - y);
        }

        bool IsLabel(Shape s) =>
            s.Kind == "sp" && s.HasGeom && s.X < Shape.Cm(2.0) && s.Cx <= Shape.Cm(3.6) && s.Cx >= Shape.Cm(1.0) && s.Text.Length > 0 && s.Text.Length < 70 && s.Y > Shape.Cm(1.2);

        static bool IsVLine(Shape s) =>
            (s.Kind == "sp" || s.Kind == "cxnSp") && s.HasGeom && s.Cx < Shape.Cm(0.25) && s.Cy > Shape.Cm(1.5) && s.Text.Length == 0;

        List<XElement> CopyShapes(SlideInfo from, SlideInfo to, List<XElement> els)
        {
            var fromRels = Pkg.Rels(from.Part);
            var toRels = Pkg.Rels(to.Part, true);
            var relMap = new Dictionary<string, string>();
            int nextRel = toRels.Root.Elements(Ns.Rel + "Relationship").Select(x => ParseInt(((string)x.Attribute("Id")).Replace("rId", ""))).DefaultIfEmpty(0).Max() + 1;
            int nextId = to.Doc.Descendants().Where(e => e.Name.LocalName == "cNvPr").Select(e => ParseInt((string)e.Attribute("id"))).DefaultIfEmpty(1).Max() + 1;
            var tree = Shape.SpTree(to.Doc);
            var result = new List<XElement>();
            foreach (var el in els)
            {
                var c = new XElement(el);
                foreach (var a in c.DescendantsAndSelf().SelectMany(e => e.Attributes()).Where(a => a.Name.Namespace == Ns.R).ToList())
                {
                    var old = a.Value;
                    if (!relMap.TryGetValue(old, out var nw))
                    {
                        var rel = fromRels?.Root.Elements(Ns.Rel + "Relationship").FirstOrDefault(x => (string)x.Attribute("Id") == old);
                        if (rel == null) continue;
                        nw = "rId" + nextRel++;
                        var copy = new XElement(rel); copy.SetAttributeValue("Id", nw);
                        var mode = (string)rel.Attribute("TargetMode");
                        if (mode == null)
                        {
                            // both slides live in ppt/slides, but normalise anyway
                            var abs = PptxPackage.Resolve(from.Part, (string)rel.Attribute("Target"));
                            copy.SetAttributeValue("Target", "/" + abs);
                        }
                        toRels.Root.Add(copy);
                        relMap[old] = nw;
                    }
                    a.Value = nw;
                }
                foreach (var cnv in c.DescendantsAndSelf().Where(e => e.Name.LocalName == "cNvPr")) cnv.SetAttributeValue("id", nextId++);
                tree.Add(c);
                result.Add(c);
            }
            return result;
        }

        static int ParseInt(string s) => int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var i) ? i : 0;

        // ------------------------------------------------------------------ titles + labels
        void FixTitle(SlideInfo s, bool section1Merged)
        {
            if (s.Title == null) return;
            string want;
            if (s.Section == 1 && !section1Merged)
            {
                want = s.Status && !s.Cause ? R.StatusTitle : s.Cause && !s.Status ? R.CauseTitle : null;
                if (string.IsNullOrWhiteSpace(want)) { StyleTitleOnly(s); return; }
            }
            else if (!R.SectionTitles.TryGetValue(s.Section, out want)) return;
            var cur = Txt.Up(s.Title.Text);
            var sizes = s.Title.El.Descendants(Ns.A + "rPr").Select(r => (string)r.Attribute("sz")).Distinct().ToList();
            var fonts = s.Title.El.Descendants(Ns.A + "latin").Select(r => (string)r.Attribute("typeface")).Distinct().ToList();
            bool sameStyle = sizes.Count == 1 && sizes[0] == ((int)(R.TitleSize * 100)).ToString() && fonts.All(f => f == R.TitleFont);
            if (cur == Txt.Up(want) && sameStyle) return;
            RunProps.ReplaceText(s.Title.El, new[] { want }, R.TitleFont, R.TitleSize, true, R.TitleColor);
            if (cur == Txt.Up(want)) Res.Changes.Add("Slide " + s.Index + ": định dạng tiêu đề \"" + want + "\" → " + R.TitleFont + " " + RunProps.Pt(R.TitleSize) + " pt đậm");
            else Res.Changes.Add("Slide " + s.Index + ": tiêu đề \"" + Short(s.Title.Text) + "\" → \"" + want + "\"" + (sameStyle ? "" : " (" + RunProps.Pt(R.TitleSize) + " pt đậm)"));
        }

        void StyleTitleOnly(SlideInfo s) => RunProps.StyleAll(s.Title.El, R.TitleFont, R.TitleSize, true, R.TitleColor);

        void FixLabels(SlideInfo s)
        {
            var labels = Shape.TopLevel(s.Doc).Where(IsLabel).ToList();
            var rules = R.Labels.Where(l => l.Section == s.Section).ToList();
            if (rules.Count == 0) return;
            foreach (var lab in labels)
            {
                var rule = rules.FirstOrDefault(r => r.Keyword.Length > 0 && Txt.Has(lab.Text, r.Keyword));
                if (rule == null)
                {
                    var generic = rules.Where(r => r.Keyword.Length == 0).ToList();
                    if (generic.Count == 1) rule = generic[0];
                    else if (labels.Count == 1 && rules.Count >= 1) rule = rules[0];
                }
                if (rule == null) continue;
                var curWords = Txt.Up(lab.Text).TrimEnd('.');
                if (curWords == Txt.Up(rule.Text)) { RunProps.StyleAll(lab.El, R.BodyFont, R.LabelSize, null, R.LabelColor); continue; }
                RunProps.ReplaceText(lab.El, new[] { rule.Text }, R.BodyFont, R.LabelSize, null, R.LabelColor);
                Res.Changes.Add("Slide " + s.Index + ": nhãn tròn \"" + Short(lab.Text) + "\" → \"" + rule.Text + "\"");
            }
        }

        // ------------------------------------------------------------------ production slides
        static readonly Regex DateRx = new Regex(@"áp\s*dụng\s+cải\s+tiến\s+(?:từ\s+)?(?:ngày\s*)?(\d{1,2})\s*[./-]\s*(\d{1,2})\s*[./-]\s*(\d{2,4})", RegexOptions.IgnoreCase);

        static string FormatDate(Match m)
        {
            int d = int.Parse(m.Groups[1].Value), mo = int.Parse(m.Groups[2].Value), y = int.Parse(m.Groups[3].Value);
            if (y < 100) y += 2000;
            if (d < 1 || d > 31 || mo < 1 || mo > 12) return null;
            return d.ToString("00") + "/" + mo.ToString("00") + "/" + y;
        }

        string FindDate(IEnumerable<SlideInfo> slides)
        {
            foreach (var s in slides)
            {
                var m = DateRx.Match(Txt.Norm(AllText(s.Doc)));
                if (m.Success) { var f = FormatDate(m); if (f != null) return f; }
            }
            return null;
        }

        Shape BodyShape(SlideInfo s) =>
            Shape.TopLevel(s.Doc).Where(x => x.Kind == "sp" && x.HasGeom && x.El != s.Title?.El && !IsLabel(x) && x.Text.Length > 0 && x.X >= Shape.Cm(2.3))
                .OrderByDescending(x => x.Area).FirstOrDefault();

        static readonly Regex LoiRx = new Regex(@"cải\s+tiến\s+lỗi\s+([^:(\n]+?)\s*(?=[:(\n]|$)", RegexOptions.IgnoreCase);
        static readonly Regex CongDoanRx = new Regex(@"công\s+đoạn\s+([^,:.;()→\n\uf0e0\-–]{2,50}?)\s*(?=[,:.;()→\n\uf0e0\-–]|$)", RegexOptions.IgnoreCase);

        static bool IsGenericHeader(string p)
        {
            var t = p.Trim().TrimStart('*', '-', '+', '•', ' ');
            return t.Length <= 70 && t.EndsWith(":") && (Txt.Low(t).Contains("cải tiến") || Txt.Low(t).Contains("sản xuất")) && !Regex.IsMatch(t, @"(?i)cải\s+tiến\s+lỗi\s+\S");
        }

        void ProductionLine(SlideInfo s, int n, string coverLoi, string ngay, string coverText, int prodCount, bool loiFromQpn = false)
        {
            var body = BodyShape(s);
            if (body == null) { Res.Warnings.Add("Slide " + s.Index + ": không thấy khung chữ chính để thêm dòng đầu cải tiến."); return; }
            var tx = body.El.Element(Ns.P + "txBody");
            var paras = tx.Elements(Ns.A + "p").ToList();
            var first = paras.FirstOrDefault(p => string.Concat(p.Descendants(Ns.A + "t").Select(t => t.Value)).Trim().Length > 0);
            if (first == null) return;
            var firstText = Txt.Norm(string.Concat(first.Descendants(Ns.A + "t").Select(t => t.Value)));
            if (Regex.IsMatch(firstText.Trim().TrimStart('*', '-', '+', '•', ' '), @"^\d+\s*\.\s*Lỗi", RegexOptions.IgnoreCase)) return;
            // already carries its own "lỗi … (áp dụng …)" header in the first two lines → leave it alone
            var head2 = paras.Select(p => Txt.Low(string.Concat(p.Descendants(Ns.A + "t").Select(t => t.Value)))).Where(t => t.Trim().Length > 0).Take(2).ToList();
            if (head2.Any(t => t.Contains("áp dụng"))) return;
            bool replace = IsGenericHeader(firstText);
            var restText = Txt.Norm(string.Join("\n", paras.Where(p => !(replace && p == first)).Select(p => string.Concat(p.Descendants(Ns.A + "t").Select(t => t.Value)))));

            // --- rules
            string loi = null, cd = null;
            var m = LoiRx.Match(restText);
            if (!loiFromQpn && m.Success && m.Groups[1].Value.Trim().Length <= 40 && !Txt.Low(m.Groups[1].Value).StartsWith("và ")) loi = m.Groups[1].Value.Trim();
            if (loi == null && !string.IsNullOrEmpty(coverLoi))
            {
                var parts = coverLoi.Split(new[] { ',', '/', '+' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
                if (prodCount <= 1) loi = coverLoi;
                else if (parts.Count == prodCount) loi = parts[n - 1];
                // several production slides but the cover lists a different number of errors → can't tell which one
            }
            foreach (Match c in CongDoanRx.Matches(restText))
            {
                var v = c.Groups[1].Value.Trim();
                var lv = Txt.Low(v);
                if (lv.StartsWith("sản xuất") || lv.StartsWith("kiểm tra") || lv.StartsWith("trước") || lv.StartsWith("sau")) continue;
                cd = v; break;
            }
            string ngayUse = ngay;
            var dm = DateRx.Match(restText);
            if (ngayUse == null && dm.Success) ngayUse = FormatDate(dm);

            // --- AI (optional): only accepted when each value is short and sane
            var aiFields = new List<string>();
            if (Ai != null)
            {
                try
                {
                    var info = Ai.ExtractProductionInfo(Trunc(restText, 2500), Trunc(coverText, 400), n);
                    if (info == null) { if (Ai.LastError != null) Res.AiErrors.Add(Ai.LastError); }
                    else
                    {
                        if (!loiFromQpn && Sane(info.Loi)) { if (!Same(info.Loi, loi)) aiFields.Add("lỗi \"" + info.Loi.Trim() + "\""); loi = info.Loi.Trim(); }
                        if (Sane(info.CongDoan)) { if (!Same(info.CongDoan, cd)) aiFields.Add("công đoạn \"" + info.CongDoan.Trim() + "\""); cd = StripPrefix(info.CongDoan.Trim()); }
                        if (info.Ngay != null && Regex.IsMatch(info.Ngay.Trim(), @"^\d{2}/\d{2}/\d{4}$") && ngayUse == null) { ngayUse = info.Ngay.Trim(); aiFields.Add("ngày " + ngayUse); }
                    }
                }
                catch (Exception e) { Res.AiErrors.Add(e.Message); }
            }

            var missing = new List<string>();
            if (string.IsNullOrEmpty(loi)) { loi = "…"; missing.Add("tên lỗi"); }
            if (string.IsNullOrEmpty(cd)) { cd = "…"; missing.Add("công đoạn"); }
            if (string.IsNullOrEmpty(ngayUse)) { ngayUse = "…"; missing.Add("ngày áp dụng"); }
            var line = R.ProductionLine.Replace("{n}", n.ToString()).Replace("{loi}", Txt.Low(loi)).Replace("{congdoan}", cd).Replace("{ngay}", ngayUse);

            var tpl = RunProps.TemplateOf(tx);
            RunProps.SetColor(tpl, null);
            RunProps.Set(tpl, R.BodyFont, R.ProductionLineSize, true, null);
            tpl.Attribute("u")?.Remove(); tpl.Attribute("i")?.Remove();
            var np = new XElement(Ns.A + "p");
            var pPr = first.Element(Ns.A + "pPr");
            if (pPr != null) np.Add(new XElement(pPr));
            np.Add(RunProps.Run(tpl, line));
            first.AddBeforeSelf(np);
            if (replace) first.Remove();
            Res.Changes.Add("Slide " + s.Index + ": " + (replace ? "dòng đầu \"" + Short(firstText) + "\" → " : "thêm dòng đầu ") + "\"" + line + "\"");
            if (aiFields.Count > 0) Res.AiFilled.Add("Slide " + s.Index + ": " + string.Join(", ", aiFields));
            if (missing.Count > 0) Res.Warnings.Add("Slide " + s.Index + ": chưa tìm ra " + string.Join(", ", missing) + " — đã để \"…\" cho anh tự điền.");
        }

        static string StripPrefix(string v) => Regex.Replace(v, @"^(?i)công\s+đoạn\s+", "");
        static bool Sane(string v) => !string.IsNullOrWhiteSpace(v) && v.Trim().Length <= 60 && !v.Contains("\n") && v.Trim() != "…";
        static bool Same(string a, string b) => b != null && Txt.Low(a).Trim() == Txt.Low(b).Trim();

        // ------------------------------------------------------------------ Trước / Sau tags
        bool IsArrow(Shape x)
        {
            if (!x.HasGeom || x.Text.Length > 0) return false;
            var prst = (string)x.El.Element(Ns.P + "spPr")?.Element(Ns.A + "prstGeom")?.Attribute("prst") ?? "";
            if (prst.IndexOf("Arrow", StringComparison.OrdinalIgnoreCase) >= 0 && !prst.StartsWith("curved", StringComparison.OrdinalIgnoreCase)) return true;
            var ln = x.El.Element(Ns.P + "spPr")?.Element(Ns.A + "ln");
            bool head = ln?.Elements().Any(e => (e.Name.LocalName == "tailEnd" || e.Name.LocalName == "headEnd") && (string)e.Attribute("type") != null && (string)e.Attribute("type") != "none") == true;
            return head && x.Cy < Shape.Cm(0.6) && x.Cx > Shape.Cm(0.3);
        }

        void Tags(SlideInfo s)
        {
            var body = BodyShape(s);
            bool HasTag(string word) => Shape.AllSp(s.Doc).Any(sp => sp != body?.El && sp != s.Title?.El &&
                Regex.IsMatch(Txt.Norm(Shape.TextOf(sp)).Trim(), "^[+\\-* ]*" + Regex.Escape(word) + @"\b", RegexOptions.IgnoreCase) && Shape.TextOf(sp).Length < 40);
            var beforeWord = R.BeforeText.Split(' ')[0];
            var afterWord = R.AfterText.Split(' ')[0];
            bool hasB = HasTag(beforeWord), hasA = HasTag(afterWord);
            if (hasB && hasA) return;
            var top = Shape.TopLevel(s.Doc);
            var items = top.Where(x => x.HasGeom && x.El != body?.El && x.El != s.Title?.El && !IsLabel(x) && !IsVLine(x)
                && (x.Kind == "pic" || x.Kind == "grpSp") && x.Cx > Shape.Cm(1) && x.Cy > Shape.Cm(1)).OrderBy(x => x.Y).ToList();
            if (items.Count == 0) { Res.Warnings.Add("Slide " + s.Index + ": không thấy cụm ảnh để gắn nhãn Trước/Sau."); return; }
            var rows = new List<List<Shape>>();
            foreach (var it in items)
            {
                var row = rows.FirstOrDefault(r => Overlap(r, it));
                if (row == null) rows.Add(new List<Shape> { it }); else row.Add(it);
            }
            var arrows = top.Where(IsArrow).ToList();
            List<Shape> beforeGrp = null, afterGrp = null;
            bool twoRow = false;
            // 1) a row with an arrow between images: left of the arrow = Trước, right = Sau
            foreach (var row in rows)
            {
                long rt = row.Min(x => x.Y), rb = row.Max(x => x.Bottom);
                var arrow = arrows.FirstOrDefault(ar => ar.Y + ar.Cy / 2 > rt && ar.Y + ar.Cy / 2 < rb);
                if (arrow == null) continue;
                long ax = arrow.X + arrow.Cx / 2;
                var l = row.Where(x => x.X + x.Cx / 2 < ax).ToList();
                var r = row.Where(x => x.X + x.Cx / 2 > ax).ToList();
                if (l.Count > 0 && r.Count > 0) { beforeGrp = l; afterGrp = r; break; }
            }
            // 2) exactly two image rows and no arrow at all: top row = Trước, bottom row = Sau (Q8 layout)
            if (beforeGrp == null && arrows.Count == 0 && rows.Count == 2) { beforeGrp = rows[0]; afterGrp = rows[1]; twoRow = true; }
            if (beforeGrp == null)
            {
                Res.Warnings.Add("Slide " + s.Index + ": không xác định được cụm ảnh Trước / Sau (không có mũi tên, " + rows.Count + " hàng ảnh), chưa gắn nhãn.");
                return;
            }
            long tagH = Shape.Cm(0.75);
            var obstacles = top.Where(x => x.HasGeom && x.El != body?.El && !IsVLine(x)).ToList();
            var added = new List<string>();
            bool Free(long x, long y, long w, long h) =>
                x >= 0 && y >= 0 && x + w <= SlideW && y + h <= SlideH &&
                !obstacles.Any(o => x < o.Right && x + w > o.X && y < o.Bottom && y + h > o.Y);
            void Place(string text, string color, List<Shape> grp)
            {
                long left = grp.Min(x => x.X), right = grp.Max(x => x.Right), gt = grp.Min(x => x.Y), gb = grp.Max(x => x.Bottom);
                long w = Shape.Cm(TagWidthCm(text));
                long gap = Shape.Cm(R.TagGapCm);
                var tries = new List<(long x, long y)>();
                if (R.TagPlacement == "right" && twoRow) tries.Add((right + gap, gt + (gb - gt) / 2 - tagH / 2));
                if (R.TagPlacement == "above") tries.Add((left, gt - tagH - Shape.Cm(0.05)));
                foreach (var t in tries)
                    if (Free(t.x, t.y, w, tagH)) { AddTag(s, text, color, t.x, t.y, w, tagH); added.Add(text); obstacles.Add(new Shape { X = t.x, Y = t.y, Cx = w, Cy = tagH, HasGeom = true }); return; }
                // fallback: inside the top-left corner of the first image of the group (never covers body text)
                var first = grp.OrderBy(x => x.X).First();
                AddTag(s, text, color, first.X + Shape.Cm(0.1), first.Y + Shape.Cm(0.1), w, tagH);
                added.Add(text);
            }
            if (!hasB) Place(R.BeforeText, R.BeforeColor, beforeGrp);
            if (!hasA) Place(R.AfterText, R.AfterColor, afterGrp);
            if (added.Count > 0) Res.Changes.Add("Slide " + s.Index + ": thêm nhãn " + string.Join(" + ", added.Select(x => "\"" + x + "\"")) + " lên cụm ảnh");
        }

        static bool Overlap(List<Shape> row, Shape it)
        {
            long top = row.Min(x => x.Y), bottom = row.Max(x => x.Bottom);
            long ov = Math.Min(bottom, it.Bottom) - Math.Max(top, it.Y);
            return ov > 0.3 * Math.Min(bottom - top, it.Cy);
        }

        double TagWidthCm(string text) => 0.4 + text.Length * 0.2 * (R.TagSize / 11.0);

        void AddTag(SlideInfo s, string text, string color, long x, long y, long w, long h)
        {
            int id = s.Doc.Descendants().Where(e => e.Name.LocalName == "cNvPr").Select(e => ParseInt((string)e.Attribute("id"))).DefaultIfEmpty(1).Max() + 1;
            XNamespace a = Ns.A, p = Ns.P;
            var sp = new XElement(p + "sp",
                new XElement(p + "nvSpPr",
                    new XElement(p + "cNvPr", new XAttribute("id", id), new XAttribute("name", "DoiSach Tag " + text)),
                    new XElement(p + "cNvSpPr", new XAttribute("txBox", "1")),
                    new XElement(p + "nvPr")),
                new XElement(p + "spPr",
                    new XElement(a + "xfrm", new XElement(a + "off", new XAttribute("x", x), new XAttribute("y", y)), new XElement(a + "ext", new XAttribute("cx", w), new XAttribute("cy", h))),
                    new XElement(a + "prstGeom", new XAttribute("prst", "rect"), new XElement(a + "avLst")),
                    new XElement(a + "solidFill", new XElement(a + "srgbClr", new XAttribute("val", "FFFFFF"))),
                    new XElement(a + "ln", new XAttribute("w", 12700), new XElement(a + "solidFill", new XElement(a + "srgbClr", new XAttribute("val", color))))),
                new XElement(p + "txBody",
                    new XElement(a + "bodyPr", new XAttribute("wrap", "none"), new XAttribute("lIns", 72000), new XAttribute("tIns", 36000), new XAttribute("rIns", 72000), new XAttribute("bIns", 36000), new XAttribute("rtlCol", "0"), new XAttribute("anchor", "ctr"), new XElement(a + "spAutoFit")),
                    new XElement(a + "lstStyle"),
                    new XElement(a + "p",
                        new XElement(a + "pPr", new XAttribute("algn", "ctr")),
                        new XElement(a + "r",
                            new XElement(a + "rPr", new XAttribute("lang", "vi-VN"), new XAttribute("sz", (int)(R.TagSize * 100)), new XAttribute("b", "1"),
                                new XElement(a + "solidFill", new XElement(a + "srgbClr", new XAttribute("val", color))),
                                new XElement(a + "latin", new XAttribute("typeface", R.BodyFont)),
                                new XElement(a + "cs", new XAttribute("typeface", R.BodyFont))),
                            new XElement(a + "t", text)))));
            Shape.SpTree(s.Doc).Add(sp);
        }

        // ------------------------------------------------------------------ global fixes
        void GlobalFixes(List<SlideInfo> slides)
        {
            var fontCount = new Dictionary<string, int>();
            var repCount = new Dictionary<string, int>();
            foreach (var s in slides)
            {
                foreach (var e in s.Doc.Descendants().Where(e => e.Name == Ns.A + "latin" || e.Name == Ns.A + "cs" || e.Name == Ns.A + "ea"))
                {
                    var tf = (string)e.Attribute("typeface");
                    var fr = R.FontReplacements.FirstOrDefault(f => f.Find == tf);
                    if (fr == null || string.IsNullOrEmpty(fr.Replace)) continue;
                    e.SetAttributeValue("typeface", fr.Replace);
                    var key = fr.Find + "\" → \"" + fr.Replace;
                    fontCount[key] = (fontCount.TryGetValue(key, out var c) ? c : 0) + 1;
                }
                foreach (var t in s.Doc.Descendants(Ns.A + "t"))
                {
                    var v = t.Value;
                    foreach (var rp in R.Replacements)
                    {
                        if (string.IsNullOrEmpty(rp.Find) || !v.Contains(rp.Find)) continue;
                        int cnt = (v.Length - v.Replace(rp.Find, "").Length) / rp.Find.Length;
                        v = v.Replace(rp.Find, rp.Replace ?? "");
                        var key = rp.Find + "\" → \"" + rp.Replace;
                        repCount[key] = (repCount.TryGetValue(key, out var c) ? c : 0) + cnt;
                    }
                    if (v != t.Value) t.Value = v;
                }
                if (R.BodySize > 0)
                {
                    var body = s.Index == 1 ? null : BodyShape(s);
                    if (body != null) foreach (var rPr in body.El.Descendants(Ns.A + "rPr")) rPr.SetAttributeValue("sz", (int)(R.BodySize * 100));
                }
            }
            foreach (var kv in fontCount) Res.Changes.Add("Đổi font \"" + kv.Key + "\" (" + kv.Value + " chỗ)");
            foreach (var kv in repCount) Res.Changes.Add("Thay chữ \"" + kv.Key + "\" (" + kv.Value + " chỗ)");
            if (R.BodySize > 0) Res.Changes.Add("Cỡ chữ thân bài → " + RunProps.Pt(R.BodySize) + " pt");
        }
    }
}
