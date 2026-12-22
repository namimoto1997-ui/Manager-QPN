using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using DoiSach.Engine;
using Xunit;

namespace DoiSach.Tests
{
    // 1.1.1 — port các sửa 11–14/12 từ không gian web + file quy tắc duy nhất data\quy-tac.json.
    public class ChuanHoa111Tests
    {
        static readonly XNamespace A = Ns.A;
        static readonly XNamespace P = Ns.P;
        static readonly string A185 = Path.Combine(Paths.Home, "workspace/doi-sach-edit/a185/orig.pptx");
        static readonly DateTime Day = new DateTime(2026, 12, 14);

        sealed class FakeAi : IAiAssist, IAiQpn
        {
            readonly string _r; public FakeAi(string r) { _r = r; }
            public ProductionInfo ExtractProductionInfo(string a, string b, int c) => null;
            public int? ClassifySlide(string t) => null;
            public string ReadQpnSymptom(byte[] i, string m) => null;
            public string ReadQpnFields(byte[] i, string m) => _r;
            public string LastError => null;
        }

        static (NormalizeResult r, string path, List<XDocument> slides) Run(IAiAssist ai = null, QuyTac rules = null, string mqis = null, string input = null)
        {
            var o = Paths.Tmp("out111.pptx");
            var c = new ChuanHoa(ai) { Today = Day, Rules = rules ?? QuyTac.Default, MqisCode = mqis };
            var r = c.Run(input ?? A185, o);
            var slides = new List<XDocument>();
            if (!r.NotDoiSach)
            {
                var p = PptxPackage.Open(o);
                slides = p.SlideParts().Select(sp => p.Xml(sp)).ToList();
            }
            return (r, o, slides);
        }

        static string AllText(XDocument d) => string.Join("\n", d.Descendants(A + "p").Select(p => string.Concat(p.Descendants(A + "t").Select(t => t.Value))));

        // ---------- 1. tên lỗi: bỏ LỖI lặp, bỏ ":", bỏ nhóm lỗi
        [Theory]
        [InlineData("Lỗi ngoại quan: Mẻ Rear, Xước Rear, Hằn Rear", "Mẻ Rear, Xước Rear, Hằn Rear")]
        [InlineData("Lỗi Thừa Nhựa", "Thừa Nhựa")]
        [InlineData("Thừa Nhựa: 1ea", "Thừa Nhựa")]
        [InlineData("Mẻ Rear: 9ea, Xước Rear: 8ea", "Mẻ Rear, Xước Rear")]
        [InlineData("Ngoại quan: Xước", "Xước")]
        public void CleanDefect_Rules(string raw, string want) => Assert.Equal(want, QuyTac.Default.CleanDefect(raw));

        [Fact]
        public void ParseSymptom_GroupBlockMultiline()
        {
            var t = "[Symptom - Hiện tượng lỗi]\nLỗi ngoại quan :\n * Mẻ Rear: 9ea\n * Xước Rear: 8ea\n * Hằn Rear: 1ea\n[Cause - Nguyên nhân]\nx";
            Assert.Equal("Mẻ Rear, Xước Rear, Hằn Rear", Normalizer.ParseSymptom(t, true));
        }

        [Fact]
        public void ParseSymptom_GroupSingleLine()
        {
            Assert.Equal("Mẻ Rear, Xước Rear, Hằn Rear",
                Normalizer.ParseSymptom("Lỗi ngoại quan: Mẻ Rear, Xước Rear, Hằn Rear", false));
        }

        [Fact]
        public void AiReply_SymptomTextRescuesTruncated()
        {
            var reply = "Model: SM-A185F\nPart name: A185\nOccur Date: 02/12/2026\n" +
                        "SymptomText: Lỗi ngoại quan :\n * Mẻ Rear: 9ea\n * Xước Rear: 8ea\n * Hằn Rear: 1ea\n" +
                        "Symptom: Lỗi ngoại quan\n";
            var q = QpnParse.FromAiReply(reply);
            Assert.Equal("A185", q.BaseModel);
            Assert.Equal("Mẻ Rear, Xước Rear, Hằn Rear", q.Loi);
            Assert.Contains("Mẻ Rear: 9ea", q.SymptomText);
        }

        // ---------- 2. SM- prefix + công tắc
        [Theory]
        [InlineData("SM-A185F", true, "A185")]
        [InlineData("SM-A185", true, "A185")]
        [InlineData("A185F", true, "A185")]
        public void BaseModel_SmPrefix(string raw, bool strip, string want) =>
            Assert.Equal(want, ModelItemTable.BaseModel(raw, strip));

