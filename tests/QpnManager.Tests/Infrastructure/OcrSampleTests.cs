using System.Text.Json;
using QpnManager.Infrastructure.Search;
using Xunit;

namespace QpnManager.Tests.Infrastructure;

public class OcrSampleTests
{
    private sealed record Sample(string File, string Cause, string Improvement, int Images);

    [Fact]
    public void CheckGeneratedFinalSlides()
    {
        var folder = Environment.GetEnvironmentVariable("QPN_OCR_FIXTURES");
        if (string.IsNullOrEmpty(folder)) return;
        var cases = JsonSerializer.Deserialize<Sample[]>(File.ReadAllText(Path.Combine(folder, "expected.json")))!;
        Assert.Equal(5, cases.Length);
        var failures = new List<string>();
        foreach (var item in cases)
        {
            var path = Path.Combine(folder, item.File);
            var original = File.ReadAllBytes(path);
            var r = FinalReportExtractor.Read(path);
            Assert.Equal(original, File.ReadAllBytes(path));
            if (r.OcrImages != item.Images || r.Cause != item.Cause || r.Improvement.ReplaceLineEndings("\n") != item.Improvement ||
                r.UnreadableImages != 0)
                failures.Add($"{item.File}: {r}");
        }
        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }
}
