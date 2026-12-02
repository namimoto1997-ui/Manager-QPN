using ClosedXML.Excel;
using QpnManager.Application.Import;
using QpnManager.Domain.Matching;
using QpnManager.Domain.Qpn;
using QpnManager.Infrastructure.Import;
using Xunit;

namespace QpnManager.Tests.Infrastructure;

public sealed class ExcelImportOptionsTests
{
    private static MemoryStream BuildTwoColumnWorkbook()
    {
        var stream = new MemoryStream();
        using (var workbook = new XLWorkbook())
        {
            var sheet = workbook.Worksheets.Add("QPN");
            sheet.Cell(1, 1).Value = "Ghi chú";
            sheet.Cell(1, 2).Value = "Mã QPN";
            sheet.Cell(2, 1).Value = "noise";
            sheet.Cell(2, 2).Value = "261130004-VOC";
            sheet.Cell(3, 1).Value = "more noise";
            sheet.Cell(3, 2).Value = "261121001";
            var other = workbook.Worksheets.Add("Khác");
            other.Cell(1, 1).Value = "999999999";
            workbook.SaveAs(stream);
        }

        stream.Position = 0;
        return stream;
    }

    [Fact]
    public void Column_letter_resolves_to_zero_based_index()
    {
        Assert.Equal(0, new CodeSourceOptions(ColumnLetter: "A").ResolveColumnIndex());
        Assert.Equal(1, new CodeSourceOptions(ColumnLetter: "b").ResolveColumnIndex());
        Assert.Equal(27, new CodeSourceOptions(ColumnLetter: "AB").ResolveColumnIndex());
        Assert.Null(new CodeSourceOptions().ResolveColumnIndex());
        Assert.Throws<ArgumentException>(() => new CodeSourceOptions(ColumnLetter: "1").ResolveColumnIndex());
    }

    [Fact]
    public async Task Reads_only_the_selected_sheet_and_column()
    {
        using var stream = BuildTwoColumnWorkbook();
        var values = await new ExcelCodeSourceReader().ReadCodesAsync(
            stream,
            new CodeSourceOptions(SheetName: "QPN", ColumnLetter: "B"));

        Assert.Equal(["Mã QPN", "261130004-VOC", "261121001"], values);
    }

    [Fact]
    public async Task Default_options_return_all_text_columns()
    {
        using var stream = BuildTwoColumnWorkbook();
        var values = await new ExcelCodeSourceReader().ReadCodesAsync(stream);
        Assert.Contains("noise", values);
        Assert.Contains("261130004-VOC", values);
        Assert.Contains("999999999", values); // all sheets are read by default
    }

    [Fact]
    public void Japanese_filename_with_countermeasure_annotation_matches_the_suffixed_code()
    {
        var matcher = new ExactFilenameMatcher();
        const string file = "261130004-VOC_对策书_V2.pptx";

        Assert.Equal(MatchKind.Exact, matcher.Match(QpnIdentifier.Parse("261130004-VOC"), file).Kind);
        Assert.Equal(MatchKind.NearMissSuffix, matcher.Match(QpnIdentifier.Parse("261130004"), file).Kind);
    }
}
