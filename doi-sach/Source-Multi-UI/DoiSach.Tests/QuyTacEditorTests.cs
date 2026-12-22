using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using DoiSach.Engine;
using Xunit;

namespace DoiSach.Tests
{
    public class QuyTacEditorTests
    {
        [Fact]
        public void NormalizeCause_BoldsCommaSeparatedDefectNameOnly()
        {
            if (!OperatingSystem.IsWindows()) return;
            var dir = Path.Combine(Path.GetTempPath(), "ds-cause-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var image = Path.Combine(dir, "fake-qpn.png");
                File.WriteAllBytes(image, Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVQIHWP4z8DwHwAFgAI/ScL/nwAAAABJRU5ErkJggg=="));
                var pictured = Path.Combine(dir, "pictured.pptx");
                File.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", "cover-one-line.pptx"), pictured);
                dynamic powerpoint = Activator.CreateInstance(Type.GetTypeFromProgID("PowerPoint.Application"));
                bool startedWithoutPresentations = powerpoint.Presentations.Count == 0;
                try
                {
                    dynamic presentation = powerpoint.Presentations.Open(pictured, 0, 0, 0);
                    try { presentation.Slides[2].Shapes.AddPicture(image, 0, -1, 100, 100, 400, 300); presentation.Save(); }
                    finally { presentation.Close(); }
                }
                finally { if (startedWithoutPresentations && powerpoint.Presentations.Count == 0) powerpoint.Quit(); }
                var pkg = PptxPackage.Open(pictured);
                var part = pkg.SlideParts()[2];
                var doc = pkg.Xml(part);
                var tree = doc.Descendants(Ns.P + "spTree").Single();
                var body = new System.Xml.Linq.XElement(Ns.P + "sp",
                    new System.Xml.Linq.XElement(Ns.P + "nvSpPr",
                        new System.Xml.Linq.XElement(Ns.P + "cNvPr", new System.Xml.Linq.XAttribute("id", "3"), new System.Xml.Linq.XAttribute("name", "Cause body")),
                        new System.Xml.Linq.XElement(Ns.P + "cNvSpPr", new System.Xml.Linq.XAttribute("txBox", "1")),
                        new System.Xml.Linq.XElement(Ns.P + "nvPr")),
                    new System.Xml.Linq.XElement(Ns.P + "spPr",
                        new System.Xml.Linq.XElement(Ns.A + "xfrm",
                            new System.Xml.Linq.XElement(Ns.A + "off", new System.Xml.Linq.XAttribute("x", "1016000"), new System.Xml.Linq.XAttribute("y", "2000000")),
                            new System.Xml.Linq.XElement(Ns.A + "ext", new System.Xml.Linq.XAttribute("cx", "10160000"), new System.Xml.Linq.XAttribute("cy", "3500000")))),
                    new System.Xml.Linq.XElement(Ns.P + "txBody",
                        new System.Xml.Linq.XElement(Ns.A + "bodyPr"), new System.Xml.Linq.XElement(Ns.A + "lstStyle"),
                        CausePara("Nguyên nhân:"),
                        CausePara("- Mẻ, xước: Do jig va chạm sản phẩm"),
                        CausePara("- Hằn: Do công đoạn trước"),
                        CausePara("- Vật tư: Do nhà cung cấp")));
                tree.Add(body);
                pkg.SetXml(part, doc);
                var input = Path.Combine(dir, "input.pptx");
                var output = Path.Combine(dir, "output.pptx");
                pkg.Save(input);
                var ai = new FakeQpnFields();
                var normalized = new ChuanHoa(ai) { Rules = QuyTac.Default, MucOverride = new Dictionary<int, int> { [2] = 2, [3] = 3 } }.Run(input, output);
                Assert.True(ai.Called);
                Assert.True(normalized.Qpn.LoiFromQpn);
                Assert.Equal("QPN (AI đọc ảnh)", normalized.Qpn.Source);
                Assert.Contains("Mẻ Rear", normalized.Qpn.Loi);
                Assert.Contains(normalized.Changes, c => c.Contains("Slide Nguyên nhân: đầu mục"));
                var result = PptxPackage.Open(output);
                var cause = result.SlideParts().Select(p => result.Xml(p)).First(d => d.Descendants(Ns.A + "t").Any(t => t.Value.Contains("Mẻ, xước")));
                foreach (var label in new[] { "Mẻ, xước:", "Hằn:" })
                {
                    var para = cause.Descendants(Ns.A + "p").First(p => string.Concat(p.Descendants(Ns.A + "t").Select(t => t.Value)).Contains(label));
                    var runs = para.Elements(Ns.A + "r").ToList();
                    var before = runs.TakeWhile(r => !r.Element(Ns.A + "t").Value.Contains(":"));
                    Assert.All(before, r => Assert.Equal("1", (string)r.Element(Ns.A + "rPr")?.Attribute("b")));
                    Assert.Contains(runs, r => r.Element(Ns.A + "t").Value.Contains(":") && (string)r.Element(Ns.A + "rPr")?.Attribute("b") == "1");
                    Assert.Contains(runs, r => r.Element(Ns.A + "t").Value.Contains("Do ") && (string)r.Element(Ns.A + "rPr")?.Attribute("b") == "0");
                }
                var unknown = cause.Descendants(Ns.A + "p").First(p => string.Concat(p.Descendants(Ns.A + "t").Select(t => t.Value)).Contains("Vật tư:"));
                Assert.All(unknown.Elements(Ns.A + "r"), r => Assert.Equal("0", (string)r.Element(Ns.A + "rPr")?.Attribute("b")));
                var withoutQpn = Path.Combine(dir, "without-qpn.pptx");
                var fallback = new ChuanHoa { Rules = QuyTac.Default, MucOverride = new Dictionary<int, int> { [2] = 2, [3] = 3 } }.Run(input, withoutQpn);
                Assert.False(fallback.Qpn.LoiFromQpn);
                var fallbackPkg = PptxPackage.Open(withoutQpn);
                var fallbackCause = fallbackPkg.SlideParts().Select(p => fallbackPkg.Xml(p)).First(d => d.Descendants(Ns.A + "t").Any(t => t.Value.Contains("Mẻ, xước")));
                var fallbackPara = fallbackCause.Descendants(Ns.A + "p").First(p => string.Concat(p.Descendants(Ns.A + "t").Select(t => t.Value)).Contains("Mẻ, xước:"));
                Assert.All(fallbackPara.Elements(Ns.A + "r"), r => Assert.Equal("0", (string)r.Element(Ns.A + "rPr")?.Attribute("b")));
                if (OperatingSystem.IsWindows())
                {
                    dynamic reopenedPowerpoint = Activator.CreateInstance(Type.GetTypeFromProgID("PowerPoint.Application"));
                    bool reopenStartedWithoutPresentations = reopenedPowerpoint.Presentations.Count == 0;
                    try
                    {
                        dynamic presentation = reopenedPowerpoint.Presentations.Open(output, -1, 0, 0);
                        try
                        {
                            bool checkedBody = false;
                            for (int slide = 1; slide <= presentation.Slides.Count; slide++)
                                for (int shape = 1; shape <= presentation.Slides[slide].Shapes.Count; shape++)
                                {
                                    dynamic item = presentation.Slides[slide].Shapes[shape];
                                    if (item.HasTextFrame == 0 || item.TextFrame.HasText == 0) continue;
                                    dynamic range = item.TextFrame.TextRange;
                                    if (!((string)range.Text).Contains("Mẻ, xước:")) continue;
                                    Assert.Equal(-1, (int)range.Find("Mẻ, xước:").Font.Bold);
                                    Assert.Equal(0, (int)range.Find("Do jig").Font.Bold);
                                    checkedBody = true;
                                }
                            Assert.True(checkedBody, "PowerPoint did not reopen the formatted cause body.");
                        }
                        finally { presentation.Close(); }
                    }
                    finally { if (reopenStartedWithoutPresentations && reopenedPowerpoint.Presentations.Count == 0) reopenedPowerpoint.Quit(); }
                }
            }
            finally { Directory.Delete(dir, true); }
        }

        static System.Xml.Linq.XElement CausePara(string text) => new System.Xml.Linq.XElement(Ns.A + "p",
            new System.Xml.Linq.XElement(Ns.A + "r", new System.Xml.Linq.XElement(Ns.A + "rPr", new System.Xml.Linq.XAttribute("lang", "vi-VN")), new System.Xml.Linq.XElement(Ns.A + "t", text)));

        sealed class FakeQpnFields : IAiAssist, IAiQpn
        {
            public bool Called;
            public string LastError => null;
            public ProductionInfo ExtractProductionInfo(string a, string b, int c) => null;
            public int? ClassifySlide(string text) => null;
            public string ReadQpnSymptom(byte[] image, string mime) => null;
            public string ReadQpnFields(byte[] image, string mime)
            {
                Called = image.Length > 0 && mime == "image/png";
                return "Model: A185\nPart name: REAR\nSymptom:\n- Mẻ Rear\n- Xước Rear\n- Hằn Rear";
            }
        }

        sealed class FakeChatModel : IChatModel
        {
            readonly string _reply;
            public string LastSystem { get; private set; }
            public string LastUser { get; private set; }
            public FakeChatModel(string reply) { _reply = reply; }
            public string Provider => "Fake";
            public string Model => "fake-model";
            public bool LastImageSent => false;
            public string LastImageNote => null;
            public Task<List<string>> ListModelsAsync(CancellationToken ct) => Task.FromResult(new List<string> { Model });
            public Task<string> CompleteAsync(string system, string user, byte[] image, string imageMime, CancellationToken ct)
            {
                LastSystem = system;
                LastUser = user;
                return Task.FromResult(_reply);
            }
        }

        [Fact]
        public void NormalizeSyntheticCover_SavesAndReopensWithTwoLines()
        {
            var input = Path.Combine(AppContext.BaseDirectory, "Fixtures", "cover-one-line.pptx");
            var dir = Path.Combine(Path.GetTempPath(), "ds-cover-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var source = PptxPackage.Open(input);
                var sourceCover = source.Xml(source.SlideParts()[0]);
                Assert.Single(sourceCover.Descendants(Ns.P + "sp").Where(s => string.Concat(s.Descendants(Ns.A + "t").Select(t => t.Value)).Contains("ĐỐI SÁCH"))
                    .SelectMany(s => s.Descendants(Ns.A + "p")));

                var output = Path.Combine(dir, "normalized.pptx");
                var result = new ChuanHoa { Rules = QuyTac.Default }.Run(input, output);
                Assert.False(result.NotDoiSach, result.NotDoiSachReason);
                Assert.True(result.CoverUpdated);
                Assert.Equal("A185", result.Qpn.Model);
                Assert.Null(result.Qpn.Item);
                var saved = Path.Combine(dir, "saved-and-reopened.pptx");
                File.Copy(output, saved);
                var reopened = PptxPackage.Open(saved);
                var cover = reopened.Xml(reopened.SlideParts()[0]);
                var title = cover.Descendants(Ns.P + "sp").First(s => string.Concat(s.Descendants(Ns.A + "t").Select(t => t.Value)).Contains("ĐỐI SÁCH"));
                var lines = title.Descendants(Ns.A + "p").Select(p => string.Concat(p.Descendants(Ns.A + "t").Select(t => t.Value))).Where(s => s.Length > 0).ToList();
                Assert.Equal(2, lines.Count);
                Assert.Equal("ĐỐI SÁCH CẢI TIẾN MODEL A185", lines[0]);
                Assert.Equal("LỖI MẺ REAR", lines[1]);

                if (!OperatingSystem.IsWindows()) return;
                dynamic powerpoint = Activator.CreateInstance(Type.GetTypeFromProgID("PowerPoint.Application"));
                bool startedWithoutPresentations = powerpoint.Presentations.Count == 0;
                try
                {
                    dynamic presentation = powerpoint.Presentations.Open(saved, -1, 0, 0);
                    try
                    {
                        Assert.True(presentation.Slides.Count >= 3);
                        dynamic slide = presentation.Slides[1];
                        bool found = false;
                        for (int i = 1; i <= slide.Shapes.Count; i++)
                        {
                            dynamic shape = slide.Shapes[i];
                            if (shape.HasTextFrame == 0 || shape.TextFrame.HasText == 0) continue;
                            string text = shape.TextFrame.TextRange.Text;
                            if (text.Contains(lines[0]) && text.Contains(lines[1]) && text.IndexOf('\r') >= 0) found = true;
                        }
                        Assert.True(found, "PowerPoint did not reopen the cover as two paragraphs.");
                        var preview = Path.Combine(dir, "cover-preview.png");
                        slide.Export(preview, "PNG", 1280, 720);
                        Assert.True(new FileInfo(preview).Length > 0);
                    }
                    finally { presentation.Close(); }
                }
                finally { if (startedWithoutPresentations && powerpoint.Presentations.Count == 0) powerpoint.Quit(); }
            }
            finally { Directory.Delete(dir, true); }
        }

        [Fact]
        public void NormalizeCover_InfersUnlabelledModelOnlyFromUnambiguousCover()
        {
            var input = Path.Combine(AppContext.BaseDirectory, "Fixtures", "cover-without-model-label.pptx");
            var output = Path.Combine(Path.GetTempPath(), "ds-unlabelled-" + Guid.NewGuid().ToString("N") + ".pptx");
            try
            {
                var result = new ChuanHoa { Rules = QuyTac.Default }.Run(input, output);
                Assert.False(result.NotDoiSach, result.NotDoiSachReason);
                Assert.True(result.CoverUpdated);
                Assert.Equal("A276 Front", result.Qpn.Model);
                Assert.Equal("bìa / tên file", result.Qpn.Source);
                var package = PptxPackage.Open(output);
                var title = package.Xml(package.SlideParts()[0]).Descendants(Ns.P + "sp")
                    .First(s => string.Concat(s.Descendants(Ns.A + "t").Select(t => t.Value)).Contains("ĐỐI SÁCH"));
                var lines = title.Descendants(Ns.A + "p").Select(p => string.Concat(p.Descendants(Ns.A + "t").Select(t => t.Value)))
                    .Where(s => s.Length > 0).ToList();
                Assert.Equal(new[] { "ĐỐI SÁCH CẢI TIẾN MODEL A276 FRONT", "LỖI TRẦY MẶT" }, lines);
            }
            finally { if (File.Exists(output)) File.Delete(output); }
        }

        [Fact]
        public void NormalizeCover_MissingModel_LeavesCoverAndExplainsWhy()
        {
            var input = Path.Combine(AppContext.BaseDirectory, "Fixtures", "cover-no-model.pptx");
            var output = Path.Combine(Path.GetTempPath(), "ds-no-model-" + Guid.NewGuid().ToString("N") + ".pptx");
            try
            {
                var result = new ChuanHoa { Rules = QuyTac.Default }.Run(input, output);
                Assert.False(result.NotDoiSach, result.NotDoiSachReason);
                Assert.False(result.CoverUpdated);
                Assert.Null(result.Qpn.Model);
                Assert.Contains(result.Warnings, w => w.Contains("Bìa: thiếu Model"));
                Assert.DoesNotContain(result.Changes, c => c.Contains("bảng trình ký"));
                var package = PptxPackage.Open(output);
                var title = package.Xml(package.SlideParts()[0]).Descendants(Ns.P + "sp")
                    .First(s => string.Concat(s.Descendants(Ns.A + "t").Select(t => t.Value)).Contains("ĐỐI SÁCH"));
                Assert.Contains("ĐỐI SÁCH CẢI TIẾN LỖI MẺ REAR", string.Concat(title.Descendants(Ns.A + "t").Select(t => t.Value)));
            }
            finally { if (File.Exists(output)) File.Delete(output); }
        }

        [Fact]
        public void NormalizeCover_ManualModelOverride_UsesTypedValue()
        {
            var input = Path.Combine(AppContext.BaseDirectory, "Fixtures", "cover-no-model.pptx");
            var output = Path.Combine(Path.GetTempPath(), "ds-manual-model-" + Guid.NewGuid().ToString("N") + ".pptx");
            try
            {
                var result = new ChuanHoa { Rules = QuyTac.Default, ModelOverride = "A276 Front" }.Run(input, output);
                Assert.False(result.NotDoiSach, result.NotDoiSachReason);
                Assert.True(result.CoverUpdated);
                Assert.Equal("A276 Front", result.Qpn.Model);
                Assert.Contains(result.Changes, c => c.Contains("Model: anh sửa tay"));
                var package = PptxPackage.Open(output);
                var title = package.Xml(package.SlideParts()[0]).Descendants(Ns.P + "sp")
                    .First(s => string.Concat(s.Descendants(Ns.A + "t").Select(t => t.Value)).Contains("ĐỐI SÁCH"));
                var lines = title.Descendants(Ns.A + "p").Select(p => string.Concat(p.Descendants(Ns.A + "t").Select(t => t.Value)))
                    .Where(s => s.Length > 0).ToList();
                Assert.Equal(new[] { "ĐỐI SÁCH CẢI TIẾN MODEL A276 FRONT", "LỖI MẺ REAR" }, lines);
            }
            finally { if (File.Exists(output)) File.Delete(output); }
        }

        [Fact]
        public void NormalizeCover_AmbiguousUnlabelledModel_RequiresUserInput()
        {
            var input = Path.Combine(AppContext.BaseDirectory, "Fixtures", "cover-ambiguous-model.pptx");
            var output = Path.Combine(Path.GetTempPath(), "ds-ambiguous-" + Guid.NewGuid().ToString("N") + ".pptx");
            try
            {
                var result = new ChuanHoa { Rules = QuyTac.Default }.Run(input, output);
                Assert.Null(result.Qpn.Model);
                Assert.Contains(result.Warnings, w => w.Contains("Bìa: thiếu Model"));
            }
            finally { if (File.Exists(output)) File.Delete(output); }
        }

        [Fact]
        public void NormalizeCover_ModelWordInDefect_DoesNotBecomeModel()
        {
            var input = Path.Combine(AppContext.BaseDirectory, "Fixtures", "cover-model-in-defect.pptx");
            var output = Path.Combine(Path.GetTempPath(), "ds-defect-model-" + Guid.NewGuid().ToString("N") + ".pptx");
            try
            {
                var result = new ChuanHoa { Rules = QuyTac.Default }.Run(input, output);
                Assert.Null(result.Qpn.Model);
                Assert.Contains(result.Warnings, w => w.Contains("Bìa: thiếu Model"));
            }
            finally { if (File.Exists(output)) File.Delete(output); }
        }

        [Fact]
        public void NormalizeCover_ManualBaseModel_DoesNotTakeItemFromDefectName()
        {
            var input = Path.Combine(AppContext.BaseDirectory, "Fixtures", "cover-no-model.pptx");
            var output = Path.Combine(Path.GetTempPath(), "ds-base-only-" + Guid.NewGuid().ToString("N") + ".pptx");
            try
            {
                var result = new ChuanHoa { Rules = QuyTac.Default, ModelOverride = "A276" }.Run(input, output);
                Assert.Equal("A276", result.Qpn.Model);
                Assert.Null(result.Qpn.Item);
                Assert.Contains(result.Warnings, w => w.Contains("không xác định được"));
            }
            finally { if (File.Exists(output)) File.Delete(output); }
        }

        [Fact]
        public async Task ApplyWithAi_UpdatesScalarsColorsAndSection_PreservesUntouched()
        {
            var reply = """
            {
              "summary": "Đổi font Arial, thân bài 13pt, màu Trước CC0000, thêm từ khóa KHẨN mục 4, tắt slide chờ mục 5",
              "patch": {
                "font": "Arial",
                "coChu": { "thanBai": 13 },
                "mau": { "truoc": "#cc0000" },
                "muc": [
                  { "muc": 4, "tuKhoa": ["TẠM THỜI", "KHẨN"] },
                  { "muc": 5, "taoSlideCho": false }
                ]
              }
            }
            """;
            var chat = new FakeChatModel(reply);
            var res = await QuyTacEditor.ApplyWithAiAsync(chat, "Đổi font Arial, thân bài 13...", QuyTac.Default, CancellationToken.None);

            Assert.True(res.Changed);
            Assert.NotNull(res.Rules);
            Assert.Equal("Arial", res.Rules.Font);
            Assert.Equal(13, res.Rules.BodySize);
            Assert.Equal(24, res.Rules.CoverSize); // untouched
            Assert.Equal("CC0000", res.Rules.TruocColor);
            Assert.Equal("0000FF", res.Rules.SauColor); // untouched
            Assert.True(res.Rules.MatchSection("Biện pháp khẩn") == 4);
            Assert.False(res.Rules.NeedsPlaceholder(5));
            Assert.True(res.Rules.NeedsPlaceholder(4)); // untouched
            Assert.DoesNotContain("_huong_dan", chat.LastUser);
            Assert.Contains(res.Changes, c => c.Contains("font:"));
            Assert.Contains(res.Changes, c => c.Contains("coChu.thanBai:"));
            Assert.Contains(res.Changes, c => c.Contains("mau.truoc:"));
            Assert.Contains(res.Changes, c => c.Contains("muc[4].tuKhoa:"));
            Assert.Contains(res.Changes, c => c.Contains("muc[5].taoSlideCho:"));
        }

        [Fact]
        public async Task ApplyWithAi_CustomRules_PersistedAndInjectedIntoAiAssist()
        {
            var reply = """
            {
              "summary": "Thêm quy tắc bổ sung xếp slide AUDIT vào mục 6",
              "patch": {
                "quyTacBoSung": ["Slide có chữ AUDIT xếp mục 6"]
              }
            }
            """;
            var chat = new FakeChatModel(reply);
            var res = await QuyTacEditor.ApplyWithAiAsync(chat, "Slide có chữ AUDIT xếp mục 6", QuyTac.Default, CancellationToken.None);
            Assert.True(res.Changed);

            var dir = Path.Combine(Path.GetTempPath(), "ds-qte-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var path = Path.Combine(dir, "quy-tac.json");
                QuyTac.Save(path, res.Rules);
                var loaded = QuyTac.LoadOrCreate(path, out _);
                Assert.Single(loaded.CustomRules);
                Assert.Equal("Slide có chữ AUDIT xếp mục 6", loaded.CustomRules[0]);

                var spy = new FakeChatModel("{\"muc\": 6}");
                var assist = new AiAssist(spy, rules: loaded);
                var muc = assist.ClassifyMuc("AUDIT CHECK");
                Assert.Equal(6, muc);
                Assert.Contains("Slide có chữ AUDIT xếp mục 6", spy.LastSystem);
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { }
            }
        }

        [Theory]
        [InlineData("""{"summary":"x","patch":{"_huong_dan":{}}}""")]
        [InlineData("""{"summary":"x","patch":{"khongTonTai":1}}""")]
        [InlineData("""{"summary":"x","patch":{"muc":[{"muc":3,"chuanHoaBia":false}]}}""")]
        [InlineData("""{"summary":"x","patch":{"mau":{"truoc":"red"}}}""")]
        [InlineData("""{"summary":"x","patch":{"coChu":{"thanBai":0}}}""")]
        [InlineData("""{"summary":"x","patch":{"muc":[{"muc":4,"tab":"A"},{"muc":4,"tab":"B"}]}}""")]
        [InlineData("not json at all")]
        public void ApplyReply_RejectsInvalidPatchSchemaOrValues(string reply)
        {
            Assert.Throws<QuyTacEditError>(() => QuyTacEditor.ApplyReply(reply, QuyTac.Default));
        }

        [Fact]
        public void ApplyReply_EmptyPatch_NoChanges()
        {
            var res = QuyTacEditor.ApplyReply("""{"summary":"Không rõ","patch":{}}""", QuyTac.Default);
            Assert.False(res.Changed);
            Assert.Null(res.Rules);
            Assert.Empty(res.Changes);
        }

        [Fact]
        public void ApplyReply_CoverTwoLines_ReportsMatchOnlyAfterValidatedEquality()
        {
            var current = QuyTac.Default;
            var same = QuyTacEditor.ApplyReply("{\"summary\":\"Hai dòng\",\"patch\":{\"biaDong1\":\"" + current.CoverLine1 + "\",\"biaDong2\":\"" + current.CoverLine2 + "\"}}", current);
            Assert.False(same.Changed);
            Assert.True(same.CoverLinesAlreadyMatch);

            var oneLine = QuyTacEditor.ApplyReply("{\"summary\":\"Một dòng\",\"patch\":{\"biaDong1\":\"" + current.CoverLine1 + "\"}}", current);
            Assert.False(oneLine.Changed);
            Assert.False(oneLine.CoverLinesAlreadyMatch);

            var changed = QuyTacEditor.ApplyReply("{\"summary\":\"Đổi dòng hai\",\"patch\":{\"biaDong1\":\"" + current.CoverLine1 + "\",\"biaDong2\":\"LỖI MỚI {loi}\"}}", current);
            Assert.True(changed.Changed);
            Assert.False(changed.CoverLinesAlreadyMatch);

            Assert.False(QuyTacEditor.ApplyReply("{\"summary\":\"biaDong1 biaDong2 patch\",\"patch\":{}}", current).CoverLinesAlreadyMatch);
            Assert.Throws<QuyTacEditError>(() => QuyTacEditor.ApplyReply("{\"summary\":\"biaDong1 biaDong2 patch\",\"patch\":{\"biaDong1\":42,\"biaDong2\":\"LỖI {loi}\"}}", current));
        }

        [Fact]
        public void Save_CreatesBackupAndReplacesAtomically()
        {
            var dir = Path.Combine(Path.GetTempPath(), "ds-qts-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var path = Path.Combine(dir, "quy-tac.json");
                var r1 = QuyTac.Default;
                QuyTac.Save(path, r1);
                var r2 = QuyTac.Default;
                r2.BodySize = 14;
                QuyTac.Save(path, r2);

                var backupDir = Path.Combine(dir, "quy-tac-backup");
                Assert.True(Directory.Exists(backupDir));
                var backups = Directory.GetFiles(backupDir, "quy-tac-*.json");
                Assert.Single(backups);
                Assert.Equal(12, QuyTac.LoadOrCreate(backups[0], out _).BodySize);
                Assert.Equal(14, QuyTac.LoadOrCreate(path, out _).BodySize);
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { }
            }
        }

        [Fact]
        public void ApplyReply_SymbolChars_MergesAndDeletesNull()
        {
            var reply = """
            {
              "summary": "Thêm U+F0F0 và xóa U+F0B7",
              "patch": {
                "kyTuKyHieu": {
                  "u+f0f0": "★",
                  "U+F0B7": null
                }
              }
            }
            """;
            var res = QuyTacEditor.ApplyReply(reply, QuyTac.Default);
            Assert.True(res.Changed);
            Assert.Equal("★", res.Rules.SymbolChars["U+F0F0"]);
            Assert.False(res.Rules.SymbolChars.ContainsKey("U+F0B7"));
            Assert.Equal("→", res.Rules.SymbolChars["U+F0E0"]);
        }

        [Theory]
        [InlineData("bao-cao", "bao-cao.pptx")]
        [InlineData("bao-cao.PPTX", "bao-cao.pptx")]
        [InlineData("A/B:C*D?  test...", "A B C D test.pptx")]
        [InlineData("   ", null)]
        [InlineData(".pptx", null)]
        [InlineData("...", null)]
        public void SanitizeFileName_CleansInvalidCharsAndEnsuresPptx(string input, string expected)
        {
            Assert.Equal(expected, ChuanHoa.SanitizeFileName(input));
        }

        [Fact]
        public async Task ApplyWithAi_UpdatesFileNameTemplate_AndFormatsFileName()
        {
            var reply = """
            {
              "summary": "Đổi mẫu tên file sang [{mqis}]_{model}_{loi}_{date}",
              "patch": {
                "tenFile": "[{mqis}]_{model}_{loi}_{date}.pptx"
              }
            }
            """;
            var chat = new FakeChatModel(reply);
            var res = await QuyTacEditor.ApplyWithAiAsync(chat, "Đổi mẫu tên file sang [{mqis}]_{model}_{loi}_{date}", QuyTac.Default, CancellationToken.None);
            Assert.True(res.Changed);
            var name = ChuanHoa.FileNameFor("A185", "Mẻ Rear", "03/12/2026", "261204087", res.Rules);
            Assert.Equal("[261204087]_A185_MẺ REAR_03.12.2026.pptx", name);
        }

        [Fact]
        public void ApplyReply_AcceptsFlatPatchAndStringNumbers()
        {
            var res = QuyTacEditor.ApplyReply("""{"coChu":{"thanBai":"14"},"boTienToSM":"false"}""", QuyTac.Default);
            Assert.True(res.Changed);
            Assert.Equal(14, res.Rules.BodySize);
            Assert.False(res.Rules.StripSmPrefix);
        }

        [Fact]
        public void ApplyReply_IgnoresUnchangedPhienBan()
        {
            var res = QuyTacEditor.ApplyReply("""{"summary":"ok","patch":{"phienBan":"1.1.1","font":"Arial"}}""", QuyTac.Default);
            Assert.True(res.Changed);
            Assert.Equal("Arial", res.Rules.Font);
        }

        [Fact]
        public void AiSettings_FromJson_PreservesTimeoutUpTo300()
        {
            var s = AiSettings.FromJson("""{"timeoutSeconds":300}""");
            Assert.Equal(300, s.TimeoutSeconds);
        }

        [Fact]
        public void AiAssist_ClassifyMucs_ParsesSlidesArrayAndMap()
        {
            var spy1 = new FakeChatModel("""{"slides":[{"id":2,"muc":2},{"id":3,"muc":3},{"id":4,"muc":4}]}""");
            var assist1 = new AiAssist(spy1);
            var batch = new List<KeyValuePair<int, string>>
            {
                new KeyValuePair<int, string>(2, "Hiện trạng"),
                new KeyValuePair<int, string>(3, "Nguyên nhân"),
                new KeyValuePair<int, string>(4, "Xử lí tạm thời"),
            };
            var r1 = assist1.ClassifyMucs(batch);
            Assert.Equal(3, r1.Count);
            Assert.Equal(2, r1[2]);
            Assert.Equal(3, r1[3]);
            Assert.Equal(4, r1[4]);

            var spy2 = new FakeChatModel("""{"2":2,"3":5}""");
            var assist2 = new AiAssist(spy2);
            var r2 = assist2.ClassifyMucs(batch);
            Assert.Equal(2, r2.Count);
            Assert.Equal(2, r2[2]);
            Assert.Equal(5, r2[3]);
        }

        sealed class ConcurrentMockAi : IAiAssist, IAiMuc, IAiMucBatch, IAiQpn
        {
            readonly CountdownEvent _gate = new CountdownEvent(2);
            public bool BothRanConcurrently { get; private set; }
            public string LastError => null;
            public ProductionInfo ExtractProductionInfo(string a, string b, int c) => null;
            public int? ClassifySlide(string t) => null;
            public int? ClassifyMuc(string t) => 2;
            public string ReadQpnSymptom(byte[] i, string m) => null;
            public Dictionary<int, int> ClassifyMucs(IList<KeyValuePair<int, string>> slides)
            {
                _gate.Signal();
                if (_gate.Wait(3000)) BothRanConcurrently = true;
                var d = new Dictionary<int, int>();
                foreach (var kv in slides) d[kv.Key] = 2;
                return d;
            }
            public string ReadQpnFields(byte[] image, string mime)
            {
                _gate.Signal();
                if (_gate.Wait(3000)) BothRanConcurrently = true;
                return "Model: A185F\nPart name: BRACKET- REAR\nOccur Date: 02/12/2026\nSymptomText: Mẻ Rear: 1ea\nSymptom: Mẻ Rear";
            }
        }

        [Fact]
        public void ChuanHoa_RunsBatchClassifyAndQpnVisionConcurrently()
        {
            var dir = Path.Combine(Path.GetTempPath(), "ds-conc-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var src = Path.Combine(dir, "in.pptx");
                var outP = Path.Combine(dir, "out.pptx");
                File.Copy(Path.Combine(AppContext.BaseDirectory, "mapping.pptx"), src);
                // Add a dummy embedded image + large pic shape on slide 2 (Hiện trạng)
                using (var zip = System.IO.Compression.ZipFile.Open(src, System.IO.Compression.ZipArchiveMode.Update))
                {
                    var imgEntry = zip.CreateEntry("ppt/media/qpn_test.png");
                    using (var s = imgEntry.Open()) s.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, 0, 8);

                    var relsEntry = zip.GetEntry("ppt/slides/_rels/slide2.xml.rels");
                    System.Xml.Linq.XDocument relsDoc;
                    using (var rs = relsEntry.Open()) relsDoc = System.Xml.Linq.XDocument.Load(rs);
                    relsDoc.Root.Add(new System.Xml.Linq.XElement(Ns.Rel + "Relationship",
                        new System.Xml.Linq.XAttribute("Id", "rIdQpnTest"),
                        new System.Xml.Linq.XAttribute("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/image"),
                        new System.Xml.Linq.XAttribute("Target", "../media/qpn_test.png")));
                    relsEntry.Delete();
                    var newRels = zip.CreateEntry("ppt/slides/_rels/slide2.xml.rels");
                    using (var rs = newRels.Open()) relsDoc.Save(rs);

                    var s2Entry = zip.GetEntry("ppt/slides/slide2.xml");
                    System.Xml.Linq.XDocument s2Doc;
                    using (var ss = s2Entry.Open()) s2Doc = System.Xml.Linq.XDocument.Load(ss);
                    var spTree = s2Doc.Descendants(Ns.P + "spTree").First();
                    spTree.Add(new System.Xml.Linq.XElement(Ns.P + "pic",
                        new System.Xml.Linq.XElement(Ns.P + "nvPicPr",
                            new System.Xml.Linq.XElement(Ns.P + "cNvPr", new System.Xml.Linq.XAttribute("id", "999"), new System.Xml.Linq.XAttribute("name", "QPN")),
                            new System.Xml.Linq.XElement(Ns.P + "cNvPicPr"),
                            new System.Xml.Linq.XElement(Ns.P + "nvPr")),
                        new System.Xml.Linq.XElement(Ns.P + "blipFill",
                            new System.Xml.Linq.XElement(Ns.A + "blip", new System.Xml.Linq.XAttribute(Ns.R + "embed", "rIdQpnTest"))),
                        new System.Xml.Linq.XElement(Ns.P + "spPr",
                            new System.Xml.Linq.XElement(Ns.A + "xfrm",
                                new System.Xml.Linq.XElement(Ns.A + "off", new System.Xml.Linq.XAttribute("x", "0"), new System.Xml.Linq.XAttribute("y", "1000000")),
                                new System.Xml.Linq.XElement(Ns.A + "ext", new System.Xml.Linq.XAttribute("cx", "5000000"), new System.Xml.Linq.XAttribute("cy", "4000000"))))));
                    s2Entry.Delete();
                    var newS2 = zip.CreateEntry("ppt/slides/slide2.xml");
                    using (var ss = newS2.Open()) s2Doc.Save(ss);
                }

                var mock = new ConcurrentMockAi();
                var res = new ChuanHoa(mock) { AiClassifyAll = true }.Run(src, outP);
                Assert.True(mock.BothRanConcurrently);
                Assert.Equal("Mẻ Rear", res.Qpn.Loi);
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { }
            }
        }
    }
}