        [Fact]
        public void Cover_AndFileName_FromGroupDefect()
        {
            var ai = new FakeAi("Model: SM-A185F\nPart name: BRACKET- REAR\nOccur Date: 02/12/2026\n" +
                                "SymptomText: Lỗi ngoại quan :\n * Mẻ Rear: 9ea\n * Xước Rear: 8ea\n * Hằn Rear: 1ea\nSymptom: Lỗi ngoại quan\n");
            var (r, _, slides) = Run(ai);
            Assert.Contains("LỖI MẺ REAR, XƯỚC REAR, HẰN REAR", AllText(slides[0]));
            Assert.DoesNotContain("NGOẠI QUAN", AllText(slides[0]));
            Assert.Equal("(CTMS)_mqis_ĐỐI SÁCH CẢI TIẾN MODEL A185 REAR LỖI MẺ REAR, XƯỚC REAR, HẰN REAR 02.12.2026.pptx", r.SuggestedFileName);
        }

        // ---------- 3. mã MQIS
        [Fact]
        public void FileName_MqisCode()
        {
            Assert.Equal("(CTMS)_261204087_ĐỐI SÁCH CẢI TIẾN MODEL A185 FRONT LỖI THỪA NHỰA 03.12.2026.pptx",
                ChuanHoa.FileNameFor("A185 Front", "Thừa Nhựa", "03/12/2026", "261204087", null));
            Assert.Contains("_mqis_", ChuanHoa.FileNameFor("A185 Front", "Thừa Nhựa", "03/12/2026", "  ", null));
        }

        [Fact]
        public void Run_MqisInSuggestedName()
        {
            var ai = new FakeAi("Model: A185F\nPart name: BRACKET- FRONT\nOccur Date: 03/12/2026\nSymptom: Thừa Nhựa: 1ea\n");
            var (r, _, _) = Run(ai, mqis: "TEST123");
            Assert.StartsWith("(CTMS)_TEST123_", r.SuggestedFileName);
        }

        // ---------- file quy tắc duy nhất
        [Fact]
        public void QuyTac_JsonRoundTripDefaults()
        {
            var r = QuyTac.FromJson(QuyTac.Default.ToJson());
            Assert.Equal("Times New Roman", r.Font);
            Assert.Equal(24, r.CoverSize); Assert.Equal(16, r.TitleSize); Assert.Equal(12, r.BodySize);
            Assert.Equal(8, r.CaptionSize); Assert.Equal(1.5, r.LineSpacing);
            Assert.Equal("FF0000", r.TruocColor); Assert.Equal("0000FF", r.SauColor); Assert.Equal("0000FF", r.ArrowColor);
            Assert.Equal("4. ĐỐI SÁCH CẢI TIẾN", r.Titles[5]);
            Assert.Equal("Đối sách kiểm soát", r.Labels[6]);
            Assert.True(r.StripSmPrefix); Assert.True(r.ShrinkWhenCovered);
            Assert.Contains("SymptomText", r.QpnFieldsPrompt);
        }

        [Fact]
        public void QuyTac_LoadOrCreate_ThenEditChangesBehavior()
        {
            var path = Paths.Tmp("quy-tac.json");
            var r1 = QuyTac.LoadOrCreate(path, out _);
            Assert.True(File.Exists(path));
            Assert.Equal(12, r1.BodySize);
            var json = File.ReadAllText(path).Replace("\"thanBai\": 12", "\"thanBai\": 10")
                                             .Replace("\"boTienToSM\": true", "\"boTienToSM\": false");
            File.WriteAllText(path, json);
            var r2 = QuyTac.LoadOrCreate(path, out _);
            Assert.Equal(10, r2.BodySize);
            Assert.False(r2.StripSmPrefix);
            // cỡ chữ thân bài đổi thật trong file xuất
            var ai = new FakeAi("Model: A185F\nPart name: BRACKET- FRONT\nOccur Date: 03/12/2026\nSymptom: Thừa Nhựa: 1ea\n");
            var (_, _, slides) = Run(ai, rules: r2);
            var cause = slides.First(d => AllText(d).Contains("2. NGUYÊN NHÂN"));
            Assert.Contains(cause.Descendants(A + "rPr"), e => (string)e.Attribute("sz") == "1000");
        }

