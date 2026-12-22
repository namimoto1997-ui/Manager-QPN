using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace DoiSach.Engine
{
    /// <summary>One validated rule change proposed by the AI (or typed by hand).</summary>
    public sealed class RuleChange
    {
        public string Op;
        public string Field;
        public object Value;
        public int Section;
        public string Keyword, Text, Find, Replace, Position;
        public string Describe;
        /// <summary>Câu trích nguyên văn từ góp ý của người dùng mà thay đổi này dựa vào.</summary>
        public string Quote;
    }

    public sealed class Proposal
    {
        public string Summary = "";
        public List<RuleChange> Changes = new List<RuleChange>();
        public RuleSet Result;
        public string ImageNote;
        public string Note;

        public string PreviewText()
        {
            var sb = new StringBuilder();
            if (!string.IsNullOrWhiteSpace(Summary)) sb.AppendLine("AI hiểu là: " + Summary.Trim()).AppendLine();
            if (Changes.Count > 0 || Note == null)
            {
                sb.AppendLine("Thay đổi quy tắc đề xuất (" + Changes.Count + "):");
                foreach (var c in Changes)
                {
                    sb.AppendLine("- " + c.Describe);
                    if (!string.IsNullOrWhiteSpace(c.Quote)) sb.AppendLine("    ← theo góp ý: \u201C" + c.Quote.Trim() + "\u201D");
                }
            }
            if (Note != null) sb.AppendLine().AppendLine(Note);
            if (ImageNote != null) sb.AppendLine().AppendLine("Lưu ý: " + ImageNote);
            return sb.ToString();
        }
    }

    public sealed class ProposalError : Exception { public ProposalError(string m) : base(m) { } }

    /// <summary>Context captured from PowerPoint when the user opens "Góp ý sửa".</summary>
    public sealed class FeedbackContext
    {
        public int SlideIndex;
        public string SlideText = "";
        public List<string> SelectedShapes = new List<string>();
        public string FileName = "";

        public string ToPromptText()
        {
            var sb = new StringBuilder();
            sb.AppendLine("File: " + FileName);
            sb.AppendLine("Slide đang mở: " + SlideIndex);
            sb.AppendLine("Chữ trên slide (rút gọn):");
            sb.AppendLine(SlideText.Length > 2500 ? SlideText.Substring(0, 2500) + "…" : SlideText);
            sb.AppendLine("Shape đang chọn:");
            if (SelectedShapes.Count == 0) sb.AppendLine("(không chọn shape nào)");
            foreach (var s in SelectedShapes.Take(10)) sb.AppendLine("- " + s);
            return sb.ToString();
        }
    }

    public static class Feedback
    {
        public const int MaxChanges = 20;

        static readonly Dictionary<string, string[]> OpKeys = new Dictionary<string, string[]>
        {
            ["set"] = new[] { "op", "field", "value" },
            ["setTitle"] = new[] { "op", "section", "value" },
            ["addKeyword"] = new[] { "op", "keyword", "section", "position" },
            ["removeKeyword"] = new[] { "op", "keyword" },
            ["addLabel"] = new[] { "op", "section", "keyword", "text" },
            ["removeLabel"] = new[] { "op", "section", "text" },
            ["addReplacement"] = new[] { "op", "find", "replace" },
            ["removeReplacement"] = new[] { "op", "find" },
            ["addFontReplacement"] = new[] { "op", "find", "replace" },
            ["removeFontReplacement"] = new[] { "op", "find" },
        };

        public static string SystemPrompt()
        {
            var fields = string.Join("\n", RuleSet.Scalars.Select(f => "  - " + f.Key + " (" + f.Kind + "): " + f.Label));
            return
"Bạn là trợ lý sửa QUY TẮC của add-in PowerPoint chuẩn hóa báo cáo đối sách QC. Người dùng chụp chỗ sai và mô tả cần sửa. " +
"Nhiệm vụ: chuyển ĐÚNG yêu cầu người dùng gõ thành thay đổi quy tắc (rules.json) tương ứng. KHÔNG sửa nội dung slide, KHÔNG viết lại văn bản báo cáo.\n" +
"LUẬT BẮT BUỘC: bảo sửa gì thì chỉ sửa đúng cái đó. CẤM thêm thay đổi người dùng không nhắc tới (đổi tiêu đề mục, kiểu chữ, cỡ chữ, màu, bật/tắt quy tắc khác…). " +
"Mỗi change PHẢI có trường \"quote\" = câu chép NGUYÊN VĂN từ góp ý của người dùng mà change đó thực hiện. Không chép được câu nào thì không được đề xuất change đó. " +
"Không hiểu yêu cầu thì trả changes = [].\n" +
"Mục: 1=Hiện trạng & nguyên nhân, 2=Xử lý tạm thời, 3=Cải tiến trong sản xuất, 4=Cải tiến trong kiểm tra, 5=Hiệu quả & đối sách lâu dài.\n" +
"Trả về ĐÚNG 1 JSON, không thêm chữ nào khác:\n" +
"{\"summary\":\"tóm tắt tiếng Việt\",\"changes\":[ ... tối đa 20 ... ]}\n" +
"Các loại change (không thêm trường khác):\n" +
"  {\"op\":\"set\",\"field\":\"<tên trường>\",\"value\":<giá trị đúng kiểu>,\"quote\":\"câu trích từ góp ý\"}\n" +
"  {\"op\":\"setTitle\",\"section\":1-5,\"value\":\"tiêu đề chuẩn của mục\"}\n" +
"  {\"op\":\"addKeyword\",\"keyword\":\"CHỮ HOA\",\"section\":1-5,\"position\":\"first\"|\"last\"}\n" +
"  {\"op\":\"removeKeyword\",\"keyword\":\"...\"}\n" +
"  {\"op\":\"addLabel\",\"section\":1-5,\"keyword\":\"từ khóa trong nhãn cũ hoặc rỗng\",\"text\":\"chữ nhãn tròn chuẩn\"}\n" +
"  {\"op\":\"removeLabel\",\"section\":1-5,\"text\":\"...\"}\n" +
"  {\"op\":\"addReplacement\",\"find\":\"...\",\"replace\":\"...\"}   (thay chữ trên mọi slide)\n" +
"  {\"op\":\"removeReplacement\",\"find\":\"...\"}\n" +
"  {\"op\":\"addFontReplacement\",\"find\":\"font cũ\",\"replace\":\"font mới\"}\n" +
"  {\"op\":\"removeFontReplacement\",\"find\":\"...\"}\n" +
"Trường dùng được với op=set:\n" + fields + "\n" +
"Mọi loại change đều thêm được \"quote\" (bắt buộc). Màu dạng RRGGBB. Cỡ chữ tính bằng pt. Mẫu chữ có thể dùng {model} {loi} {n} {congdoan} {ngay}. Nếu không cần đổi gì hoặc không hiểu thì changes = [].";
        }

        public static string UserPrompt(string userText, FeedbackContext ctx, RuleSet current) =>
            "Góp ý của người dùng:\n" + (userText ?? "").Trim() + "\n\nNgữ cảnh PowerPoint:\n" + (ctx?.ToPromptText() ?? "(không có)") +
            "\n\nQuy tắc hiện tại (rules.json):\n" + current.ToJson();

        public const string NoFitMessage = "Chưa hiểu yêu cầu — nhắn Tiểu Đệ trong chat kèm ảnh.";

        static readonly System.Text.RegularExpressions.Regex QpnTopic = new System.Text.RegularExpressions.Regex(
            @"\bqpn\b|tên\s*lỗi|ten\s*loi|phiếu\s*lỗi|symptom|hiện\s*tượng\s*lỗi", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        /// <summary>Góp ý về tên lỗi / phiếu QPN → xử lý bằng quy tắc, không cần AI. Null nếu góp ý nói chuyện khác.</summary>
        public static Proposal RuleBasedProposal(string userText, RuleSet current)
        {
            if (string.IsNullOrWhiteSpace(userText) || !QpnTopic.IsMatch(Txt.Norm(userText))) return null;
            var work = current.Clone();
            var c = new RuleChange { Op = "set", Field = "defectNameFromQpn", Value = true, Quote = QuoteSentence(userText, QpnTopic) };
            Apply(work, c);
            work.Validate();
            var p = new Proposal
            {
                Summary = "Tên lỗi (bìa + dòng đầu slide cải tiến) lấy theo tên lỗi trong phiếu QPN ở slide Hiện trạng, chỉ lấy tên lỗi, bỏ số lượng.",
                Result = work,
                Note = "Xử lý bằng quy tắc, không cần hỏi AI:\n" +
                       "- Chỉ lấy tên lỗi, bỏ số lượng / đơn vị (ea, pcs) / tỷ lệ % / số thứ tự — đây là cách làm mặc định từ bản 1.0.7.\n" +
                       "- Phiếu QPN là ẢNH chụp nên phải bật AI đọc ảnh (Cài đặt AI → Ollama, model qwen2.5vl) thì add-in mới đọc được tên lỗi; không bật thì vẫn giữ tên lỗi trên bìa / tên file."
            };
            p.Changes.Add(c);
            return p;
        }

        static readonly HashSet<string> Stop = new HashSet<string>(new[] {
            "và","của","thì","là","sẽ","lấy","theo","trong","không","chỉ","cho","các","những","một","này","đó","đấy","sửa","muốn","cần","phần","chỗ","nào",
            "sai","đúng","với","khi","được","bị","có","ở","slide","file","lỗi","phải","lại","thế","như","đã","rồi","ra","vào","bỏ","thêm","đổi","thành","hết",
            "cái","nó","chữ","anh","em","tao","mày","giúp","nhé","nha","đi","mục","số","về","để","từ","trên","dưới","sau","trước","mới","cũ","the","to","of" });

        static HashSet<string> Words(string s)
        {
            var set = new HashSet<string>();
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(Txt.Norm(s ?? "").ToLowerInvariant(), @"[\p{L}\d]+"))
                if (m.Value.Length >= 2 && !Stop.Contains(m.Value)) set.Add(m.Value);
            return set;
        }

        static string Flat(string s) => System.Text.RegularExpressions.Regex.Replace(Txt.Norm(s ?? "").ToLowerInvariant(), @"\s+", " ").Trim().Trim('.', ',', ';', '"', '\u201C', '\u201D', '\'');

        /// <summary>Câu trong góp ý chứa từ khóa (để hiện "theo góp ý: …").</summary>
        static string QuoteSentence(string userText, System.Text.RegularExpressions.Regex hit)
        {
            foreach (var sen in System.Text.RegularExpressions.Regex.Split(Txt.Norm(userText ?? ""), @"(?<=[\.!?;\n])\s*"))
                if (hit.IsMatch(sen) && sen.Trim().Length > 0) return sen.Trim();
            return (userText ?? "").Trim();
        }

        /// <summary>Gia 08/12 "bảo sửa gì thì sửa đấy": chỉ giữ thay đổi có câu trích nguyên văn từ góp ý VÀ nội dung khớp câu đó.
        /// Không còn gì → Changes rỗng, Result null, Note = NoFitMessage.</summary>
        public static Proposal FilterRelevant(Proposal p, string userText, RuleSet current)
        {
            if (p == null) return null;
            var flatUser = Flat(userText);
            var keep = new List<RuleChange>();
            foreach (var c in p.Changes)
            {
                var quote = Flat(c.Quote);
                if (quote.Length < 3 || flatUser.Length == 0) continue;
                if (!flatUser.Contains(quote))
                {
                    // model nhỏ hay chép lệch dấu cách / 1–2 chữ: chấp nhận khi ≥ 80% từ của câu trích có trong góp ý
                    var qw = System.Text.RegularExpressions.Regex.Matches(quote, @"[\p{L}\d]+").Cast<System.Text.RegularExpressions.Match>().Select(m => m.Value).ToList();
                    var uw = new HashSet<string>(System.Text.RegularExpressions.Regex.Matches(flatUser, @"[\p{L}\d]+").Cast<System.Text.RegularExpressions.Match>().Select(m => m.Value));
                    if (qw.Count < 2 || qw.Count(uw.Contains) < 0.8 * qw.Count) continue;   // không trích đúng góp ý → bỏ
                }
                var want = Words(quote);
                // so với nội dung riêng của thay đổi (không so phần chữ chung kiểu "Tiêu đề mục", "Thêm từ khóa")
                var label = c.Field != null ? RuleSet.Scalars.FirstOrDefault(f => f.Key == c.Field)?.Label : null;
                string oldTitle = null;
                if (c.Op == "setTitle") current.SectionTitles.TryGetValue(c.Section, out oldTitle);
                var have = Words(string.Join(" ", label, c.Keyword, c.Text, c.Find, c.Replace, c.Value as string, oldTitle));
                bool sectionNamed = c.Section > 0 && System.Text.RegularExpressions.Regex.IsMatch(quote, @"mục\s*" + c.Section + @"(?!\d)");
                if (have.Overlaps(want) || sectionNamed) keep.Add(c);
            }
            var dropped = p.Changes.Count - keep.Count;
            var q = new Proposal { Summary = p.Summary, ImageNote = p.ImageNote };
            if (keep.Count == 0) { q.Summary = ""; q.Note = NoFitMessage; return q; }
            var work = current.Clone();
            foreach (var c in keep) { Apply(work, c); q.Changes.Add(c); }
            try { work.Validate(); } catch (RuleError e) { throw new ProposalError("Sau khi lọc, quy tắc không hợp lệ: " + e.Message); }
            q.Result = work;
            if (dropped > 0) q.Note = "Đã bỏ " + dropped + " thay đổi AI tự thêm, không có trong góp ý.";
            return q;
        }

        const string DescSystem = "Bạn đọc ảnh chụp màn hình 1 slide PowerPoint báo cáo đối sách QC (tiếng Việt). Chỉ mô tả khách quan, không đoán, không đề xuất.";
        const string DescUser = "Chép nguyên văn chữ thấy trong ảnh (giữ dấu tiếng Việt), rồi mô tả ngắn vị trí / kiểu chữ / màu của phần được khoanh hoặc nổi bật nếu có. Tối đa 15 dòng.";

        /// <summary>Ask the model, then parse + validate strictly. Throws ProposalError / AiError.
        /// <paramref name="vision"/> (vd qwen2.5vl) đọc ảnh trước thành chữ, rồi model chữ (vd qwen3:4b) đề xuất. Null = gửi ảnh thẳng cho model.</summary>
        public static async Task<Proposal> AskAsync(IChatModel model, string userText, FeedbackContext ctx, RuleSet current, byte[] image, string mime, CancellationToken ct, IChatModel vision = null)
        {
            var user = UserPrompt(userText, ctx, current);
            string imageNote = null;
            if (image != null && vision != null && !ReferenceEquals(vision, model))
            {
                try
                {
                    var desc = await vision.CompleteAsync(DescSystem, DescUser, image, mime, ct).ConfigureAwait(false);
                    if (vision.LastImageSent && !string.IsNullOrWhiteSpace(desc))
                    {
                        user += "\n\nẢnh chụp chỗ sai (do model đọc ảnh " + vision.Model + " chép lại, chỉ để tham khảo):\n" + desc.Trim();
                        imageNote = "Ảnh do " + vision.Model + " đọc, " + model.Model + " đề xuất.";
                    }
                    else imageNote = "Model đọc ảnh " + vision.Model + " không đọc được ảnh" + (vision.LastImageNote != null ? " (" + vision.LastImageNote + ")" : "") + " — chỉ gửi chữ.";
                }
                catch (AiError e) { imageNote = "Model đọc ảnh lỗi: " + e.Message + " — chỉ gửi chữ."; }
                image = null;
            }
            var reply = await model.CompleteAsync(SystemPrompt(), user, image, mime, ct).ConfigureAwait(false);
            var p = Parse(reply, current);
            p.ImageNote = imageNote ?? (image != null && !model.LastImageSent ? (model.LastImageNote ?? "Model không nhận ảnh, chỉ gửi chữ.") : null);
            return p;
        }

        /// <summary>Strict schema check. Nothing is saved here; Result holds the new rules for preview.</summary>
        public static Proposal Parse(string reply, RuleSet current)
        {
            var json = MiniJson.ExtractObject(reply);
            if (json == null) throw new ProposalError("AI không trả về JSON.");
            Dictionary<string, object> root;
            try { root = MiniJson.Parse(json) as Dictionary<string, object>; }
            catch (MiniJson.JsonException e) { throw new ProposalError("JSON của AI bị lỗi: " + e.Message); }
            if (root == null) throw new ProposalError("JSON của AI phải là đối tượng {summary, changes}.");
            foreach (var k in root.Keys) if (k != "summary" && k != "changes") throw new ProposalError("JSON có trường lạ '" + k + "'.");
            var p = new Proposal();
            if (root.TryGetValue("summary", out var sm)) p.Summary = sm as string ?? throw new ProposalError("'summary' phải là chữ.");
            if (!root.TryGetValue("changes", out var ch) || !(ch is List<object> list)) throw new ProposalError("Thiếu danh sách 'changes'.");
            if (list.Count > MaxChanges) throw new ProposalError("AI đề xuất quá " + MaxChanges + " thay đổi.");
            var work = current.Clone();
            int i = 0;
            foreach (var item in list)
            {
                i++;
                var d = item as Dictionary<string, object> ?? throw new ProposalError("Thay đổi #" + i + " không phải đối tượng.");
                var c = ParseChange(d, i);
                Apply(work, c);
                p.Changes.Add(c);
            }
            try { work.Validate(); }
            catch (RuleError e) { throw new ProposalError("Sau khi áp dụng, quy tắc không hợp lệ: " + e.Message); }
            p.Result = work;
            return p;
        }

        static RuleChange ParseChange(Dictionary<string, object> d, int i)
        {
            if (!d.TryGetValue("op", out var opo) || !(opo is string op) || !OpKeys.ContainsKey(op)) throw new ProposalError("Thay đổi #" + i + ": 'op' không hợp lệ.");
            foreach (var k in d.Keys) if (k != "quote" && !OpKeys[op].Contains(k)) throw new ProposalError("Thay đổi #" + i + " (" + op + "): trường lạ '" + k + "'.");
            string Str(string k, bool req)
            {
                if (!d.TryGetValue(k, out var v) || v == null) { if (req) throw new ProposalError("Thay đổi #" + i + " (" + op + "): thiếu '" + k + "'."); return ""; }
                var s = v as string ?? throw new ProposalError("Thay đổi #" + i + ": '" + k + "' phải là chữ.");
                if (s.Length > 200) throw new ProposalError("Thay đổi #" + i + ": '" + k + "' quá dài.");
                return s;
            }
            int Sec()
            {
                if (d.TryGetValue("section", out var v) && v is double n && n >= 1 && n <= 5 && n == Math.Floor(n)) return (int)n;
                throw new ProposalError("Thay đổi #" + i + " (" + op + "): 'section' phải là số 1–5.");
            }
            var c = new RuleChange { Op = op, Quote = d.TryGetValue("quote", out var qo) && qo is string qs ? qs.Trim() : null };
            switch (op)
            {
                case "set":
                    c.Field = Str("field", true);
                    var f = RuleSet.Scalars.FirstOrDefault(x => x.Key == c.Field) ?? throw new ProposalError("Thay đổi #" + i + ": không có trường quy tắc '" + c.Field + "'.");
                    if (!d.TryGetValue("value", out var v)) throw new ProposalError("Thay đổi #" + i + ": thiếu 'value'.");
                    if ((f.Kind == "string" && !(v is string)) || (f.Kind == "number" && !(v is double)) || (f.Kind == "bool" && !(v is bool)))
                        throw new ProposalError("Thay đổi #" + i + ": '" + c.Field + "' cần kiểu " + f.Kind + ".");
                    c.Value = v; break;
                case "setTitle": c.Section = Sec(); c.Value = Str("value", true); if (((string)c.Value).Trim().Length == 0) throw new ProposalError("Thay đổi #" + i + ": tiêu đề rỗng."); break;
                case "addKeyword":
                    c.Keyword = Str("keyword", true).Trim(); c.Section = Sec(); c.Position = Str("position", false);
                    if (c.Keyword.Length == 0) throw new ProposalError("Thay đổi #" + i + ": từ khóa rỗng.");
                    if (c.Position != "" && c.Position != "first" && c.Position != "last") throw new ProposalError("Thay đổi #" + i + ": position chỉ được first/last.");
                    break;
                case "removeKeyword": c.Keyword = Str("keyword", true); break;
                case "addLabel": c.Section = Sec(); c.Keyword = Str("keyword", false); c.Text = Str("text", true); break;
                case "removeLabel": c.Section = Sec(); c.Text = Str("text", true); break;
                case "addReplacement": case "addFontReplacement": c.Find = Str("find", true); c.Replace = Str("replace", false); if (c.Find.Length == 0) throw new ProposalError("Thay đổi #" + i + ": 'find' rỗng."); break;
                case "removeReplacement": case "removeFontReplacement": c.Find = Str("find", true); break;
            }
            return c;
        }

        static string Show(object v) => v is double d ? d.ToString("0.##", CultureInfo.InvariantCulture) : v is bool b ? (b ? "bật" : "tắt") : "\"" + v + "\"";

        /// <summary>Apply one change to a rule set (in place) and fill its Vietnamese "trước → sau" description.</summary>
        public static void Apply(RuleSet r, RuleChange c)
        {
            switch (c.Op)
            {
                case "set":
                    {
                        var f = RuleSet.Scalars.First(x => x.Key == c.Field);
                        var before = f.Get(r);
                        try { f.Set(r, c.Value); } catch (RuleError e) { throw new ProposalError(e.Message); }
                        c.Describe = f.Label + ": " + Show(before) + " → " + Show(f.Get(r));
                        break;
                    }
                case "setTitle":
                    {
                        r.SectionTitles.TryGetValue(c.Section, out var before);
                        r.SectionTitles[c.Section] = ((string)c.Value).Trim();
                        c.Describe = "Tiêu đề mục " + c.Section + ": \"" + before + "\" → \"" + r.SectionTitles[c.Section] + "\"";
                        break;
                    }
                case "addKeyword":
                    {
                        var kw = Txt.Up(c.Keyword);
                        var existing = r.SectionKeywords.FirstOrDefault(k => Txt.Up(k.Keyword) == kw);
                        if (existing != null) r.SectionKeywords.Remove(existing);
                        var nk = new KeywordRule { Keyword = kw, Section = c.Section };
                        if (c.Position == "last") r.SectionKeywords.Add(nk); else r.SectionKeywords.Insert(0, nk);
                        c.Describe = existing != null
                            ? "Từ khóa \"" + kw + "\": mục " + existing.Section + " → mục " + c.Section
                            : "Thêm từ khóa \"" + kw + "\" → mục " + c.Section + (c.Position == "last" ? " (xét sau cùng)" : " (xét trước tiên)");
                        break;
                    }
                case "removeKeyword":
                    {
                        int n = r.SectionKeywords.RemoveAll(k => Txt.Up(k.Keyword) == Txt.Up(c.Keyword));
                        if (n == 0) throw new ProposalError("Không có từ khóa \"" + c.Keyword + "\" để xóa.");
                        c.Describe = "Xóa từ khóa \"" + c.Keyword + "\"";
                        break;
                    }
                case "addLabel":
                    {
                        var ex = r.Labels.FirstOrDefault(l => l.Section == c.Section && Txt.Up(l.Keyword) == Txt.Up(c.Keyword));
                        if (ex != null)
                        {
                            c.Describe = "Nhãn tròn mục " + c.Section + (c.Keyword.Length > 0 ? " (có chữ \"" + c.Keyword + "\")" : "") + ": \"" + ex.Text + "\" → \"" + c.Text + "\"";
                            ex.Text = c.Text;
                        }
                        else
                        {
                            r.Labels.Insert(0, new LabelRule { Section = c.Section, Keyword = c.Keyword, Text = c.Text });
                            c.Describe = "Thêm nhãn tròn mục " + c.Section + (c.Keyword.Length > 0 ? " khi nhãn cũ có \"" + c.Keyword + "\"" : "") + ": \"" + c.Text + "\"";
                        }
                        break;
                    }
                case "removeLabel":
                    {
                        int n = r.Labels.RemoveAll(l => l.Section == c.Section && l.Text == c.Text);
                        if (n == 0) throw new ProposalError("Không có nhãn \"" + c.Text + "\" ở mục " + c.Section + " để xóa.");
                        c.Describe = "Xóa nhãn tròn mục " + c.Section + ": \"" + c.Text + "\"";
                        break;
                    }
                case "addReplacement":
                case "addFontReplacement":
                    {
                        var list = c.Op == "addReplacement" ? r.Replacements : r.FontReplacements;
                        var ex = list.FirstOrDefault(x => x.Find == c.Find);
                        var what = c.Op == "addReplacement" ? "Thay chữ" : "Đổi font";
                        if (ex != null) { c.Describe = what + " \"" + c.Find + "\": \"" + ex.Replace + "\" → \"" + c.Replace + "\""; ex.Replace = c.Replace; }
                        else { list.Add(new ReplaceRule { Find = c.Find, Replace = c.Replace }); c.Describe = "Thêm " + Txt.Low(what) + ": \"" + c.Find + "\" → \"" + c.Replace + "\""; }
                        break;
                    }
                case "removeReplacement":
                case "removeFontReplacement":
                    {
                        var list = c.Op == "removeReplacement" ? r.Replacements : r.FontReplacements;
                        if (list.RemoveAll(x => x.Find == c.Find) == 0) throw new ProposalError("Không có cặp \"" + c.Find + "\" để xóa.");
                        c.Describe = (c.Op == "removeReplacement" ? "Xóa thay chữ \"" : "Xóa đổi font \"") + c.Find + "\"";
                        break;
                    }
            }
        }
    }
}
