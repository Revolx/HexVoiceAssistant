using System.Security.Cryptography;
using System.Text;
using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class UpdateChecksumTests
{
    private const string ExeName = "HexVoiceAssistant.exe";

    [Fact]
    public void TestConstants_AreRealSha256Digests()
    {
        Assert.Equal(TestSupport.AbcSha256, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("abc"))).ToLowerInvariant());
        Assert.Equal(TestSupport.EmptySha256, Convert.ToHexString(SHA256.HashData(Array.Empty<byte>())).ToLowerInvariant());
    }

    // Checksum files in the wild use "hash  name", "hash *name", and tab-separated forms.
    [Theory]
    [InlineData("{0}  HexVoiceAssistant.exe")]
    [InlineData("{0} *HexVoiceAssistant.exe")]
    [InlineData("{0} HexVoiceAssistant.exe")]
    [InlineData("{0}   HexVoiceAssistant.exe")]
    [InlineData("{0}\tHexVoiceAssistant.exe")]
    [InlineData("{0}\t*HexVoiceAssistant.exe")]
    [InlineData("  {0}  *HexVoiceAssistant.exe  ")]
    [InlineData("{0}  hexvoiceassistant.exe")]
    [InlineData("{0}  HEXVOICEASSISTANT.EXE")]
    [InlineData("{0}  *hexvoiceassistant.exe")]
    [InlineData("{0}\t  *HexVoiceAssistant.exe")]
    public void FindExpectedSha256_ParsesSupportedChecksumLines(string template)
    {
        var text = string.Format(template, TestSupport.AbcSha256);
        Assert.Equal(TestSupport.AbcSha256.ToUpperInvariant(), UpdateService.FindExpectedSha256(text, ExeName));
    }

    [Fact]
    public void FindExpectedSha256_AcceptsUppercaseAndMixedCaseHashes()
    {
        var uppercase = TestSupport.AbcSha256.ToUpperInvariant();
        Assert.Equal(uppercase, UpdateService.FindExpectedSha256(uppercase + "  " + ExeName, ExeName));

        const string mixed = "Ba7816Bf8F01cFea414140De5dAe2223b00361a396177a9Cb410fF61f20015aD";
        Assert.Equal(uppercase, UpdateService.FindExpectedSha256(mixed + " *" + ExeName, ExeName));
    }

    [Fact]
    public void FindExpectedSha256_SelectsExecutableEntryAmongOtherAssets()
    {
        var text = string.Join("\r\n",
            TestSupport.EmptySha256 + "  OtherApp.exe",
            TestSupport.AbcSha256 + "  " + ExeName,
            TestSupport.EmptySha256 + "  README.md");
        Assert.Equal(TestSupport.AbcSha256.ToUpperInvariant(), UpdateService.FindExpectedSha256(text, ExeName));
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    [InlineData("\r")]
    public void FindExpectedSha256_HandlesAllLineEndings(string newline)
    {
        var text = newline + TestSupport.EmptySha256 + "  OtherApp.exe" + newline
            + TestSupport.AbcSha256 + " *" + ExeName + newline;
        Assert.Equal(TestSupport.AbcSha256.ToUpperInvariant(), UpdateService.FindExpectedSha256(text, ExeName));
    }

    [Fact]
    public void FindExpectedSha256_IgnoresEntriesForOtherFiles()
    {
        var text = string.Join("\n",
            TestSupport.EmptySha256 + "  OtherApp.exe",
            TestSupport.AbcSha256 + "  " + ExeName + ".bak",
            TestSupport.EmptySha256 + "  dist/" + ExeName,
            TestSupport.AbcSha256 + "  My" + ExeName,
            TestSupport.EmptySha256 + "  " + ExeName + ".sig");
        Assert.Null(UpdateService.FindExpectedSha256(text, ExeName));
    }

    [Fact]
    public void FindExpectedSha256_RequiresTheRequestedAssetName()
    {
        var text = TestSupport.AbcSha256 + "  " + ExeName;
        Assert.Null(UpdateService.FindExpectedSha256(text, "OtherApp.exe"));
        Assert.Equal(TestSupport.AbcSha256.ToUpperInvariant(), UpdateService.FindExpectedSha256(text, ExeName));
    }

    [Fact]
    public void FindExpectedSha256_ReturnsNull_ForEmptyOrUnmatchedChecksumFiles()
    {
        Assert.Null(UpdateService.FindExpectedSha256(string.Empty, ExeName));
        Assert.Null(UpdateService.FindExpectedSha256(" \r\n\t\r\n", ExeName));
        Assert.Null(UpdateService.FindExpectedSha256(TestSupport.AbcSha256, ExeName));
        Assert.Null(UpdateService.FindExpectedSha256(TestSupport.AbcSha256 + "  OtherApp.exe", ExeName));
        Assert.Null(UpdateService.FindExpectedSha256(TestSupport.AbcSha256 + "  " + ExeName + ".sig", ExeName));
    }

    [Fact]
    public void FindExpectedSha256_RejectsInvalidHashesForTheExecutable()
    {
        // A SHA-1 digest (40 hex characters) is not a SHA-256 digest.
        const string sha1OfAbc = "a9993e364706816aba3e25717850c26c9cd0d89d";
        Assert.Null(UpdateService.FindExpectedSha256(sha1OfAbc + "  " + ExeName, ExeName));

        // 64 characters, but "g" is not a hex digit.
        Assert.Null(UpdateService.FindExpectedSha256(new string('g', 64) + "  " + ExeName, ExeName));

        // Too short (63 hex characters) and too long (65 hex characters).
        Assert.Null(UpdateService.FindExpectedSha256(TestSupport.AbcSha256[..63] + "  " + ExeName, ExeName));
        Assert.Null(UpdateService.FindExpectedSha256(TestSupport.AbcSha256 + "a  " + ExeName, ExeName));

        // Not a hash at all.
        Assert.Null(UpdateService.FindExpectedSha256("not-a-hash  " + ExeName, ExeName));
    }

    [Fact]
    public void IsSha256_Accepts64HexCharactersInAnyCase()
    {
        Assert.True(UpdateService.IsSha256(TestSupport.AbcSha256));
        Assert.True(UpdateService.IsSha256(TestSupport.AbcSha256.ToUpperInvariant()));
        Assert.True(UpdateService.IsSha256("Ba7816Bf8F01cFea414140De5dAe2223b00361a396177a9Cb410fF61f20015aD"));
        Assert.True(UpdateService.IsSha256(TestSupport.EmptySha256));
        Assert.True(UpdateService.IsSha256(new string('0', 64)));
        Assert.True(UpdateService.IsSha256(new string('f', 64)));
        Assert.True(UpdateService.IsSha256(new string('A', 64)));
    }

    [Fact]
    public void IsSha256_RejectsWrongLengthsAndNonHexCharacters()
    {
        Assert.False(UpdateService.IsSha256(string.Empty));
        Assert.False(UpdateService.IsSha256(" "));
        Assert.False(UpdateService.IsSha256("a9993e364706816aba3e25717850c26c9cd0d89d"));
        Assert.False(UpdateService.IsSha256(new string('a', 63)));
        Assert.False(UpdateService.IsSha256(new string('a', 65)));
        Assert.False(UpdateService.IsSha256("g" + new string('a', 63)));
        Assert.False(UpdateService.IsSha256(new string('a', 63) + "-"));
        Assert.False(UpdateService.IsSha256("sha256:" + new string('a', 64)));
        Assert.False(UpdateService.IsSha256(new string('a', 32) + " " + new string('a', 31)));
        Assert.False(UpdateService.IsSha256(new string('a', 62) + "  "));
    }
}
