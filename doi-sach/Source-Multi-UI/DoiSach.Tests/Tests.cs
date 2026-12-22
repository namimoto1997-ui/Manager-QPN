using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using DoiSach.Engine;
using Xunit;

namespace DoiSach.Tests
{
    static class Paths
    {
        public static readonly string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        public static readonly string Q8 = Path.Combine(Home, "workspace/doi-sach-edit/q8/orig.pptx");
        public static readonly string Drive = Path.Combine(Home, "workspace/drive-doi-sach-analysis/files");
        public static string Tmp(string name)
        {
            var d = Path.Combine(Home, "workspace/build-tmp/doisach-tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(d);
            return Path.Combine(d, name);
        }
        public static string Sha(string f) { using (var s = SHA256.Create()) using (var fs = File.OpenRead(f)) return Convert.ToBase64String(s.ComputeHash(fs)); }
    }

    static class Inspect
    {
        public static List<string> Titles(string pptx, RuleSet r = null)
        {
            var p = PptxPackage.Open(pptx);
            return p.SlideParts().Select(sp => Shape.TopLevel(p.Xml(sp)).Where(s => s.Kind == "sp" && s.HasGeom && s.Y < Shape.Cm(2.6) && s.Cx > Shape.Cm(8) && s.Text.Length > 0).OrderBy(s => s.Y).Select(s => s.Text).FirstOrDefault() ?? "").ToList();
        }

        public static string SlideText(string pptx, int index)
        {
            var p = PptxPackage.Open(pptx);
            var d = p.Xml(p.SlideParts()[index]);
            return string.Join("\n", d.Descendants(Ns.A + "p").Select(x => string.Concat(x.Descendants(Ns.A + "t").Select(t => t.Value))));
        }

        /// <summary>Every r:* reference in every slide must resolve to a relationship whose (internal) target exists; content types must cover all slides.</summary>
        public static void AssertConsistent(string pptx)
        {
            var p = PptxPackage.Open(pptx);
            var slides = p.SlideParts();
            Assert.NotEmpty(slides);
            var ct = p.Xml("[Content_Types].xml");
            foreach (var sp in slides)
            {
                Assert.True(p.Exists(sp), "missing slide part " + sp);
                Assert.Contains(ct.Root.Elements(Ns.Ct + "Override"), o => ((string)o.Attribute("PartName")).TrimStart('/') == sp);
                var rels = p.Rels(sp);
                var map = rels?.Root.Elements(Ns.Rel + "Relationship").ToDictionary(x => (string)x.Attribute("Id"), x => x) ?? new Dictionary<string, XElement>();
                foreach (var a in p.Xml(sp).Descendants().SelectMany(e => e.Attributes()).Where(a => a.Name.Namespace == Ns.R && a.Value.Length > 0))
                {
                    Assert.True(map.ContainsKey(a.Value), sp + ": dangling " + a.Value);
                    var rel = map[a.Value];
                    if ((string)rel.Attribute("TargetMode") == "External") continue;
                    var target = PptxPackage.Resolve(sp, (string)rel.Attribute("Target"));
                    Assert.True(p.Exists(target), sp + ": target missing " + target);
                }
                var ids = p.Xml(sp).Descendants().Where(e => e.Name.LocalName == "cNvPr").Select(e => (string)e.Attribute("id")).ToList();
                Assert.Equal(ids.Count, ids.Distinct().Count());
            }
            // presentation rels all resolve
            foreach (var r in p.Rels("ppt/presentation.xml").Root.Elements(Ns.Rel + "Relationship"))
                if ((string)r.Attribute("TargetMode") != "External")
                    Assert.True(p.Exists(PptxPackage.Resolve("ppt/presentation.xml", (string)r.Attribute("Target"))), "presentation rel target missing " + r.Attribute("Target"));
        }
    }

    static class Rules
    {
        /// <summary>Old (1.0.3) behaviour: merge Hiện trạng + Nguyên nhân into one slide.</summary>
        public static RuleSet Merge() { var r = RuleSet.CreateDefault(); r.MergeStatusCause = true; return r; }
    }

    public class Q8Tests
    {
        [Fact]
        public void Q8_matches_the_hand_made_result()
        {
            var outp = Paths.Tmp("q8_theo-mau.pptx");
            var before = Paths.Sha(Paths.Q8);
            var res = new Normalizer(Rules.Merge()).Run(Paths.Q8, outp);
            Assert.Equal(before, Paths.Sha(Paths.Q8)); // original untouched
            Assert.False(res.NotDoiSach);
            Assert.Equal(7, res.SlidesBefore);
            Assert.Equal(6, res.SlidesAfter);
            Inspect.AssertConsistent(outp);
            var t = Inspect.Titles(outp);
            Assert.Equal("1. PHÂN TÍCH HIỆN TRẠNG & NGUYÊN NHÂN", t[1]);
            Assert.Equal("2. PHƯƠNG PHÁP XỬ LÝ TẠM THỜI", t[2]);
            Assert.Equal("3. CẢI TIẾN TRONG SẢN XUẤT", t[3]);
            Assert.Equal("4. CẢI TIẾN TRONG KIỂM TRA", t[4]);
            Assert.Equal("5. HIỆU QUẢ CẢI TIẾN VÀ ĐỐI SÁCH LÂU DÀI", t[5]);
            var cover = Inspect.SlideText(outp, 0);
            Assert.Contains("ĐỐI SÁCH CẢI TIẾN MODEL Q8 SUB\nLỖI LỆCH TAPE", cover);
            var s1 = Inspect.SlideText(outp, 1);
            Assert.Contains("Hiện trạng", s1);
            Assert.Contains("Nguyên nhân lọt lỗi trong kiểm tra:", s1); // cause text moved in verbatim
            var prod = Inspect.SlideText(outp, 3);
            Assert.StartsWith("1. Lỗi lệch tape (Công đoạn máy gắn và nén tape, Áp dụng cải tiến ngày 01/12/2026)", prod.Split('\n').Where(l => l.Length > 0).ElementAt(1));
            Assert.DoesNotContain("Cải tiến trong công đoạn sản xuất:", prod);
            Assert.Contains("Trước cải tiến", prod);
            Assert.Contains("Sau cải tiến", prod);
            Assert.Contains("Cải tiến trong sản xuất", prod);
            var insp = Inspect.SlideText(outp, 4);
            Assert.Contains("Point quản lý trọng điểm", insp);
            Assert.DoesNotContain("Poin quản", insp);
            Assert.Contains("ngày 01/12/2026", Inspect.SlideText(outp, 5));
            // no "Times" font left on slides
            var p = PptxPackage.Open(outp);
            Assert.DoesNotContain(p.SlideParts().SelectMany(sp => p.Xml(sp).Descendants(Ns.A + "latin")), e => (string)e.Attribute("typeface") == "Times");
            // merged slide has the cause picture/text in the bottom half and nothing below the slide
            var d = p.Xml(p.SlideParts()[1]);
            var (cx, cy) = p.SlideSize();
            Assert.All(Shape.TopLevel(d).Where(s => s.HasGeom), s => Assert.True(s.Bottom <= cy, s.Name + " goes below the slide"));
            // media of the deleted slide is not referenced any more; slide count in docProps
            Assert.Equal(6, p.SlideParts().Count);
        }

        [Fact]
        public void Running_twice_is_stable()
        {
            var o1 = Paths.Tmp("a.pptx"); var o2 = Paths.Tmp("b.pptx");
            new Normalizer(Rules.Merge()).Run(Paths.Q8, o1);
            var r2 = new Normalizer(Rules.Merge()).Run(o1, o2);
            Assert.Equal(6, r2.SlidesAfter);
            Assert.DoesNotContain(r2.Changes, c => c.Contains("Gộp") || c.Contains("thêm dòng đầu") || c.Contains("dòng đầu \"") || c.Contains("thêm nhãn"));
            Assert.Equal(Inspect.Titles(o1), Inspect.Titles(o2));
            Inspect.AssertConsistent(o2);
        }

        [Fact]
        public void Refuses_to_overwrite_and_output_name()
        {
            Assert.Throws<InvalidOperationException>(() => new Normalizer(RuleSet.CreateDefault()).Run(Paths.Q8, Paths.Q8));
            var copy = Paths.Tmp("bao cao.pptx");
            File.Copy(Paths.Q8, copy);
            var o = Normalizer.OutputPathFor(copy);
            Assert.EndsWith("bao cao_theo-mau.pptx", o);
            File.WriteAllText(o, "x");
            Assert.EndsWith("bao cao_theo-mau (2).pptx", Normalizer.OutputPathFor(copy));
        }

