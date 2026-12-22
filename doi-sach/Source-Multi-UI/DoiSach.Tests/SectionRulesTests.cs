using System;
using System.IO;
using System.Linq;
using DoiSach.Engine;
using Xunit;

namespace DoiSach.Tests;

public class SectionRulesTests
{
    [Theory]
    [InlineData("Hiệu quả cải tiến", 7)]
    [InlineData("kiểm tra sản xuất", 6)]
    [InlineData("Nguyên nhân và hiện trạng", 2)]
    [InlineData("xử lý tạm thời", 4)]
    [InlineData("quản lý", 7)]
    [InlineData("sản xuất", 5)]
    [InlineData("nguyên nhân", 3)]
    public void LegacyPriority(string title, int expected)
    {
        var rules = QuyTac.FromJson("""{"muc":[{"muc":2,"tab":"Ảnh"}]}""");
        Assert.Equal(expected, rules.MatchSection(title));
        Assert.Equal(rules.TitleSize, rules.TitlePoints(expected));
        Assert.True(rules.NeedsPlaceholder(expected));
    }

    [Theory]
    [InlineData("""{"muc":[{"muc":4},{"muc":4}]}""")]
    [InlineData("""{"muc":[{"muc":8}]}""")]
    [InlineData("""{"muc":[{"muc":4,"tuKhoa":[" "]}]}""")]
    [InlineData("""{"muc":[{"muc":3,"coChuTieuDe":-1}]}""")]
    [InlineData("""{"muc":[{"muc":5,"taoSlideCho":"false"}]}""")]
    public void RejectInvalidMapping(string json) =>
        Assert.Throws<FormatException>(() => QuyTac.FromJson(json));

    [Fact]
    public void MappingChangesSavedSlides()
    {
        var rules = QuyTac.FromJson("""
        {"uuTienTuKhoa":true,"muc":[
          {"muc":1,"chuanHoaBia":false},
          {"muc":4,"tuKhoa":["biện pháp khẩn"],"tieuDe":"3. KHẨN CẤP","coChuTieuDe":21,"coChuThanBai":14},
          {"muc":5,"taoSlideCho":false},
          {"muc":6,"chiGiuKiemSoatCuoi":false},
          {"muc":3,"coChuTieuDe":19,"nhanOval":"Lý do"}
        ]}
        """);
        rules = QuyTac.FromJson(rules.ToJson());
        Assert.True(rules.PreferRules);
        Assert.Equal(14, rules.BodyPoints(4));
        Assert.Equal(rules.BodySize, rules.BodyPoints(6));
        Assert.Equal(0, rules.MatchSection("Tạm thời"));
        var input = Path.Combine(AppContext.BaseDirectory, "mapping.pptx");
        var output = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".pptx");
        try
        {
            var result = new ChuanHoa { Rules = rules }.Run(input, output);
            Assert.Equal(new[] { 1, 2, 3, 4, 6, 6, 7 }, result.Slides.Select(x => x.Muc));
            var pkg = PptxPackage.Open(output);
            var slides = pkg.SlideParts().Select(part => pkg.Xml(part)).ToList();
            Assert.Equal(7, slides.Count);
            Assert.Contains("Lý do", slides[2].Descendants(Ns.A + "t").Select(t => t.Value));
            void Check(int index, string title, int size)
            {
                var run = slides[index].Descendants(Ns.A + "r").First(x => x.Element(Ns.A + "t")?.Value == title);
                Assert.Equal(size, (int)run.Element(Ns.A + "rPr").Attribute("sz"));
            }
            Check(0, "BÁO CÁO ĐỐI SÁCH", 1800);
            Check(2, rules.Titles[3], 1900);
            Check(3, "3. KHẨN CẤP", 2100);
            Assert.Contains(slides[3].Descendants(Ns.A + "r"), r =>
                (r.Element(Ns.A + "t")?.Value ?? "").Contains("Kiểm tra lô hàng") &&
                (int?)r.Element(Ns.A + "rPr")?.Attribute("sz") == 1400);
            Check(6, rules.Titles[7], 1600);
        }
        finally { File.Delete(output); }
    }
}