        [Fact]
        public void QuyTac_BrokenJsonFallsBack()
        {
            var path = Paths.Tmp("quy-tac.json");
            File.WriteAllText(path, "{ hỏng");
            var r = QuyTac.LoadOrCreate(path, out var note);
            Assert.Equal(12, r.BodySize);
            Assert.Contains("Không đọc được", note);
        }

        // ---------- 4+5. Wingdings → →, không "- -" / "- +"
        static string MutatedA185(Action<List<XDocument>> mutate)
        {
            var pkg = PptxPackage.Open(A185);
            var docs = pkg.SlideParts().Select(sp => pkg.Xml(sp)).ToList();
            mutate(docs);
            var o = Paths.Tmp("mutated.pptx");
            pkg.Save(o);
            return o;
        }

        [Fact]
        public void WingdingsArrow_BecomesUnicode_NoSquare()
        {
            var input = MutatedA185(docs =>
            {
                // chèn ký tự mũi tên Wingdings U+F0E0 vào 1 đoạn thân bài slide Nguyên nhân (slide 3 gốc)
                var t = docs[2].Descendants(A + "t").First(x => x.Value.Contains("nguyên nhân") || x.Value.Length > 20);
                t.Value = t.Value + " \uF0E0 phát sinh NG";
                var rPr = t.Parent.Element(A + "rPr");
                if (rPr != null)
                {
                    rPr.Elements(A + "latin").Remove();
                    rPr.Add(new XElement(A + "latin", new XAttribute("typeface", "Wingdings")));
                }
            });
            var ai = new FakeAi("Model: A185F\nPart name: BRACKET- FRONT\nOccur Date: 03/12/2026\nSymptom: Thừa Nhựa: 1ea\n");
            var (r, _, slides) = Run(ai, input: input);
            var all = string.Join("\n", slides.Select(AllText));
            Assert.Contains("→ phát sinh NG", all);
            Assert.DoesNotContain("\uF0E0", all);
            Assert.Contains(r.Changes, c => c.Contains("Wingdings"));
        }

        [Fact]
        public void TypedDashPlus_NoAutoBullet()
        {
            var input = MutatedA185(docs =>
            {
                // slide Đối sách kiểm soát gốc (slide 7): thêm bullet tự động cho dòng đã có "- " và 1 dòng "+ "
                var paras = docs[6].Descendants(A + "p").Where(p => string.Concat(p.Descendants(A + "t").Select(t => t.Value)).TrimStart().StartsWith("- ")).ToList();
                foreach (var p in paras.Take(2))
                {
                    var pPr = p.Element(A + "pPr") ?? new XElement(A + "pPr");
                    if (p.Element(A + "pPr") == null) p.AddFirst(pPr);
                    pPr.Elements(A + "buNone").Remove();
                    pPr.Add(new XElement(A + "buFont", new XAttribute("typeface", "Arial")));
                    pPr.Add(new XElement(A + "buChar", new XAttribute("char", "-")));
                }
            });
            var ai = new FakeAi("Model: A185F\nPart name: BRACKET- FRONT\nOccur Date: 03/12/2026\nSymptom: Thừa Nhựa: 1ea\n");
            var (_, _, slides) = Run(ai, input: input);
            foreach (var d in slides)
                foreach (var p in d.Descendants(A + "p"))
                {
                    var text = string.Concat(p.Descendants(A + "t").Select(t => t.Value)).TrimStart();
                    if (text.StartsWith("- ") || text.StartsWith("+ "))
                    {
                        var pPr = p.Element(A + "pPr");
                        Assert.True(pPr == null || (pPr.Element(A + "buChar") == null && pPr.Element(A + "buAutoNum") == null),
                            "dòng \"" + text + "\" còn bullet tự động");
                    }
                    Assert.False(text.StartsWith("- +"), "ra \"- +\": " + text);
                    Assert.False(text.StartsWith("- -"), "ra \"- -\": " + text);
                }
        }