        [Fact]
        public void Lock_file_and_single_slide_are_not_doi_sach()
        {
            var lockf = Paths.Tmp("~$abc.pptx");
            File.Copy(Paths.Q8, lockf);
            Assert.True(new Normalizer(RuleSet.CreateDefault()).Run(lockf, lockf + ".out.pptx").NotDoiSach);
            var qpn = Directory.GetFiles(Paths.Drive, "260623001.pptx", SearchOption.AllDirectories).FirstOrDefault();
            if (qpn != null)
            {
                var r = new Normalizer(RuleSet.CreateDefault()).Run(qpn, Paths.Tmp("q.pptx"));
                Assert.True(r.NotDoiSach);
                Assert.Contains("không phải file đối sách", r.NotDoiSachReason);
            }
        }
    }

    public class DriveSampleTests
    {
        public static IEnumerable<object[]> Sample()
        {
            if (!Directory.Exists(Paths.Drive)) yield break;
            var files = Directory.GetFiles(Paths.Drive, "*.pptx", SearchOption.AllDirectories).OrderBy(x => x, StringComparer.Ordinal).ToList();
            for (int i = 0; i < files.Count; i += 9) yield return new object[] { files[i] };
        }

        [Theory]
        [MemberData(nameof(Sample))]
        public void Drive_file_normalizes_without_breaking_the_package(string file)
        {
            var outp = Paths.Tmp("o.pptx");
            var r = new Normalizer(RuleSet.CreateDefault()).Run(file, outp);
            if (r.NotDoiSach) return;
            Assert.True(r.SlidesAfter <= r.SlidesBefore && r.SlidesAfter >= r.SlidesBefore - 1);
            Inspect.AssertConsistent(outp);
            // every picture of the original is still referenced somewhere (nothing dropped) — count blips
            int Blips(string f) { var p = PptxPackage.Open(f); return p.SlideParts().Sum(sp => p.Xml(sp).Descendants(Ns.A + "blip").Count()); }
            Assert.Equal(Blips(file), Blips(outp));
        }
    }

    public class RuleTests
    {
        [Fact]
        public void Default_rules_roundtrip_through_json()
        {
            var r = RuleSet.CreateDefault();
            var j = r.ToJson();
            var back = RuleSet.FromJson(j);
            Assert.Equal(j, back.ToJson());
            Assert.Contains("\"HIỆU QUẢ\"", j); // Vietnamese stays readable in the file
        }

        [Fact]
        public void Custom_rules_change_the_output()
        {
            var r = Rules.Merge();
            r.SectionTitles[3] = "3. ĐỐI SÁCH CẢI TIẾN CÔNG ĐOẠN SẢN XUẤT";
            r.TitleSize = 18;
            r.Replacements.Add(new ReplaceRule { Find = "sorting all stock", Replace = "sorting toàn bộ" });
            r.AddBeforeAfterTags = false;
            var store = new RuleStore(Path.GetDirectoryName(Paths.Tmp("x")));
            store.Save(r);
            var loaded = store.Load(out var warn);
            Assert.Null(warn);
            var outp = Paths.Tmp("c.pptx");
            new Normalizer(loaded).Run(Paths.Q8, outp);
            Assert.Equal("3. ĐỐI SÁCH CẢI TIẾN CÔNG ĐOẠN SẢN XUẤT", Inspect.Titles(outp)[3]);
            Assert.Contains("sorting toàn bộ", Inspect.SlideText(outp, 2));
            Assert.DoesNotContain("Trước cải tiến\n", Inspect.SlideText(outp, 3) + "\n");
            var p = PptxPackage.Open(outp);
            var title = Shape.TopLevel(p.Xml(p.SlideParts()[3])).First(s => s.Text.StartsWith("3."));
            Assert.All(title.El.Descendants(Ns.A + "rPr"), e => Assert.Equal("1800", (string)e.Attribute("sz")));
        }

        [Fact]
        public void Custom_keyword_classifies_unusual_title()
        {
            // rename slide 6 title to something no default keyword matches, then teach the rules
            var src = Paths.Tmp("k.pptx");
            File.Copy(Paths.Q8, src);
            var p = PptxPackage.Open(src);
            var sp = p.SlideParts()[5];
            foreach (var t in p.Xml(sp).Descendants(Ns.A + "t").Where(t => t.Value.Contains("KIỂM TRA") || t.Value.Contains("KIỂM SOÁT"))) t.Value = t.Value.Replace("CẢI TIẾN KIỂM SOÁT TRONG KIỂM TRA", "PHƯƠNG ÁN GIÁM SÁT OQC");
            var src2 = Paths.Tmp("k2.pptx"); p.Save(src2);
            var r0 = new Normalizer(Rules.Merge()).Run(src2, Paths.Tmp("o0.pptx"));
            Assert.Contains(r0.Warnings, w => w.Contains("không nhận ra"));
            var rules = Rules.Merge();
            rules.SectionKeywords.Insert(0, new KeywordRule { Keyword = "GIÁM SÁT", Section = 4 });
            var o = Paths.Tmp("o1.pptx");
            var r1 = new Normalizer(rules).Run(src2, o);
            Assert.DoesNotContain(r1.Warnings, w => w.Contains("không nhận ra"));
            Assert.Equal("4. CẢI TIẾN TRONG KIỂM TRA", Inspect.Titles(o)[4]);
        }

        [Theory]
        [InlineData("{\"titleSize\": \"to\"}", "phải là số")]
        [InlineData("{\"beforeColor\": \"red\"}", "RRGGBB")]
        [InlineData("{\"abc\": 1}", "không hợp lệ")]
        [InlineData("{\"sectionKeywords\": [{\"keyword\":\"X\",\"section\":9}]}", "1–5")]
        [InlineData("{\"sectionKeywords\": []}", "ít nhất 1")]
        [InlineData("not json", "JSON")]
        public void Invalid_rules_are_rejected(string json, string msg)
        {
            var e = Assert.Throws<RuleError>(() => RuleSet.FromJson(json));
            Assert.Contains(msg, e.Message);
        }

        [Fact]
        public void Broken_rules_file_falls_back_to_defaults()
        {
            var dir = Path.GetDirectoryName(Paths.Tmp("x"));
            File.WriteAllText(Path.Combine(dir, "rules.json"), "{ broken");
            var r = new RuleStore(dir).Load(out var warn);
            Assert.NotNull(warn);
            Assert.Equal(RuleSet.CreateDefault().ToJson(), r.ToJson());
        }

        [Fact]
        public void Save_backs_up_and_undo_restores_export_import()
        {
            var dir = Path.GetDirectoryName(Paths.Tmp("x"));
            var store = new RuleStore(dir);
            Assert.False(store.CanUndo);
            store.Save(RuleSet.CreateDefault());
            var r = store.Load(); r.TitleSize = 20; store.Save(r);
            Assert.True(store.CanUndo);
            Assert.Equal(20, store.Load().TitleSize);
            Assert.True(store.Undo());
            Assert.Equal(16, store.Load().TitleSize);
            Assert.False(store.Undo());
            var exp = Path.Combine(dir, "export.json");
            r.CoverSize = 26; store.Save(r); store.Export(exp);
            store.ResetToDefault();
            Assert.Equal(24, store.Load().CoverSize);
            Assert.Equal(26, store.Import(exp).CoverSize);
            Assert.Equal(26, store.Load().CoverSize);
        }
    }

    public class DefaultRulesTests
    {
        [Fact]
        public void Default_keeps_status_and_cause_as_two_slides()
        {
            var outp = Paths.Tmp("q8_default.pptx");
            var res = new Normalizer(RuleSet.CreateDefault()).Run(Paths.Q8, outp);
            Assert.Equal(7, res.SlidesBefore);
            Assert.Equal(7, res.SlidesAfter);
            Inspect.AssertConsistent(outp);
            var t = Inspect.Titles(outp);
            Assert.Equal("1. HIỆN TRẠNG", t[1]);
            Assert.Equal("1. NGUYÊN NHÂN", t[2]);
            Assert.Equal("2. PHƯƠNG PHÁP XỬ LÝ TẠM THỜI", t[3]);
            Assert.Equal("3. CẢI TIẾN TRONG SẢN XUẤT", t[4]);
            Assert.Equal("4. CẢI TIẾN TRONG KIỂM TRA", t[5]);
            Assert.Equal("5. HIỆU QUẢ CẢI TIẾN VÀ ĐỐI SÁCH LÂU DÀI", t[6]);
            Assert.DoesNotContain(res.Changes, c => c.Contains("Gộp"));
            Assert.Contains(res.Changes, c => c.Contains("căn khung tiêu đề vào giữa 2 đường kẻ"));
            // no AI → QPN picture can't be read, cover name kept, user is told why
            Assert.Contains(res.Warnings, w => w.StartsWith("Tên lỗi: phiếu QPN là ảnh chụp"));
            Assert.Contains("LỖI LỆCH TAPE", Inspect.SlideText(outp, 0));
        }

