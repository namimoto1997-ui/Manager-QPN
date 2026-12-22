using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using DoiSach.Engine;
using Xunit;

namespace DoiSach.Tests
{
    // 1.1.0 — mỗi quy tắc trong Quy-tac-chuan-hoa-doi-sach_tong-hop.md có ít nhất 1 test.
    public class ChuanHoaTests
    {
        static readonly XNamespace A = "http://schemas.openxmlformats.org/drawingml/2006/main";
        static readonly XNamespace P = "http://schemas.openxmlformats.org/presentationml/2006/main";
        static readonly string A185 = Path.Combine(Paths.Home, "workspace/doi-sach-edit/a185/orig.pptx");
        const string QpnReply = "Model: A185F\nPart name: BRACKET- FRONT\nOccur Date: 03/12/2026\nSymptom: -Thừa Nhựa: 1ea\n";
        static readonly DateTime Day = new DateTime(2026, 12, 11);

        sealed class FakeAi : IAiAssist, IAiQpn
        {
            readonly string _r; public FakeAi(string r) { _r = r; }
            public ProductionInfo ExtractProductionInfo(string a, string b, int c) => null;
            public int? ClassifySlide(string t) => null;
            public string ReadQpnSymptom(byte[] i, string m) => null;
            public string ReadQpnFields(byte[] i, string m) => _r;
            public string LastError => null;
        }

        sealed class Out
        {
            public NormalizeResult R; public string Path; public List<XDocument> Slides; public string ShaIn, ShaAfter;
        }

        static Out Run(IAiAssist ai, string input = null)
        {
            input = input ?? A185;
            var o = new Out { ShaIn = Paths.Sha(input), Path = Paths.Tmp("out.pptx") };
            var c = new ChuanHoa(ai) { Today = Day };
            o.R = c.Run(input, o.Path);
            o.ShaAfter = Paths.Sha(input);
            if (!o.R.NotDoiSach)
            {
                var p = PptxPackage.Open(o.Path);
                o.Slides = p.SlideParts().Select(sp => p.Xml(sp)).ToList();
            }
            return o;
        }

        static readonly Lazy<Out> WithAi = new Lazy<Out>(() => Run(new FakeAi(QpnReply)));
        static readonly Lazy<Out> NoAi = new Lazy<Out>(() => Run(null));

        static IEnumerable<XElement> Paras(XDocument d) => d.Descendants(A + "p");
        static string PT(XElement p) => string.Concat(p.Descendants(A + "t").Select(t => t.Value));
        static string Title(XDocument d)
        {
            var sps = d.Descendants(P + "sp").Select(sp => new { sp, g = Shape.From(sp) })
                .Where(x => x.g.HasGeom && x.g.Y < Shape.Cm(2.0) && Shape.TextOf(x.sp).Trim().Length > 0).OrderBy(x => x.g.Y).ToList();
            return sps.Count == 0 ? "" : Shape.TextOf(sps[0].sp).Trim();
        }
        static XElement ParaStarting(XDocument d, string start) => Paras(d).First(p => PT(p).StartsWith(start));

        // ---------------- quy tắc 5: tên file
        [Fact]
        public void FileName_Rule5()
        {
            Assert.Equal("(CTMS)_mqis_ĐỐI SÁCH CẢI TIẾN MODEL A185 FRONT LỖI THỪA NHỰA 03.12.2026.pptx",
                ChuanHoa.FileNameFor("A185 Front", "Thừa Nhựa", "03/12/2026"));
        }

        [Fact]
        public void FileName_FromRun()
        {
            Assert.Equal("(CTMS)_mqis_ĐỐI SÁCH CẢI TIẾN MODEL A185 FRONT LỖI THỪA NHỰA 03.12.2026.pptx", WithAi.Value.R.SuggestedFileName);
        }

        [Fact]
        public void OutputPath_NeverOverwritesOriginal()
        {
            var d = Path.GetDirectoryName(Paths.Tmp("x"));
            var input = Path.Combine(d, "a.pptx"); File.WriteAllText(input, "x");
            Assert.NotEqual(Path.GetFullPath(input), ChuanHoa.OutputPathFor(input, "a.pptx"));
            var taken = Path.Combine(d, "b.pptx"); File.WriteAllText(taken, "x");
            Assert.EndsWith("b (2).pptx", ChuanHoa.OutputPathFor(input, "b.pptx"));
        }

        [Fact]
        public void Original_Untouched()
        {
            Assert.Equal(WithAi.Value.ShaIn, WithAi.Value.ShaAfter);
        }

