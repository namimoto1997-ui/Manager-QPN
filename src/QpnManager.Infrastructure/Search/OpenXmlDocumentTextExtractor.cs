using System.Globalization;
using System.Text;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Presentation;
using ExcelDataReader;
using QpnManager.Application.Search;
using A = DocumentFormat.OpenXml.Drawing;

namespace QpnManager.Infrastructure.Search;

/// <summary>
/// Read-only text extractor for PPTX, XLSX/XLS, and plain text files.
/// Opens every file with <see cref="FileShare.ReadWrite"/> | <see cref="FileShare.Delete"/> so an open Office
/// document is never blocked or altered.
/// </summary>
public sealed class OpenXmlDocumentTextExtractor : IDocumentTextExtractor
{
    private const int MaxCharsPerUnit = 64_000;
    private const int MaxRowsPerSheet = 20_000;
    private static int _codePagesRegistered;

    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".pptx", ".xlsx", ".xls", ".txt", ".csv", ".md"
    };

    public OpenXmlDocumentTextExtractor()
    {
        if (Interlocked.Exchange(ref _codePagesRegistered, 1) == 0)
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        }
    }

    public bool CanExtract(string filePath)
        => !string.IsNullOrWhiteSpace(filePath) && SupportedExtensions.Contains(Path.GetExtension(filePath));

    public Task<IReadOnlyList<ExtractedTextUnit>> ExtractAsync(string filePath, CancellationToken ct = default)
    {
        if (!CanExtract(filePath) || !File.Exists(filePath))
        {
            return Task.FromResult<IReadOnlyList<ExtractedTextUnit>>([]);
        }

        return Task.Run(() => ExtractCore(filePath, ct), ct);
    }

    private static IReadOnlyList<ExtractedTextUnit> ExtractCore(string filePath, CancellationToken ct)
    {
        var ext = Path.GetExtension(filePath).ToLowerInvariant();
        using var stream = new FileStream(
            filePath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete);

        return ext switch
        {
            ".pptx" => ExtractPptx(stream, ct),
            ".xlsx" or ".xls" => ExtractExcel(stream, ct),
            _ => ExtractPlainText(stream, ct),
        };
    }

    private static IReadOnlyList<ExtractedTextUnit> ExtractPptx(Stream stream, CancellationToken ct)
    {
        var units = new List<ExtractedTextUnit>();
        using var doc = PresentationDocument.Open(stream, isEditable: false);
        var presentationPart = doc.PresentationPart;
        var slideIds = presentationPart?.Presentation?.SlideIdList?.Elements<SlideId>().ToList();
        if (presentationPart is null || slideIds is null || slideIds.Count == 0)
        {
            return units;
        }

        var slideIndex = 0;
        foreach (var slideId in slideIds)
        {
            ct.ThrowIfCancellationRequested();
            slideIndex++;
            if (slideId.RelationshipId?.Value is not { } relId)
            {
                continue;
            }

            if (presentationPart.GetPartById(relId) is not SlidePart slidePart)
            {
                continue;
            }

            var sb = new StringBuilder();
            if (slidePart.Slide is not null)
            {
                foreach (var paragraph in slidePart.Slide.Descendants<A.Paragraph>())
                {
                    var line = string.Concat(paragraph.Descendants<A.Text>().Select(t => t.Text)).Trim();
                    if (line.Length > 0)
                    {
                        sb.AppendLine(line);
                        if (sb.Length >= MaxCharsPerUnit)
                        {
                            break;
                        }
                    }
                }
            }

            if (slidePart.NotesSlidePart?.NotesSlide is not null && sb.Length < MaxCharsPerUnit)
            {
                foreach (var paragraph in slidePart.NotesSlidePart.NotesSlide.Descendants<A.Paragraph>())
                {
                    var line = string.Concat(paragraph.Descendants<A.Text>().Select(t => t.Text)).Trim();
                    if (line.Length > 0)
                    {
                        sb.AppendLine(line);
                        if (sb.Length >= MaxCharsPerUnit)
                        {
                            break;
                        }
                    }
                }
            }

            var body = sb.ToString().Trim();
            if (body.Length > 0)
            {
                units.Add(new ExtractedTextUnit("Slide", $"Slide {slideIndex}", Truncate(body, MaxCharsPerUnit)));
            }
        }

        return units;
    }

    private static IReadOnlyList<ExtractedTextUnit> ExtractExcel(Stream stream, CancellationToken ct)
    {
        var units = new List<ExtractedTextUnit>();
        using var reader = ExcelReaderFactory.CreateReader(stream, new ExcelReaderConfiguration { LeaveOpen = true });

        do
        {
            ct.ThrowIfCancellationRequested();
            var sheetName = string.IsNullOrWhiteSpace(reader.Name) ? "Sheet" : reader.Name;
            var sb = new StringBuilder();
            var rows = 0;

            while (reader.Read() && rows < MaxRowsPerSheet && sb.Length < MaxCharsPerUnit)
            {
                ct.ThrowIfCancellationRequested();
                rows++;
                var rowHasText = false;
                for (var col = 0; col < reader.FieldCount; col++)
                {
                    if (reader.IsDBNull(col))
                    {
                        continue;
                    }

                    var raw = Convert.ToString(reader.GetValue(col), CultureInfo.InvariantCulture)?.Trim();
                    if (string.IsNullOrEmpty(raw))
                    {
                        continue;
                    }

                    if (rowHasText)
                    {
                        sb.Append(" | ");
                    }

                    sb.Append(raw);
                    rowHasText = true;
                    if (sb.Length >= MaxCharsPerUnit)
                    {
                        break;
                    }
                }

                if (rowHasText)
                {
                    sb.AppendLine();
                }
            }

            var body = sb.ToString().Trim();
            if (body.Length > 0)
            {
                units.Add(new ExtractedTextUnit("Sheet", $"Sheet: {sheetName}", Truncate(body, MaxCharsPerUnit)));
            }
        }
        while (reader.NextResult());

        return units;
    }

    private static IReadOnlyList<ExtractedTextUnit> ExtractPlainText(Stream stream, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, leaveOpen: true);
        var buffer = new char[MaxCharsPerUnit];
        var read = reader.ReadBlock(buffer, 0, buffer.Length);
        var body = new string(buffer, 0, read).Trim();
        return body.Length > 0
            ? [new ExtractedTextUnit("Text", "Body", body)]
            : [];
    }

    private static string Truncate(string text, int max)
        => text.Length <= max ? text : text[..max];
}