        [Fact]
        public void Version1_rules_file_is_migrated_to_new_defaults()
        {
            var r = RuleSet.FromJson("{\"version\":1,\"mergeStatusCause\":true,\"coverCenterBetweenLines\":false}");
            Assert.False(r.MergeStatusCause);
            Assert.True(r.CoverCenterBetweenLines);
            Assert.True(r.DefectNameFromQpn);
            Assert.Equal(RuleSet.CurrentVersion, r.Version);
            var r2 = RuleSet.FromJson("{\"version\":2,\"mergeStatusCause\":true,\"defectNameFromQpn\":false}");
            Assert.True(r2.MergeStatusCause);   // the user's own choice in a new file is kept
            Assert.False(r2.DefectNameFromQpn);
            Assert.Contains(RuleSet.Scalars, f => f.Key == "defectNameFromQpn"); // shown in the Quy tắc form
        }
    }

    public class QpnTests
    {
        [Theory]
        [InlineData("[Symptom - Hiện tượng lỗi]\n-Dị vật  : 1ea\n-Bong ATN : 1ea\n-Burr màng loa :1ea\v\n-[Cause - Nguyên nhân]\n Lỗi nguyên vật liệu", "Dị vật, Bong ATN, Burr màng loa")]
        [InlineData("[Symptom - Hiện tượng lỗi]\n\n-Lệch Tape: 2ea\n\n-[Cause - Nguyên nhân]\nLỗi nguyên vật liệu", "Lệch Tape")]
        [InlineData("Lệch Tape: 2ea", "Lệch Tape")]
        [InlineData("[Symptom - Hiện tượng lỗi]\nLỗi ngoại quan :\n * Đâm Xước\n[Cause - Nguyên nhân]\n-Vendor lọt lỗi", "Đâm Xước")]
        [InlineData("- Lỗi bụi: 1ea", "bụi")]
        [InlineData("- Xước R2 3ea\n- Đâm (2ea)\n- đâm 1 ea", "Xước R2, Đâm")]
        public void Symptom_block_is_parsed(string text, string expect) => Assert.Equal(expect, Normalizer.ParseSymptom(text, !text.StartsWith("[") ? false : true));

        [Theory]
        [InlineData("KHÔNG CÓ")]
        [InlineData("")]
        [InlineData("Ảnh này là phiếu QPN của công ty Intops, nội dung gồm nhiều thông tin về lỗi sản phẩm")]
        public void Bad_ai_answers_are_ignored(string reply) => Assert.Null(Normalizer.ParseSymptom(reply, false));

        [Fact]
        public void Ollama_json_mode_only_when_prompt_asks_for_json()
        {
            var plain = OllamaChat.BuildChatBody("qwen2.5vl:3b", "Chỉ chép nguyên văn.", "Đọc Symptom", new byte[] { 1 });
            var json = OllamaChat.BuildChatBody("qwen2.5vl:3b", "Trả về đúng 1 JSON", "x", null);
            Assert.DoesNotContain("\"format\"", plain);
            Assert.Contains("\"format\":\"json\"", json);
            Assert.NotNull(MiniJson.Parse(plain)); Assert.NotNull(MiniJson.Parse(json));
        }

        [Fact]
        public void Symptom_needs_header_when_reading_slide_text() => Assert.Null(Normalizer.ParseSymptom("Hiện trạng\nLỗi phát sinh 3 ea", true));

        [Fact]
        public void Qpn_picture_read_by_ai_sets_cover_and_production_line()
        {
            var ai = new QpnAi { Reply = "Gãy chốt: 2ea\nXước, đâm: 1ea" };
            var outp = Paths.Tmp("qpn_ai.pptx");
            var r = new Normalizer(RuleSet.CreateDefault(), ai).Run(Paths.Q8, outp);
            Assert.Equal(1, ai.Calls);
            Assert.Equal("image/png", ai.Mime);
            Assert.Contains("ĐỐI SÁCH CẢI TIẾN MODEL Q8 SUB\nLỖI GÃY CHỐT, XƯỚC, ĐÂM", Inspect.SlideText(outp, 0));
            Assert.Contains(r.AiFilled, x => x.StartsWith("Tên lỗi lấy từ QPN (AI đọc ảnh): \"Gãy chốt, Xước, đâm\""));
            // production first line uses the QPN name, not the AI's other guess
            Assert.StartsWith("1. Lỗi gãy chốt, xước, đâm (", Inspect.SlideText(outp, 4).Split('\n').Where(l => l.Length > 0).ElementAt(1));
        }

        [Fact]
        public void Qpn_ai_error_falls_back_to_cover_name()
        {
            var ai = new ThrowingAi();
            var outp = Paths.Tmp("qpn_err.pptx");
            var r = new Normalizer(RuleSet.CreateDefault(), ai).Run(Paths.Q8, outp);
            Assert.Contains(r.AiErrors, e => e.Contains("180 giây"));
            Assert.Contains("LỖI LỆCH TAPE", Inspect.SlideText(outp, 0));
        }

        [Fact]
        public void Qpn_rule_can_be_turned_off()
        {
            var rules = RuleSet.CreateDefault(); rules.DefectNameFromQpn = false;
            var ai = new QpnAi { Reply = "Gãy chốt: 2ea" };
            var r = new Normalizer(rules, ai).Run(Paths.Q8, Paths.Tmp("qpn_off.pptx"));
            Assert.Equal(0, ai.Calls);
            Assert.DoesNotContain(r.Warnings, w => w.StartsWith("Tên lỗi"));
        }

        [Fact]
        public void Qpn_table_on_slide_is_read_by_rules()
        {
            // put a real-text QPN cell on the Hiện trạng slide
            var src = Paths.Tmp("qpn_txt.pptx");
            var p = PptxPackage.Open(Paths.Q8);
            var sp = p.SlideParts()[1];
            var tb = Shape.TopLevel(p.Xml(sp)).First(s => s.Text.Contains("Hiện trạng") && !s.Text.StartsWith("1."));
            var t = tb.El.Descendants(Ns.A + "t").First();
            t.Value = "Hiện trạng";
            var para = t.Parent.Parent;
            para.AddAfterSelf(new System.Xml.Linq.XElement(Ns.A + "p", new System.Xml.Linq.XElement(Ns.A + "r", new System.Xml.Linq.XElement(Ns.A + "t", "[Symptom - Hiện tượng lỗi]"))),
                new System.Xml.Linq.XElement(Ns.A + "p", new System.Xml.Linq.XElement(Ns.A + "r", new System.Xml.Linq.XElement(Ns.A + "t", "-Lệch tape, phồng tape : 2ea"))),
                new System.Xml.Linq.XElement(Ns.A + "p", new System.Xml.Linq.XElement(Ns.A + "r", new System.Xml.Linq.XElement(Ns.A + "t", "[Cause - Nguyên nhân]"))));
            p.Save(src);
            var outp = Paths.Tmp("qpn_txt_out.pptx");
            var r = new Normalizer(RuleSet.CreateDefault()).Run(src, outp);
            Assert.Contains(r.Changes, c => c == "Tên lỗi lấy từ QPN (quy tắc): \"Lệch tape, phồng tape\"");
            Assert.Contains("LỖI LỆCH TAPE, PHỒNG TAPE", Inspect.SlideText(outp, 0));
        }
    }

    // ---------------------------------------------------------------- AI fallback
    sealed class ThrowingAi : IAiAssist
    {
        public int Calls;
        public string LastError => "Xingchi: không kết nối được";
        public ProductionInfo ExtractProductionInfo(string a, string b, int i) { Calls++; throw new AiError("Xingchi không trả lời trong 30 giây."); }
        public int? ClassifySlide(string t) { Calls++; return null; }
        public string ReadQpnSymptom(byte[] img, string mime) { Calls++; throw new AiError("Ollama không trả lời trong 180 giây."); }
    }

    sealed class FixedAi : IAiAssist
    {
        public string LastError => null;
        public ProductionInfo ExtractProductionInfo(string a, string b, int i) => new ProductionInfo { Loi = "lệch tape", CongDoan = "gắn và nén tape", Ngay = "01/12/2026" };
        public int? ClassifySlide(string t) => 4;
        public string ReadQpnSymptom(byte[] img, string mime) => null;
    }

