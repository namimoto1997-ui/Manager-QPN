using QpnManager.Domain.Matching;
using QpnManager.Domain.Qpn;
using Xunit;

namespace QpnManager.Tests.Domain;

/// <summary>Covers the mandatory matching scenarios listed in the master prompt, section 16.</summary>
public sealed class ExactFilenameMatcherTests
{
    private readonly ExactFilenameMatcher _matcher = new();

    [Fact]
    public void Exact_qpn_matches_plain_file()
    {
        var match = _matcher.Match(QpnIdentifier.Parse("261130004"), @"C:\qpn\261130004.pptx");
        Assert.Equal(MatchKind.Exact, match.Kind);
        Assert.True(match.IsExact);
    }

    [Fact]
    public void Qpn_with_voc_suffix_matches_suffixed_file()
    {
        var match = _matcher.Match(QpnIdentifier.Parse("261130004-VOC"), "261130004-VOC.pptx");
        Assert.Equal(MatchKind.Exact, match.Kind);
    }

    [Fact]
    public void Suffixed_file_does_not_match_plain_code()
    {
        var match = _matcher.Match(QpnIdentifier.Parse("261130004"), "261130004-VOC.pptx");
        Assert.Equal(MatchKind.NearMissSuffix, match.Kind);
        Assert.False(match.IsExact);
    }

    [Fact]
    public void Plain_file_does_not_match_suffixed_code()
    {
        var match = _matcher.Match(QpnIdentifier.Parse("261130004-VOC"), "261130004.pptx");
        Assert.Equal(MatchKind.NearMissSuffix, match.Kind);
    }

    [Fact]
    public void Suffix_comparison_is_case_insensitive()
    {
        Assert.Equal(MatchKind.Exact, _matcher.Match(QpnIdentifier.Parse("261130004-VOC"), "261130004-voc.xlsx").Kind);
        Assert.Equal(MatchKind.Exact, _matcher.Match(QpnIdentifier.Parse("261130004-voc"), "261130004-VOC.xlsx").Kind);
    }

    [Fact]
    public void Similar_numeric_identifier_is_not_an_exact_match()
    {
        // A 10+ digit number visually contains the code: it is a candidate, never an exact match.
        Assert.Equal(MatchKind.NearMissNumber, _matcher.Match(QpnIdentifier.Parse("261130004"), "2611300041.pptx").Kind);
        Assert.Equal(MatchKind.NearMissNumber, _matcher.Match(QpnIdentifier.Parse("261130004"), "26113000456.pptx").Kind);
        Assert.Equal(MatchKind.NearMissNumber, _matcher.Match(QpnIdentifier.Parse("261130004"), "26113000.pptx").Kind);
        Assert.Equal(MatchKind.None, _matcher.Match(QpnIdentifier.Parse("261130004"), "999999999.pptx").Kind);
    }

    [Fact]
    public void Substring_code_is_never_an_exact_match()
    {
        // "113000" is a substring of the filename identifier but a different QPN.
        var match = _matcher.Match(QpnIdentifier.Parse("113000"), "261130004.pptx");
        Assert.NotEqual(MatchKind.Exact, match.Kind);
        Assert.Equal(MatchKind.NearMissNumber, match.Kind);
    }

    [Fact]
    public void Multiple_identifiers_in_one_filename_match_each_code()
    {
        const string file = "261130004_261121001.pptx";
        Assert.Equal(MatchKind.Exact, _matcher.Match(QpnIdentifier.Parse("261130004"), file).Kind);
        Assert.Equal(MatchKind.Exact, _matcher.Match(QpnIdentifier.Parse("261121001"), file).Kind);
        Assert.Equal(2, _matcher.Scan(file).Count);
    }

    [Fact]
    public void Unicode_filename_is_normalized_before_matching()
    {
        var file = "261130004-VO\u0301C.pptx"; // NFD form
        var composed = "261130004-VO\u00D3C.pptx";
        Assert.Equal(_matcher.Match(QpnIdentifier.Parse("261130004-VÓC"), composed).Kind,
            _matcher.Match(QpnIdentifier.Parse("261130004-VÓC"), file).Kind);
    }

    [Fact]
    public void Semantic_words_after_code_do_not_block_exact_match()
    {
        Assert.Equal(MatchKind.Exact, _matcher.Match(QpnIdentifier.Parse("261130004"), "261130004-Review-Final-v3.pptx").Kind);
        Assert.Equal(MatchKind.Exact, _matcher.Match(QpnIdentifier.Parse("261130004"), "261130004 (1).pptx").Kind);
        Assert.Equal(MatchKind.Exact, _matcher.Match(QpnIdentifier.Parse("261130004"), "QPN_261130004_Final.xlsx").Kind);
    }

    [Fact]
    public void Version_tokens_after_suffix_do_not_change_identity()
    {
        Assert.Equal(MatchKind.Exact, _matcher.Match(QpnIdentifier.Parse("261130004-VOC"), "261130004-VOC-v2.pptx").Kind);
        Assert.Equal(MatchKind.Exact, _matcher.Match(QpnIdentifier.Parse("261130004-VOC"), "261130004-VOC_v3.pptx").Kind);
        // "V2" contains a digit, so it is a version marker rather than a suffix.
        Assert.Equal(MatchKind.Exact, _matcher.Match(QpnIdentifier.Parse("261130004"), "261130004-v2.pptx").Kind);
        Assert.Equal(MatchKind.NearMissSuffix, _matcher.Match(QpnIdentifier.Parse("261130004"), "261130004-VOC-v2.pptx").Kind);
    }

    [Fact]
    public void Nested_folder_paths_only_use_the_leaf_name()
    {
        var match = _matcher.Match(QpnIdentifier.Parse("261121001"), @"D:\2026\QPN\11\deep\nested\261121001.pptx");
        Assert.Equal(MatchKind.Exact, match.Kind);
        Assert.Equal("261121001.pptx", match.FileName);
    }

    [Fact]
    public void Digits_glued_to_letters_are_not_a_code_token()
    {
        Assert.Equal(MatchKind.None, _matcher.Match(QpnIdentifier.Parse("261130004"), "261130004A.pptx").Kind);
    }

    [Fact]
    public void Each_file_in_a_list_is_matched_independently()
    {
        var code = QpnIdentifier.Parse("261130004");
        string[] files = ["261130004.pptx", "261130004-VOC.pptx", "other.pptx"];

        Assert.Collection(
            files.Select(f => _matcher.Match(code, f)),
            m => Assert.Equal(MatchKind.Exact, m.Kind),
            m => Assert.Equal(MatchKind.NearMissSuffix, m.Kind),
            m => Assert.Equal(MatchKind.None, m.Kind));
    }
}
