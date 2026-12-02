using QpnManager.Domain.Qpn;
using Xunit;

namespace QpnManager.Tests.Domain;

public sealed class QpnIdentifierTests
{
    [Theory]
    [InlineData("261130004", "261130004", null)]
    [InlineData("261130004-VOC", "261130004", "VOC")]
    [InlineData("261130004-voc", "261130004", "VOC")]
    [InlineData("  261130004-voc  ", "261130004", "VOC")]
    [InlineData("261130004 - VOC", "261130004", "VOC")]
    [InlineData("２６１１３０００４", "261130004", null)]
    public void Parses_valid_codes(string raw, string expectedNumeric, string? expectedSuffix)
    {
        Assert.True(QpnIdentifier.TryParse(raw, out var identifier));
        Assert.NotNull(identifier);
        Assert.Equal(expectedNumeric, identifier!.NumericPart);
        Assert.Equal(expectedSuffix, identifier.Suffix);
        Assert.Equal(expectedNumeric.Length, identifier.NumericPart.Length);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("26113")]
    [InlineData("abcdefgh")]
    [InlineData("26113000A")]
    [InlineData("261130004-V0C")]
    [InlineData("261130004-")]
    [InlineData("261130004-TOOLONGSUFFIX")]
    [InlineData("2611 30004")]
    [InlineData("261130004-VOC-2")]
    public void Rejects_invalid_codes(string? raw)
    {
        Assert.False(QpnIdentifier.TryParse(raw, out var identifier));
        Assert.Null(identifier);
    }

    [Fact]
    public void Suffix_is_part_of_identity()
    {
        var plain = QpnIdentifier.Parse("261130004");
        var suffixed = QpnIdentifier.Parse("261130004-VOC");

        Assert.NotEqual(plain.Code, suffixed.Code);
        Assert.NotEqual(plain, suffixed);
        Assert.True(suffixed.HasSuffix);
        Assert.False(plain.HasSuffix);
    }

    [Fact]
    public void Similar_numbers_are_never_collapsed()
    {
        Assert.NotEqual(QpnIdentifier.Parse("261130004").Code, QpnIdentifier.Parse("2611300040").Code);
        Assert.NotEqual(QpnIdentifier.Parse("261121001").Code, QpnIdentifier.Parse("26112100").Code);
    }

    [Fact]
    public void Parse_throws_for_invalid_input()
        => Assert.Throws<FormatException>(() => QpnIdentifier.Parse("invalid"));

    [Fact]
    public void Unicode_decomposed_input_matches_composed_form()
    {
        var composed = "261130004-V\u00D3C";
        var decomposed = composed.Normalize(System.Text.NormalizationForm.FormD);

        Assert.True(QpnIdentifier.TryParse(decomposed, out var identifier));
        Assert.Equal("261130004-VÓC", identifier!.Code);
    }
}