    sealed class QpnAi : IAiAssist
    {
        public string Reply; public int Calls; public string Mime;
        public string LastError => null;
        public ProductionInfo ExtractProductionInfo(string a, string b, int i) => new ProductionInfo { Loi = "sai lỗi", CongDoan = null, Ngay = null };
        public int? ClassifySlide(string t) => null;
        public string ReadQpnSymptom(byte[] img, string mime) { Calls++; Mime = mime; Assert.NotNull(img); Assert.True(img.Length > 1000); return Reply; }
    }

    sealed class FakeChat : IChatModel
    {
        public Func<string, string, byte[], string> Reply;
        public bool Vision = true;
        public string Provider => "Fake";
        public string Model { get; set; } = "fake";
        public bool LastImageSent { get; private set; }
        public string LastImageNote { get; private set; }
        public Task<List<string>> ListModelsAsync(CancellationToken ct) => Task.FromResult(new List<string> { "fake" });
        public Task<string> CompleteAsync(string s, string u, byte[] img, string mime, CancellationToken ct)
        {
            LastImageSent = img != null && Vision; LastImageNote = img != null && !Vision ? "không có vision" : null;
            return Task.FromResult(Reply(s, u, Vision ? img : null));
        }
    }

    public class AiFallbackTests
    {
        [Fact]
        public void Ai_errors_fall_back_to_rules()
        {
            var ai = new ThrowingAi();
            var outp = Paths.Tmp("ai.pptx");
            var r = new Normalizer(Rules.Merge(), ai).Run(Paths.Q8, outp);
            Assert.True(ai.Calls >= 1);
            Assert.NotEmpty(r.AiErrors);
            Assert.Empty(r.AiFilled);
            Assert.StartsWith("1. Lỗi lệch tape (Công đoạn máy gắn và nén tape, Áp dụng cải tiến ngày 01/12/2026)", Inspect.SlideText(outp, 3).Split('\n').Where(l => l.Length > 0).ElementAt(1));
            Assert.Contains("AI lỗi, đã dùng quy tắc thay", r.Summary());
        }

        [Fact]
        public void Ai_values_are_used_and_reported()
        {
            var outp = Paths.Tmp("ai2.pptx");
            var r = new Normalizer(Rules.Merge(), new FixedAi()).Run(Paths.Q8, outp);
            Assert.StartsWith("1. Lỗi lệch tape (Công đoạn gắn và nén tape, Áp dụng cải tiến ngày 01/12/2026)", Inspect.SlideText(outp, 3).Split('\n').Where(l => l.Length > 0).ElementAt(1));
            Assert.Contains(r.AiFilled, x => x.Contains("công đoạn \"gắn và nén tape\""));
            Assert.Contains("Do AI điền", r.Summary());
        }

        [Fact]
        public void AiAssist_ignores_values_not_found_in_the_slide_and_bad_json()
        {
            var chat = new FakeChat { Reply = (s, u, i) => "```json\n{\"loi\":\"bavia\",\"congdoan\":\"gắn và nén tape\",\"ngay\":\"01/12/2026\"}\n```" };
            var info = new AiAssist(chat).ExtractProductionInfo("Công đoạn gắn và nén tape bị lệch", "LỖI LỆCH TAPE", 1);
            Assert.Null(info.Loi); // "bavia" is not in the slide → hallucination dropped
            Assert.Equal("gắn và nén tape", info.CongDoan);
            var bad = new AiAssist(new FakeChat { Reply = (s, u, i) => "xin lỗi tôi không biết" });
            Assert.Null(bad.ExtractProductionInfo("x", "y", 1));
            Assert.NotNull(bad.LastError);
            Assert.Null(new AiAssist(new FakeChat { Reply = (s, u, i) => "{\"section\": 7}" }).ClassifySlide("x"));
            Assert.Equal(2, new AiAssist(new FakeChat { Reply = (s, u, i) => "{\"section\": 2}" }).ClassifySlide("x"));
        }

        [Fact]
        public void AiAssist_stops_calling_after_two_failures()
        {
            int n = 0;
            var chat = new FakeChat { Reply = (s, u, i) => { n++; throw new AiError("timeout"); } };
            var a = new AiAssist(chat);
            for (int i = 0; i < 5; i++) a.ClassifySlide("x");
            Assert.Equal(2, n);
        }

        [Fact]
        public void Factory_returns_null_without_key_or_when_disabled()
        {
            var dir = Path.GetDirectoryName(Paths.Tmp("x"));
            var keys = new KeyStore(dir, new PlainProtector());
            Assert.Null(AiFactory.Create(new AiSettings(), keys, out var note));
            Assert.Contains("API key", note);
            Assert.Null(AiFactory.Create(new AiSettings { Enabled = false }, keys, out note));
            keys.Save("sk-test");
            Assert.IsType<XingchiChat>(AiFactory.Create(new AiSettings(), keys, out note));
            Assert.Equal("xingchi", new AiSettings().Provider);
            Assert.Null(AiFactory.Create(new AiSettings { Provider = "ollama", OllamaModel = "" }, keys, out note));
            Assert.IsType<OllamaChat>(AiFactory.Create(new AiSettings { Provider = "ollama", OllamaModel = "qwen2.5vl:3b" }, keys, out note));
        }

        [Fact]
        public void Settings_roundtrip_and_key_file_is_not_plain_text()
        {
            var dir = Path.GetDirectoryName(Paths.Tmp("x"));
            var st = new SettingsStore(dir);
            st.Save(new AiSettings { Provider = "ollama", OllamaUrl = "http://100.124.239.27:11434", OllamaModel = "qwen3:4b", TimeoutSeconds = 45 });
            var s = st.Load();
            Assert.Equal("ollama", s.Provider); Assert.Equal("qwen3:4b", s.OllamaModel); Assert.Equal(45, s.TimeoutSeconds);
            var keys = new KeyStore(dir, new PlainProtector());
            keys.Save("sk-secret-123");
            Assert.DoesNotContain("sk-secret-123", File.ReadAllText(keys.FilePath));
            Assert.Equal("sk-secret-123", keys.Load());
            Assert.DoesNotContain("sk-secret", File.ReadAllText(st.FilePath));
        }
    }

    /// <summary>Test stand-in for DPAPI: XOR, enough to prove the file is not plain text.</summary>
    sealed class PlainProtector : IKeyProtector
    {
        public byte[] Protect(byte[] p) => p.Select(b => (byte)(b ^ 0x5A)).ToArray();
        public byte[] Unprotect(byte[] b) => Protect(b);
    }

    // ---------------------------------------------------------------- feedback proposals
    public class FeedbackTests
    {
        const string Good = "Đây là đề xuất:\n```json\n{\"summary\":\"Nhãn Trước để bên trên, tiêu đề mục 3 đổi\",\"changes\":[" +
            "{\"op\":\"set\",\"field\":\"tagPlacement\",\"value\":\"above\"}," +
            "{\"op\":\"set\",\"field\":\"titleSize\",\"value\":14}," +
            "{\"op\":\"setTitle\",\"section\":3,\"value\":\"3. ĐỐI SÁCH CẢI TIẾN SẢN XUẤT\"}," +
            "{\"op\":\"addKeyword\",\"keyword\":\"giám sát\",\"section\":4,\"position\":\"first\"}," +
            "{\"op\":\"addReplacement\",\"find\":\"sorting all stock\",\"replace\":\"sorting toàn bộ\"}," +
            "{\"op\":\"addLabel\",\"section\":3,\"keyword\":\"\",\"text\":\"Đối sách cải tiến\"}" +
            "]}\n```";

        [Fact]
        public void Valid_proposal_parses_with_vietnamese_preview()
        {
            var cur = RuleSet.CreateDefault();
            var p = Feedback.Parse(Good, cur);
            Assert.Equal(6, p.Changes.Count);
            var txt = p.PreviewText();
            Assert.Contains("Cỡ chữ tiêu đề mục: 16 → 14", txt);
            Assert.Contains("Vị trí nhãn Trước/Sau (right/above/inside): \"right\" → \"above\"", txt);
            Assert.Contains("Tiêu đề mục 3: \"3. CẢI TIẾN TRONG SẢN XUẤT\" → \"3. ĐỐI SÁCH CẢI TIẾN SẢN XUẤT\"", txt);
            Assert.Contains("Thêm từ khóa \"GIÁM SÁT\" → mục 4", txt);
            Assert.Contains("Nhãn tròn mục 3: \"Cải tiến trong sản xuất\" → \"Đối sách cải tiến\"", txt);
            Assert.Equal(16, cur.TitleSize); // current rules untouched until applied
            Assert.Equal(14, p.Result.TitleSize);
            Assert.Equal("GIÁM SÁT", p.Result.SectionKeywords[0].Keyword);
        }

