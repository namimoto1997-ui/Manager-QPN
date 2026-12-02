using ClosedXML.Excel;
using QpnManager.Application.Import;
using QpnManager.Infrastructure.Import;
using Xunit;

namespace QpnManager.Tests.Infrastructure;

public sealed class ExcelCodeSourceReaderTests
{
    private static MemoryStream BuildWorkbook()
    {
        var stream = new MemoryStream();
        using (var workbook = new XLWorkbook())
        {
            var sheet = workbook.Worksheets.Add("QPN");
            sheet.Cell(1, 1).Value = "Mã QPN";
            sheet.Cell(2, 1).Value = "261130004-VOC";
            sheet.Cell(3, 1).Value = "261121001";
            sheet.Cell(4, 1).Value = 261130005; // numeric cell, no suffix
            workbook.SaveAs(stream);
        }

        stream.Position = 0;
        return stream;
    }

    [Fact]
    public async Task Reads_codes_from_xlsx_without_modifying_names_or_values()
    {
        using var stream = BuildWorkbook();
        var reader = new ExcelCodeSourceReader();

        var values = await reader.ReadCodesAsync(stream);

        Assert.Contains("Mã QPN", values);
        Assert.Contains("261130004-VOC", values);
        Assert.Contains("261121001", values);
        Assert.Contains("261130005", values);
        Assert.True(stream.CanRead);
    }

    [Fact]
    public async Task Unknown_sheet_name_yields_no_rows()
    {
        using var stream = BuildWorkbook();
        var values = await new ExcelCodeSourceReader().ReadCodesAsync(stream, new CodeSourceOptions(SheetName: "Missing"));
        Assert.Empty(values);
    }

    [Fact]
    public async Task ListSheetsAsync_returns_sheet_names_and_preview_rows()
    {
        using var stream = BuildWorkbook();
        var sheets = await new ExcelCodeSourceReader().ListSheetsAsync(stream, previewRowCount: 2);

        var sheet = Assert.Single(sheets);
        Assert.Equal("QPN", sheet.Name);
        Assert.Equal(4, sheet.RowCount);
        Assert.True(sheet.ColumnCount >= 1);
        Assert.Equal(2, sheet.PreviewRows.Count);
        Assert.Contains(sheet.PreviewRows.SelectMany(r => r), v => v == "261130004-VOC");
    }
}
