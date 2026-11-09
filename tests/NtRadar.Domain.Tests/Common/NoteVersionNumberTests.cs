using NtRadar.Domain.Common;
using NtRadar.Domain.Entities;

namespace NtRadar.Domain.Tests.Common;

// T-701: forma canônica da versão ("M.mm" + sufixo de letra minúsculo)
public class NoteVersionNumberTests
{
    [Theory]
    [InlineData("1.0", "1.00")]
    [InlineData("1.00", "1.00")]
    [InlineData("2.0", "2.00")]
    [InlineData("1.1", "1.1")]
    [InlineData("1.4", "1.4")]
    [InlineData("v2.5", "2.5")]
    [InlineData("1-1", "1.1")]
    [InlineData("1.01", "1.01")]
    [InlineData("1.10", "1.10")]
    [InlineData("1.02", "1.02")]
    [InlineData("v1.0", "1.00")]
    [InlineData("v.1.02", "1.02")]
    [InlineData("V.1.02", "1.02")]
    [InlineData("v-1.02", "1.02")]
    [InlineData("1-02", "1.02")]
    [InlineData("_v1.02", "1.02")]
    [InlineData("1.02b", "1.02b")]
    [InlineData("1.02B", "1.02b")]
    [InlineData("V2.0", "2.00")]
    [InlineData(" 1.10 ", "1.10")]
    [InlineData("01.02", "1.02")]
    [InlineData("1.10.1", "1.10.1")]
    [InlineData("1.010.01", "1.10.1")]
    [InlineData("1.100", "1.100")]
    public void Canonicalize_KnownForms(string input, string expected)
    {
        Assert.Equal(expected, NoteVersionNumber.Canonicalize(input));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Canonicalize_BlankIsNull(string? input)
    {
        Assert.Null(NoteVersionNumber.Canonicalize(input));
    }

    [Fact]
    public void Canonicalize_UnrecognizedFormat_FallsBackToLowercase()
    {
        Assert.Equal("rev c", NoteVersionNumber.Canonicalize(" Rev C "));
    }

    [Fact]
    public void Canonicalize_IsIdempotent()
    {
        foreach (string input in new[] { "1.0", "v.1.02B", "1-1", "1.10.1" })
        {
            string once = NoteVersionNumber.Canonicalize(input)!;
            Assert.Equal(once, NoteVersionNumber.Canonicalize(once));
        }
    }

    [Theory]
    [InlineData("1.1", true)]
    [InlineData("v1.4", true)]
    [InlineData("1.0", false)]
    [InlineData("1.00", false)]
    [InlineData("1.01", false)]
    [InlineData("1.10", false)]
    [InlineData("1.10.1", false)]
    [InlineData("rev c", false)]
    [InlineData(null, false)]
    public void IsAmbiguous_OnlySingleDigitNonZeroMinor(string? input, bool expected)
    {
        Assert.Equal(expected, NoteVersionNumber.IsAmbiguous(input));
    }

    [Fact]
    public void NoteVersionCreate_StoresCanonicalVersion()
    {
        NoteVersion version = NoteVersion.Create(
            Guid.NewGuid(), "v.1.0B", new DateOnly(2026, 10, 1), new Uri("https://example.com/a.pdf"), null);

        Assert.Equal("1.00b", version.Version);
    }
}