        [Theory]
        [InlineData("không có json", "không trả về JSON")]
        [InlineData("{\"changes\":[{\"op\":\"deleteAll\"}]}", "'op' không hợp lệ")]
        [InlineData("{\"changes\":[{\"op\":\"set\",\"field\":\"titleSize\",\"value\":\"lớn\"}]}", "cần kiểu number")]
        [InlineData("{\"changes\":[{\"op\":\"set\",\"field\":\"hack\",\"value\":1}]}", "không có trường quy tắc")]
        [InlineData("{\"changes\":[{\"op\":\"set\",\"field\":\"titleSize\",\"value\":14,\"extra\":1}]}", "trường lạ 'extra'")]
        [InlineData("{\"changes\":[{\"op\":\"set\",\"field\":\"beforeColor\",\"value\":\"đỏ\"}]}", "RRGGBB")]
        [InlineData("{\"changes\":[{\"op\":\"set\",\"field\":\"titleSize\",\"value\":500}]}", "4 đến 96")]
        [InlineData("{\"changes\":[{\"op\":\"setTitle\",\"section\":8,\"value\":\"x\"}]}", "1–5")]
        [InlineData("{\"changes\":[{\"op\":\"removeKeyword\",\"keyword\":\"KHÔNG CÓ\"}]}", "Không có từ khóa")]
        [InlineData("{\"summary\":\"x\"}", "Thiếu danh sách")]
        [InlineData("{\"summary\":\"x\",\"changes\":[],\"run\":\"rm\"}", "trường lạ 'run'")]
        [InlineData("{\"changes\":[{\"op\":\"set\",\"field\":\"titleSize\"", "không trả về JSON")]
        public void Invalid_proposals_are_rejected(string reply, string msg)
        {
            var e = Assert.Throws<ProposalError>(() => Feedback.Parse(reply, RuleSet.CreateDefault()));
            Assert.Contains(msg, e.Message);
        }

        [Fact]
        public void Too_many_changes_rejected()
        {
            var items = string.Join(",", Enumerable.Range(0, 21).Select(i => "{\"op\":\"addReplacement\",\"find\":\"a" + i + "\",\"replace\":\"b\"}"));
            Assert.Throws<ProposalError>(() => Feedback.Parse("{\"changes\":[" + items + "]}", RuleSet.CreateDefault()));
        }

        [Fact]
        public void Apply_saves_with_backup_and_undo_restores()
        {
            var dir = Path.GetDirectoryName(Paths.Tmp("x"));
            var store = new RuleStore(dir);
            store.Save(RuleSet.CreateDefault());
            var p = Feedback.Parse(Good, store.Load());
            store.Save(p.Result);
            Assert.Equal(14, store.Load().TitleSize);
            Assert.Equal("above", store.Load().TagPlacement);
            Assert.True(store.Undo());
            Assert.Equal(16, store.Load().TitleSize);
            Assert.Equal("right", store.Load().TagPlacement);
        }

        [Fact]
        public async Task AskAsync_sends_context_and_rules_and_reports_dropped_image()
        {
            string seenUser = null; byte[] seenImg = null;
            var chat = new FakeChat { Vision = false, Reply = (s, u, img) => { seenUser = u; seenImg = img; return "{\"summary\":\"ok\",\"changes\":[]}"; } };
            var ctx = new FeedbackContext { SlideIndex = 4, SlideText = "3. CẢI TIẾN TRONG SẢN XUẤT", FileName = "q8.pptx" };
            ctx.SelectedShapes.Add("DoiSach Tag Trước cải tiến — x 17,4 cm, y 5,6 cm — \"Trước cải tiến\" (Times New Roman 11 pt)");
            var p = await Feedback.AskAsync(chat, "nhãn Trước bị đè lên ảnh", ctx, RuleSet.CreateDefault(), new byte[] { 1, 2, 3 }, "image/png", CancellationToken.None);
            Assert.Contains("nhãn Trước bị đè lên ảnh", seenUser);
            Assert.Contains("Slide đang mở: 4", seenUser);
            Assert.Contains("DoiSach Tag Trước cải tiến", seenUser);
            Assert.Contains("\"tagPlacement\"", seenUser); // current rules.json included
            Assert.Null(seenImg);
            Assert.NotNull(p.ImageNote);
            Assert.Empty(p.Changes);
        }

        [Fact]
        public void System_prompt_lists_every_rule_field()
        {
            var sp = Feedback.SystemPrompt();
            foreach (var f in RuleSet.Scalars) Assert.Contains(f.Key, sp);
        }
    }

    // ---------------------------------------------------------------- HTTP clients
    sealed class FakeHandler : HttpMessageHandler
    {
        public readonly List<(string method, string url, string body, string auth)> Seen = new List<(string, string, string, string)>();
        public Func<HttpRequestMessage, string, (HttpStatusCode, string)> Respond;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
        {
            var body = r.Content == null ? null : await r.Content.ReadAsStringAsync();
            Seen.Add((r.Method.Method, r.RequestUri.ToString(), body, r.Headers.Authorization?.ToString()));
            var (st, resp) = Respond(r, body);
            return new HttpResponseMessage(st) { Content = new StringContent(resp ?? "", Encoding.UTF8, "application/json") };
        }
    }

    public class HttpClientTests
    {
        const string RespOk = "{\"output\":[{\"type\":\"message\",\"content\":[{\"type\":\"output_text\",\"text\":\"{\\\"section\\\":3}\"}]}]}";

        [Fact]
        public async Task Xingchi_uses_responses_api_with_input_image()
        {
            var h = new FakeHandler { Respond = (r, b) => (HttpStatusCode.OK, RespOk) };
            var x = new XingchiChat("sk-k", null, 10, new HttpClient(h));
            Assert.Equal("gpt-6.1-sol", x.Model);
            var t = await x.CompleteAsync("sys", "hi", new byte[] { 137, 80 }, "image/png", CancellationToken.None);
            Assert.Equal("{\"section\":3}", t);
            Assert.True(x.LastImageSent);
            Assert.Single(h.Seen);
            Assert.Equal("https://api.xingchiapi.com/v1/responses", h.Seen[0].url);
            Assert.Equal("Bearer sk-k", h.Seen[0].auth);
            Assert.Contains("\"type\":\"input_image\"", h.Seen[0].body);
            Assert.Contains("\"image_url\":\"data:image/png;base64,iVA=\"", h.Seen[0].body);
        }

        [Fact]
        public async Task Xingchi_image_rejected_retries_text_only()
        {
            var h = new FakeHandler { Respond = (r, b) => b.Contains("input_image") ? (HttpStatusCode.BadRequest, "{\"error\":{\"message\":\"model does not support image input\"}}") : (HttpStatusCode.OK, RespOk) };
            var x = new XingchiChat("sk-k", "gpt-6.1-sol", 10, new HttpClient(h));
            await x.CompleteAsync("s", "u", new byte[] { 1 }, "image/png", CancellationToken.None);
            Assert.False(x.LastImageSent);
            Assert.Contains("không nhận ảnh", x.LastImageNote);
            Assert.Equal(2, h.Seen.Count);
            Assert.DoesNotContain("input_image", h.Seen[1].body);
        }

        [Fact]
        public async Task Xingchi_client_not_allowed_is_explained_and_key_not_in_message()
        {
            var h = new FakeHandler { Respond = (r, b) => (HttpStatusCode.Forbidden, "{\"error\":{\"code\":\"client_not_allowed\",\"message\":\"...\"}}") };
            var x = new XingchiChat("sk-supersecret", "gpt-6.1-sol", 10, new HttpClient(h));
            var e = await Assert.ThrowsAsync<AiError>(() => x.CompleteAsync("s", "u", null, null, CancellationToken.None));
            Assert.Contains("chặn ứng dụng gọi trực tiếp", e.Message);
            Assert.DoesNotContain("supersecret", e.Message);
        }

