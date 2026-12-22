using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Xml.Linq;

namespace DoiSach.Engine
{
    /// <summary>
    /// Chuẩn hóa Đối sách 1.1.1 — làm đúng file "Quy tắc chuẩn hóa file đối sách" (tổng hợp 10/12/2026, mẫu A185 Front)
    /// + các sửa 11–14/12. TOÀN BỘ tham số quy tắc nằm ở data\quy-tac.json (class QuyTac).
    /// Mục nội bộ (Muc): 1 Bìa, 2 Hiện trạng, 3 Nguyên nhân, 4 Xử lí tạm thời, 5 Đối sách cải tiến, 6 Đối sách kiểm soát, 7 Hiệu quả cải tiến.
    /// AI chỉ phân loại slide và đọc ảnh phiếu QPN; không AI nào viết lại chữ.
    /// </summary>
    public sealed class ChuanHoa
    {
        public const string Version = "1.1.1";
        public static readonly string[] TabNames = { "", "Bìa", "1. Hiện trạng", "2. Nguyên nhân", "3. Xử lí tạm thời", "4. Đối sách cải tiến", "5. Đối sách kiểm soát", "6. Hiệu quả cải tiến" };
        public static readonly string[] Titles = { "", "", "1. HIỆN TRẠNG", "2. NGUYÊN NHÂN", "3. XỬ LÍ TẠM THỜI", "4. ĐỐI SÁCH CẢI TIẾN", "5. ĐỐI SÁCH KIỂM SOÁT", "6. HIỆU QUẢ CẢI TIẾN" };
        public static readonly string[] LabelTexts = { "", "", "Hiện trạng", "Nguyên nhân", "Xử lí tạm thời", "Đối sách cải tiến", "Đối sách kiểm soát", "Hiệu quả cải tiến" };

        string Tnr => Rules.Font;
        string Red => Rules.TruocColor;
        string Blue => Rules.SauColor;
        string[] Tabs => Rules.TabNames;
        string[] TitleArr => Rules.Titles;
        string[] LabelArr => Rules.Labels;

        readonly IAiAssist Ai;
        public ChuanHoa(IAiAssist ai = null) { Ai = ai; }

        /// <summary>Ngày chuẩn hóa (ghi vào dòng "Lỗi … (Áp dụng cải tiến …)").</summary>
        public DateTime Today = DateTime.Today;
        /// <summary>Slide gốc (1-based) → mục 2..7 do anh chọn lại. Thắng cả AI lẫn quy tắc.</summary>
        public Dictionary<int, int> MucOverride = new Dictionary<int, int>();
        /// <summary>true: có AI thì AI xếp mục cho mọi slide, quy tắc dự phòng.</summary>
        public bool AiClassifyAll;
        public IList<KeyValuePair<string, string>> ModelItems = ModelItemTable.Default;
        public IList<KeyValuePair<string, string>> Spelling = SpellDict.Default;
        /// <summary>Toàn bộ quy tắc (data\quy-tac.json). Mặc định = quy tắc đã chốt.</summary>
        public QuyTac Rules = QuyTac.Default;
        /// <summary>Mã MQIS anh ghi (thay chữ "mqis" trong tên file). Trống = giữ chữ mqis.</summary>
        public string MqisCode;
        /// <summary>Model / tên lỗi anh sửa tay trên app — thắng dữ liệu QPN.</summary>
        public string ModelOverride, LoiOverride;
        /// <summary>Thông báo tiến độ từng bước khi chạy nền.</summary>
        public Action<string> Progress;

        PptxPackage Pkg;
        NormalizeResult Res;
        long W, H;

        sealed class S
        {
            public string Part; public XDocument Doc; public int Orig; public int Muc, RuleMuc;
            public bool Merged, ByAi, ByUser, Placeholder, Moved, Bare;
            public XElement Title;
            public string TitleText => Title == null ? "" : Shape.TextOf(Title);
        }

        // ================================================================== tên file (quy tắc 5)
        static readonly Regex BadChars = new Regex("[\\\\/:*?\"<>|\\r\\n\\t]");

        public static string FileNameFor(string model, string loi, string ngay) => FileNameFor(model, loi, ngay, null, null);

        /// <summary>Làm sạch tên tệp xuất do người dùng sửa tay hoặc sinh từ mẫu: bỏ ký tự cấm của Windows, gom khoảng trắng, bảo đảm đuôi .pptx.</summary>
        public static string SanitizeFileName(string rawName)
        {
            if (string.IsNullOrWhiteSpace(rawName)) return null;
            var name = BadChars.Replace(rawName, " ");
            name = Regex.Replace(name, @"\s{2,}", " ").Trim().TrimEnd('.');
            if (name.Length == 0) return null;
            if (string.Equals(name, ".pptx", StringComparison.OrdinalIgnoreCase)) return null;
            if (!name.EndsWith(".pptx", StringComparison.OrdinalIgnoreCase)) name += ".pptx";
            var stem = Path.GetFileNameWithoutExtension(name).Trim().TrimEnd('.');
            if (stem.Length == 0) return null;
            return stem + ".pptx";
        }

        /// <summary>Tên file theo mẫu trong quy-tac.json; mqis = mã anh ghi (trống → chữ mqis mặc định).</summary>
        public static string FileNameFor(string model, string loi, string ngay, string mqis, QuyTac rules)
        {
            rules = rules ?? QuyTac.Default;
            var code = string.IsNullOrWhiteSpace(mqis) ? rules.MqisDefault : mqis.Trim();
            var name = QuyTac.Fill(rules.FileNameTemplate, Txt.Up(model ?? ""), Txt.Up(rules.CleanDefect(loi) ?? ""), ngay, code);
            return SanitizeFileName(name) ?? "chuan-hoa.pptx";
        }

        /// <summary>Đường dẫn file mới cạnh file gốc theo tên chuẩn; không bao giờ trùng file gốc / file đã có.</summary>
        public static string OutputPathFor(string input, string suggestedName)
        {
            var dir = Path.GetDirectoryName(Path.GetFullPath(input));
            var name = string.IsNullOrEmpty(suggestedName) ? Path.GetFileNameWithoutExtension(input) + "_chuan-hoa.pptx" : suggestedName;
            var stem = Path.GetFileNameWithoutExtension(name);
            var p = Path.Combine(dir, name);
            for (int i = 2; File.Exists(p) || string.Equals(Path.GetFullPath(p), Path.GetFullPath(input), StringComparison.OrdinalIgnoreCase); i++)
                p = Path.Combine(dir, stem + " (" + i + ").pptx");
            return p;
        }

