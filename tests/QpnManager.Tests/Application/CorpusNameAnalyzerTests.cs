using QpnManager.Application.Matching;
using Xunit;

namespace QpnManager.Tests.Application;

public sealed class CorpusNameAnalyzerTests
{
    [Fact]
    public void Report_measures_lengths_suffixes_labels_and_glued_tokens()
    {
        var report = new CorpusNameAnalyzer().Analyze(
        [
            "261130004.pptx",
            "261130004-VOC.pptx",
            "2611210010.xlsx",
            "12345_notes.pptx",
            "261130004 - VOC.pptx",
            "261130004A.pptx",
            "261130004_対策書_V2.pptx",
            "261130004-Review.pptx",
            "notes.pptx",
        ]);

        Assert.Equal(9, report.FileCount);
        Assert.Equal(6, report.FilesWithIdentifier);
        Assert.Equal(6, report.IdentifierCount);
        Assert.Equal(3, report.FilesWithoutIdentifier.Count);

        Assert.Equal(5, report.DigitLengths[9]);
        Assert.Equal(1, report.DigitLengths[10]);
        Assert.Equal(1, report.DigitLengths[5]);

        Assert.Equal(2, report.AcceptedSuffixes.Single().Count);
        Assert.Equal("VOC", report.AcceptedSuffixes[0].Token);
        Assert.Equal(["Review", "対策書"], report.Labels.Select(l => l.Token).OrderBy(t => t, StringComparer.Ordinal).ToArray());

        Assert.Single(report.GluedFiles);
        Assert.Contains("261130004A", report.GluedFiles[0]);

        Assert.Equal(9, report.MinObservedDigits);
        Assert.Equal(10, report.MaxObservedDigits);
        Assert.Equal(1, report.OutOfRangeRuns);

        Assert.Equal(2, report.SuffixedNames);
        Assert.Equal(1, report.SpacedSuffixNames);

        var shared = Assert.Single(report.SharedNumbers);
        Assert.Equal("261130004", shared.NumericPart);
        Assert.Equal(5, shared.FileCount);
        Assert.Equal(["(none)", "VOC"], shared.Suffixes);
    }

    [Fact]
    public void Japanese_annotation_keeps_the_plain_identifier_and_is_reported_as_a_label()
    {
        var file = new CorpusNameAnalyzer().AnalyzeFile("261130004_対策書_V2.pptx");

        Assert.True(file.HasIdentifier);
        var identifier = Assert.Single(file.Identifiers);
        Assert.Equal("261130004", identifier.Code);
        Assert.Null(identifier.Suffix);

        var label = Assert.Single(file.Labels);
        Assert.Equal("対策書", label.Token);
        Assert.Equal("_", label.Separator);
    }

    [Fact]
    public void Identifier_glued_to_letters_is_reported_instead_of_disappearing()
    {
        var report = new CorpusNameAnalyzer().Analyze(["261130004A.pptx"]);

        Assert.Equal(0, report.FilesWithIdentifier);
        var file = Assert.Single(report.Files);
        Assert.Equal("261130004A", Assert.Single(file.GluedTokens));
        Assert.Empty(file.Identifiers);
    }

    [Fact]
    public void Spaced_suffix_separator_is_counted_for_D007()
    {
        var report = new CorpusNameAnalyzer().Analyze(["261130004 - VOC.pptx", "261130004-VOC.pptx"]);

        Assert.Equal(2, report.SuffixedNames);
        Assert.Equal(1, report.SpacedSuffixNames);
        Assert.Equal(1, report.SuffixSeparators[" - "]);
        Assert.Equal(1, report.SuffixSeparators["-"]);
    }

    [Fact]
    public void Empty_corpus_reports_the_configured_range_without_failing()
    {
        var report = new CorpusNameAnalyzer().Analyze([]);

        Assert.Equal(0, report.FileCount);
        Assert.Equal(0, report.FilesWithIdentifier);
        Assert.Empty(report.DigitLengths);
        Assert.Equal(6, report.MinObservedDigits);
        Assert.Equal(14, report.MaxObservedDigits);
    }
}