        // ---------------- quy tắc QPN: Model / Item / ngày / tên lỗi
        [Theory]
        [InlineData("A185F", "A185")]
        [InlineData("A165", "A165")]
        [InlineData("F976", "F976")]
        public void BaseModel_DropsSuffix(string raw, string want) => Assert.Equal(want, ModelItemTable.BaseModel(raw));

        [Fact]
        public void PickItem_ByPartName()
        {
            var it = ModelItemTable.PickItem("A185", "BRACKET- FRONT", ModelItemTable.Default, out var inTable);
            Assert.True(inTable);
            Assert.Equal("Front", it, ignoreCase: true);
        }

        [Fact]
        public void ModelItem_CsvMatchesDefault()
        {
            var csv = Path.Combine(Paths.Home, "workspace/your_files/doi-sach-drive/Bang-Model-Item.csv");
            if (!File.Exists(csv)) return;
            var t = ModelItemTable.LoadCsv(csv);
            Assert.NotEmpty(t);
            Assert.Contains(t, x => x.Key == "A185");
        }

        [Fact]
        public void QpnReply_Parse()
        {
            var q = QpnParse.FromAiReply(QpnReply);
            Assert.Equal("A185F", q.ModelRaw);
            Assert.Equal("03/12/2026", q.OccurDate);
            Assert.Equal("Thừa Nhựa", q.Loi);
            Assert.Contains("FRONT", q.PartName);
        }

        [Fact]
        public void QpnReply_Unreadable()
        {
            var q = QpnParse.FromAiReply("Model: KHÔNG CÓ\nPart name: KHÔNG CÓ\nOccur Date: KHÔNG CÓ\nSymptom: KHÔNG CÓ");
            Assert.True(q == null || (q.ModelRaw == null && q.Loi == null));
        }

        [Theory]
        [InlineData("3/12/2026", "03/12/2026")]
        [InlineData("03.12.2026", "03/12/2026")]
        public void NormDate(string s, string want) => Assert.Equal(want, QpnParse.NormDate(s));

        [Fact]
        public void NoAi_StillRuns_WithWarning()
        {
            var o = NoAi.Value;
            Assert.False(o.R.NotDoiSach);
            Assert.Equal(8, o.Slides.Count);
            Assert.Contains(o.R.Warnings, w => w.Contains("QPN"));
        }

        // ---------------- quy tắc 15: chính tả — chỉ từ điển cố định
        [Fact]
        public void Spell_WholeWordOnly()
        {
            Assert.Equal("không phát hiện", SpellDict.Apply("không phtas hiện", SpellDict.Default));
            Assert.Equal("Point", SpellDict.Apply("Poin", SpellDict.Default));
            Assert.Equal("Points", SpellDict.Apply("Points", SpellDict.Default));
            Assert.Equal("chữ bình thường", SpellDict.Apply("chữ bình thường", SpellDict.Default));
        }

        [Fact]
        public void Spell_FileRoundTrip()
        {
            var d = SpellDict.Parse(SpellDict.ToText(SpellDict.Default));
            Assert.Equal(SpellDict.Default.Count, d.Count);
            Assert.Equal("phát", d.First(x => x.Key == "phtas").Value);
        }

        [Fact]
        public void Spell_AppliedInDeck()
        {
            var all = string.Concat(WithAi.Value.Slides.SelectMany(Paras).Select(PT));
            Assert.DoesNotContain("phtas", all);
            Assert.Contains("không phát hiện", all);
        }

        // ---------------- quy tắc 3: thứ tự + tiêu đề chuẩn
        [Fact]
        public void Order_And_Muc()
        {
            Assert.Equal(new[] { 1, 2, 3, 4, 5, 5, 6, 7 }, WithAi.Value.R.Slides.Select(x => x.Muc).ToArray());
        }

        [Fact]
        public void Titles_Standard()
        {
            var t = WithAi.Value.Slides.Skip(1).Select(Title).ToList();
            Assert.Equal(new[] { "1. HIỆN TRẠNG", "2. NGUYÊN NHÂN", "3. XỬ LÍ TẠM THỜI", "4. ĐỐI SÁCH CẢI TIẾN", "4. ĐỐI SÁCH CẢI TIẾN", "5. ĐỐI SÁCH KIỂM SOÁT", "6. HIỆU QUẢ CẢI TIẾN" }, t);
        }

        [Fact]
        public void Titles_16pt_Bold()
        {
            foreach (var d in WithAi.Value.Slides.Skip(1))
            {
                var r = d.Descendants(A + "r").First(x => PT(x.Parent) == Title(d));
                Assert.Equal("1600", (string)r.Element(A + "rPr").Attribute("sz"));
                Assert.Equal("1", (string)r.Element(A + "rPr").Attribute("b"));
            }
        }