        [Fact]
        public async Task Xingchi_falls_back_to_chat_completions_when_responses_missing()
        {
            var h = new FakeHandler
            {
                Respond = (r, b) => r.RequestUri.AbsolutePath.EndsWith("/responses") ? (HttpStatusCode.NotFound, "") :
                    (HttpStatusCode.OK, "{\"choices\":[{\"message\":{\"content\":\"ok\"}}]}")
            };
            var x = new XingchiChat("k", "m", 10, new HttpClient(h));
            Assert.Equal("ok", await x.CompleteAsync("s", "u", new byte[] { 1 }, "image/jpeg", CancellationToken.None));
            Assert.Contains("\"image_url\":{\"url\":\"data:image/jpeg;base64,", h.Seen[1].body);
        }

        [Fact]
        public async Task Xingchi_list_models_parses_ids()
        {
            var h = new FakeHandler { Respond = (r, b) => (HttpStatusCode.OK, "{\"data\":[{\"id\":\"gpt-6.1-sol\"},{\"id\":\"gpt-6-astra\"},{\"x\":1}],\"object\":\"list\"}") };
            var m = await new XingchiChat("k", null, 10, new HttpClient(h)).ListModelsAsync(CancellationToken.None);
            Assert.Equal(new[] { "gpt-6-astra", "gpt-6.1-sol" }, m);
        }

        [Fact]
        public async Task Ollama_sends_image_only_for_vision_models()
        {
            bool vision = false;
            var h = new FakeHandler
            {
                Respond = (r, b) => r.RequestUri.AbsolutePath == "/api/show"
                    ? (HttpStatusCode.OK, vision ? "{\"capabilities\":[\"completion\",\"vision\"]}" : "{\"capabilities\":[\"completion\"]}")
                    : (HttpStatusCode.OK, "{\"message\":{\"role\":\"assistant\",\"content\":\"{}\"}}")
            };
            var o = new OllamaChat("http://localhost:11434/", "qwen3:4b", 10, new HttpClient(h));
            await o.CompleteAsync("s", "u", new byte[] { 1, 2 }, "image/png", CancellationToken.None);
            Assert.False(o.LastImageSent);
            Assert.Contains("không có vision", o.LastImageNote);
            Assert.DoesNotContain("\"images\"", h.Seen.Last().body);
            vision = true;
            var o2 = new OllamaChat("http://localhost:11434", "qwen2.5vl:3b", 10, new HttpClient(h));
            await o2.CompleteAsync("s", "u", new byte[] { 1, 2 }, "image/png", CancellationToken.None);
            Assert.True(o2.LastImageSent);
            Assert.Contains("\"images\":[\"AQI=\"]", h.Seen.Last().body);
            Assert.Equal("http://localhost:11434/api/chat", h.Seen.Last().url);
        }

        [Fact]
        public async Task Ollama_tags_and_unreachable_message()
        {
            var h = new FakeHandler { Respond = (r, b) => (HttpStatusCode.OK, "{\"models\":[{\"name\":\"qwen3:4b\"},{\"name\":\"qwen2.5vl:3b\"}]}") };
            Assert.Equal(new[] { "qwen2.5vl:3b", "qwen3:4b" }, await new OllamaChat("http://x:1", "m", 5, new HttpClient(h)).ListModelsAsync(CancellationToken.None));
            var dead = new OllamaChat("http://127.0.0.1:9", "m", 5, new HttpClient());
            var e = await Assert.ThrowsAsync<AiError>(() => dead.ListModelsAsync(CancellationToken.None));
            Assert.Contains("Không kết nối được Ollama", e.Message);
        }
    }

    public class MiniJsonTests
    {
        [Fact]
        public void Parse_serialize_unicode_and_escapes()
        {
            var o = MiniJson.Parse("{\"a\":\"Lỗi \\\"x\\\" \\u0041\",\"b\":[1,2.5,true,null],\"c\":{}}") as Dictionary<string, object>;
            Assert.Equal("Lỗi \"x\" A", o["a"]);
            Assert.Equal(2.5, ((List<object>)o["b"])[1]);
            var s = MiniJson.Serialize(o, false);
            Assert.Equal("{\"a\":\"Lỗi \\\"x\\\" A\",\"b\":[1,2.5,true,null],\"c\":{}}", s);
            Assert.Equal("{\"x\":{\"y\":\"}\"}}", MiniJson.ExtractObject("trả lời: {\"x\":{\"y\":\"}\"}} hết"));
        }
    }
}

namespace DoiSach.Tests
{
    public class SharedRulesTests
    {
        [Fact]
        public void Empty_shared_path_uses_local_store()
        {
            var local = Path.GetDirectoryName(Paths.Tmp("x"));
            var st = RuleStore.Resolve("", local, out var w);
            Assert.Null(w); Assert.False(st.IsShared);
            Assert.Equal(Path.Combine(local, "rules.json"), st.FilePath);
        }

        [Fact]
        public void Reachable_shared_file_is_used_with_backup_folder_and_undo()
        {
            var local = Path.GetDirectoryName(Paths.Tmp("x"));
            var sharedDir = Path.GetDirectoryName(Paths.Tmp("y"));
            var file = Path.Combine(sharedDir, "rules.json");
            var st = RuleStore.Resolve(file, local, out var w);
            Assert.Null(w); Assert.True(st.IsShared);
            Assert.Equal(file, st.FilePath);
            Assert.Equal(Path.Combine(sharedDir, "backup"), st.BackupDir);

            var r = RuleSet.CreateDefault(); st.Save(r);
            var r2 = r.Clone(); r2.Replacements.Add(new ReplaceRule { Find = "abcxyz", Replace = "abc" }); st.Save(r2);
            Assert.True(st.CanUndo);
            // a second store opened on the same file (add-in vs MCP) sees the change and can undo it
            var other = new RuleStore(file, true);
            Assert.Contains(other.Load().Replacements, x => x.Find == "abcxyz");
            Assert.True(other.Undo());
            Assert.DoesNotContain(st.Load().Replacements, x => x.Find == "abcxyz");
            Assert.False(File.Exists(Path.Combine(local, "rules.json")));
        }

        [Fact]
        public void Unreachable_shared_falls_back_to_local_with_warning()
        {
            var local = Path.GetDirectoryName(Paths.Tmp("x"));
            var missing = Path.Combine(Path.GetDirectoryName(Paths.Tmp("z")), "khong-co", "rules.json");
            var st = RuleStore.Resolve(missing, local, out var w);
            Assert.NotNull(w); Assert.Contains("quy tắc trên máy này", w); Assert.False(st.IsShared);
            Assert.Equal(Path.Combine(local, "rules.json"), st.FilePath);
        }

        [Fact]
        public void Hanging_share_check_times_out_and_falls_back()
        {
            var local = Path.GetDirectoryName(Paths.Tmp("x"));
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var st = RuleStore.Resolve(Path.Combine(local, "share", "rules.json"), local, out var w, d => { Thread.Sleep(5000); return true; }, 300);
            Assert.True(sw.ElapsedMilliseconds < 3000);
            Assert.NotNull(w); Assert.False(st.IsShared);
        }

        [Fact]
        public void Non_json_shared_path_is_rejected_without_throwing()
        {
            var local = Path.GetDirectoryName(Paths.Tmp("x"));
            var st = RuleStore.Resolve(Path.Combine(local, "rules.txt"), local, out var w);
            Assert.NotNull(w); Assert.False(st.IsShared);
        }

        [Fact]
        public void Settings_round_trip_shared_path_and_old_settings_default_empty()
        {
            var s = new AiSettings { SharedRulesPath = RuleStore.SuggestedSharedPath };
            var back = AiSettings.FromJson(MiniJson.Serialize(s.ToDict()));
            Assert.Equal(@"\\192.168.103.20\work\_quy-tac\rules.json", back.SharedRulesPath);
            Assert.Equal("", AiSettings.FromJson("{\"enabled\":false}").SharedRulesPath);
        }
    }
}

namespace DoiSach.Tests
{
    using System.Collections.Generic;
    using DoiSach.Engine;
    using Xunit;

    public class QpnQtyTests
    {
        [Theory]
        [InlineData("Xước 12 EA", "Xước")]
        [InlineData("Cong: 3pcs", "Cong")]
        [InlineData("Lệch tape (5)", "Lệch tape")]
        [InlineData("Vập - 2 ea", "Vập")]
        [InlineData("1. Xước", "Xước")]
        [InlineData("0.5%", "")]
        [InlineData("Xước 12EA (0.5%)", "Xước")]
        [InlineData("Xước: 12/500 pcs", "Xước")]
        [InlineData("Cong x3", "Cong")]
        [InlineData("12 ea Bụi", "Bụi")]
        [InlineData("Lệch tape2ea", "Lệch tape")]
        [InlineData("Xước R2 3ea", "Xước R2")]
        [InlineData("Bụi lông = 4", "Bụi lông")]
        [InlineData("Đâm Xước", "Đâm Xước")]
        public void Quantity_is_stripped(string raw, string expect) => Assert.Equal(expect, Normalizer.StripQty(raw));

