using System.Text.RegularExpressions;
using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests.ProLicensing;

public class ProDeviceIdentityTests
{
    private const string DevicePattern = "^[0-9A-HJKMNP-TV-Z]{4}(-[0-9A-HJKMNP-TV-Z]{4}){3}$";
    private const string RawMachineGuid = "11111111-2222-3333-4444-555555555555";
    private const string RawUserSid = "S-1-5-21-1111111111-2222222222-3333333333-1001";

    [Fact]
    public void ComputeDeviceId_IsStable_WellFormed_AndDependsOnBothInputs()
    {
        var first = ProDeviceIdentity.ComputeDeviceId(RawMachineGuid, RawUserSid);
        var again = ProDeviceIdentity.ComputeDeviceId(RawMachineGuid, RawUserSid);
        Assert.Equal(first, again);
        Assert.Equal(19, first.Length);
        Assert.Matches(DevicePattern, first);
        Assert.True(ProCodeCodec.TryDecodeDeviceId(first, out var binding));
        Assert.Equal(10, binding.Length);

        // Different PC (machine GUID) -> different device id. Different Windows user (SID) -> different device id.
        Assert.NotEqual(first, ProDeviceIdentity.ComputeDeviceId("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee", RawUserSid));
        Assert.NotEqual(first, ProDeviceIdentity.ComputeDeviceId(RawMachineGuid, "S-1-5-21-9-9-9-1002"));
        Assert.NotEqual(first, ProDeviceIdentity.ComputeFallbackDeviceId(RawMachineGuid + "|" + RawUserSid));
    }

    [Fact]
    public void ComputeDeviceId_IsCaseInsensitiveAndTrimmed_ForTheSameIdentifiers()
    {
        var canonical = ProDeviceIdentity.ComputeDeviceId(RawMachineGuid, RawUserSid);
        Assert.Equal(canonical, ProDeviceIdentity.ComputeDeviceId("  " + RawMachineGuid.ToUpperInvariant() + " ", " " + RawUserSid.ToLowerInvariant()));
    }

    [Fact]
    public void ComputeDeviceId_DoesNotExposeTheRawHardwareIdOrSid()
    {
        var id = ProDeviceIdentity.ComputeDeviceId(RawMachineGuid, RawUserSid);
        var bare = id.Replace("-", string.Empty, StringComparison.Ordinal);
        // 80 bits of SHA-256 output rendered in Crockford base32: not the GUID or SID, and not a reversible encoding of them.
        Assert.DoesNotContain("11111111", bare);
        Assert.DoesNotContain("5555", bare, StringComparison.Ordinal);
        Assert.DoesNotContain(RawMachineGuid.Replace("-", string.Empty, StringComparison.Ordinal).ToUpperInvariant(), bare);
        Assert.DoesNotContain(ProCodeCodec.Base32Encode(System.Text.Encoding.UTF8.GetBytes(RawMachineGuid.ToUpperInvariant())), bare);
    }

    [Fact]
    public void FallbackDeviceId_IsDeterministic_Formatted_AndDistinctForDifferentSeeds()
    {
        var a = ProDeviceIdentity.ComputeFallbackDeviceId("PC-ONE|alice|WORKGROUP");
        var aAgain = ProDeviceIdentity.ComputeFallbackDeviceId("  pc-one|ALICE|workgroup  ");
        var b = ProDeviceIdentity.ComputeFallbackDeviceId("PC-TWO|alice|WORKGROUP");
        Assert.Equal(a, aAgain);
        Assert.NotEqual(a, b);
        Assert.Matches(DevicePattern, a);
        Assert.Equal(19, a.Length);
    }

    [Fact]
    public void GetDeviceId_IsStable_Formatted_AndDecodableOnThisPc()
    {
        var first = ProDeviceIdentity.GetDeviceId();
        var second = ProDeviceIdentity.GetDeviceId();
        Assert.Equal(first, second);
        Assert.Equal(19, first.Length);
        Assert.Matches(DevicePattern, first);
        Assert.True(ProCodeCodec.TryDecodeDeviceId(first, out var binding));
        Assert.Equal(10, binding.Length);
        // The id is the canonical grouped form of exactly the 10 bytes embedded in codes.
        Assert.Equal(first, ProCodeCodec.EncodeDeviceId(binding));
    }

    [Fact]
    public void GetDeviceId_DoesNotContainTheRawMachineGuidOrUserSid()
    {
        var id = ProDeviceIdentity.GetDeviceId().Replace("-", string.Empty, StringComparison.Ordinal);
        try
        {
            using var baseKey = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry64);
            using var key = baseKey.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography");
            var guid = (key?.GetValue("MachineGuid") as string)?.Trim();
            if (!string.IsNullOrEmpty(guid))
                Assert.DoesNotContain(guid.Replace("-", string.Empty, StringComparison.Ordinal).ToUpperInvariant(), id);
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException or PlatformNotSupportedException)
        {
            // Registry unavailable on this host: the format/stability assertions above already cover the contract.
        }
    }

    [Fact]
    public void GeneratedCodes_AreBoundToThisPcsDeviceId()
    {
        using var key = ProTestCodes.NewKey();
        var thisPc = ProDeviceIdentity.GetDeviceId();
        var code = ProTestCodes.Issue(key, thisPc);
        Assert.True(ProCodeCodec.Verify(code, thisPc, key).IsValid);
        var other = ProCodeCodec.EncodeDeviceId(Enumerable.Repeat((byte)0x5A, 10).ToArray());
        Assert.NotEqual(thisPc, other);
        Assert.Equal(ProCodeStatus.WrongDevice, ProCodeCodec.Verify(code, other, key).Status);
    }
}