        [Fact]
        public void Ovals_ExactText_12pt_NoMidWordBreak()
        {
            var want = new[] { "Hiện trạng", "Nguyên nhân", "Xử lí tạm thời", "Đối sách cải tiến", "Đối sách cải tiến", "Đối sách kiểm soát", "Hiệu quả cải tiến" };
            var s = WithAi.Value.Slides;
            for (int i = 1; i < s.Count; i++)
            {
                var ov = s[i].Descendants(P + "sp").FirstOrDefault(sp => (string)sp.Element(P + "spPr")?.Element(A + "prstGeom")?.Attribute("prst") == "ellipse");
                Assert.NotNull(ov);
                Assert.Equal(want[i - 1], Shape.TextOf(ov).Trim());
                Assert.All(ov.Descendants(A + "rPr"), r => Assert.Equal("1200", (string)r.Attribute("sz")));
                var bp = ov.Descendants(A + "bodyPr").First();
                if (Shape.From(ov).Cx < Shape.Cm(3)) { Assert.Equal("0", (string)bp.Attribute("lIns")); Assert.Equal("0", (string)bp.Attribute("rIns")); }
            }
        }

        // ---------------- quy tắc 6: bìa
        [Fact]
        public void Cover_Text_And_Centered()
        {
            var d = WithAi.Value.Slides[0];
            var paras = Paras(d).Where(p => PT(p).Trim().Length > 0 && PT(p).Contains("ĐỐI SÁCH") || PT(p).StartsWith("LỖI")).ToList();
            Assert.Contains(paras, p => PT(p) == "ĐỐI SÁCH CẢI TIẾN MODEL A185 FRONT");
            Assert.Contains(paras, p => PT(p) == "LỖI THỪA NHỰA");
            Assert.All(paras, p => Assert.Equal("ctr", (string)p.Element(A + "pPr")?.Attribute("algn")));
            Assert.All(paras.SelectMany(p => p.Elements(A + "r")), r => Assert.Equal("2400", (string)r.Element(A + "rPr").Attribute("sz")));
        }

        [Fact]
        public void Cover_SignatureTable_BlackBorders_WhiteFill_BoldBlack()
        {
            var d = WithAi.Value.Slides[0];
            var tbl = d.Descendants(A + "tbl").Single();
            var text = string.Join("|", tbl.Descendants(A + "tc").Select(tc => string.Concat(tc.Descendants(A + "t").Select(t => t.Value))));
            foreach (var w in new[] { "Approval", "Creator", "Check", "Confirm", "Position", "PIC", "Manager", "Date" }) Assert.Contains(w, text);
            foreach (var tc in tbl.Descendants(A + "tc").Where(t => t.Attribute("hMerge") == null && t.Attribute("vMerge") == null))
            {
                var pr = tc.Element(A + "tcPr");
                foreach (var ln in new[] { "lnL", "lnR", "lnT", "lnB" })
                    Assert.Equal("000000", (string)pr.Element(A + ln).Descendants(A + "srgbClr").First().Attribute("val"));
                // thứ tự: 4 viền trước, fill sau (PowerPoint 2013 bỏ viền nếu sai thứ tự)
                var names = pr.Elements().Select(e => e.Name.LocalName).ToList();
                Assert.Equal(new[] { "lnL", "lnR", "lnT", "lnB" }, names.Take(4).ToArray());
                Assert.Contains(names[4], new[] { "noFill", "solidFill" });
            }
            foreach (var r in tbl.Descendants(A + "r"))
            {
                var rp = r.Element(A + "rPr");
                Assert.Equal("1", (string)rp.Attribute("b"));
                Assert.Equal("000000", (string)rp.Descendants(A + "srgbClr").First().Attribute("val"));
            }
            Assert.Empty(d.Descendants(P + "pic"));
        }

        [Fact]
        public void Cover_SignatureTable_IdenticalToApprovedA185()
        {
            var refFile = Path.Combine(Paths.Home, "workspace/your_files/doi-sach-drive/a185/(CTMS)_mqis_ĐỐI SÁCH CẢI TIẾN MODEL A185 FRONT LỖI THỪA NHỰA 03.12.2026.pptx");
            if (!File.Exists(refFile)) return;
            var rp = PptxPackage.Open(refFile);
            var want = rp.Xml(rp.SlideParts()[0]).Descendants(A + "tbl").Single();
            var got = WithAi.Value.Slides[0].Descendants(A + "tbl").Single();
            Assert.True(XNode.DeepEquals(want, got));
            var wf = want.Ancestors(P + "graphicFrame").First().Element(P + "xfrm");
            var gfx = got.Ancestors(P + "graphicFrame").First().Element(P + "xfrm");
            Assert.True(XNode.DeepEquals(wf, gfx));
        }