        // ================================================================== chạy
        public NormalizeResult Run(string inPath, string outPath)
        {
            Res = new NormalizeResult();
            var fname = Path.GetFileName(inPath);
            if (fname.StartsWith("~$")) { Skip("file khóa tạm của PowerPoint (~$), không phải báo cáo."); return Res; }
            if (!inPath.EndsWith(".pptx", StringComparison.OrdinalIgnoreCase)) { Skip("chỉ hỗ trợ file .pptx (file .ppt cũ hãy Lưu thành .pptx trước)."); return Res; }
            if (string.Equals(Path.GetFullPath(inPath), Path.GetFullPath(outPath), StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Không được ghi đè file gốc.");
            Progress?.Invoke("Đang đọc file PPTX…");
            Pkg = PptxPackage.Open(inPath);
            (W, H) = Pkg.SlideSize();
            var parts = Pkg.SlideParts();
            Res.SlidesBefore = parts.Count;
            var slides = parts.Select((p, i) => new S { Part = p, Doc = Pkg.Xml(p), Orig = i + 1 }).Where(s => s.Doc != null).ToList();
            if (slides.Count <= 1) { Skip("file chỉ có " + slides.Count + " slide (phiếu QPN?), không phải file đối sách."); return Res; }
            if (slides.Count <= 2 && slides.Any(s => Txt.Has(AllText(s.Doc), "QUALITY PROBLEM NOTICE")) && !slides.Any(s => Txt.Has(AllText(s.Doc), "TẠM THỜI")))
            { Skip("file là phiếu Quality Problem Notice, không phải file đối sách."); return Res; }

            var cover = slides[0]; cover.Muc = 1;
            var content = slides.Skip(1).ToList();
            Classify(content, out var prefetched);
            if (Rules.KeepLastControlOnly) Positional(content);

            // ---- dữ liệu QPN (mục 4, 14)
            var q = ReadQpn(content, cover, fname, prefetched);
            Res.Qpn = q;
            Progress?.Invoke("Đang chuẩn hóa bố cục và định dạng…");

            // ---- tách Hiện trạng + Nguyên nhân (mục 13)
            content = SplitMerged(content);

            // ---- sắp thứ tự (mục 3)
            var sorted = content.Select((s, i) => new { s, i }).OrderBy(x => x.s.Muc).ThenBy(x => x.i).Select(x => x.s).ToList();
            if (!sorted.SequenceEqual(content)) Res.Changes.Add("Sắp lại thứ tự slide theo mẫu: Hiện trạng → Nguyên nhân → Xử lí tạm thời → Đối sách cải tiến → Đối sách kiểm soát → Hiệu quả cải tiến.");
            content = sorted;

            // ---- bìa (mục 6)
            if (Rules.NormalizeCover) FixCover(cover, q);

            // ---- từng mục
            var defects = new List<string>();
            foreach (var s in content.Where(x => x.Muc == 2)) FixStatus(s, content);
            foreach (var s in content.Where(x => x.Muc == 3)) defects.AddRange(FixCause(s, q));
            foreach (var s in content.Where(x => x.Muc == 4)) FixTemp(s);
            var dsct = content.Where(x => x.Muc == 5).ToList();
            var names = DefectNames(q, defects);
            for (int i = 0; i < dsct.Count; i++) FixImprove(dsct[i], i < Math.Max(1, names.Count) && names.Count > 0 ? names[Math.Min(i, names.Count - 1)] : null, i < Math.Max(1, names.Count));
            foreach (var s in content.Where(x => x.Muc == 6)) FixControl(s);

            // ---- thiếu slide / số slide Đối sách cải tiến (mục 13)
            content = AddPlaceholders(content, defects.Count);

            // ---- tiêu đề + nhãn oval + cỡ chữ (mục 2, 3)
            foreach (var s in content) { FixTitle(s); FixLabel(s); FixSizes(s); }

            // ---- font + chính tả (mục 1, 15)
            GlobalFixes(Rules.NormalizeCover ? slides.Take(1).Concat(content).ToList() : content);

            // ---- chữ bị ảnh đè → thu nhỏ cả ảnh lẫn chữ (Gia chốt 11/12)
            foreach (var s in content) FitCovered(s);

            // ---- ghi thứ tự slide
            WriteOrder(cover, content);
            var all = new[] { cover }.Concat(content).ToList();
            for (int i = 0; i < all.Count; i++)
            {
                var s = all[i];
                Res.Slides.Add(new SlideMuc { OutIndex = i + 1, OrigIndex = s.Placeholder ? 0 : s.Orig, Part = s.Part, Muc = s.Muc, RuleMuc = s.RuleMuc, ByAi = s.ByAi, ByUser = s.ByUser,
                    Title = s.Muc == 1 ? Tabs[1] : TitleArr[s.Muc] + (s.Placeholder ? " (slide chờ)" : "") });
            }
            Res.SlidesAfter = all.Count;
            Res.SuggestedFileName = q != null && q.Model != null && q.Loi != null ? FileNameFor(q.Model, q.Loi, q.OccurDate, MqisCode, Rules) : null;
            if (Res.SuggestedFileName == null) Res.Warnings.Add("Tên file: thiếu " + (q?.Model == null ? "Model" : "tên lỗi") + " nên chưa đặt được tên chuẩn (CTMS)_mqis_… — anh tự đặt tên khi lưu.");
            else if (q.OccurDate == null) Res.Warnings.Add("Tên file: chưa có ngày phát sinh (ô Occur Date) — anh thêm ngày vào cuối tên file.");
            Pkg.Save(outPath);
            return Res;
        }

        void Skip(string why) { Res.NotDoiSach = true; Res.NotDoiSachReason = why; }

        // ================================================================== tiện ích
        internal static string AllText(XDocument d) => string.Join("\n", d.Descendants(Ns.A + "p").Select(PText));
        static string PText(XElement p) => string.Concat(p.Descendants().Where(e => e.Name == Ns.A + "t" || e.Name == Ns.A + "br").Select(e => e.Name == Ns.A + "br" ? "\v" : e.Value));
        static string Short(string s) { s = (s ?? "").Replace("\n", " ").Replace("\v", " "); return s.Length > 60 ? s.Substring(0, 60) + "…" : s; }
        static long Cm(double c) => Shape.Cm(c);
        static int ParseInt(string s) => int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var i) ? i : 0;
        static string Up(string s) => Txt.Up(s);

        static string PrstOf(XElement sp) => (string)sp.Element(Ns.P + "spPr")?.Element(Ns.A + "prstGeom")?.Attribute("prst") ?? "";
        static bool IsTxBody(XElement sp) => sp.Element(Ns.P + "txBody") != null;

        bool IsOval(XElement sp)
        {
            if (sp.Name != Ns.P + "sp") return false;
            var t = Shape.TextOf(sp).Trim();
            if (t.Length == 0 || t.Length > 70) return false;
            var prst = PrstOf(sp);
            if (prst == "ellipse" || prst == "flowChartConnector") return true;
            var s = Shape.From(sp);
            return sp.Parent?.Name == Ns.P + "spTree" && s.HasGeom && s.X < Cm(2.0) && s.Cx <= Cm(3.6) && s.Cx >= Cm(1.0) && s.Y > Cm(1.2) && s.Cy > Cm(1.0);
        }

        static bool IsVLine(Shape s) => (s.Kind == "sp" || s.Kind == "cxnSp") && s.HasGeom && s.Cx < Cm(0.25) && s.Cy > Cm(1.5) && s.Text.Length == 0;

        static readonly Regex TagRx = new Regex(@"^\s*(trước|sau)(\s+cải\s+tiến)?\s*$", RegexOptions.IgnoreCase);
        static bool IsTag(XElement sp) => TagRx.IsMatch(Txt.Norm(Shape.TextOf(sp)));

        XElement FindLabel(S s) => s.Doc.Descendants(Ns.P + "sp").FirstOrDefault(IsOval);

        XElement FindTitle(XDocument doc)
        {
            var candidates = Shape.TopLevel(doc).Where(x => x.Kind == "sp" && x.HasGeom &&
                x.Y < Cm(2.6) && x.Cx > Cm(8) && !IsOval(x.El) && x.Text.Length < 160);
            Shape best = null;
            bool bestMatched = false;
            foreach (var shape in candidates)
            {
                var t = Txt.Norm(shape.Text).Trim();
                if (t.Length == 0 || t.Split('\n').Count(l => l.Trim().Length > 0) > 2) continue;
                bool matched = Rules.MatchSection(t) != 0;
                if (!matched && !Regex.IsMatch(t, @"^\d") && !(Up(t) == t && t.Any(char.IsLetter))) continue;
                if (best == null || (matched && !bestMatched) || (matched == bestMatched && shape.Y < best.Y))
                {
                    best = shape;
                    bestMatched = matched;
                }
            }
            return best?.El;
        }

        Shape BodyOf(S s, IEnumerable<XElement> exclude = null)
        {
            var ex = new HashSet<XElement>(exclude ?? new XElement[0]);
            return Shape.TopLevel(s.Doc).Where(x => x.Kind == "sp" && x.HasGeom && x.El != s.Title && !IsOval(x.El) && !IsTag(x.El) && !ex.Contains(x.El) && x.Text.Trim().Length > 0)
                .OrderByDescending(x => x.Text.Trim().Length * 1.0 + x.Area / 1e10).FirstOrDefault();
        }

        // ================================================================== phân loại (mục 3)
        bool HasQpnPicture(S s)
        {
            if (Txt.Has(AllText(s.Doc), "QUALITY PROBLEM NOTICE")) return true;
            return Shape.TopLevel(s.Doc).Any(x => x.Kind == "pic" && x.HasGeom && x.Area >= 0.2 * W * H);
        }

        bool IsMergedSlide(S s)
        {
            var t = Up(s.TitleText);
            if (Rules.Matches(2, t) && Rules.Matches(3, t)) return true;
            var ovals = s.Doc.Descendants(Ns.P + "sp").Where(IsOval).Select(e => Up(Shape.TextOf(e))).ToList();
            return ovals.Any(o => Rules.Matches(2, o)) && ovals.Any(o => Rules.Matches(3, o));
        }

        sealed class PrefetchedQpn
        {
            public HashSet<S> Slides;
            public Task<(QpnData qpn, string aiError, string warning)> Task;
        }

        void Classify(List<S> slides, out PrefetchedQpn prefetched)
        {
            prefetched = null;
            var needAi = new List<S>();
            int prev = 2;
            foreach (var s in slides)
            {
                s.Title = FindTitle(s.Doc);
                int m = Rules.MatchSection(s.TitleText);
                if (m == 0 && s.Title == null && HasQpnPicture(s) && prev <= 2) { m = 2; s.Bare = true; }
                if (m == 0 && s.Title == null)
                {
                    var lab = FindLabel(s);
                    if (lab != null) m = Rules.MatchSection(Shape.TextOf(lab));
                }
                s.RuleMuc = m;
                if (MucOverride != null && MucOverride.TryGetValue(s.Orig, out var um) && um >= 2 && um <= 7)
                {
                    s.Muc = um; s.ByUser = true;
                    Res.Changes.Add("Slide " + s.Orig + ": anh chọn mục " + Tabs[um] + ".");
                }
                else if (AiClassifyAll && !(Rules.PreferRules && m != 0) && (Ai is IAiMucBatch || Ai is IAiMuc))
                {
                    needAi.Add(s);
                }
                else s.Muc = m;
                prev = s.Muc != 0 ? s.Muc : prev;
            }

            if (Ai != null && needAi.Count >= 1)
            {
                var cand = slides.Where(s => s.RuleMuc == 2 && (!s.ByUser || s.Muc == 2)).ToList();
                if (cand.Count > 0 && !cand.Any(s => QpnParse.FromSlideText(AllText(s.Doc), Rules) != null))
                {
                    var payloads = ExtractQpnImagePayloads(cand);
                    if (payloads.Count > 0)
                    {
                        var task = Task.Run(() => ReadQpnFromPayloads(payloads));
                        task.ContinueWith(t => { var _ = t.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
                        prefetched = new PrefetchedQpn { Slides = new HashSet<S>(cand), Task = task };
                    }
                }
            }

            if (needAi.Count > 1 && Ai is IAiMucBatch batch)
            {
                Progress?.Invoke(prefetched != null
                    ? "Đang quét đồng loạt " + needAi.Count + " slide + ảnh phiếu QPN bằng AI…"
                    : "Đang phân loại " + needAi.Count + " slide bằng AI…");
                var batchInput = needAi.Select(s => new KeyValuePair<int, string>(s.Orig, Short(s.TitleText) + "\n" + Trunc(AllText(s.Doc), 600))).ToList();
                Dictionary<int, int> batchRes = null;
                try { batchRes = batch.ClassifyMucs(batchInput); }
                catch (Exception e) { Res.AiErrors.Add(e.Message); }

                if (batchRes == null)
                {
                    if (Ai.LastError != null) Res.AiErrors.Add(Ai.LastError);
                    foreach (var s in needAi) s.Muc = s.RuleMuc;
                }
                else
                {
                    if (Ai.LastError != null) Res.AiErrors.Add(Ai.LastError);
                    foreach (var s in needAi)
                    {
                        if (batchRes.TryGetValue(s.Orig, out var a) && a >= 2 && a <= 7)
                        {
                            s.Muc = a; s.ByAi = true;
                            Res.AiFilled.Add("Slide " + s.Orig + ": AI xếp vào " + Tabs[a] + (s.RuleMuc != 0 && s.RuleMuc != a ? " (quy tắc: " + Tabs[s.RuleMuc] + ")" : "") + ".");
                        }
                        else if (Ai.LastError == null && Ai is IAiMuc am)
                        {
                            int? single = null;
                            try { single = am.ClassifyMuc(Short(s.TitleText) + "\n" + Trunc(AllText(s.Doc), 1500)); } catch (Exception e) { Res.AiErrors.Add(e.Message); }
                            if (single.HasValue && single.Value >= 2 && single.Value <= 7)
                            {
                                s.Muc = single.Value; s.ByAi = true;
                                Res.AiFilled.Add("Slide " + s.Orig + ": AI xếp vào " + Tabs[single.Value] + (s.RuleMuc != 0 && s.RuleMuc != single.Value ? " (quy tắc: " + Tabs[s.RuleMuc] + ")" : "") + ".");
                            }
                            else { if (Ai.LastError != null) Res.AiErrors.Add(Ai.LastError); s.Muc = s.RuleMuc; }
                        }
                        else s.Muc = s.RuleMuc;
                    }
                }
            }
            else if (needAi.Count >= 1 && Ai is IAiMuc am)
            {
                for (int idx = 0; idx < needAi.Count; idx++)
                {
                    var s = needAi[idx];
                    Progress?.Invoke("Đang phân loại slide " + (idx + 1) + "/" + needAi.Count + " bằng AI…");
                    int? a = null;
                    try { a = am.ClassifyMuc(Short(s.TitleText) + "\n" + Trunc(AllText(s.Doc), 1500)); } catch (Exception e) { Res.AiErrors.Add(e.Message); }
                    if (a.HasValue && a.Value >= 2 && a.Value <= 7)
                    {
                        s.Muc = a.Value; s.ByAi = true;
                        Res.AiFilled.Add("Slide " + s.Orig + ": AI xếp vào " + Tabs[a.Value] + (s.RuleMuc != 0 && s.RuleMuc != a.Value ? " (quy tắc: " + Tabs[s.RuleMuc] + ")" : "") + ".");
                    }
                    else { if (Ai.LastError != null) Res.AiErrors.Add(Ai.LastError); s.Muc = s.RuleMuc; }
                }
            }

            prev = 2;
            foreach (var s in slides)
            {
                if (s.Muc == 0)
                {
                    s.Muc = prev;
                    Res.Warnings.Add("Slide " + s.Orig + ": không nhận ra mục (tiêu đề \"" + Short(s.TitleText) + "\"), tạm xếp theo slide trước: " + Tabs[prev] + " — anh kiểm tra lại.");
                }
                if (!s.ByUser && Rules.SplitStatusCause && (s.Muc == 2 || s.Muc == 3) && IsMergedSlide(s)) { s.Merged = true; s.Muc = 2; }
                prev = s.Muc;
            }
        }

        static string Trunc(string s, int n) => s.Length > n ? s.Substring(0, n) : s;

        /// <summary>Slide ngay trên slide cuối là Đối sách kiểm soát; các slide "kiểm soát" phía trước nó → Đối sách cải tiến.</summary>
        void Positional(List<S> slides)
        {
            var ks = slides.Where(s => s.Muc == 6).ToList();
            if (ks.Count <= 1) return;
            var keep = ks.Last();
            foreach (var s in ks.Where(x => x != keep && !x.ByUser))
            {
                s.Muc = 5; s.Moved = true;
                Res.Changes.Add("Slide " + s.Orig + " (\"" + Short(s.TitleText) + "\"): nằm trước slide Đối sách kiểm soát cuối nên xếp vào 4. Đối sách cải tiến.");
            }
        }

        // ================================================================== QPN (mục 4, 14)
        QpnData ReadQpn(List<S> slides, S cover, string fname, PrefetchedQpn prefetched)
        {
            var status = slides.Where(s => s.Muc == 2).ToList();
            QpnData q = null;
            foreach (var s in status) { q = QpnParse.FromSlideText(AllText(s.Doc), Rules); if (q != null) { q.Source = "QPN (chữ trên slide)"; break; } }
            if (q == null && status.Count > 0)
            {
                if (Ai == null)
                {
                    if (ExtractQpnImagePayloads(status).Count > 0)
                        Res.Warnings.Add("Phiếu QPN là ảnh chụp: cần bật AI đọc ảnh (Ollama qwen2.5vl:3b) mới lấy được Model / ngày phát sinh / tên lỗi — đang tạm lấy theo bìa / tên file.");
                }
                else if (prefetched != null && status.Any(s => prefetched.Slides.Contains(s)))
                {
                    if (!prefetched.Task.IsCompleted)
                        Progress?.Invoke("Đang chờ AI đọc xong ảnh phiếu QPN…");
                    var (pq, aiErr, warn) = prefetched.Task.GetAwaiter().GetResult();
                    if (aiErr != null) Res.AiErrors.Add(aiErr);
                    if (warn != null) Res.Warnings.Add(warn);
                    q = pq;
                }
                else
                {
                    var payloads = ExtractQpnImagePayloads(status);
                    if (payloads.Count > 0)
                    {
                        Progress?.Invoke("Đang đọc ảnh phiếu QPN bằng AI…");
                        var (pq, aiErr, warn) = ReadQpnFromPayloads(payloads);
                        if (aiErr != null) Res.AiErrors.Add(aiErr);
                        if (warn != null) Res.Warnings.Add(warn);
                        q = pq;
                    }
                }
            }
            else if (status.Count == 0) Res.Warnings.Add("Không thấy slide Hiện trạng (phiếu QPN) — Model / tên lỗi tạm lấy theo bìa / tên file.");

            // ---- dự phòng: bìa + tên file (chỉ khi thiếu)
            ParseCover(cover, fname, out var cModel, out var cLoi, out var cDate);
            if (q == null) q = new QpnData { Source = "bìa / tên file" };
            bool fromQpn = q.Source != "bìa / tên file";
            q.LoiFromQpn = fromQpn && q.Loi != null;
            if (q.BaseModel == null && cModel != null)
            {
                q.BaseModel = ModelItemTable.BaseModel(cModel, Rules.StripSmPrefix) ?? cModel;
                if (fromQpn) Res.Warnings.Add("Model: phiếu QPN không đọc được ô Model, tạm lấy theo bìa / tên file: " + q.BaseModel + ".");
            }
            if (q.Loi == null && cLoi != null)
            {
                q.Loi = cLoi;
                if (fromQpn) Res.Warnings.Add("Tên lỗi: phiếu QPN không đọc được ô Symptom, tạm lấy theo bìa / tên file: " + cLoi + ".");
            }
            if (q.OccurDate == null && cDate != null)
            {
                q.OccurDate = cDate;
                Res.Warnings.Add("Ngày phát sinh: chưa đọc được ô Occur Date trên QPN, tạm lấy ngày trong bìa / tên file: " + cDate + " — anh kiểm tra lại.");
            }
            if (q.Loi != null) q.Loi = Rules.CleanDefect(q.Loi);
            if (!string.IsNullOrWhiteSpace(LoiOverride)) { q.Loi = Rules.CleanDefect(LoiOverride.Trim()); q.LoiFromQpn = false; Res.Changes.Add("Tên lỗi: anh sửa tay thành \"" + q.Loi + "\"."); }
            if (!string.IsNullOrWhiteSpace(ModelOverride))
            {
                q.BaseModel = ModelItemTable.BaseModel(ModelOverride, Rules.StripSmPrefix) ?? ModelOverride.Trim();
                var typedModel = Regex.Match(ModelOverride.Trim(), @"^(?:SM[\s-]*)?[A-Z]{1,3}\s?\d{2,4}[A-Z]{0,3}(?:\s+(.+))?$", RegexOptions.IgnoreCase);
                q.Item = typedModel.Success && typedModel.Groups[1].Success ? typedModel.Groups[1].Value.Trim() : null;
                Res.Changes.Add("Model: anh sửa tay thành \"" + ModelOverride.Trim() + "\".");
            }
            if (q.BaseModel != null)
            {
                var hint = q.PartName;
                var item = q.Item ?? ModelItemTable.PickItem(q.BaseModel, hint, ModelItems, out _);
                ModelItemTable.PickItem(q.BaseModel, null, ModelItems, out var inTable);
                if (item == null && inTable)
                {
                    item = ModelItemTable.PickItem(q.BaseModel, cModel, ModelItems, out _);
                    if (item != null) Res.Warnings.Add("Item: " + (q.PartName == null ? "không đọc được ô Part name" : "ô Part name \"" + q.PartName + "\" không khớp bảng") + ", chọn theo phần Model trên bìa / tên file: " + item + " — anh kiểm tra lại.");
                    else Res.Warnings.Add("Item: model " + q.BaseModel + " có nhiều Item trong bảng nhưng không xác định được (Part name: " + (q.PartName ?? "không có") + ") — anh tự thêm Item.");
                }
                else if (!inTable) Res.Warnings.Add("Model " + q.BaseModel + " chưa có trong bảng Model–Item — để Model không kèm Item, anh bổ sung bảng nếu cần.");
                q.Item = item;
            }
            var line = "Model " + (q.Model ?? "?") + " · Ngày phát sinh " + (q.OccurDate ?? "?") + " · Tên lỗi " + (q.Loi ?? "?") + " (nguồn: " + q.Source + ")";
            if (q.Source.Contains("AI")) Res.AiFilled.Add("Dữ liệu QPN do AI đọc ảnh: " + line);
            else Res.Changes.Add("Dữ liệu QPN: " + line);
            return q;
        }

        List<(byte[] bytes, string mime)> ExtractQpnImagePayloads(List<S> statusSlides)
        {
            var pics = new List<(Shape sh, S sl)>();
            foreach (var s in statusSlides)
                foreach (var el in s.Doc.Descendants(Ns.P + "pic"))
                {
                    var sh = Shape.From(el);
                    if (sh.HasGeom && sh.Cx > Cm(3) && sh.Cy > Cm(2)) pics.Add((sh, s));
                }
            var payloads = new List<(byte[] bytes, string mime)>();
            foreach (var (sh, sl) in pics.OrderByDescending(x => x.sh.Area).Take(2))
            {
                var bytes = ImageBytes(sl, sh.El, out var mime);
                if (bytes != null) payloads.Add((bytes, mime));
            }
            return payloads;
        }

        (QpnData qpn, string aiError, string warning) ReadQpnFromPayloads(List<(byte[] bytes, string mime)> payloads)
        {
            string aiErr = null;
            foreach (var (bytes, mime) in payloads)
            {
                try
                {
                    if (Ai is IAiQpn aq)
                    {
                        var reply = aq.ReadQpnFields(bytes, mime);
                        if (reply == null) { if (Ai.LastError != null) { aiErr = Ai.LastError; break; } continue; }
                        var q = QpnParse.FromAiReply(reply, Rules);
                        if (q != null) { q.Source = "QPN (AI đọc ảnh)"; return (q, null, null); }
                    }
                    else
                    {
                        var reply = Ai.ReadQpnSymptom(bytes, mime);
                        if (reply == null) { if (Ai.LastError != null) { aiErr = Ai.LastError; break; } continue; }
                        var v = Normalizer.ParseSymptom(reply, false, Rules);
                        if (v != null) return (new QpnData { Loi = v, Source = "QPN (AI đọc ảnh)" }, null, null);
                    }
                }
                catch (Exception e) { aiErr = e.Message; break; }
            }
            return (null, aiErr, "AI không đọc được phiếu QPN trong ảnh — dùng bìa / tên file.");
        }

        byte[] ImageBytes(S sl, XElement pic, out string mime)
        {
            mime = null;
            var rid = (string)pic.Descendants(Ns.A + "blip").FirstOrDefault()?.Attribute(Ns.R + "embed");
            if (rid == null) return null;
            var rel = Pkg.Rels(sl.Part)?.Root.Elements(Ns.Rel + "Relationship").FirstOrDefault(x => (string)x.Attribute("Id") == rid);
            if (rel == null || (string)rel.Attribute("TargetMode") == "External") return null;
            var part = PptxPackage.Resolve(sl.Part, (string)rel.Attribute("Target"));
            var ext = Path.GetExtension(part).ToLowerInvariant();
            mime = ext == ".png" ? "image/png" : (ext == ".jpg" || ext == ".jpeg") ? "image/jpeg" : "image/" + ext.TrimStart('.');
            return Pkg.Raw(part);
        }

        void ParseCover(S cover, string fileName, out string model, out string loi, out string date)
        {
            model = null; loi = null; date = null;
            var main = MainCoverShape(cover);
            var up = main != null ? string.Join("\n", Shape.TextOf(main).Split('\n').Select(Up).Where(x => x.Trim().Length > 0)) : "";
            var modelArea = Regex.Split(up, @"\bLỖI\b")[0];
            var m = Regex.Match(modelArea, @"MODEL\s*:?\s*([^\n]+)");
            if (m.Success) model = m.Groups[1].Value.Trim();
            if (model == null)
            {
                var unlabelled = Regex.Match(up, @"^ĐỐI SÁCH CẢI TIẾN\s+(.+?)\s+LỖI\b");
                if (unlabelled.Success)
                {
                    var candidate = unlabelled.Groups[1].Value.Trim();
                    var code = Regex.Match(candidate, @"^(?:SM[\s-]*)?[A-Z]{1,3}\s?\d{2,4}[A-Z]{0,3}(?:\s+(.+))?$");
                    if (code.Success)
                    {
                        var baseModel = ModelItemTable.BaseModel(candidate, Rules.StripSmPrefix);
                        var item = code.Groups[1].Value.Trim();
                        if (item.Length == 0 || (ModelItems ?? ModelItemTable.Default).Any(x => x.Key.Equals(baseModel, StringComparison.OrdinalIgnoreCase) && Up(x.Value) == item))
                            model = candidate;
                    }
                }
            }
            m = Regex.Match(up, @"LỖI\s*:?\s*([^\n]+?)\s*(?=\n|MODEL|$)");
            if (m.Success) loi = m.Groups[1].Value.Trim().TrimEnd(',', '.');
            var fn = Up(Path.GetFileNameWithoutExtension(fileName).Replace('_', ' '));
            if (model == null) { m = Regex.Match(fn, @"MODEL\s+(.+?)\s+LỖI"); if (m.Success) model = m.Groups[1].Value.Trim(); }
            if (loi == null) { m = Regex.Match(fn, @"LỖI\s*:?\s*(.+?)\s*(?:NGÀY|\(|\d{1,2}[./-]\d{1,2}[./-]\d{2,4}|$)"); if (m.Success) loi = m.Groups[1].Value.Trim(); }
            date = QpnParse.NormDate(fn) ?? QpnParse.NormDate(up);
            if (model != null) model = Regex.Replace(model, @"\s*[–\-]\s*", " ").Trim();
            if (loi != null && loi.Length == 0) loi = null;
            if (loi != null) loi = Lower(loi);
        }

        /// <summary>Tên lỗi trên bìa viết HOA → chữ thường (đầu câu viết hoa) để ghi vào dòng "Lỗi …".</summary>
        static string Lower(string s)
        {
            if (string.IsNullOrEmpty(s) || s != Up(s)) return s;
            var l = s.ToLowerInvariant();
            return char.ToUpperInvariant(l[0]) + l.Substring(1);
        }

        List<string> DefectNames(QpnData q, List<string> causeDefects)
        {
            var qn = (q?.Loi ?? "").Split(new[] { ", " }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
            if (causeDefects.Count <= 1) return q?.Loi != null ? new List<string> { q.Loi } : causeDefects.Take(1).ToList();
            if (qn.Count == causeDefects.Count) return qn;
            Res.Warnings.Add("Nguyên nhân có " + causeDefects.Count + " lỗi nhưng phiếu QPN có " + Math.Max(1, qn.Count) + " tên lỗi — dòng \"Lỗi …\" các slide Đối sách cải tiến sau slide 1 lấy theo tên lỗi ở slide Nguyên nhân.");
            var l = new List<string>();
            for (int i = 0; i < causeDefects.Count; i++) l.Add(i == 0 && q?.Loi != null ? (qn.Count > 0 ? qn[0] : q.Loi) : causeDefects[i]);
            return l;
        }

        // ================================================================== bìa (mục 6)
        XElement MainCoverShape(S cover) =>
            Shape.TopLevel(cover.Doc).Where(s => s.Kind == "sp" && Txt.Has(s.Text, "ĐỐI SÁCH")).OrderByDescending(s => s.Area).FirstOrDefault()?.El;

        void FixCover(S cover, QpnData q)
        {
            var main = MainCoverShape(cover);
            if (main == null) { Res.Warnings.Add("Bìa: không thấy khung tiêu đề có chữ \"ĐỐI SÁCH\", giữ nguyên tiêu đề bìa."); return; }
            if (q.Model == null || q.Loi == null) { Res.Warnings.Add("Bìa: thiếu " + (q.Model == null ? "Model" : "tên lỗi") + ", giữ nguyên tiêu đề bìa."); return; }
            var l1 = Up(QuyTac.Fill(Rules.CoverLine1, q.Model, q.Loi, q.OccurDate, MqisCode));
            var l2 = Up(QuyTac.Fill(Rules.CoverLine2, q.Model, q.Loi, q.OccurDate, MqisCode));
            var before = Short(Shape.TextOf(main));
            SetLines(main, new[] { l1, l2 }, Rules.CoverSize, Rules.CoverBold);
            Res.CoverUpdated = true;
            Res.Changes.Add("Bìa: \"" + before + "\" → \"" + l1 + " / " + l2 + "\"");
            CenterCover(cover, main);
            // xóa ảnh / bảng đính kèm + ô chữ trống
            var tree = Shape.SpTree(cover.Doc);
            int del = 0;
            foreach (var e in tree.Elements().ToList())
            {
                if (e == main) continue;
                bool kill = e.Name == Ns.P + "pic" || e.Name == Ns.P + "graphicFrame"
                    || (e.Name == Ns.P + "grpSp" && e.Descendants().Any(x => x.Name == Ns.P + "pic" || x.Name == Ns.P + "graphicFrame"))
                    || (e.Name == Ns.P + "sp" && IsTxBody(e) && Shape.TextOf(e).Trim().Length == 0 && (string)e.Descendants().FirstOrDefault(x => x.Name.LocalName == "cNvSpPr")?.Attribute("txBox") == "1");
                if (kill) { e.Remove(); del++; }
            }
            if (del > 0) Res.Changes.Add("Bìa: xóa " + del + " ảnh/bảng/ô trống đính kèm.");
            AddSignatureTable(cover);
            Res.Changes.Add("Bìa: thêm bảng trình ký 4×4 (Approval / Creator / Check / Confirm) ở góc dưới phải.");
        }

        /// <summary>Thay toàn bộ đoạn của khung bằng các dòng; giữ pPr + định dạng run đầu tiên.</summary>
        static void SetLines(XElement sp, IList<string> lines, double size, bool? bold)
        {
            var tx = sp.Element(Ns.P + "txBody");
            var paras = tx.Elements(Ns.A + "p").ToList();
            var first = paras.FirstOrDefault(p => PText(p).Trim().Length > 0) ?? paras.FirstOrDefault();
            var pPr = first?.Element(Ns.A + "pPr");
            var tpl = RunTemplate(first);
            if (size > 0) tpl.SetAttributeValue("sz", (int)Math.Round(size * 100));
            if (bold.HasValue) tpl.SetAttributeValue("b", bold.Value ? "1" : "0");
            var anchor = paras.FirstOrDefault();
            var newParas = lines.Select(line =>
            {
                var p = new XElement(Ns.A + "p");
                if (pPr != null) p.Add(new XElement(pPr));
                p.Add(RunProps.Run(tpl, line));
                return p;
            }).ToList();
            if (anchor != null) anchor.AddBeforeSelf(newParas); else tx.Add(newParas);
            foreach (var p in paras) p.Remove();
        }

        static XElement RunTemplate(XElement p)
        {
            var r = p?.Elements(Ns.A + "r").FirstOrDefault(x => x.Element(Ns.A + "rPr") != null && string.Concat(x.Elements(Ns.A + "t").Select(t => t.Value)).Trim().Length > 0)
                ?? p?.Elements(Ns.A + "r").FirstOrDefault(x => x.Element(Ns.A + "rPr") != null);
            var src = r?.Element(Ns.A + "rPr") ?? p?.Element(Ns.A + "endParaRPr");
            var c = src != null ? new XElement(src) : new XElement(Ns.A + "rPr", new XAttribute("lang", "vi-VN"));
            c.Name = Ns.A + "rPr";
            foreach (var a in new[] { "dirty", "err", "noProof" }) c.Attribute(a)?.Remove();
            return c;
        }

        void CenterCover(S cover, XElement mainEl)
        {
            var main = Shape.From(mainEl);
            if (!main.HasGeom) return;
            bool IsLine(Shape x)
            {
                if (!x.HasGeom || x.El == mainEl) return false;
                bool lineGeom = x.Kind == "cxnSp" || (x.Kind == "sp" && PrstOf(x.El).StartsWith("line"));
                bool thin = x.Cx > 0 && x.Cy <= Math.Max(Cm(0.15), x.Cx / 40);
                bool overlap = x.X < main.Right && x.Right > main.X;
                return (lineGeom || (x.Kind == "sp" && thin && string.IsNullOrWhiteSpace(x.Text))) && thin && overlap;
            }
            var pool = new List<Shape>(Shape.TopLevel(cover.Doc));
            try
            {
                bool showMaster = (string)cover.Doc.Root.Attribute("showMasterSp") != "0";
                var lay = RelTarget(cover.Part, "slideLayout");
                var layDoc = lay == null ? null : Pkg.Xml(lay);
                if (layDoc != null)
                {
                    pool.AddRange(Shape.TopLevel(layDoc).Where(x => !x.El.Descendants(Ns.P + "ph").Any()));
                    showMaster = showMaster && (string)layDoc.Root.Attribute("showMasterSp") != "0";
                    var mas = RelTarget(lay, "slideMaster");
                    var masDoc = mas == null ? null : Pkg.Xml(mas);
                    if (showMaster && masDoc != null) pool.AddRange(Shape.TopLevel(masDoc).Where(x => !x.El.Descendants(Ns.P + "ph").Any()));
                }
            }
            catch { }
            var lines = pool.Where(IsLine).ToList();
            long mid = main.Y + main.Cy / 2;
            var above = lines.Where(l => l.Y + l.Cy / 2 <= mid).OrderByDescending(l => l.Y).FirstOrDefault();
            var below = lines.Where(l => l.Y + l.Cy / 2 > mid).OrderBy(l => l.Y).FirstOrDefault();
            var bodyPr = mainEl.Element(Ns.P + "txBody")?.Element(Ns.A + "bodyPr");
            // chữ căn giữa ngang (giữ căn giữa gốc; nếu gốc không căn thì căn giữa)
            foreach (var p in mainEl.Element(Ns.P + "txBody").Elements(Ns.A + "p"))
            {
                var pPr = p.Element(Ns.A + "pPr");
                if (pPr == null) { pPr = new XElement(Ns.A + "pPr"); p.AddFirst(pPr); }
                pPr.SetAttributeValue("algn", "ctr");
            }
            if (above == null || below == null) { Res.Warnings.Add("Bìa: không thấy đủ 2 đường kẻ trên/dưới khung tiêu đề, giữ nguyên vị trí khung."); return; }
            long top = above.Y + above.Cy, bottom = below.Y;
            if (bottom - top < Cm(0.5)) return;
            long cy = Math.Min(main.Cy, bottom - top);
            long y = top + (bottom - top - cy) / 2;
            if (Math.Abs(y - main.Y) < 3600 && cy == main.Cy && (string)bodyPr?.Attribute("anchor") == "ctr") return;
            main.SetGeom(main.X, y, main.Cx, cy);
            bodyPr?.SetAttributeValue("anchor", "ctr");
            Res.Changes.Add("Bìa: căn khung tiêu đề vào giữa 2 đường kẻ.");
        }

        string RelTarget(string part, string type) => Pkg.Rels(part)?.Root.Elements(Ns.Rel + "Relationship")
            .Where(x => ((string)x.Attribute("Type") ?? "").EndsWith("/" + type)).Select(x => PptxPackage.Resolve(part, (string)x.Attribute("Target"))).FirstOrDefault();

        void AddSignatureTable(S cover)
        {
            // chép nguyên văn từ file A185 đã duyệt (vị trí góc dưới phải, viền đen 1pt, chữ đen đậm 11pt TNR, căn giữa)
            var gf = XElement.Parse(SignatureTableXml.GraphicFrame);
            foreach (var e in gf.DescendantsAndSelf()) { e.Attributes().Where(at => at.IsNamespaceDeclaration).Remove(); }
            var c = gf.Descendants(Ns.P + "cNvPr").First();
            c.SetAttributeValue("id", NextId(cover.Doc)); c.SetAttributeValue("name", "Bang trinh ky");
            Shape.SpTree(cover.Doc).Add(gf);
        }

        static int NextId(XDocument d) => d.Descendants().Where(e => e.Name.LocalName == "cNvPr").Select(e => ParseInt((string)e.Attribute("id"))).DefaultIfEmpty(1).Max() + 1;

        // ================================================================== tách Hiện trạng + Nguyên nhân (mục 13)
        List<S> SplitMerged(List<S> slides)
        {
            var result = new List<S>();
            foreach (var s in slides)
            {
                if (!s.Merged) { result.Add(s); continue; }
                var top = Shape.TopLevel(s.Doc).Where(x => x.El != s.Title).ToList();
                var ovals = top.Where(x => IsOval(x.El)).ToList();
                var nnOval = ovals.FirstOrDefault(o => Rules.Matches(3, Up(o.Text)));
                var nnText = top.Where(x => x.Kind == "sp" && !IsOval(x.El) && Regex.IsMatch(Txt.Norm(x.Text), @"(?im)^\W*nguyên\s+nhân")).OrderBy(x => x.Y).FirstOrDefault();
                long split = long.MaxValue;
                if (nnText != null) split = nnText.Y;
                if (nnOval != null) split = Math.Min(split, nnOval.Y);
                if (split == long.MaxValue)
                {
                    s.Merged = false;
                    Res.Warnings.Add("Slide " + s.Orig + ": có cả Hiện trạng và Nguyên nhân nhưng không tìm được ranh giới để tách — để nguyên ở mục Hiện trạng, anh tự tách.");
                    result.Add(s); continue;
                }
                var htShapes = top.Where(x => x.HasGeom && x.Y + x.Cy / 2 < split).ToList();
                var nnShapes = top.Where(x => !htShapes.Contains(x)).ToList();
                bool htHasText = htShapes.Any(x => x.Kind == "sp" && !IsOval(x.El) && x.Text.Trim().Length > 0) || htShapes.Any(x => x.Kind == "graphicFrame");
                bool otherHt = slides.Any(o => o != s && o.Muc == 2 && !o.Merged);
                if (otherHt && !htHasText)
                {
                    foreach (var x in htShapes) x.El.Remove();
                    s.Merged = false; s.Muc = 3;
                    Relayout(s, nnShapes);
                    Res.Changes.Add("Slide " + s.Orig + ": tách Hiện trạng + Nguyên nhân — đã có slide phiếu QPN riêng nên bỏ phần hiện trạng (ảnh lỗi nhỏ, nhãn, đường kẻ), giữ phần nguyên nhân thành slide 2. NGUYÊN NHÂN.");
                    result.Add(s); continue;
                }
                // nhân đôi slide: bản trên = Hiện trạng, bản dưới = Nguyên nhân
                var ht = CloneSlide(s);
                foreach (var e in Shape.TopLevel(ht.Doc).Where(x => x.El.Name != Ns.P + "nvGrpSpPr").ToList())
                {
                    var src = top.FirstOrDefault(t => SameShape(t.El, e.El));
                    if (src != null && nnShapes.Contains(src)) e.El.Remove();
                }
                ht.Title = FindTitle(ht.Doc); ht.Muc = 2; ht.Merged = false;
                Relayout(ht, Shape.TopLevel(ht.Doc).Where(x => x.El != ht.Title).ToList());
                foreach (var x in htShapes) x.El.Remove();
                s.Merged = false; s.Muc = 3;
                Relayout(s, nnShapes);
                Res.Changes.Add("Slide " + s.Orig + ": tách Hiện trạng + Nguyên nhân thành 2 slide (1. HIỆN TRẠNG và 2. NGUYÊN NHÂN).");
                result.Add(ht); result.Add(s);
            }
            return result;
        }

        static bool SameShape(XElement a, XElement b)
        {
            string Id(XElement e) => (string)e.Descendants().FirstOrDefault(x => x.Name.LocalName == "cNvPr")?.Attribute("id");
            return a.Name == b.Name && Id(a) == Id(b);
        }

        /// <summary>Phần còn lại sau khi tách: đẩy nội dung lên ngay dưới tiêu đề (2,0 cm), đường kẻ dọc 2,0 cm → đáy, nhãn oval giữa đường kẻ.</summary>
        void Relayout(S s, List<Shape> shapes)
        {
            long top = Cm(2.0), bottom = H - Cm(0.69);
            var labels = shapes.Where(x => IsOval(x.El)).ToList();
            var lines = shapes.Where(IsVLine).ToList();
            var content = shapes.Where(x => x.HasGeom && !labels.Contains(x) && !lines.Contains(x)).ToList();
            if (content.Count > 0)
            {
                long minY = content.Min(x => x.Y);
                long dy = top - minY;
                foreach (var c in content) c.SetGeom(c.X, Math.Max(0, c.Y + dy), c.Cx, c.Cy);
            }
            foreach (var l in lines) l.SetGeom(l.X, top, l.Cx, bottom - top);
            foreach (var l in labels) l.SetGeom(l.X, top + (bottom - top) / 2 - l.Cy / 2, l.Cx, l.Cy);
        }

        // ================================================================== thêm / nhân slide
        int _slideNo;
        string NewSlidePart()
        {
            if (_slideNo == 0)
                _slideNo = Pkg.SlideParts().Select(p => ParseInt(Regex.Match(p, @"slide(\d+)\.xml$").Groups[1].Value)).DefaultIfEmpty(0).Max();
            string part;
            do part = "ppt/slides/slide" + (++_slideNo) + ".xml"; while (Pkg.Exists(part));
            return part;
        }

        void Register(string part)
        {
            var ct = Pkg.Xml("[Content_Types].xml");
            ct.Root.Add(new XElement(Ns.Ct + "Override", new XAttribute("PartName", "/" + part), new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.presentationml.slide+xml")));
            var prels = Pkg.Rels("ppt/presentation.xml");
            int next = prels.Root.Elements(Ns.Rel + "Relationship").Select(x => ParseInt(((string)x.Attribute("Id")).Replace("rId", ""))).DefaultIfEmpty(0).Max() + 1;
            var rid = "rId" + next;
            prels.Root.Add(new XElement(Ns.Rel + "Relationship", new XAttribute("Id", rid), new XAttribute("Type", Ns.SlideRelType), new XAttribute("Target", "slides/" + part.Substring("ppt/slides/".Length))));
            var pres = Pkg.Xml("ppt/presentation.xml");
            var lst = pres.Root.Element(Ns.P + "sldIdLst");
            uint id = lst.Elements(Ns.P + "sldId").Select(x => (uint)(long)x.Attribute("id")).DefaultIfEmpty(255u).Max() + 1;
            lst.Add(new XElement(Ns.P + "sldId", new XAttribute("id", id), new XAttribute(Ns.R + "id", rid)));
            var app = Pkg.Xml("docProps/app.xml");
            var sl = app?.Root.Element(Ns.Ep + "Slides");
            if (sl != null && int.TryParse(sl.Value, out var n)) sl.Value = (n + 1).ToString();
            _structureChanged = true;
        }

        bool _structureChanged;

        S CloneSlide(S s)
        {
            var part = NewSlidePart();
            var doc = new XDocument(s.Doc);
            Pkg.SetXml(part, doc);
            var rels = Pkg.Rels(s.Part);
            var nr = new XDocument(new XElement(Ns.Rel + "Relationships"));
            if (rels != null)
                foreach (var r in rels.Root.Elements(Ns.Rel + "Relationship").Where(x => (string)x.Attribute("Type") != Ns.NotesRelType))
                    nr.Root.Add(new XElement(r));
            Pkg.SetXml(PptxPackage.RelsPathOf(part), nr);
            Register(part);
            return new S { Part = part, Doc = doc, Orig = s.Orig };
        }

        S NewSlide(string layoutPart, int muc)
        {
            var part = NewSlidePart();
            XNamespace a = Ns.A, p = Ns.P, r = Ns.R;
            var doc = new XDocument(new XDeclaration("1.0", "UTF-8", "yes"),
                new XElement(p + "sld", new XAttribute(XNamespace.Xmlns + "a", a), new XAttribute(XNamespace.Xmlns + "r", r), new XAttribute(XNamespace.Xmlns + "p", p),
                    new XElement(p + "cSld", new XElement(p + "spTree",
                        new XElement(p + "nvGrpSpPr", new XElement(p + "cNvPr", new XAttribute("id", 1), new XAttribute("name", "")), new XElement(p + "cNvGrpSpPr"), new XElement(p + "nvPr")),
                        new XElement(p + "grpSpPr", new XElement(a + "xfrm", new XElement(a + "off", new XAttribute("x", 0), new XAttribute("y", 0)), new XElement(a + "ext", new XAttribute("cx", 0), new XAttribute("cy", 0)),
                            new XElement(a + "chOff", new XAttribute("x", 0), new XAttribute("y", 0)), new XElement(a + "chExt", new XAttribute("cx", 0), new XAttribute("cy", 0)))))),
                    new XElement(p + "clrMapOvr", new XElement(a + "masterClrMapping"))));
            Pkg.SetXml(part, doc);
            var rels = new XDocument(new XElement(Ns.Rel + "Relationships",
                new XElement(Ns.Rel + "Relationship", new XAttribute("Id", "rId1"), new XAttribute("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/slideLayout"),
                    new XAttribute("Target", "../slideLayouts/" + layoutPart.Substring(layoutPart.LastIndexOf('/') + 1)))));
            Pkg.SetXml(PptxPackage.RelsPathOf(part), rels);
            Register(part);
            return new S { Part = part, Doc = doc, Muc = muc, Placeholder = true };
        }

        string ContentLayout(List<S> content)
        {
            var lays = content.Where(s => !s.Placeholder && !s.Bare).Select(s => RelTarget(s.Part, "slideLayout")).Where(x => x != null).ToList();
            return lays.GroupBy(x => x).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault()
                ?? content.Select(s => RelTarget(s.Part, "slideLayout")).FirstOrDefault(x => x != null);
        }

        void SetLayout(S s, string layoutPart)
        {
            var rel = Pkg.Rels(s.Part)?.Root.Elements(Ns.Rel + "Relationship").FirstOrDefault(x => ((string)x.Attribute("Type") ?? "").EndsWith("/slideLayout"));
            if (rel != null && layoutPart != null) rel.SetAttributeValue("Target", "../slideLayouts/" + layoutPart.Substring(layoutPart.LastIndexOf('/') + 1));
        }

        // ---- mẫu tiêu đề / nhãn oval / đường kẻ dọc (theo file A185 đã duyệt)
        List<S> _all = new List<S>();

        XElement TitleShape(string text, int muc)
        {
            XNamespace a = Ns.A, p = Ns.P;
            return new XElement(p + "sp",
                new XElement(p + "nvSpPr", new XElement(p + "cNvPr", new XAttribute("id", 2), new XAttribute("name", "Tieu de")), new XElement(p + "cNvSpPr"), new XElement(p + "nvPr")),
                new XElement(p + "spPr",
                    new XElement(a + "xfrm", new XElement(a + "off", new XAttribute("x", 323640), new XAttribute("y", 162000)), new XElement(a + "ext", new XAttribute("cx", Math.Min(6909120, W - 323640 - Cm(0.5))), new XAttribute("cy", 406080))),
                    new XElement(a + "prstGeom", new XAttribute("prst", "rect"), new XElement(a + "avLst")), new XElement(a + "noFill"), new XElement(a + "ln", new XAttribute("w", 0), new XElement(a + "noFill"))),
                new XElement(p + "txBody",
                    new XElement(a + "bodyPr", new XAttribute("wrap", "square"), new XAttribute("lIns", 90000), new XAttribute("tIns", 45000), new XAttribute("rIns", 90000), new XAttribute("bIns", 45000), new XAttribute("anchor", "ctr"), new XElement(a + "noAutofit")),
                    new XElement(a + "lstStyle"),
                    new XElement(a + "p", new XElement(a + "pPr", new XAttribute("algn", "l"), new XElement(a + "lnSpc", new XElement(a + "spcPct", new XAttribute("val", 100000)))),
                        new XElement(a + "r", Rpr(Rules.TitlePoints(muc), Rules.TitleBold, "000000"), new XElement(a + "t", text)))));
        }

        XElement Rpr(double size, bool bold, string color)
        {
            XNamespace a = Ns.A;
            var r = new XElement(a + "rPr", new XAttribute("lang", "vi-VN"), new XAttribute("sz", (int)(size * 100)), new XAttribute("b", bold ? 1 : 0));
            if (color != null) r.Add(new XElement(a + "solidFill", new XElement(a + "srgbClr", new XAttribute("val", color))));
            r.Add(new XElement(a + "latin", new XAttribute("typeface", Tnr)), new XElement(a + "ea", new XAttribute("typeface", Tnr)), new XElement(a + "cs", new XAttribute("typeface", Tnr)));
            return r;
        }

        XElement OvalShape(string text, long y, long cy)
        {
            XNamespace a = Ns.A, p = Ns.P;
            var src = _all.Select(s => s.Doc.Descendants(Ns.P + "sp").FirstOrDefault(e => IsOval(e) && PrstOf(e) == "ellipse")).FirstOrDefault(e => e != null);
            XElement fill = src?.Element(p + "spPr")?.Elements().FirstOrDefault(e => e.Name == a + "solidFill");
            fill = fill != null ? new XElement(fill) : new XElement(a + "solidFill", new XElement(a + "schemeClr", new XAttribute("val", "bg1"), new XElement(a + "lumMod", new XAttribute("val", 50000))));
            return new XElement(p + "sp",
                new XElement(p + "nvSpPr", new XElement(p + "cNvPr", new XAttribute("id", 3), new XAttribute("name", "Nhan oval")), new XElement(p + "cNvSpPr"), new XElement(p + "nvPr")),
                new XElement(p + "spPr",
                    new XElement(a + "xfrm", new XElement(a + "off", new XAttribute("x", 127244), new XAttribute("y", y)), new XElement(a + "ext", new XAttribute("cx", 813602), new XAttribute("cy", cy))),
                    new XElement(a + "prstGeom", new XAttribute("prst", "ellipse"), new XElement(a + "avLst")), fill, new XElement(a + "ln", new XAttribute("w", 9525), new XElement(a + "noFill"))),
                new XElement(p + "txBody",
                    new XElement(a + "bodyPr", new XAttribute("wrap", "square"), new XAttribute("lIns", 0), new XAttribute("tIns", 45000), new XAttribute("rIns", 0), new XAttribute("bIns", 45000), new XAttribute("anchor", "ctr"), new XElement(a + "noAutofit")),
                    new XElement(a + "lstStyle"),
                    new XElement(a + "p", new XElement(a + "pPr", new XAttribute("algn", "ctr")),
                        new XElement(a + "r", Rpr(Rules.OvalSize, Rules.OvalBold, "FFFFFF"), new XElement(a + "t", text)))));
        }

        XElement VLine()
        {
            XNamespace a = Ns.A, p = Ns.P;
            long top = Cm(2.0), bottom = H - Cm(0.69);
            return new XElement(p + "cxnSp",
                new XElement(p + "nvCxnSpPr", new XElement(p + "cNvPr", new XAttribute("id", 4), new XAttribute("name", "Duong ke doc")), new XElement(p + "cNvCxnSpPr"), new XElement(p + "nvPr")),
                new XElement(p + "spPr",
                    new XElement(a + "xfrm", new XElement(a + "off", new XAttribute("x", 1066800), new XAttribute("y", top)), new XElement(a + "ext", new XAttribute("cx", 0), new XAttribute("cy", bottom - top))),
                    new XElement(a + "prstGeom", new XAttribute("prst", "line"), new XElement(a + "avLst")),
                    new XElement(a + "ln", new XAttribute("w", 28575), new XElement(a + "solidFill", new XElement(a + "srgbClr", new XAttribute("val", "FFC000"))), new XElement(a + "prstDash", new XAttribute("val", "sysDot")), new XElement(a + "round"))));
        }

        void AddShape(S s, XElement el)
        {
            int id = NextId(s.Doc);
            foreach (var c in el.DescendantsAndSelf().Where(e => e.Name.LocalName == "cNvPr")) c.SetAttributeValue("id", id++);
            Shape.SpTree(s.Doc).Add(el);
        }

        // ================================================================== Hiện trạng (mục 7)
        void FixStatus(S s, List<S> content)
        {
            _all = content;
            if (!s.Bare) return;
            // slide chỉ có ảnh phiếu QPN → thêm tiêu đề, nhãn, đường kẻ dọc, đặt ảnh QPN to bên phải như file A185
            var lay = ContentLayout(content);
            if (lay != null && lay != RelTarget(s.Part, "slideLayout")) SetLayout(s, lay);
            var pic = Shape.TopLevel(s.Doc).Where(x => x.Kind == "pic" && x.HasGeom).OrderByDescending(x => x.Area).FirstOrDefault();
            if (pic != null)
            {
                long x0 = Cm(3.5), y0 = Cm(2.0);
                long maxW = W - x0 - Cm(0.5), maxH = H - y0 - Cm(0.69);
                double sc = Math.Min((double)maxW / pic.Cx, (double)maxH / pic.Cy);
                pic.SetGeom(x0, y0, (long)(pic.Cx * sc), (long)(pic.Cy * sc));
            }
            long top = Cm(2.0), bottom = H - Cm(0.69);
            long oy = 2160000, ocy = 1054219;
            if (H != 5143500) oy = top + (bottom - top) / 2 - ocy / 2;
            AddShape(s, VLine());
            AddShape(s, OvalShape(LabelArr[2], oy, ocy));
            var t = TitleShape(TitleArr[2], 2);
            AddShape(s, t);
            s.Title = t;
            Res.Changes.Add("Slide " + s.Orig + " (phiếu QPN): thêm tiêu đề \"1. HIỆN TRẠNG\", nhãn oval, đường kẻ dọc; đặt ảnh QPN to bên phải.");
        }

        // ================================================================== Nguyên nhân (mục 8)
        static readonly Regex Marker = new Regex(@"^[\s\u00A0]*(?:[-–—•·*➢►▪■●○◦\u2022\uF0D8\uF0A7\uF0FC]+[\s\u00A0]*|\d{1,2}\s*[.)](?!\d)[\s\u00A0]*)");
        static readonly Regex MarkerOrSpace = new Regex(@"^[\s\u00A0]*(?:[-–—•·*➢►▪■●○◦\u2022\uF0D8\uF0A7\uF0FC]+[\s\u00A0]*|\d{1,2}\s*[.)](?!\d)[\s\u00A0]*)?");
        static readonly Regex PlusMarker = new Regex(@"^[\s\u00A0]*\+[\s\u00A0]*");

        static bool HasAutoBullet(XElement p)
        {
            var pPr = p.Element(Ns.A + "pPr");
            return pPr != null && (pPr.Element(Ns.A + "buChar") != null || pPr.Element(Ns.A + "buAutoNum") != null) && pPr.Element(Ns.A + "buNone") == null;
        }

        static readonly string[] PPrOrder = { "lnSpc", "spcBef", "spcAft", "buClrTx", "buClr", "buSzTx", "buSzPct", "buSzPts", "buFontTx", "buFont", "buNone", "buAutoNum", "buChar", "buBlip", "tabLst", "defRPr", "extLst" };

        static void PIns(XElement pPr, XElement child)
        {
            int idx = Array.IndexOf(PPrOrder, child.Name.LocalName);
            pPr.Elements(child.Name).Remove();
            var after = pPr.Elements().LastOrDefault(e => Array.IndexOf(PPrOrder, e.Name.LocalName) >= 0 && Array.IndexOf(PPrOrder, e.Name.LocalName) < idx);
            if (after != null) after.AddAfterSelf(child); else pPr.AddFirst(child);
        }

        /// <summary>Định dạng đoạn: lề, giãn dòng, bullet (null = bỏ bullet tự động; '\u00D8' = ➢ Wingdings).</summary>
        static void SetPara(XElement p, long marL, long indent, int? lnPct, bool zeroSpacing, char? wingdings)
        {
            var pPr = p.Element(Ns.A + "pPr");
            if (pPr == null) { pPr = new XElement(Ns.A + "pPr"); p.AddFirst(pPr); }
            pPr.SetAttributeValue("marL", marL);
            pPr.SetAttributeValue("indent", indent);
            pPr.Attribute("lvl")?.Remove();
            if (lnPct.HasValue) PIns(pPr, new XElement(Ns.A + "lnSpc", new XElement(Ns.A + "spcPct", new XAttribute("val", lnPct.Value))));
            if (zeroSpacing)
            {
                PIns(pPr, new XElement(Ns.A + "spcBef", new XElement(Ns.A + "spcPts", new XAttribute("val", 0))));
                PIns(pPr, new XElement(Ns.A + "spcAft", new XElement(Ns.A + "spcPts", new XAttribute("val", 0))));
            }
            foreach (var n in new[] { "buClrTx", "buClr", "buSzTx", "buSzPct", "buSzPts", "buFontTx", "buFont", "buNone", "buAutoNum", "buChar", "buBlip" }) pPr.Elements(Ns.A + n).Remove();
            if (wingdings.HasValue)
            {
                PIns(pPr, new XElement(Ns.A + "buFont", new XAttribute("typeface", "Wingdings"), new XAttribute("pitchFamily", 2), new XAttribute("charset", 2)));
                PIns(pPr, new XElement(Ns.A + "buChar", new XAttribute("char", wingdings.Value.ToString())));
            }
            else PIns(pPr, new XElement(Ns.A + "buNone"));
        }

        /// <summary>Tách đoạn có xuống dòng mềm (a:br) thành nhiều đoạn.</summary>
        static void SplitBreaks(XElement tx)
        {
            foreach (var p in tx.Elements(Ns.A + "p").Where(p => p.Elements(Ns.A + "br").Any()).ToList())
            {
                var pPr = p.Element(Ns.A + "pPr");
                var end = p.Element(Ns.A + "endParaRPr");
                var cur = new List<XElement>();
                var groups = new List<List<XElement>>();
                foreach (var e in p.Elements().Where(e => e.Name != Ns.A + "pPr" && e.Name != Ns.A + "endParaRPr"))
                {
                    if (e.Name == Ns.A + "br") { groups.Add(cur); cur = new List<XElement>(); }
                    else cur.Add(e);
                }
                groups.Add(cur);
                foreach (var g in groups)
                {
                    var np = new XElement(Ns.A + "p");
                    if (pPr != null) np.Add(new XElement(pPr));
                    foreach (var e in g) np.Add(new XElement(e));
                    if (end != null) np.Add(new XElement(end));
                    p.AddBeforeSelf(np);
                }
                p.Remove();
            }
        }

        static List<XElement> Runs(XElement p) => p.Elements(Ns.A + "r").ToList();

        /// <summary>Bỏ ký tự đầu dòng gõ tay (theo regex) ở đầu đoạn, xuyên qua nhiều run.</summary>
        static void StripLeading(XElement p, Regex rx)
        {
            var text = string.Concat(Runs(p).Select(r => (string)r.Element(Ns.A + "t") ?? ""));
            var m = rx.Match(text);
            if (!m.Success || m.Length == 0) return;
            int cut = m.Length;
            foreach (var r in Runs(p))
            {
                if (cut <= 0) break;
                var t = r.Element(Ns.A + "t");
                if (t == null) continue;
                if (t.Value.Length <= cut) { cut -= t.Value.Length; r.Remove(); }
                else { t.Value = t.Value.Substring(cut); cut = 0; }
            }
        }

        static void Prepend(XElement p, string prefix)
        {
            var r = Runs(p).FirstOrDefault();
            if (r == null)
            {
                var tpl = RunTemplate(p);
                var nr = RunProps.Run(tpl, prefix);
                var pPr = p.Element(Ns.A + "pPr");
                if (pPr != null) pPr.AddAfterSelf(nr); else p.AddFirst(nr);
                return;
            }
            var t = r.Element(Ns.A + "t");
            t.Value = prefix + t.Value;
            t.SetAttributeValue(XNamespace.Xml + "space", "preserve");
        }

        /// <summary>Cắt run tại vị trí ký tự (đếm trong đoạn) để định dạng riêng phần trước/sau.</summary>
        static void SplitAt(XElement p, int pos)
        {
            int acc = 0;
            foreach (var r in Runs(p))
            {
                var t = r.Element(Ns.A + "t");
                if (t == null) continue;
                int len = t.Value.Length;
                if (pos > acc && pos < acc + len)
                {
                    var right = new XElement(r);
                    right.Element(Ns.A + "t").Value = t.Value.Substring(pos - acc);
                    right.Element(Ns.A + "t").SetAttributeValue(XNamespace.Xml + "space", "preserve");
                    t.Value = t.Value.Substring(0, pos - acc);
                    t.SetAttributeValue(XNamespace.Xml + "space", "preserve");
                    r.AddAfterSelf(right);
                    return;
                }
                acc += len;
            }
        }

        static void SetBold(IEnumerable<XElement> runs, bool b)
        {
            foreach (var r in runs)
            {
                var rPr = r.Element(Ns.A + "rPr");
                if (rPr == null) { rPr = new XElement(Ns.A + "rPr", new XAttribute("lang", "vi-VN")); r.AddFirst(rPr); }
                rPr.SetAttributeValue("b", b ? "1" : "0");
            }
        }

        XElement EmptyPara(XElement like)
        {
            var p = new XElement(Ns.A + "p");
            var tpl = RunTemplate(like);
            tpl.Name = Ns.A + "endParaRPr";
            SetPara(p, 0, 0, Rules.LineSpacingPct, false, null);
            p.Add(tpl);
            return p;
        }

        static readonly Regex CauseHead = new Regex(@"^\W*nguyên\s+nhân\b", RegexOptions.IgnoreCase);

        /// <summary>Đầu mục Nguyên nhân mọi biến thể ("- Vấn đề trong sản xuất:", "Nguyên nhân trong kiểm tra:", đánh số…) → đầu mục chuẩn trong quy-tac.json.</summary>
        string HeadingKind(string t)
        {
            var s = Txt.Norm(t).Trim();
            s = Marker.Replace(s, "");
            s = PlusMarker.Replace(s, "");
            if (s.Length == 0 || s.Length > 60) return null;
            if (!s.TrimEnd().EndsWith(":") && s.Length > 40) return null;
            var l = s.ToLowerInvariant();
            bool leak = Rules.LeakKeywords.Any(k => l.Contains(k.ToLowerInvariant()));
            bool cause = Rules.CauseKeywords.Any(k => l.Contains(k.ToLowerInvariant()));
            if (!leak && !cause) return null;
            if (!CauseHead.IsMatch(s) && !l.Contains("vấn đề") && !l.Contains("sản xuất") && !leak) return null;
            return leak ? Rules.LeakHeading : Rules.CauseHeading;
        }

        static bool MatchesQpnDefect(string label, QpnData q)
        {
            if (q == null || !q.LoiFromQpn || string.IsNullOrWhiteSpace(q.Loi)) return false;
            var names = q.Loi.Split(',').Select(x => Txt.Norm(x).Trim()).Where(x => x.Length > 0).ToList();
            var labels = label.Split(',').Select(x => Txt.Norm(x).Trim()).Where(x => x.Length > 0).ToList();
            return labels.Count > 0 && labels.All(x => names.Any(n => Regex.IsMatch(n, @"^" + Regex.Escape(x) + @"(?:\s|$)", RegexOptions.IgnoreCase)));
        }

        List<string> FixCause(S s, QpnData q)
        {
            var defects = new List<string>();
            // xóa ảnh lỗi nhỏ (ảnh lỗi đã có trên phiếu QPN)
            int pics = 0;
            foreach (var pic in Shape.TopLevel(s.Doc).Where(x => (x.Kind == "pic") && x.HasGeom && x.Area < 0.10 * W * H).ToList()) { pic.El.Remove(); pics++; }
            if (pics > 0) Res.Changes.Add("Slide Nguyên nhân: xóa " + pics + " ảnh lỗi nhỏ (ảnh lỗi đã có trên phiếu QPN).");
            var body = BodyOf(s);
            if (body == null) return defects;
            var tx = body.El.Element(Ns.P + "txBody");
            // xuống dòng mềm giữa câu → nối liền
            foreach (var br in tx.Descendants(Ns.A + "br").ToList())
            {
                var rPr = br.Element(Ns.A + "rPr");
                br.ReplaceWith(new XElement(Ns.A + "r", rPr != null ? new XElement(rPr) : new XElement(Ns.A + "rPr", new XAttribute("lang", "vi-VN")), new XElement(Ns.A + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), " ")));
            }
            var paras = tx.Elements(Ns.A + "p").ToList();
            var outParas = new List<XElement>();
            XElement cur = null; string heading = null; bool anyHeading = false;
            foreach (var p in paras)
            {
                var text = Txt.Norm(PText(p));
                if (text.Trim().Length == 0) { cur = null; continue; }
                var hk = HeadingKind(text);
                if (hk != null)
                {
                    var h = new XElement(Ns.A + "p");
                    if (p.Element(Ns.A + "pPr") != null) h.Add(new XElement(p.Element(Ns.A + "pPr")));
                    var tpl = RunTemplate(p); tpl.SetAttributeValue("b", "1");
                    h.Add(RunProps.Run(tpl, hk));
                    SetPara(h, 171450, -171450, Rules.LineSpacingPct, false, '\u00D8');
                    if (anyHeading) outParas.Add(EmptyPara(p));
                    outParas.Add(h);
                    heading = hk; anyHeading = true; cur = null;
                    continue;
                }
                bool newPoint = cur == null || HasAutoBullet(p) || Marker.IsMatch(text) && Marker.Match(text).Length > 0 || PlusMarker.IsMatch(text) || Regex.IsMatch(text.TrimStart(), @"^Lỗi\b", RegexOptions.IgnoreCase);
                if (newPoint)
                {
                    cur = new XElement(p);
                    outParas.Add(cur);
                    cur.SetAttributeValue("heading", heading ?? "");
                }
                else
                {
                    // nối đoạn bị ngắt giữa câu
                    var prevText = PText(cur);
                    bool needSpace = prevText.Length > 0 && !char.IsWhiteSpace(prevText[prevText.Length - 1]) && !char.IsWhiteSpace(text[0]);
                    var runs = Runs(p).Select(r => new XElement(r)).ToList();
                    if (needSpace && runs.Count > 0) { var t0 = runs[0].Element(Ns.A + "t"); t0.Value = " " + t0.Value; t0.SetAttributeValue(XNamespace.Xml + "space", "preserve"); }
                    var end = cur.Element(Ns.A + "endParaRPr");
                    if (end != null) end.AddBeforeSelf(runs); else cur.Add(runs);
                }
            }
            foreach (var p in outParas.Where(x => x.Attribute("heading") != null))
            {
                var hd = (string)p.Attribute("heading"); p.Attribute("heading").Remove();
                var text = Txt.Norm(PText(p));
                bool plus = PlusMarker.IsMatch(text);
                if (plus)
                {
                    StripLeading(p, PlusMarker); Prepend(p, "+ "); SetBold(Runs(p), false);
                }
                else
                {
                    StripLeading(p, Marker); Prepend(p, "- ");
                    var t2 = PText(p);
                    int colon = t2.IndexOf(':');
                    var name = colon > 2 ? t2.Substring(2, colon - 2).Trim() : null;
                    if (name != null && colon <= 60 && name.Split(' ').Length <= 8 && !Regex.IsMatch(name, @"[.;!?]"))
                    {
                        SplitAt(p, colon + 1);
                        int acc = 0;
                        bool boldName = MatchesQpnDefect(name, q);
                        foreach (var r in Runs(p))
                        {
                            var len = ((string)r.Element(Ns.A + "t") ?? "").Length;
                            SetBold(new[] { r }, boldName && acc < colon + 1);
                            acc += len;
                        }
                        if (hd != Rules.LeakHeading && Regex.IsMatch(name, @"^Lỗi\b", RegexOptions.IgnoreCase))
                            defects.Add(Regex.Replace(name, @"^(?i)lỗi\s+", "").Trim());
                    }
                    else SetBold(Runs(p), false);
                }
                SetPara(p, 0, 0, Rules.LineSpacingPct, false, null);
                foreach (var r in Runs(p)) r.Element(Ns.A + "rPr")?.SetAttributeValue("sz", Rules.Sz(Rules.BodyPoints(s.Muc)));
            }
            foreach (var p in paras) p.Remove();
            var anchor = tx.Elements().LastOrDefault(e => e.Name == Ns.A + "bodyPr" || e.Name == Ns.A + "lstStyle");
            if (outParas.Count == 0) outParas.Add(EmptyPara(paras.FirstOrDefault()));
            if (anchor != null) anchor.AddAfterSelf(outParas); else tx.AddFirst(outParas);
            // chữ xuống dòng theo từ, khung không đè lên đường kẻ dọc
            var bodyPr = tx.Element(Ns.A + "bodyPr");
            if (bodyPr != null) bodyPr.SetAttributeValue("wrap", "square");
            Res.Changes.Add("Slide Nguyên nhân: đầu mục ➢ đậm (\"Nguyên nhân:\" / \"Nguyên nhân lọt lỗi:\"), " + (q?.LoiFromQpn == true ? "tên lỗi khớp QPN đậm" : "chưa có tên lỗi QPN xác nhận nên không bôi đậm nhãn lỗi") + ", nối đoạn bị ngắt, giãn dòng 1,5.");
            if (!anyHeading) Res.Warnings.Add("Slide Nguyên nhân: không thấy đầu mục \"Nguyên nhân trong sản xuất / kiểm tra\" — chỉ sửa gạch đầu dòng.");
            return defects;
        }

        // ================================================================== Xử lí tạm thời (mục 9) + Đối sách kiểm soát (mục 11)
        void DashList(S s, bool zeroSpacing, string what)
        {
            var body = BodyOf(s);
            if (body == null) return;
            var tx = body.El.Element(Ns.P + "txBody");
            SplitBreaks(tx);
            foreach (var p in tx.Elements(Ns.A + "p"))
            {
                var text = Txt.Norm(PText(p));
                if (text.Trim().Length == 0) continue;
                if (PlusMarker.IsMatch(text)) { StripLeading(p, PlusMarker); Prepend(p, "+ "); }
                else { StripLeading(p, MarkerOrSpace); Prepend(p, "- "); }
                SetPara(p, 0, 0, Rules.LineSpacingPct, zeroSpacing, null);
            }
            Res.Changes.Add("Slide " + what + ": mỗi ý 1 dòng \"- \" gõ tay, bỏ bullet tự động, giãn dòng 1,5 (giữ nguyên chữ).");
        }

        void FixTemp(S s) => DashList(s, false, "Xử lí tạm thời");
        void FixControl(S s) => DashList(s, true, "Đối sách kiểm soát");

        // ================================================================== Đối sách cải tiến (mục 10)
        static readonly Regex TsRx = new Regex(@"^[\s\u00A0\-+•*·–]*(trước|sau)((?:\s+cải\s+tiến)?)\s*[:：]", RegexOptions.IgnoreCase);
        static readonly Regex HeaderRx = new Regex(@"^\W*(\d+\s*[.)]\s*)?lỗi\b|áp\s*dụng\s*cải\s*tiến", RegexOptions.IgnoreCase);
        static readonly Regex CdRx = new Regex(@"công\s*đoạn\s*[:\-]?\s*([^,()\n]*?)\s*(?=[,()]|$)", RegexOptions.IgnoreCase);

        void FixImprove(S s, string loi, bool header)
        {
            var body = BodyOf(s);
            if (header && loi == null) Res.Warnings.Add("Slide Đối sách cải tiến: không đọc được tên lỗi (QPN/Nguyên nhân/bìa) nên chưa thêm dòng \"Lỗi ... (Áp dụng cải tiến ...)\" — anh tự ghi.");
            if (header && body != null && loi != null)
            {
                var tx = body.El.Element(Ns.P + "txBody");
                var paras = tx.Elements(Ns.A + "p").ToList();
                var nonEmpty = paras.Where(p => PText(p).Trim().Length > 0).Take(2).ToList();
                var old = nonEmpty.FirstOrDefault(p => HeaderRx.IsMatch(Txt.Norm(PText(p))) && !TsRx.IsMatch(Txt.Norm(PText(p))));
                string cd = "";
                if (old != null) { var m = CdRx.Match(Txt.Norm(PText(old))); if (m.Success) cd = m.Groups[1].Value.Trim(); }
                var line = QuyTac.Fill(Rules.ImproveHeader, null, Rules.CleanDefect(loi), null, null, Today.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), cd);
                var like = old ?? nonEmpty.FirstOrDefault() ?? paras.FirstOrDefault();
                var np = new XElement(Ns.A + "p");
                if (like?.Element(Ns.A + "pPr") != null) np.Add(new XElement(like.Element(Ns.A + "pPr")));
                var tpl = RunTemplate(like);
                tpl.SetAttributeValue("b", "1"); tpl.SetAttributeValue("sz", Rules.Sz(Rules.BodyPoints(s.Muc)));
                tpl.Attribute("u")?.Remove(); tpl.Attribute("i")?.Remove();
                RunProps.SetColor(tpl, "000000");
                np.Add(RunProps.Run(tpl, line));
                var lnPct = (int?)like?.Element(Ns.A + "pPr")?.Element(Ns.A + "lnSpc")?.Element(Ns.A + "spcPct")?.Attribute("val");
                SetPara(np, 171450, -171450, lnPct, false, '\u00D8');
                if (old != null) { old.AddBeforeSelf(np); old.Remove(); }
                else if (like != null) like.AddBeforeSelf(np);
                else tx.Add(np);
                Res.Changes.Add("Slide Đối sách cải tiến: dòng đầu \"➢ " + line + "\"" + (old != null ? " (thay \"" + Short(PText(old)) + "\")" : ""));
                if (cd.Length == 0) Res.Warnings.Add("Slide Đối sách cải tiến: file chưa ghi công đoạn — để trống sau \"Công đoạn\" cho anh tự ghi.");
            }
            else if (header && body == null) Res.Warnings.Add("Slide Đối sách cải tiến: không có khung chữ để thêm dòng \"Lỗi … (Áp dụng cải tiến …)\".");

            // đoạn có Trước/Sau → form "- nội dung / + Trước: / + Sau:"
            int groups = 0;
            foreach (var sp in s.Doc.Descendants(Ns.P + "sp").Where(e => IsTxBody(e) && e != s.Title && !IsOval(e) && !IsTag(e)).ToList())
            {
                var paras = sp.Element(Ns.P + "txBody").Elements(Ns.A + "p").ToList();
                for (int i = 0; i < paras.Count; i++)
                {
                    var t = Txt.Norm(PText(paras[i]));
                    var m = TsRx.Match(t);
                    if (!m.Success) continue;
                    // đoạn nội dung ngay trên nhóm Trước/Sau
                    if (i == 0 || !TsRx.IsMatch(Txt.Norm(PText(paras[i - 1]))))
                    {
                        int k = i - 1;
                        while (k >= 0 && PText(paras[k]).Trim().Length == 0) k--;
                        if (k >= 0 && !HeaderRx.IsMatch(Txt.Norm(PText(paras[k]))))
                        {
                            var c = paras[k];
                            StripLeading(c, Marker); StripLeading(c, PlusMarker); Prepend(c, "- ");
                            SetBold(Runs(c), false);
                            SetPara(c, 0, 0, null, false, null);
                            groups++;
                        }
                    }
                    RebuildTs(paras[i], m);
                }
            }
            if (groups > 0) Res.Changes.Add("Slide Đối sách cải tiến: " + groups + " đoạn Trước/Sau sửa theo form \"- nội dung / + Trước: / + Sau:\" (chữ Trước đỏ, Sau xanh).");

            // nhãn Trước/Sau cải tiến trên ảnh
            foreach (var sp in s.Doc.Descendants(Ns.P + "sp").Where(IsTag))
            {
                bool before = Txt.Norm(Shape.TextOf(sp)).Trim().ToLowerInvariant().StartsWith("trước");
                foreach (var r in sp.Descendants(Ns.A + "r"))
                {
                    var rPr = r.Element(Ns.A + "rPr");
                    if (rPr == null) { rPr = new XElement(Ns.A + "rPr", new XAttribute("lang", "vi-VN")); r.AddFirst(rPr); }
                    rPr.SetAttributeValue("sz", Rules.Sz(Rules.TagSize));
                    if (before || !IsBlue(rPr)) RunProps.SetColor(rPr, before ? Red : Blue);
                }
                foreach (var e in sp.Descendants(Ns.A + "endParaRPr")) e.SetAttributeValue("sz", Rules.Sz(Rules.TagSize));
            }
            FixArrow(s);
        }

        // giữ màu xanh sẵn có (vd 0070C0) — quy tắc chỉ yêu cầu "chữ xanh"
        static bool IsBlue(XElement rPr)
        {
            var v = (string)rPr.Element(Ns.A + "solidFill")?.Element(Ns.A + "srgbClr")?.Attribute("val");
            if (v == null || v.Length != 6) return false;
            int r = Convert.ToInt32(v.Substring(0, 2), 16), g = Convert.ToInt32(v.Substring(2, 2), 16), b = Convert.ToInt32(v.Substring(4, 2), 16);
            return b >= 0xA0 && r <= 0x40 && g <= 0x90;
        }

        void RebuildTs(XElement p, Match m)
        {
            var text = Txt.Norm(PText(p));
            var word = m.Groups[1].Value;
            word = char.ToUpperInvariant(word[0]) + word.Substring(1).ToLowerInvariant();
            var label = word + (m.Groups[2].Value.Length > 0 ? " " + Regex.Replace(m.Groups[2].Value.Trim(), @"\s+", " ") : "") + ":";
            var tpl = RunTemplate(p);
            tpl.SetAttributeValue("b", "0"); tpl.Attribute("i")?.Remove(); tpl.Attribute("u")?.Remove();
            RunProps.SetColor(tpl, null);
            var colored = new XElement(tpl); RunProps.SetColor(colored, word.StartsWith("T") ? Red : Blue);
            // giữ nguyên các run phần nội dung phía sau (font/ký tự đặc biệt không bị mất), chỉ cắt phần dấu + nhãn ở đầu
            int cut = m.Length;
            var rest = new List<XElement>();
            foreach (var e in p.Elements().Where(e => e.Name == Ns.A + "r" || e.Name == Ns.A + "br" || e.Name == Ns.A + "fld").ToList())
            {
                if (cut <= 0) { rest.Add(new XElement(e)); continue; }
                if (e.Name == Ns.A + "br") { cut--; continue; }
                var t = e.Element(Ns.A + "t");
                var v = t?.Value ?? "";
                if (v.Length <= cut) { cut -= v.Length; continue; }
                var c = new XElement(e);
                c.Element(Ns.A + "t").Value = v.Substring(cut);
                c.Element(Ns.A + "t").SetAttributeValue(XNamespace.Xml + "space", "preserve");
                rest.Add(c); cut = 0;
            }
            // bỏ khoảng trắng thừa đầu nội dung, chèn đúng 1 dấu cách sau nhãn
            while (rest.Count > 0 && rest[0].Name == Ns.A + "r")
            {
                var t = rest[0].Element(Ns.A + "t");
                var v = (t?.Value ?? "").TrimStart(' ', '\u00A0');
                if (v.Length == 0) { rest.RemoveAt(0); continue; }
                t.Value = " " + v;
                t.SetAttributeValue(XNamespace.Xml + "space", "preserve");
                break;
            }
            foreach (var e in p.Elements().Where(e => e.Name == Ns.A + "r" || e.Name == Ns.A + "br" || e.Name == Ns.A + "fld").ToList()) e.Remove();
            var runs = new List<XElement> { RunProps.Run(tpl, "+ "), RunProps.Run(colored, label) };
            runs.AddRange(rest);
            var end = p.Element(Ns.A + "endParaRPr");
            if (end != null) end.AddBeforeSelf(runs); else p.Add(runs);
            SetPara(p, 0, 0, null, false, null);
        }

        // ================================================================== mũi tên Trước → Sau (mục 10, Gia 11/12)
        sealed class ArrowHit
        {
            public XElement El; public long X, Y, Cx, Cy;
            public double Ox, Oy, Sx, Sy, ChOx, ChOy; // biến đổi tọa độ nhóm → slide
            public void Set(long x, long y, long cx, long cy)
            {
                var xf = El.Element(Ns.P + "spPr")?.Element(Ns.A + "xfrm");
                if (xf == null) return;
                xf.Element(Ns.A + "off").SetAttributeValue("x", (long)Math.Round(ChOx + (x - Ox) / Sx));
                xf.Element(Ns.A + "off").SetAttributeValue("y", (long)Math.Round(ChOy + (y - Oy) / Sy));
                xf.Element(Ns.A + "ext").SetAttributeValue("cx", (long)Math.Round(cx / Sx));
                xf.Element(Ns.A + "ext").SetAttributeValue("cy", (long)Math.Round(cy / Sy));
                X = x; Y = y; Cx = cx; Cy = cy;
            }
        }

        void CollectArrows(XElement parent, double ox, double oy, double sx, double sy, double chox, double choy, List<ArrowHit> outp)
        {
            foreach (var e in parent.Elements())
            {
                if (e.Name == Ns.P + "grpSp")
                {
                    var xf = e.Element(Ns.P + "grpSpPr")?.Element(Ns.A + "xfrm");
                    if (xf == null) continue;
                    long gx = (long)xf.Element(Ns.A + "off").Attribute("x"), gy = (long)xf.Element(Ns.A + "off").Attribute("y");
                    long gcx = (long)xf.Element(Ns.A + "ext").Attribute("cx"), gcy = (long)xf.Element(Ns.A + "ext").Attribute("cy");
                    long chx = (long)xf.Element(Ns.A + "chOff").Attribute("x"), chy = (long)xf.Element(Ns.A + "chOff").Attribute("y");
                    long chcx = Math.Max(1, (long)xf.Element(Ns.A + "chExt").Attribute("cx")), chcy = Math.Max(1, (long)xf.Element(Ns.A + "chExt").Attribute("cy"));
                    double nsx = sx * gcx / chcx, nsy = sy * gcy / chcy;
                    double nox = ox + (gx - chox) * sx, noy = oy + (gy - choy) * sy;
                    CollectArrows(e, nox, noy, nsx, nsy, chx, chy, outp);
                }
                else if (e.Name == Ns.P + "sp" || e.Name == Ns.P + "cxnSp")
                {
                    var prst = PrstOf(e);
                    if (prst.IndexOf("arrow", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    if (Shape.TextOf(e).Trim().Length > 0) continue;
                    var sh = Shape.From(e);
                    if (!sh.HasGeom || sh.Cx <= 0 || sh.Cy <= 0) continue;
                    outp.Add(new ArrowHit
                    {
                        El = e, Ox = ox, Oy = oy, Sx = sx, Sy = sy, ChOx = chox, ChOy = choy,
                        X = (long)Math.Round(ox + (sh.X - chox) * sx), Y = (long)Math.Round(oy + (sh.Y - choy) * sy),
                        Cx = (long)Math.Round(sh.Cx * sx), Cy = (long)Math.Round(sh.Cy * sy),
                    });
                }
            }
        }

        List<Shape> PhotoShapes(S s) => Shape.TopLevel(s.Doc)
            .Where(x => x.HasGeom && (x.Kind == "pic" || (x.Kind == "grpSp" && x.El.Descendants(Ns.P + "pic").Any())))
            .ToList();

        /// <summary>Mũi tên giữa ảnh Trước và Sau: phóng to (giữ tâm, không đè ảnh) + đổi xanh giống chữ "Sau:".</summary>
        void FixArrow(S s)
        {
            var arrows = new List<ArrowHit>();
            var tree = Shape.SpTree(s.Doc);
            if (tree == null) return;
            CollectArrows(tree, 0, 0, 1, 1, 0, 0, arrows);
            if (arrows.Count == 0) return;
            var photos = PhotoShapes(s);
            int done = 0;
            foreach (var a in arrows)
            {
                long cxm = a.X + a.Cx / 2, cym = a.Y + a.Cy / 2;
                var left = photos.Where(ph => ph.Right <= cxm + Cm(0.5) && ph.Y < cym + Cm(2) && ph.Bottom > cym - Cm(2)).ToList();
                var right = photos.Where(ph => ph.X >= cxm - Cm(0.5) && ph.Y < cym + Cm(2) && ph.Bottom > cym - Cm(2)).ToList();
                if (left.Count == 0 || right.Count == 0) continue; // không nằm giữa 2 ảnh → không đụng
                long gapL = left.Max(ph => ph.Right), gapR = right.Min(ph => ph.X);
                double maxCx = Rules.ArrowMaxWidthCm > 0 ? Cm(Rules.ArrowMaxWidthCm) : double.MaxValue;
                if (gapR > gapL) maxCx = Math.Min(maxCx, (gapR - gapL) * 0.96);
                double newCx = Math.Min(a.Cx * Math.Max(1.0, Rules.ArrowEnlarge), maxCx);
                if (newCx < a.Cx) newCx = a.Cx; // không bao giờ thu nhỏ mũi tên
                double k = newCx / a.Cx;
                if (Rules.ArrowMaxHeightCm > 0) k = Math.Min(k, Cm(Rules.ArrowMaxHeightCm) / (double)a.Cy);
                if (k < 1) k = 1;
                newCx = a.Cx * k;
                double newCy = Math.Min(a.Cy * k, H * 0.55);
                long nx = Math.Max(0, Math.Min(W - (long)newCx, cxm - (long)(newCx / 2)));
                long ny = Math.Max(0, Math.Min(H - (long)newCy, cym - (long)(newCy / 2)));
                a.Set(nx, ny, (long)newCx, (long)newCy);
                RecolorShape(a.El, Rules.ArrowColor);
                done++;
            }
            if (done > 0) Res.Changes.Add("Slide Đối sách cải tiến: phóng to " + done + " mũi tên giữa ảnh Trước/Sau (giữ tâm, không đè ảnh) và đổi sang màu xanh " + Rules.ArrowColor + " giống chữ \"Sau:\".");
        }

        static void RecolorShape(XElement sp, string hex)
        {
            var spPr = sp.Element(Ns.P + "spPr");
            if (spPr == null) return;
            string[] fills = { "noFill", "solidFill", "gradFill", "blipFill", "pattFill", "grpFill" };
            foreach (var f in spPr.Elements().Where(e => fills.Contains(e.Name.LocalName)).ToList()) f.Remove();
            var fill = new XElement(Ns.A + "solidFill", new XElement(Ns.A + "srgbClr", new XAttribute("val", hex)));
            var geom = spPr.Element(Ns.A + "prstGeom") ?? spPr.Element(Ns.A + "custGeom") ?? spPr.Element(Ns.A + "xfrm");
            if (geom != null) geom.AddAfterSelf(fill); else spPr.AddFirst(fill);
            var ln = spPr.Element(Ns.A + "ln");
            if (ln == null) { ln = new XElement(Ns.A + "ln", new XAttribute("w", 12700)); fill.AddAfterSelf(ln); }
            foreach (var f in ln.Elements().Where(e => fills.Contains(e.Name.LocalName)).ToList()) f.Remove();
            ln.AddFirst(new XElement(Ns.A + "solidFill", new XElement(Ns.A + "srgbClr", new XAttribute("val", hex))));
        }

        // ================================================================== chữ bị ảnh đè → thu nhỏ cả ảnh lẫn chữ (Gia chốt 11/12)
        sealed class ParaM { public double Height; public double TextWidth; public bool Blank; public int Lines = 1; public double LineHeight; public double LastLineWidth; }

        sealed class ImageHit { public Shape Top; public long X, Y, Cx, Cy; }

        /// <summary>Ảnh thật trên slide (kể cả ảnh trong nhóm, đổi tọa độ về slide). Top = shape ngoài cùng để thu nhỏ.</summary>
        List<ImageHit> CollectImages(S s, XElement bodyEl)
        {
            var outp = new List<ImageHit>();
            foreach (var top in Shape.TopLevel(s.Doc).Where(x => x.HasGeom && x.El != bodyEl))
            {
                if (top.Kind == "pic" || top.Kind == "graphicFrame")
                {
                    if (top.Cx >= Cm(1.0) && top.Cy >= Cm(0.8) && top.Area < 0.7 * W * H)
                        outp.Add(new ImageHit { Top = top, X = top.X, Y = top.Y, Cx = top.Cx, Cy = top.Cy });
                }
                else if (top.Kind == "grpSp")
                {
                    var xf = top.El.Element(Ns.P + "grpSpPr")?.Element(Ns.A + "xfrm");
                    if (xf == null) continue;
                    long chx = (long)xf.Element(Ns.A + "chOff").Attribute("x"), chy = (long)xf.Element(Ns.A + "chOff").Attribute("y");
                    long chcx = Math.Max(1, (long)xf.Element(Ns.A + "chExt").Attribute("cx")), chcy = Math.Max(1, (long)xf.Element(Ns.A + "chExt").Attribute("cy"));
                    CollectPics(top.El, top, top.X, top.Y, (double)top.Cx / chcx, (double)top.Cy / chcy, chx, chy, outp);
                }
            }
            return outp;
        }

        void CollectPics(XElement parent, Shape top, double ox, double oy, double sx, double sy, double chox, double choy, List<ImageHit> outp)
        {
            foreach (var e in parent.Elements())
            {
                if (e.Name == Ns.P + "grpSp")
                {
                    var xf = e.Element(Ns.P + "grpSpPr")?.Element(Ns.A + "xfrm");
                    if (xf == null) continue;
                    long gx = (long)xf.Element(Ns.A + "off").Attribute("x"), gy = (long)xf.Element(Ns.A + "off").Attribute("y");
                    long gcx = (long)xf.Element(Ns.A + "ext").Attribute("cx"), gcy = (long)xf.Element(Ns.A + "ext").Attribute("cy");
                    long chx = (long)xf.Element(Ns.A + "chOff").Attribute("x"), chy = (long)xf.Element(Ns.A + "chOff").Attribute("y");
                    long chcx = Math.Max(1, (long)xf.Element(Ns.A + "chExt").Attribute("cx")), chcy = Math.Max(1, (long)xf.Element(Ns.A + "chExt").Attribute("cy"));
                    CollectPics(e, top, ox + (gx - chox) * sx, oy + (gy - choy) * sy, sx * gcx / chcx, sy * gcy / chcy, chx, chy, outp);
                }
                else if (e.Name == Ns.P + "pic")
                {
                    var sh = Shape.From(e);
                    if (!sh.HasGeom) continue;
                    long x = (long)Math.Round(ox + (sh.X - chox) * sx), y = (long)Math.Round(oy + (sh.Y - choy) * sy);
                    long cx = (long)Math.Round(sh.Cx * sx), cy = (long)Math.Round(sh.Cy * sy);
                    if (cx >= Cm(1.0) && cy >= Cm(0.8) && (double)cx * cy < 0.7 * W * H)
                        outp.Add(new ImageHit { Top = top, X = x, Y = y, Cx = cx, Cy = cy });
                }
            }
        }

        void FitCovered(S s)
        {
            if (!Rules.ShrinkWhenCovered || s.Placeholder || s.Muc < 3) return;
            bool full = Rules.ShrinkFullCheckMuc.Contains(s.Muc);
            bool overflowOnly = Rules.ShrinkOverflowOnlyMuc.Contains(s.Muc);
            if (!full && !overflowOnly) return;
            var body = BodyOf(s);
            if (body == null || IsCaption(body.El, s)) return;
            var tx = body.El.Element(Ns.P + "txBody");
            if (tx == null) return;
            var bodyPr = tx.Element(Ns.A + "bodyPr");
            long lIns = AttrL(bodyPr, "lIns", 91440), rIns = AttrL(bodyPr, "rIns", 91440), tIns = AttrL(bodyPr, "tIns", 45720);
            double usableW = Math.Max(Cm(3), body.Cx - lIns - rIns);
            var paras = new List<ParaM>();
            foreach (var p in tx.Elements(Ns.A + "p"))
            {
                var text = Regex.Replace(Txt.Norm(PText(p)).Replace('\v', ' '), @"\s+", " ").Trim();
                double fontPt = p.Descendants(Ns.A + "rPr").Select(r => (int?)r.Attribute("sz")).Where(z => z.HasValue).Select(z => z.Value / 100.0).DefaultIfEmpty(0).Max();
                if (fontPt <= 0) fontPt = ((int?)p.Element(Ns.A + "endParaRPr")?.Attribute("sz") ?? Rules.Sz(Rules.BodyPoints(s.Muc))) / 100.0;
                var pPr = p.Element(Ns.A + "pPr");
                double spacing = 1.0; double? absLinePt = null;
                var lnSpc = pPr?.Element(Ns.A + "lnSpc");
                if (lnSpc?.Element(Ns.A + "spcPct") != null) spacing = (int)lnSpc.Element(Ns.A + "spcPct").Attribute("val") / 100000.0;
                else if (lnSpc?.Element(Ns.A + "spcPts") != null) absLinePt = (int)lnSpc.Element(Ns.A + "spcPts").Attribute("val") / 100.0;
                double linePt = absLinePt ?? fontPt * 1.15 * spacing;
                bool bold = p.Descendants(Ns.A + "rPr").Any(r => (string)r.Attribute("b") == "1");
                double charW = fontPt * 12700 * (bold ? 0.47 : 0.43);
                int lines = text.Length == 0 ? 1 : Math.Max(1, (int)Math.Ceiling(text.Length * charW / usableW));
                double spc = ((int?)pPr?.Element(Ns.A + "spcBef")?.Element(Ns.A + "spcPts")?.Attribute("val") ?? 0) / 100.0
                           + ((int?)pPr?.Element(Ns.A + "spcAft")?.Element(Ns.A + "spcPts")?.Attribute("val") ?? 0) / 100.0;
                paras.Add(new ParaM
                {
                    Blank = text.Length == 0,
                    Height = (lines * linePt + spc) * 12700,
                    TextWidth = lines > 1 ? usableW : text.Length * charW,
                    Lines = lines,
                    LineHeight = linePt * 12700,
                    LastLineWidth = text.Length == 0 ? 0 : Math.Max(charW * 4, text.Length * charW - (lines - 1) * usableW),
                });
            }
            if (paras.All(x => x.Blank)) return;
            var images = CollectImages(s, body.El);
            if (full && images.Count == 0) full = false; // không có ảnh thì chỉ còn tràn đáy

            bool Bad(double r)
            {
                double top = body.Y + tIns;
                foreach (var pm in paras)
                {
                    // đoạn trống đệm giữ nguyên chiều cao (không thu) để chữ dưới hàng ảnh không trồi lên đè ảnh
                    double h = pm.Blank ? pm.Height : pm.Height * r;
                    if (!pm.Blank)
                    {
                        if (top + h > H - Cm(0.25)) return true; // chữ tràn đáy slide
                        if (full)
                        {
                            double tx0 = body.X + lIns;
                            for (int li = 0; li < pm.Lines; li++)
                            {
                                double lw = li < pm.Lines - 1 ? usableW : Math.Min(usableW, pm.LastLineWidth * r);
                                double lt = top + li * pm.LineHeight * r, lb = lt + pm.LineHeight * r;
                                foreach (var im in images)
                                {
                                    // ảnh thu nhỏ quanh tâm của shape ngoài cùng
                                    double tcx = im.Top.X + im.Top.Cx / 2.0, tcy = im.Top.Y + im.Top.Cy / 2.0;
                                    double pcx = tcx + (im.X + im.Cx / 2.0 - tcx) * r, pcy = tcy + (im.Y + im.Cy / 2.0 - tcy) * r;
                                    double ix0 = pcx - im.Cx * r / 2, iy0 = pcy - im.Cy * r / 2;
                                    double ix1 = ix0 + im.Cx * r, iy1 = iy0 + im.Cy * r;
                                    double ovX = Math.Min(tx0 + lw, ix1) - Math.Max(tx0, ix0);
                                    double ovY = Math.Min(lb, iy1) - Math.Max(lt, iy0);
                                    if (ovX > Cm(0.8) && ovY > Cm(0.25)) return true; // chữ bị ảnh đè
                                }
                            }
                        }
                    }
                    top += h;
                }
                if (full && images.Any(im => { double tcy = im.Top.Y + im.Top.Cy / 2.0; double pcy = tcy + (im.Y + im.Cy / 2.0 - tcy) * r; return pcy + im.Cy * r / 2 > H - Cm(0.05); })) return true; // ảnh tràn đáy
                return false;
            }

            if (!Bad(1.0)) return;
            double min = Math.Max(0.3, Math.Min(1.0, Rules.ShrinkMinRatio));
            double r;
            bool stillBad;
            if (Bad(min)) { r = min; stillBad = true; }
            else
            {
                double lo = min, hi = 1.0;
                for (int i = 0; i < 24; i++) { double mid = (lo + hi) / 2; if (Bad(mid)) hi = mid; else lo = mid; }
                r = lo; stillBad = false;
            }
            if (r >= 0.995 && !stillBad) return;

            // áp dụng: chữ thân bài + ảnh + chú thích đi theo ảnh, cùng một tỉ lệ; giãn dòng giữ nguyên
            foreach (var p in tx.Elements(Ns.A + "p").Where(p => PText(p).Trim().Length > 0))
                foreach (var e in p.Descendants().Where(e => e.Name == Ns.A + "rPr" || e.Name == Ns.A + "endParaRPr"))
                {
                    var sz = (int?)e.Attribute("sz");
                    if (sz.HasValue) e.SetAttributeValue("sz", Math.Max(400, (int)Math.Round(sz.Value * r / 10.0) * 10));
                }
            var caps = s.Doc.Descendants(Ns.P + "sp").Where(e => e != body.El && (IsCaption(e, s) || IsTag(e)))
                .Select(Shape.From).Where(x => x.HasGeom).ToList();
            foreach (var im in images.Select(x => x.Top).Distinct())
            {
                long oldBottom = im.Bottom;
                long ncx = (long)(im.Cx * r), ncy = (long)(im.Cy * r);
                im.SetGeom(im.X + (im.Cx - ncx) / 2, im.Y + (im.Cy - ncy) / 2, ncx, ncy);
                foreach (var cap in caps.Where(c => c.X < im.Right + Cm(1) && c.Right > im.X - Cm(1) && c.Y >= im.Y && c.Y - oldBottom < Cm(1.5)).ToList())
                {
                    long nx = im.X + (long)((cap.X - im.X) * r);
                    long ny = im.Bottom + Math.Max(0, (long)((cap.Y - oldBottom) * r));
                    cap.SetGeom(nx, ny, (long)(cap.Cx * r), (long)(cap.Cy * r));
                    foreach (var e in cap.El.Descendants().Where(e => e.Name == Ns.A + "rPr" || e.Name == Ns.A + "endParaRPr"))
                    {
                        var sz = (int?)e.Attribute("sz");
                        if (sz.HasValue) e.SetAttributeValue("sz", Math.Max(300, (int)Math.Round(sz.Value * r / 10.0) * 10));
                    }
                    caps.Remove(cap);
                }
            }
            double newBody = Math.Round(Rules.BodyPoints(s.Muc) * r, 1);
            Res.Changes.Add("Slide " + s.Orig + " (" + Tabs[s.Muc] + "): chữ bị ảnh đè/tràn nên thu nhỏ cả ảnh (còn " + Math.Round(r * 100) + "% kích thước gốc) và cỡ chữ thân bài (" +
                Rules.BodyPoints(s.Muc).ToString("0.#", CultureInfo.InvariantCulture) + "pt → " + newBody.ToString("0.#", CultureInfo.InvariantCulture) +
                "pt) theo cùng tỉ lệ cho vừa, giữ giãn dòng, tỉ lệ ảnh và bố cục; chú thích đi theo ảnh.");
            if (stillBad) Res.Warnings.Add("Slide " + s.Orig + " (" + Tabs[s.Muc] + "): đã thu nhỏ tới giới hạn " + Math.Round(min * 100) + "% mà chữ vẫn bị ảnh đè/tràn — anh xem lại slide này.");
        }

        static long AttrL(XElement e, string name, long def)
        {
            var v = (string)e?.Attribute(name);
            return v != null && long.TryParse(v, out var n) ? n : def;
        }

        // ================================================================== slide chờ (mục 13)
        List<S> AddPlaceholders(List<S> content, int defectCount)
        {
            _all = content;
            var lay = ContentLayout(content);
            if (lay == null) { Res.Warnings.Add("Không tìm được bố cục slide để tạo slide chờ."); return content; }
            var list = new List<S>(content);
            for (int m = 2; m <= 7; m++)
            {
                if (!Rules.NeedsPlaceholder(m) || list.Any(x => x.Muc == m)) continue;
                var ns = MakePlaceholder(lay, m);
                int idx = list.FindIndex(x => x.Muc > m);
                if (idx < 0) list.Add(ns); else list.Insert(idx, ns);
                Res.Changes.Add("Thiếu mục " + TitleArr[m] + " → tạo slide chờ (tiêu đề + nhãn oval, nội dung trống).");
            }
            int have = list.Count(x => x.Muc == 5);
            while (Rules.NeedsPlaceholder(5) && have < defectCount)
            {
                var ns = MakePlaceholder(lay, 5);
                int idx = list.FindLastIndex(x => x.Muc == 5);
                list.Insert(idx + 1, ns);
                have++;
                Res.Changes.Add("Nguyên nhân có " + defectCount + " lỗi nhưng chỉ có " + (have - 1) + " slide Đối sách cải tiến → thêm slide chờ \"4. ĐỐI SÁCH CẢI TIẾN\".");
            }
            return list;
        }

        S MakePlaceholder(string lay, int m)
        {
            var s = NewSlide(lay, m);
            long top = Cm(2.0), bottom = H - Cm(0.69);
            long ocy = 1054219;
            AddShape(s, VLine());
            AddShape(s, OvalShape(LabelArr[m], top + (bottom - top) / 2 - ocy / 2, ocy));
            var t = TitleShape(TitleArr[m], m);
            AddShape(s, t);
            s.Title = t;
            return s;
        }

        // ================================================================== tiêu đề + nhãn + cỡ chữ (mục 2, 3)
        void FixTitle(S s)
        {
            if (s.Muc < 2) return;
            var want = TitleArr[s.Muc];
            if (s.Title == null)
            {
                bool free = !Shape.TopLevel(s.Doc).Any(x => x.HasGeom && x.Y < Cm(1.4) && x.Bottom > Cm(0.15) && x.X < Cm(19));
                if (!free) { Res.Warnings.Add("Slide " + s.Orig + ": không có tiêu đề và phía trên không còn chỗ trống — anh tự thêm \"" + want + "\"."); return; }
                var t = TitleShape(want, s.Muc); AddShape(s, t); s.Title = t;
                Res.Changes.Add("Slide " + s.Orig + ": thêm tiêu đề \"" + want + "\".");
                return;
            }
            var tx = s.Title.Element(Ns.P + "txBody");
            var paras = tx.Elements(Ns.A + "p").ToList();
            var first = paras.FirstOrDefault(p => PText(p).Trim().Length > 0) ?? paras.First();
            var cur = Txt.Norm(PText(first)).Trim();
            var tpl = RunTemplate(first);
            tpl.SetAttributeValue("sz", Rules.Sz(Rules.TitlePoints(s.Muc))); tpl.SetAttributeValue("b", Rules.TitleBold ? "1" : "0");
            foreach (var e in first.Elements().Where(e => e.Name == Ns.A + "r" || e.Name == Ns.A + "br" || e.Name == Ns.A + "fld").ToList()) e.Remove();
            var end = first.Element(Ns.A + "endParaRPr");
            var run = RunProps.Run(tpl, want);
            if (end != null) end.AddBeforeSelf(run); else first.Add(run);
            // các đoạn khác của khung tiêu đề (nếu có chữ) → gộp vào là bỏ; chỉ xóa đoạn có chữ (đoạn trống giữ nguyên)
            foreach (var p in paras.Where(p => p != first && PText(p).Trim().Length > 0)) p.Remove();
            foreach (var e in s.Title.Descendants(Ns.A + "endParaRPr")) e.SetAttributeValue("sz", Rules.Sz(Rules.TitlePoints(s.Muc)));
            var g = Shape.From(s.Title);
            if (g.HasGeom && g.Cx < Cm(12)) g.SetGeom(g.X, g.Y, Math.Max(g.Cx, Math.Min(Cm(19.2), W - g.X - Cm(0.5))), g.Cy);
            if (cur != want) Res.Changes.Add("Slide " + s.Orig + ": tiêu đề \"" + Short(cur) + "\" → \"" + want + "\"");
        }

        void FixLabel(S s)
        {
            if (s.Muc < 2) return;
            var want = LabelArr[s.Muc];
            var lab = FindLabel(s);
            if (lab == null) { if (!s.Placeholder) Res.Warnings.Add("Slide " + s.Orig + " (" + Tabs[s.Muc] + "): không có nhãn oval — anh tự thêm nếu cần."); return; }
            var cur = Regex.Replace(Txt.Norm(Shape.TextOf(lab)), @"\s+", " ").Trim();
            SetLines(lab, new[] { want }, Rules.OvalSize, Rules.OvalBold);
            foreach (var e in lab.Descendants(Ns.A + "endParaRPr")) { e.SetAttributeValue("sz", Rules.Sz(Rules.OvalSize)); e.SetAttributeValue("b", Rules.OvalBold ? "1" : "0"); }
            var bodyPr = lab.Element(Ns.P + "txBody").Element(Ns.A + "bodyPr");
            if (bodyPr != null && Shape.From(lab).Cx < Cm(3.0)) { bodyPr.SetAttributeValue("lIns", 0); bodyPr.SetAttributeValue("rIns", 0); bodyPr.SetAttributeValue("wrap", "square"); }
            if (cur != want) Res.Changes.Add("Slide " + s.Orig + ": nhãn oval \"" + cur + "\" → \"" + want + "\"");
        }

        void FixSizes(S s)
        {
            if (s.Muc < 2 || s.Placeholder) return;
            // thân bài 12 pt
            var body = BodyOf(s);
            if (body != null && !IsCaption(body.El, s))
                foreach (var r in body.El.Descendants().Where(e => e.Name == Ns.A + "rPr" || e.Name == Ns.A + "endParaRPr")) r.SetAttributeValue("sz", Rules.Sz(Rules.BodyPoints(s.Muc)));
            // chú thích ảnh 8 pt
            foreach (var sp in s.Doc.Descendants(Ns.P + "sp").Where(e => e != body?.El && IsCaption(e, s)).ToList())
                foreach (var r in sp.Descendants().Where(e => e.Name == Ns.A + "rPr" || e.Name == Ns.A + "endParaRPr")) r.SetAttributeValue("sz", Rules.Sz(Rules.CaptionSize));
        }

        bool IsCaption(XElement sp, S s)
        {
            if (sp == s.Title || IsOval(sp) || IsTag(sp) || !IsTxBody(sp)) return false;
            var t = Txt.Norm(Shape.TextOf(sp)).Trim();
            if (t.Length == 0 || t.Length > 120 || t.Split('\n').Count(l => l.Trim().Length > 0) > 3) return false;
            var sizes = sp.Descendants(Ns.A + "rPr").Select(r => (int?)r.Attribute("sz")).ToList();
            if (sizes.Count == 0 || sizes.Any(z => z == null || z > 1100)) return false;
            var me = Shape.From(sp);
            if (!me.HasGeom) return false;
            var parent = sp.Parent;
            var pics = parent.Elements().Where(e => e.Name == Ns.P + "pic" || e.Name == Ns.P + "grpSp" && e.Descendants(Ns.P + "pic").Any()).Select(Shape.From).Where(x => x.HasGeom).ToList();
            return pics.Any(pc =>
            {
                bool hov = me.X < pc.Right && me.Right > pc.X;
                long gap = me.Y >= pc.Bottom ? me.Y - pc.Bottom : pc.Y >= me.Bottom ? pc.Y - me.Bottom : 0;
                return hov && gap <= Math.Max(pc.Cy / 3, Cm(1.0)) && me.Cy < pc.Cy;
            });
        }

        // ================================================================== font + chính tả (mục 1, 15)
        static readonly string[] ROrder = { "ln", "noFill", "solidFill", "gradFill", "blipFill", "pattFill", "grpFill", "effectLst", "effectDag", "highlight", "uLnTx", "uLn", "uFillTx", "uFill", "latin", "ea", "cs", "sym", "hlinkClick", "hlinkMouseOver", "rtl", "extLst" };

        void SetTnr(XElement rPr)
        {
            foreach (var n in new[] { "latin", "ea", "cs" }) rPr.Elements(Ns.A + n).Remove();
            int idx = Array.IndexOf(ROrder, "latin");
            var after = rPr.Elements().LastOrDefault(e => Array.IndexOf(ROrder, e.Name.LocalName) >= 0 && Array.IndexOf(ROrder, e.Name.LocalName) < idx);
            var add = new[] { "latin", "ea", "cs" }.Select(n => new XElement(Ns.A + n, new XAttribute("typeface", Tnr))).ToArray();
            if (after != null) after.AddAfterSelf(add); else rPr.AddFirst(add);
        }

        static readonly HashSet<string> SymbolFonts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { "Wingdings", "Wingdings 2", "Wingdings 3", "Symbol", "Webdings", "ZapfDingbats" };

        void GlobalFixes(List<S> slides)
        {
            int fonts = 0, symbols = 0, dashFix = 0;
            var rep = new Dictionary<string, int>();
            foreach (var s in slides)
            {
                // 1) ký tự mũi tên Wingdings → "→" (không thì đổi font xong hiện ô vuông □)
                foreach (var t in s.Doc.Descendants(Ns.A + "t").ToList())
                {
                    var v = t.Value;
                    foreach (var kv in Rules.SymbolChars)
                    {
                        if (!kv.Key.StartsWith("U+", StringComparison.OrdinalIgnoreCase)) continue;
                        if (!int.TryParse(kv.Key.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var cp)) continue;
                        var ch = ((char)cp).ToString();
                        if (v.Contains(ch)) { symbols += v.Split(new[] { ch }, StringSplitOptions.None).Length - 1; v = v.Replace(ch, kv.Value); }
                    }
                    if (v != t.Value) t.Value = v;
                }
                // 2) font toàn bộ; run còn ký tự đặc biệt của font ký hiệu thì GIỮ font ký hiệu (không ép Times)
                foreach (var r in s.Doc.Descendants(Ns.A + "r").ToList())
                {
                    var rPr = r.Element(Ns.A + "rPr");
                    if (rPr == null) continue;
                    var text = string.Concat(r.Elements(Ns.A + "t").Select(t => t.Value));
                    bool pua = text.Any(c => c >= '\uE000' && c <= '\uF8FF');
                    var latin = (string)rPr.Element(Ns.A + "latin")?.Attribute("typeface");
                    var sym = (string)rPr.Element(Ns.A + "sym")?.Attribute("typeface");
                    if (pua && (SymbolFonts.Contains(latin ?? "") || SymbolFonts.Contains(sym ?? ""))) continue;
                    var before = string.Join("|", rPr.Elements().Where(e => e.Name == Ns.A + "latin" || e.Name == Ns.A + "ea" || e.Name == Ns.A + "cs").Select(e => (string)e.Attribute("typeface")));
                    if (before == Tnr + "|" + Tnr + "|" + Tnr) continue;
                    SetTnr(rPr); fonts++;
                }
                foreach (var rPr in s.Doc.Descendants().Where(e => e.Name == Ns.A + "endParaRPr" || e.Name == Ns.A + "defRPr").ToList())
                {
                    var before = string.Join("|", rPr.Elements().Where(e => e.Name == Ns.A + "latin" || e.Name == Ns.A + "ea" || e.Name == Ns.A + "cs").Select(e => (string)e.Attribute("typeface")));
                    if (before == Tnr + "|" + Tnr + "|" + Tnr) continue;
                    SetTnr(rPr); fonts++;
                }
                // 3) dòng đã có "- " / "+ " gõ tay → bỏ bullet tự động (không ra "- -", "- +"), căn thẳng lề trái
                if (s.Muc >= 2)
                    foreach (var p in s.Doc.Descendants(Ns.A + "p").ToList())
                    {
                        var text = Txt.Norm(PText(p)).TrimStart();
                        if (!text.StartsWith("- ") && !text.StartsWith("+ ")) continue;
                        if (!HasAutoBullet(p)) continue;
                        SetPara(p, 0, 0, null, false, null);
                        dashFix++;
                    }
                // 4) chính tả theo từ điển cố định
                foreach (var t in s.Doc.Descendants(Ns.A + "t"))
                {
                    var v = SpellDict.Apply(t.Value, Spelling, rep);
                    if (v != t.Value) t.Value = v;
                }
            }
            if (symbols > 0) Res.Changes.Add("Đã đổi " + symbols + " ký tự mũi tên Wingdings thành \"→\" để không hiện ô vuông khi đổi sang " + Tnr + ".");
            if (dashFix > 0) Res.Changes.Add("Bỏ bullet tự động ở " + dashFix + " dòng đã có \"- \" / \"+ \" gõ tay (không ra \"- -\" / \"- +\").");
            if (fonts > 0) Res.Changes.Add("Font: đổi toàn bộ chữ sang " + Tnr + " (" + fonts + " chỗ).");
            foreach (var kv in rep) Res.Changes.Add("Sửa chính tả \"" + kv.Key + "\" (" + kv.Value + " chỗ).");
        }

        // ================================================================== thứ tự slide trong file
        void WriteOrder(S cover, List<S> content)
        {
            var pres = Pkg.Xml("ppt/presentation.xml");
            var prels = Pkg.Rels("ppt/presentation.xml");
            var lst = pres.Root.Element(Ns.P + "sldIdLst");
            var byPart = lst.Elements(Ns.P + "sldId").ToDictionary(x =>
            {
                var rid = (string)x.Attribute(Ns.R + "id");
                var rel = prels.Root.Elements(Ns.Rel + "Relationship").First(r => (string)r.Attribute("Id") == rid);
                return PptxPackage.Resolve("ppt/presentation.xml", (string)rel.Attribute("Target"));
            }, x => x);
            var order = new[] { cover }.Concat(content).Select(s => s.Part).ToList();
            var cur = lst.Elements(Ns.P + "sldId").Select(x => x).ToList();
            var want = order.Where(byPart.ContainsKey).Select(p => byPart[p]).ToList();
            if (cur.SequenceEqual(want) && !_structureChanged) return;
            foreach (var e in cur) e.Remove();
            foreach (var e in want) lst.Add(e);
            // danh sách section (PowerPoint 2010+) không khớp thứ tự mới → bỏ để PowerPoint không phải sửa file
            foreach (var ext in pres.Root.Descendants(Ns.P + "ext").Where(e => e.Element(Ns.P14 + "sectionLst") != null).ToList()) ext.Remove();
            var extLst = pres.Root.Element(Ns.P + "extLst");
            if (extLst != null && !extLst.Elements().Any()) extLst.Remove();
        }
    }
}
