using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Presentation;
using QpnManager.Infrastructure.Search;
using Xunit;
using A = DocumentFormat.OpenXml.Drawing;

namespace QpnManager.Tests.Infrastructure;

public class FinalReportTests
{
    private static Shape Text(string line) => new(new TextBody(new A.Paragraph(new A.Run(new A.Text(line)))));

    private static FinalReportText Read(params Slide[] slides)
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".pptx");
        try
        {
            using (var doc = PresentationDocument.Create(path, PresentationDocumentType.Presentation))
            {
                var pp = doc.AddPresentationPart();
                var ids = new SlideIdList();
                pp.Presentation = new Presentation(ids);
                uint i = 256;
                foreach (var slide in slides)
                {
                    var part = pp.AddNewPart<SlidePart>();
                    part.Slide = slide;
                    ids.Append(new SlideId { Id = i++, RelationshipId = pp.GetIdOfPart(part) });
                }
            }
            var bytes = File.ReadAllBytes(path);
            var result = FinalReportExtractor.Read(path);
            Assert.Equal(bytes, File.ReadAllBytes(path));
            return result;
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Sections_stop_at_other_headings_and_skip_hidden_slides()
    {
        var result = Read(
            new Slide(new CommonSlideData(new ShapeTree(Text("3. Nguyên nhân"), Text("Mòn gá"), Text("4. Phương pháp xử lí tạm thời"), Text("Loại")))),
            new Slide(new CommonSlideData(new ShapeTree(Text("5. Nội dung cải tiến: Thay gá")))),
            new Slide(new CommonSlideData(new ShapeTree(Text("Cải tiến: Sai")))) { Show = false },
            new Slide(new CommonSlideData(new ShapeTree(Text("5. Nội dung cải tiến (2/2)"), Text("Bảo trì"), Text("7. Hiệu quả cải tiến"), Text("Loại")))));
        Assert.Equal("Mòn gá", result.Cause);
        Assert.Equal("Thay gá" + Environment.NewLine + "Bảo trì", result.Improvement);
        Assert.Equal("2, 4", result.ImprovementSlides);
    }

    [Fact]
    public void Table_maps_parallel_columns()
    {
        static A.TableRow Row(params string[] cells) => new(cells.Select(c =>
            new A.TableCell(new A.TextBody(new A.Paragraph(new A.Run(new A.Text(c)))))));
        var table = new A.Table(Row("STT", "Nguyên nhân", "Cải tiến"), Row("1", "Rung", "Siết vít"));
        var result = Read(new Slide(new CommonSlideData(new ShapeTree(new GraphicFrame(new A.Graphic(new A.GraphicData(table)))))));
        Assert.Equal("Rung", result.Cause);
        Assert.Equal("Siết vít", result.Improvement);
    }

    [Fact]
    public void Partial_report_does_not_infer_improvement_from_effectiveness()
    {
        var result = Read(new Slide(new CommonSlideData(new ShapeTree(Text("NGUYEN NHAN: Bụi"), Text("Hiệu quả cải tiến: 100%")))));
        Assert.Equal("Bụi", result.Cause);
        Assert.Empty(result.Improvement);
        Assert.True(FinalReportExtractor.IsFinal("123-VOC_FINAL_v2.pptx"));
        Assert.False(FinalReportExtractor.IsFinal("123_finalist.pptx"));
    }
}