        // ---------------- quy tắc 7: Hiện trạng (ảnh QPN)
        [Fact]
        public void Status_QpnPicture_Geometry()
        {
            var d = WithAi.Value.Slides[1];
            var pic = Shape.From(d.Descendants(P + "pic").Single());
            Assert.Equal(Shape.Cm(3.5), pic.X, Shape.Cm(0.05));
            Assert.Equal(Shape.Cm(2.0), pic.Y, Shape.Cm(0.05));
            Assert.True(pic.Cy <= Shape.Cm(11.65));
            Assert.True(pic.Y + pic.Cy <= 5143500);
        }

        // ---------------- quy tắc 8: Nguyên nhân
        [Fact]
        public void Cause_Headings_Arrow_Bold()
        {
            var d = WithAi.Value.Slides[2];
            foreach (var h in new[] { "Nguyên nhân:", "Nguyên nhân lọt lỗi:" })
            {
                var p = Paras(d).First(x => PT(x) == h);
                Assert.Equal("Ø", (string)p.Element(A + "pPr").Element(A + "buChar").Attribute("char"));
                Assert.All(p.Elements(A + "r"), r => Assert.Equal("1", (string)r.Element(A + "rPr").Attribute("b")));
            }
        }

        [Fact]
        public void Cause_Points_Dash_BoldName_FlushLeft()
        {
            var d = WithAi.Value.Slides[2];
            var p = ParaStarting(d, "- Lỗi thiếu nhựa:");
            var ppr = p.Element(A + "pPr");
            Assert.Equal("0", (string)ppr.Attribute("marL") ?? "0");
            Assert.Equal("0", (string)ppr.Attribute("indent") ?? "0");
            Assert.NotNull(ppr.Element(A + "buNone"));
            var runs = p.Elements(A + "r").ToList();
            Assert.Equal("1", (string)runs[0].Element(A + "rPr").Attribute("b"));
            Assert.Equal("0", (string)runs.Last().Element(A + "rPr").Attribute("b"));
            // đoạn bị ngắt dòng được nối lại
            Assert.Contains("bỏ 5 short đầu", PT(p));
            Assert.Equal("square", (string)d.Descendants(A + "bodyPr").First(b => b.Parent.Descendants(A + "t").Any(t => t.Value.Contains("thiếu nhựa"))).Attribute("wrap"));
        }

        [Fact]
        public void Cause_Box_RightOfDottedLine()
        {
            var d = WithAi.Value.Slides[2];
            var body = d.Descendants(P + "sp").First(sp => Shape.TextOf(sp).Contains("Lỗi thiếu nhựa"));
            Assert.Equal(Shape.Cm(2.87), Shape.From(body).X, Shape.Cm(0.05));
        }

        // ---------------- quy tắc 9 + 11: Xử lí tạm thời / Đối sách kiểm soát
        [Fact]
        public void Temp_DashLines_NoAutoBullet()
        {
            var d = WithAi.Value.Slides[3];
            var ps = Paras(d).Where(p => PT(p).StartsWith("- ")).ToList();
            Assert.Equal(4, ps.Count);
            Assert.All(ps, p => Assert.NotNull(p.Element(A + "pPr").Element(A + "buNone")));
            Assert.All(ps, p => Assert.Equal("150000", (string)p.Element(A + "pPr").Element(A + "lnSpc").Element(A + "spcPct").Attribute("val")));
        }

        [Fact]
        public void Control_DashLines_SingleSpaceAfterDash()
        {
            var d = WithAi.Value.Slides[6];
            var ps = Paras(d).Where(p => PT(p).StartsWith("-")).Select(PT).ToList();
            Assert.Equal(5, ps.Count);
            Assert.All(ps, t => Assert.Matches(@"^- \S", t));
            Assert.Contains("- Đào tạo hàng ngày lúc 10h10-10h20 và 15h10-15h20..", ps);
        }

        // ---------------- quy tắc 10: Đối sách cải tiến — dòng Lỗi + Trước/Sau
        [Fact]
        public void Improve_LoiLine_TodayDate_KeepCongDoan()
        {
            var d = WithAi.Value.Slides[4];
            var p = Paras(d).First(x => PT(x).StartsWith("Lỗi "));
            Assert.Equal("Lỗi Thừa Nhựa (Áp dụng cải tiến 11/12/2026 - Công đoạn Đúc)", PT(p));
            Assert.Equal("Ø", (string)p.Element(A + "pPr").Element(A + "buChar").Attribute("char"));
        }