        [Theory]
        [InlineData("[Symptom - Hiện tượng lỗi]\n-Xước : 12ea\n-Cong : 3 pcs\n-Lệch Tape (5)\n-Vập - 2 ea\n[Cause - Nguyên nhân]\nx", "Xước, Cong, Lệch Tape, Vập")]
        [InlineData("Xước 12ea, Cong 3ea, Xước 1ea", "Xước, Cong")]
        [InlineData("1. Xước: 2ea\n2. Cong: 1ea\nSL: 3ea\nTỷ lệ: 0,5%", "Xước, Cong")]
        [InlineData("Xước, Cong, Lệch tape, Vập", "Xước, Cong, Lệch tape, Vập")]
        public void Ai_or_slide_symptom_keeps_only_names(string text, string expect) =>
            Assert.Equal(expect, Normalizer.ParseSymptom(text, text.StartsWith("[")));
    }

    public class FeedbackRuleTests
    {
        const string GiaText = "phần tên lỗi sẽ lấy theo tên lỗi trong ảnh QPN ở slide 2 chỉ lấy tên lỗi không lấy số lượng";

        [Fact]
        public void Qpn_feedback_is_handled_without_ai()
        {
            var cur = RuleSet.CreateDefault(); cur.DefectNameFromQpn = false;
            var p = Feedback.RuleBasedProposal(GiaText, cur);
            Assert.NotNull(p);
            Assert.Single(p.Changes);
            Assert.True(p.Result.DefectNameFromQpn);
            Assert.Contains("bỏ số lượng", p.PreviewText());
            Assert.Contains("AI đọc ảnh", p.PreviewText());
        }

        [Fact]
        public void Other_feedback_is_not_rule_based() => Assert.Null(Feedback.RuleBasedProposal("tiêu đề mục 2 đổi màu đỏ", RuleSet.CreateDefault()));

        // AI trả thừa: 5 thay đổi tiêu đề Gia không nhắc + 1 thay đổi đúng yêu cầu
        const string Extra = "{\"summary\":\"x\",\"changes\":[" +
            "{\"op\":\"setTitle\",\"section\":1,\"value\":\"Hiện trạng & Nguyên nhân\",\"quote\":\"cỡ chữ tiêu đề mục để 14\"}," +
            "{\"op\":\"setTitle\",\"section\":2,\"value\":\"Xử lý tạm thời\"}," +
            "{\"op\":\"set\",\"field\":\"titleSize\",\"value\":14,\"quote\":\"cỡ chữ tiêu đề mục để 14\"}," +
            "{\"op\":\"set\",\"field\":\"tagPlacement\",\"value\":\"above\",\"quote\":\"nhãn để lên trên\"}," +
            "{\"op\":\"addFontReplacement\",\"find\":\"Arial\",\"replace\":\"Times New Roman\",\"quote\":\"cỡ chữ tiêu đề mục để 14\"}" +
            "]}";

        [Fact]
        public void Extra_ai_changes_not_in_request_are_dropped()
        {
            var cur = RuleSet.CreateDefault();
            var p = Feedback.FilterRelevant(Feedback.Parse(Extra, cur), "cỡ chữ tiêu đề mục để 14", cur);
            Assert.Single(p.Changes);
            Assert.Equal("titleSize", p.Changes[0].Field);
            Assert.Equal(14, p.Result.TitleSize);
            Assert.Equal(cur.SectionTitles[1], p.Result.SectionTitles[1]);   // tiêu đề không đổi
            Assert.Equal("right", p.Result.TagPlacement);                      // câu trích bịa → bỏ
            Assert.DoesNotContain(p.Result.FontReplacements, f => f.Find == "Arial");
            var txt = p.PreviewText();
            Assert.Contains("theo góp ý: \u201Ccỡ chữ tiêu đề mục để 14\u201D", txt);
            Assert.Contains("Đã bỏ 4", txt);
        }

        [Fact]
        public void Gia_case_titles_proposed_for_qpn_request_are_all_dropped()
        {
            var cur = RuleSet.CreateDefault();
            var reply = "{\"summary\":\"x\",\"changes\":[" + string.Join(",", Enumerable.Range(1, 5).Select(i =>
                "{\"op\":\"setTitle\",\"section\":" + i + ",\"value\":\"tiêu đề " + i + "\",\"quote\":\"chỉ lấy tên lỗi không lấy số lượng\"}")) + "]}";
            var p = Feedback.FilterRelevant(Feedback.Parse(reply, cur), GiaText, cur);
            Assert.Empty(p.Changes);
            Assert.Null(p.Result);
            Assert.Contains(Feedback.NoFitMessage, p.PreviewText());
        }

        [Fact]
        public void No_quote_or_no_text_means_no_proposal()
        {
            var cur = RuleSet.CreateDefault();
            var p = Feedback.FilterRelevant(Feedback.Parse("{\"changes\":[{\"op\":\"set\",\"field\":\"titleSize\",\"value\":14}]}", cur), "cỡ chữ tiêu đề mục để 14", cur);
            Assert.Empty(p.Changes);
            p = Feedback.FilterRelevant(Feedback.Parse(Extra, cur), "", cur);
            Assert.Empty(p.Changes);
            Assert.Equal("Chưa hiểu yêu cầu — nhắn Tiểu Đệ trong chat kèm ảnh.", Feedback.NoFitMessage);
        }

        [Fact]
        public void Prompt_forbids_extra_changes_and_requires_quote()
        {
            var sp = Feedback.SystemPrompt();
            Assert.Contains("CẤM thêm thay đổi", sp);
            Assert.Contains("\"quote\"", sp);
        }

        [Fact]
        public async Task Image_is_read_by_vision_model_then_text_model_proposes()
        {
            byte[] textGotImg = new byte[] { 9 }; string textUser = null, visionModelUsed = null;
            var vision = new FakeChat { Model = "qwen2.5vl:3b", Reply = (s, u, img) => { visionModelUsed = "vl"; Assert.NotNull(img); return "ĐỐI SÁCH CẢI TIẾN MODEL Q8 SUB"; } };
            var text = new FakeChat { Model = "qwen3:4b", Vision = false, Reply = (s, u, img) => { textGotImg = img; textUser = u; return "{\"summary\":\"x\",\"changes\":[]}"; } };
            var p = await Feedback.AskAsync(text, "cỡ chữ bìa 20", new FeedbackContext(), RuleSet.CreateDefault(), new byte[] { 1, 2 }, "image/png", CancellationToken.None, vision);
            Assert.Equal("vl", visionModelUsed);
            Assert.Null(textGotImg);
            Assert.Contains("ĐỐI SÁCH CẢI TIẾN MODEL Q8 SUB", textUser);
            Assert.Contains("qwen2.5vl:3b", p.ImageNote);
            Assert.Contains("qwen3:4b", p.ImageNote);
        }
    }
}

namespace DoiSach.Tests
{
    using DoiSach.Engine;
    using Xunit;

    public class TwoModelTests
    {
        [Fact]
        public void Defaults_are_qwen3_text_and_qwen25vl_vision()
        {
            var s = new AiSettings();
            Assert.Equal("qwen3:4b", s.OllamaModel);
            Assert.Equal("qwen2.5vl:3b", s.OllamaVisionModel);
        }

        [Fact]
        public void Old_settings_with_one_vl_model_are_migrated()
        {
            var s = AiSettings.FromJson("{\"provider\":\"ollama\",\"ollamaModel\":\"qwen2.5vl:3b\"}");
            Assert.Equal("qwen3:4b", s.OllamaModel);
            Assert.Equal("qwen2.5vl:3b", s.OllamaVisionModel);
            var t = AiSettings.FromJson("{\"provider\":\"ollama\",\"ollamaModel\":\"llama3.2\"}");
            Assert.Equal("llama3.2", t.OllamaModel);
            Assert.Equal("qwen2.5vl:3b", t.OllamaVisionModel);
            var u = AiSettings.FromJson(MiniJson.Serialize(new AiSettings { OllamaModel = "a", OllamaVisionModel = "b" }.ToDict()));
            Assert.Equal("a", u.OllamaModel); Assert.Equal("b", u.OllamaVisionModel);
        }