        // ---------- 7. đầu mục Nguyên nhân mọi biến thể
        [Theory]
        [InlineData("- Vấn đề trong sản xuất:")]
        [InlineData("Nguyên nhân trong sản xuất:")]
        [InlineData("1. Vấn đề trong sản xuất:")]
        public void CauseHeading_Variants(string heading)
        {
            var input = MutatedA185(docs =>
            {
                var t = docs[2].Descendants(A + "t").FirstOrDefault(x => x.Value.Contains("Nguyên nhân trong sản xuất") || x.Value.Contains("Nguyên nhân:"));
                if (t != null) t.Value = heading;
                else
                {
                    var first = docs[2].Descendants(A + "t").First(x => x.Value.Trim().Length > 0 && !x.Value.Contains("NGUYÊN"));
                    first.Value = heading;
                }
            });
            var ai = new FakeAi("Model: A185F\nPart name: BRACKET- FRONT\nOccur Date: 03/12/2026\nSymptom: Thừa Nhựa: 1ea\n");
            var (_, _, slides) = Run(ai, input: input);
            var cause = slides.First(d => AllText(d).Contains("2. NGUYÊN NHÂN"));
            var text = AllText(cause);
            Assert.Contains("Nguyên nhân:", text);
            Assert.DoesNotContain("Vấn đề trong sản xuất", text);
            Assert.DoesNotContain("- Nguyên nhân:", text);
        }

        // ---------- 6. mũi tên Trước/Sau to + xanh
        [Fact]
        public void Arrow_EnlargedAndBlue()
        {
            var ai = new FakeAi("Model: A185F\nPart name: BRACKET- FRONT\nOccur Date: 03/12/2026\nSymptom: Thừa Nhựa: 1ea\n");
            var (r, _, slides) = Run(ai);
            var arrows = slides.SelectMany(d => d.Descendants(P + "sp"))
                .Where(sp => ((string)sp.Element(P + "spPr")?.Element(A + "prstGeom")?.Attribute("prst") ?? "")
                    .IndexOf("arrow", StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            if (arrows.Count == 0) return; // file mẫu không có mũi tên shape thì bỏ qua
            Assert.Contains(arrows, sp => sp.Descendants(A + "srgbClr").Any(c => (string)c.Attribute("val") == "0000FF"));
            Assert.Contains(r.Changes, c => c.Contains("mũi tên"));
        }

        // ---------- 8. thu nhỏ khi chữ bị ảnh đè (tổng hợp: khung chữ dài + ảnh to đè)
        [Fact]
        public void Shrink_WhenTextCoveredByImage()
        {
            var input = MutatedA185(docs =>
            {
                // slide Đối sách kiểm soát: nhân nội dung khung chữ dài ra để chữ tràn/đè ảnh
                var body = Shape.TopLevel(docs[6]).Where(x => x.Kind == "sp" && x.Text.Length > 100).OrderByDescending(x => x.Text.Length).First();
                var tx = body.El.Element(P + "txBody");
                var paras = tx.Elements(A + "p").ToList();
                for (int i = 0; i < 3; i++)
                    foreach (var p in paras) tx.Add(new XElement(p));
            });
            var ai = new FakeAi("Model: A185F\nPart name: BRACKET- FRONT\nOccur Date: 03/12/2026\nSymptom: Thừa Nhựa: 1ea\n");
            var (r, _, slides) = Run(ai, input: input);
            Assert.Contains(r.Changes.Concat(r.Warnings), c => c.Contains("thu nhỏ"));
            var ctrl = slides.First(d => AllText(d).Contains("5. ĐỐI SÁCH KIỂM SOÁT"));
            var sizes = ctrl.Descendants(A + "rPr").Select(e => (int?)e.Attribute("sz")).Where(z => z.HasValue).Select(z => z.Value).ToList();
            Assert.Contains(sizes, z => z < 1200 && z >= 700);
        }

        [Fact]
        public void Shrink_OffInRules_NoShrink()
        {
            var rules = QuyTac.Default; rules.ShrinkWhenCovered = false;
            var input = MutatedA185(docs =>
            {
                var body = Shape.TopLevel(docs[6]).Where(x => x.Kind == "sp" && x.Text.Length > 100).OrderByDescending(x => x.Text.Length).First();
                var tx = body.El.Element(P + "txBody");
                var paras = tx.Elements(A + "p").ToList();
                for (int i = 0; i < 3; i++)
                    foreach (var p in paras) tx.Add(new XElement(p));
            });
            var ai = new FakeAi("Model: A185F\nPart name: BRACKET- FRONT\nOccur Date: 03/12/2026\nSymptom: Thừa Nhựa: 1ea\n");
            var (r, _, _) = Run(ai, rules: rules, input: input);
            Assert.DoesNotContain(r.Changes, c => c.Contains("thu nhỏ cả ảnh"));
        }
    }
}