        [Fact]
        public void Improve_OnlyFirstSlideGetsLoiLine_WhenOneDefect()
        {
            var d = WithAi.Value.Slides[5];
            Assert.DoesNotContain(Paras(d), x => PT(x).StartsWith("Lỗi ") && PT(x).Contains("Áp dụng cải tiến"));
        }

        [Fact]
        public void Improve_TruocSau_Colors()
        {
            var d = WithAi.Value.Slides[5];
            var truoc = d.Descendants(A + "r").Where(r => r.Element(A + "t").Value == "Trước:").ToList();
            var sau = d.Descendants(A + "r").Where(r => r.Element(A + "t").Value == "Sau:").ToList();
            Assert.Equal(2, truoc.Count); Assert.Equal(2, sau.Count);
            Assert.All(truoc, r => Assert.Equal("FF0000", (string)r.Descendants(A + "srgbClr").First().Attribute("val")));
            Assert.All(sau, r => Assert.Equal("0000FF", (string)r.Descendants(A + "srgbClr").First().Attribute("val")));
            Assert.All(truoc.Concat(sau), r => Assert.StartsWith("+ ", PT(r.Parent)));
        }

        [Fact]
        public void Improve_Tags_8pt()
        {
            var d = WithAi.Value.Slides[4];
            foreach (var w in new[] { "Trước cải tiến", "Sau cải tiến" })
            {
                var sp = d.Descendants(P + "sp").First(x => Shape.TextOf(x).Trim() == w);
                Assert.All(sp.Descendants(A + "rPr"), r => Assert.Equal("800", (string)r.Attribute("sz")));
            }
        }

        // ---------------- quy tắc 2: font Times New Roman, cỡ chữ
        [Fact]
        public void Fonts_AllTimesNewRoman()
        {
            foreach (var d in WithAi.Value.Slides)
                foreach (var f in d.Descendants().Where(e => (e.Name == A + "latin" || e.Name == A + "ea" || e.Name == A + "cs") && e.Parent.Name != A + "buFont"))
                    Assert.Equal("Times New Roman", (string)f.Attribute("typeface"));
        }

        [Fact]
        public void Body_12pt()
        {
            var d = WithAi.Value.Slides[3];
            foreach (var p in Paras(d).Where(p => PT(p).StartsWith("- ")))
                Assert.All(p.Elements(A + "r"), r => Assert.Equal("1200", (string)r.Element(A + "rPr").Attribute("sz")));
        }

        // ---------------- quy tắc 13: thiếu mục → slide chờ; skip file không phải đối sách
        [Fact]
        public void Skip_SingleSlideQpn()
        {
            var f = Directory.Exists(Paths.Drive) ? Directory.GetFiles(Paths.Drive, "260627048.pptx", SearchOption.AllDirectories).FirstOrDefault() : null;
            if (f == null) return;
            var o = Run(null, f);
            Assert.True(o.R.NotDoiSach);
        }

        [Fact]
        public void Placeholders_ForMissingSections()
        {
            // bỏ slide Hiệu quả + Đối sách kiểm soát của A185 → phải sinh 2 slide chờ, slide cuối = Hiệu quả
            var src = Paths.Tmp("cut.pptx");
            File.Copy(A185, src);
            var pkg = PptxPackage.Open(src);
            var parts = pkg.SlideParts();
            Assert.True(parts.Count == 8);
            pkg.DeleteSlide(parts[7]); pkg.DeleteSlide(parts[6]);
            var src2 = Paths.Tmp("cut2.pptx");
            pkg.Save(src2); src = src2;
            var o = Run(new FakeAi(QpnReply), src);
            var mucs = o.R.Slides.Select(x => x.Muc).ToArray();
            Assert.Equal(6, mucs[mucs.Length - 2]);
            Assert.Equal(7, mucs.Last());
            Assert.Equal("6. HIỆU QUẢ CẢI TIẾN", Title(o.Slides.Last()));
            Assert.Contains(o.R.Changes, c => c.Contains("slide chờ"));
        }

        [Fact]
        public void Drive_Sample_NoErrors()
        {
            if (!Directory.Exists(Paths.Drive)) return;
            var files = Directory.GetFiles(Paths.Drive, "*.pptx", SearchOption.AllDirectories).OrderBy(x => x, StringComparer.Ordinal).Where((x, i) => i % 20 == 0).ToList();
            foreach (var f in files) new ChuanHoa(null).Run(f, Paths.Tmp("d.pptx"));
        }
    }
}