        [Fact]
        public void Vision_factory_uses_vision_model_with_long_timeout()
        {
            var v = AiFactory.CreateVision(new AiSettings { Provider = "ollama" }, null);
            Assert.Equal("qwen2.5vl:3b", v.Model);
            var w = AiFactory.CreateVision(new AiSettings { Provider = "ollama", OllamaVisionModel = "" }, null);
            Assert.Equal("qwen3:4b", w.Model);
            Assert.Null(AiFactory.CreateVision(new AiSettings { Provider = "ollama", Enabled = false }, null));
        }

        [Fact]
        public void Qwen3_thinking_is_turned_off_and_think_block_removed()
        {
            Assert.Contains("\"think\":false", OllamaChat.BuildChatBody("qwen3:4b", "Trả về đúng 1 JSON", "x", null));
            Assert.Contains("\"think\":false", OllamaChat.BuildChatBody("qwen3:4b", "a", "b", null));
            Assert.DoesNotContain("think", OllamaChat.BuildChatBody("qwen2.5vl:3b", "a", "b", new byte[] { 1 }));
            Assert.NotNull(MiniJson.Parse(OllamaChat.BuildChatBody("qwen3:4b", "Trả về đúng 1 JSON", "x", null)));
            Assert.Equal("{\"ok\":true}", OllamaChat.StripThink("<think>\nhmm…\n</think>\n{\"ok\":true}"));
            Assert.Equal("Xước", OllamaChat.StripThink("Xước"));
        }
    }
}

namespace DoiSach.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using DoiSach.Engine;
    using Xunit;

    sealed class MucAi : IAiAssist, IAiMuc
    {
        public Func<string, int?> F; public int Calls;
        public string LastError => null;
        public ProductionInfo ExtractProductionInfo(string a, string b, int i) => null;
        public int? ClassifySlide(string t) => null;
        public string ReadQpnSymptom(byte[] img, string mime) => null;
        public int? ClassifyMuc(string t) { Calls++; return F(t); }
    }

    public class SevenMucTests
    {
        static RuleSet R7() { var r = RuleSet.CreateDefault7(); r.DefectNameFromQpn = false; return r; }

        static List<string> Titles(string pptx)
        {
            var p = PptxPackage.Open(pptx);
            return p.SlideParts().Select(x => TextEdit.TextBoxes(p.Xml(x)).Select(b => b.Text).FirstOrDefault(t => System.Text.RegularExpressions.Regex.IsMatch(t, @"^\d\. ")) ?? "").ToList();
        }

        [Fact]
        public void Q8_gets_seven_muc_with_new_titles_and_original_untouched()
        {
            var before = File.ReadAllBytes(Paths.Q8);
            var outp = Paths.Tmp("q8-7muc.pptx");
            var r = new Normalizer(R7()).Run(Paths.Q8, outp);
            Assert.Equal(before, File.ReadAllBytes(Paths.Q8));
            Assert.Equal(new[] { 1, 2, 3, 4, 5, 6, 7 }, r.Slides.Select(s => s.Muc).ToArray());
            var t = Titles(outp);
            Assert.Contains("1. HIỆN TRẠNG", t);
            Assert.Contains("2. NGUYÊN NHÂN", t);
            Assert.Contains("3. PHƯƠNG PHÁP XỬ LÝ TẠM THỜI", t);
            Assert.Contains("4. NỘI DUNG CẢI TIẾN", t);
            Assert.Contains("5. ĐỐI SÁCH KIỂM SOÁT", t);
            Assert.Contains("6. HIỆU QUẢ CẢI TIẾN", t);
            Assert.Equal(r.SlidesBefore, r.SlidesAfter);   // giữ nguyên slide
            // chạy lại trên file đã chuẩn hóa: vẫn đúng mục (từ khóa nhận được tiêu đề mới)
            var r2 = new Normalizer(R7()).Run(outp, Paths.Tmp("q8-7muc-2.pptx"));
            Assert.Equal(new[] { 1, 2, 3, 4, 5, 6, 7 }, r2.Slides.Select(s => s.Muc).ToArray());
        }

        [Fact]
        public void Old_default_rules_are_unchanged_for_mcp()
        {
            var r = new Normalizer(RuleSet.CreateDefault()).Run(Paths.Q8, Paths.Tmp("q8-old.pptx"));
            Assert.Contains(r.Changes, c => c.Contains("\"3. CẢI TIẾN TRONG SẢN XUẤT\""));
            Assert.Equal("", RuleSet.CreateDefault().StatusTitle);
        }

        [Fact]
        public void User_override_moves_slide_and_retitles_it()
        {
            var n = new Normalizer(R7()) { MucOverride = new Dictionary<int, int> { [6] = 7 } };
            var outp = Paths.Tmp("q8-ov.pptx");
            var r = n.Run(Paths.Q8, outp);
            var s6 = r.Slides.Single(s => s.OrigIndex == 6);
            Assert.Equal(7, s6.Muc); Assert.True(s6.ByUser); Assert.Equal(6, s6.RuleMuc);
            Assert.Equal("6. HIỆU QUẢ CẢI TIẾN", Titles(outp)[5]);
        }

        [Fact]
        public void Ai_classifies_all_slides_and_rules_are_fallback()
        {
            var ai = new MucAi { F = t => t.Contains("TẠM THỜI") ? 4 : (int?)null };
            var r = new Normalizer(R7(), ai) { AiClassifyAll = true }.Run(Paths.Q8, Paths.Tmp("q8-ai.pptx"));
            Assert.Equal(6, ai.Calls);                                     // mọi slide trừ bìa
            Assert.True(r.Slides.Single(s => s.Muc == 4).ByAi);
            Assert.Equal(new[] { 1, 2, 3, 4, 5, 6, 7 }, r.Slides.Select(s => s.Muc).ToArray()); // AI không trả lời → quy tắc
            var wrong = new MucAi { F = t => 5 };
            var r2 = new Normalizer(R7(), wrong) { AiClassifyAll = true }.Run(Paths.Q8, Paths.Tmp("q8-ai2.pptx"));
            Assert.All(r2.Slides.Skip(1), s => Assert.Equal(5, s.Muc));
            Assert.Contains(r2.AiFilled, x => x.Contains("quy tắc xếp mục 7"));
            var r3 = new Normalizer(R7(), wrong) { AiClassifyAll = true, MucOverride = new Dictionary<int, int> { [7] = 7 } }.Run(Paths.Q8, Paths.Tmp("q8-ai3.pptx"));
            Assert.Equal(7, r3.Slides.Last().Muc);                          // anh chọn thắng AI
        }

        [Fact]
        public void Text_edit_changes_one_box_into_new_file()
        {
            var outp = Paths.Tmp("q8-n.pptx");
            var r = new Normalizer(R7()).Run(Paths.Q8, outp);
            var p = PptxPackage.Open(outp);
            var part = r.Slides[3].Part;
            var box = TextEdit.TextBoxes(p.Xml(part)).First();
            var e = Paths.Tmp("q8-e.pptx");
            Assert.Equal(1, TextEdit.Apply(outp, e, new[] { (part, box.Id, "Dòng 1\nDòng 2") }));
            var q = PptxPackage.Open(e);
            Assert.Equal("Dòng 1\nDòng 2", TextEdit.TextBoxes(q.Xml(part)).Single(b => b.Id == box.Id).Text);
            Assert.Throws<InvalidOperationException>(() => TextEdit.Apply(outp, outp, new (string, string, string)[0]));
        }

        [Fact]
        public void Mapping_between_sections_and_muc()
        {
            Assert.Equal(1, RuleSet.MucOf(0, false, false, true));
            Assert.Equal(2, RuleSet.MucOf(1, true, false));
            Assert.Equal(3, RuleSet.MucOf(1, false, true));
            Assert.Equal(2, RuleSet.MucOf(1, true, true));
            Assert.Equal(7, RuleSet.MucOf(5, false, false));
            Assert.Equal(8, RuleSet.MucNames.Length);
        }

        [Fact]
        public void Think_text_without_open_tag_is_removed()
        {
            Assert.Equal("{\"muc\": 7}", OllamaChat.StripThink("Okay, let me think...\n</think>\n\n{\"muc\": 7}"));
        }

        [Fact]
        public void Caching_ai_asks_once_per_slide_text()
        {
            var ai = new MucAi { F = t => 4 };
            var c = new DoiSach.App.CachingAi(ai);
            Assert.Equal(4, c.ClassifyMuc("x")); Assert.Equal(4, c.ClassifyMuc("x")); Assert.Equal(4, c.ClassifyMuc("y"));
            Assert.Equal(2, ai.Calls);
        }
    }
}
