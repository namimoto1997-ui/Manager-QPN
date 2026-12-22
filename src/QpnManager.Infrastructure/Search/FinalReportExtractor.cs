using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Presentation;
using A = DocumentFormat.OpenXml.Drawing;

namespace QpnManager.Infrastructure.Search;

public sealed record FinalReportText(string Cause, string Improvement, string CauseSlides, string ImprovementSlides,
    int OcrImages = 0, int UnreadableImages = 0, string? OcrError = null);

public static class FinalReportExtractor
{
    private enum Section { None, Cause, Improvement }

    public static bool IsFinal(string name) =>
        Regex.IsMatch(name, @"(?i)(?<!\p{L})final(?!\p{L})");

    private static Section Heading(string text, out string body)
    {
        var line = Regex.Replace(text.Trim(), @"^[•■▶\-#\s]*(?:\(?\d+[.)/: -]+\s*)?", "");
        var parts = line.Split([':', '：'], 2);
        body = parts.Length == 2 ? parts[1].Trim() : "";
        var key = new string(parts[0].Normalize(NormalizationForm.FormD)
            .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray())
            .ToLowerInvariant().Replace('đ','d').Normalize();
        key = Regex.Replace(key.Trim(' ','.','-'), @"\s+", " ");
        key = Regex.Replace(key, @"\s*\(\d+/\d+\)$", "");
        return key switch
        {
            "nguyen nhan" or "nguyen nhan goc" or "nguyen nhan phat sinh" or "phan tich nguyen nhan"
                or "root cause" or "root cause analysis" or "원인" => Section.Cause,
            "noi dung cai tien" or "cai tien" or "doi sach cai tien" or "bien phap cai tien"
                or "cai tien trong san xuat" or "cai tien trong san xat" or "doi sach cai tien cong doan san xuat"
                or "improvement" or "corrective action" or "개선 내용" or "개선내용" => Section.Improvement,
            _ => Section.None
        };
    }

    private static string Paragraph(A.Paragraph p) =>
        string.Concat(p.Descendants<A.Text>().Select(t => t.Text)).Trim();

    public static FinalReportText Read(string path, CancellationToken token = default)
    {
        using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var doc = PresentationDocument.Open(stream, false);
        using var ocr = new FinalImageReader();
        var part = doc.PresentationPart ?? throw new InvalidDataException("Thiếu nội dung PowerPoint.");
        var lines = new List<(Section Kind, int Slide, string Text)>();
        var number = 0;
        void Add(Section kind, string value)
        {
            if (kind != Section.None && !string.IsNullOrWhiteSpace(value))
                lines.Add((kind, number, value.Trim()));
        }

        foreach (var id in part.Presentation?.SlideIdList?.Elements<SlideId>() ?? [])
        {
            number++;
            token.ThrowIfCancellationRequested();
            if (id.RelationshipId?.Value is not string rel || part.GetPartById(rel) is not SlidePart slide ||
                slide.Slide is not { } content || content.Show?.Value == false) continue;
            var current = Section.None;
            void Parse(string text)
            {
                if (text.Length == 0) return;
                var kind = Heading(text, out var body);
                if (kind != Section.None)
                {
                    current = kind;
                    Add(kind, body);
                }
                else if (Regex.IsMatch(text, @"(?i)^\s*(?:\d+[.) -]+\s*)?(?:hiệu quả cải tiến|đối sách kiểm soát|hiện trạng|phương pháp xử l[íý] tạm thời|cải tiến trong kiểm tra|kết quả sau cải tiến|effectiveness|control measure|temporary action)\b"))
                    current = Section.None;
                else Add(current, text);
            }

            foreach (var node in content.Descendants().Where(n => n is Shape or A.Table or Picture))
            {
                if (node is Picture picture)
                {
                    token.ThrowIfCancellationRequested();
                    foreach (var line in ocr.Read(slide, picture.BlipFill?.Blip?.Embed?.Value)) Parse(line);
                    continue;
                }
                if (node is Shape shape)
                {
                    var type = shape.NonVisualShapeProperties?.ApplicationNonVisualDrawingProperties?.GetFirstChild<PlaceholderShape>()?.Type?.Value;
                    if (type == PlaceholderValues.SlideNumber || type == PlaceholderValues.Footer || type == PlaceholderValues.DateAndTime) continue;
                    foreach (var p in shape.Descendants<A.Paragraph>()) Parse(Paragraph(p));
                    continue;
                }
                // Keep parallel table columns separate, including tables with other fields.
                var rows = node.Elements<A.TableRow>().Select(row => row.Elements<A.TableCell>()
                    .Select(cell => string.Join("\n", cell.Descendants<A.Paragraph>().Select(Paragraph)).Trim()).ToArray()).ToArray();
                if (rows.Length == 0) continue;
                var columns = rows[0].Select(c => Heading(c, out _)).ToArray();
                if (columns.Contains(Section.Cause) && columns.Contains(Section.Improvement))
                {
                    foreach (var row in rows.Skip(1))
                        for (var i = 0; i < Math.Min(row.Length, columns.Length); i++) Add(columns[i], row[i]);
                }
                else foreach (var cell in rows.SelectMany(row => row))
                    foreach (var line in cell.Split('\n')) Parse(line);
            }
        }
        string Content(Section section) => string.Join(Environment.NewLine, lines.Where(x => x.Kind == section).Select(x => x.Text));
        string Slides(Section section) => string.Join(", ", lines.Where(x => x.Kind == section).Select(x => x.Slide).Distinct());
        return new(Content(Section.Cause), Content(Section.Improvement), Slides(Section.Cause), Slides(Section.Improvement),
            ocr.Recognized, ocr.Unreadable, ocr.Error);
    }
}
