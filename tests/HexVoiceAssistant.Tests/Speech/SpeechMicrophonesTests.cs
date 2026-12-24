using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

[Collection(SettingsStoreCollection.Name)]
public class SpeechMicrophonesTests
{
    private static readonly SpeechMicrophone[] Devices =
    {
        new("id-a", "Alpha Mic"),
        new("id-b", "Beta Mic"),
    };

    // ---------------------------------------------------------------- pure formatting / normalisation

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("none")]
    [InlineData("NONE")]
    [InlineData("default")]
    [InlineData("system default")]
    [InlineData("System Default")]
    [InlineData("system-default")]
    public void NormalizeDeviceId_TreatsDefaultAliasesAsSystemDefault(string? value)
    {
        Assert.Null(SpeechMicrophones.NormalizeDeviceId(value));
    }

    [Fact]
    public void NormalizeDeviceId_KeepsAStableEndpointIdAndTrimsIt()
    {
        Assert.Equal("{0.0.1.00000000}.{abc}", SpeechMicrophones.NormalizeDeviceId("  {0.0.1.00000000}.{abc}  "));
        Assert.Equal("id-a", SpeechMicrophones.NormalizeDeviceId("id-a"));
    }

    [Fact]
    public void FriendlyName_CleansWindowsEndpointNames()
    {
        Assert.Equal("Microphone (Realtek(R) Audio)", SpeechMicrophones.FriendlyName("  Microphone   (Realtek(R) Audio)  "));
        Assert.Equal("Headset Mic", SpeechMicrophones.FriendlyName("\"Headset\tMic\""));
        // Whitespace controls collapse to a space; other control characters are dropped.
        Assert.Equal("Mic One", SpeechMicrophones.FriendlyName("Mic\nOne"));
        Assert.Equal("MicOne", SpeechMicrophones.FriendlyName("Mic\u0001One"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\t\r\n")]
    [InlineData("\"\"")]
    public void FriendlyName_FallsBackToGenericName(string? raw)
    {
        Assert.Equal("Microphone", SpeechMicrophones.FriendlyName(raw));
    }

    [Fact]
    public void FriendlyName_CapsVeryLongNamesWithAnEllipsis()
    {
        var name = SpeechMicrophones.FriendlyName(new string('x', 500));
        Assert.Equal(96, name.Length);
        Assert.EndsWith("\u2026", name);
    }

    [Fact]
    public void CreateCatalog_FormatsNames_DeduplicatesIds_AndDisambiguatesDuplicateNames()
    {
        var catalog = SpeechMicrophones.CreateCatalog(new[]
        {
            ("id-1", "Microphone   (USB)"),
            ("id-1", "Duplicate id is ignored"),
            ("id-2", "Microphone (USB)"),
            ("id-3", "  Headset Mic "),
            ("  ", "No id is ignored"),
        });

        Assert.Equal(3, catalog.Count);
        Assert.Equal(new[] { "id-1", "id-2", "id-3" }, catalog.Select(device => device.Id).ToArray());
        Assert.Equal(new[] { "Microphone (USB)", "Microphone (USB) (2)", "Headset Mic" }, catalog.Select(device => device.Name).ToArray());
        Assert.All(catalog, device => Assert.False(device.IsDefault));
    }

    [Fact]
    public void WithDefault_PutsSystemDefaultFirst_AndLabelsIt()
    {
        var choices = SpeechMicrophones.WithDefault(Devices);
        Assert.Equal(3, choices.Count);
        var first = choices[0];
        Assert.True(first.IsDefault);
        Assert.Equal(string.Empty, first.Id);
        Assert.Equal("System default", first.Name);
        Assert.Equal("System default", first.Label);
        Assert.Equal(new[] { "Alpha Mic", "Beta Mic" }, choices.Skip(1).Select(device => device.Label).ToArray());
        Assert.Equal("System default", SpeechMicrophones.WithDefault(Array.Empty<SpeechMicrophone>())[0].Label);
    }

    [Fact]
    public void DisplayName_ResolvesDefaultKnownUnknownAndNameBasedValues()
    {
        Assert.Equal("System default", SpeechMicrophones.DisplayName(null, Devices));
        Assert.Equal("System default", SpeechMicrophones.DisplayName("", Devices));
        Assert.Equal("System default", SpeechMicrophones.DisplayName("none", Devices));
        Assert.Equal("Alpha Mic", SpeechMicrophones.DisplayName("id-a", Devices));
        Assert.Equal("Alpha Mic", SpeechMicrophones.DisplayName("  id-a  ", Devices));
        Assert.Equal("Alpha Mic", SpeechMicrophones.DisplayName("Alpha Mic", Devices));
        Assert.Equal("Unavailable microphone", SpeechMicrophones.DisplayName("missing-id", Devices));
    }

    [Fact]
    public void Find_ReturnsNullForDefaultOrUnknown_AndMatchesByIdThenName()
    {
        Assert.Null(SpeechMicrophones.Find(null, Devices));
        Assert.Null(SpeechMicrophones.Find("none", Devices));
        Assert.Null(SpeechMicrophones.Find("missing", Devices));
        Assert.Equal("id-a", SpeechMicrophones.Find("ID-A", Devices)!.Id);
        Assert.Equal("id-b", SpeechMicrophones.Find("Beta Mic", Devices)!.Id);
    }

    // ---------------------------------------------------------------- fake catalog environment seam

    [Fact]
    public void ParseFakeDevices_ReadsIdPipeNameEntries_AndSynthesizesMissingIds()
    {
        var catalog = SpeechMicrophones.ParseFakeDevices("id1|Name One; id2 | Name Two ; ; plain");
        Assert.Equal(3, catalog.Count);
        Assert.Equal(new[] { "id1", "id2", "fake-3" }, catalog.Select(device => device.Id).ToArray());
        Assert.Equal(new[] { "Name One", "Name Two", "plain" }, catalog.Select(device => device.Name).ToArray());
        Assert.Empty(SpeechMicrophones.ParseFakeDevices("  ; ; "));
        Assert.Empty(SpeechMicrophones.ParseFakeDevices(null));
    }

    [Fact]
    public void List_WithFakeDevicesEnvironment_ReturnsTheFakeCatalog_WithoutTouchingHardware()
    {
        var previous = Environment.GetEnvironmentVariable(SpeechMicrophones.FakeDevicesEnvironmentVariable);
        try
        {
            Environment.SetEnvironmentVariable(SpeechMicrophones.FakeDevicesEnvironmentVariable, "mic-a|Alpha;mic-b|Beta");

            var devices = SpeechMicrophones.List();
            var choices = SpeechMicrophones.ListChoices();

            Assert.Equal(new[] { "mic-a", "mic-b" }, devices.Select(device => device.Id).ToArray());
            Assert.Equal(new[] { "Alpha", "Beta" }, devices.Select(device => device.Name).ToArray());
            Assert.Equal(3, choices.Count);
            Assert.True(choices[0].IsDefault);
            Assert.Equal("System default", SpeechMicrophones.DisplayName(null, choices));
            Assert.Equal("Beta", SpeechMicrophones.DisplayName("mic-b", choices));
        }
        finally
        {
            Environment.SetEnvironmentVariable(SpeechMicrophones.FakeDevicesEnvironmentVariable, previous);
        }
    }

    [Fact]
    public void List_WithoutFakeSeam_NeverThrows()
    {
        var previous = Environment.GetEnvironmentVariable(SpeechMicrophones.FakeDevicesEnvironmentVariable);
        try
        {
            Environment.SetEnvironmentVariable(SpeechMicrophones.FakeDevicesEnvironmentVariable, null);
            var devices = SpeechMicrophones.List();
            Assert.NotNull(devices);
            Assert.All(devices, device => Assert.False(string.IsNullOrWhiteSpace(device.Id)));
            Assert.All(devices, device => Assert.False(string.IsNullOrWhiteSpace(device.Name)));
        }
        finally
        {
            Environment.SetEnvironmentVariable(SpeechMicrophones.FakeDevicesEnvironmentVariable, previous);
        }
    }

    // ---------------------------------------------------------------- settings persistence

    [Fact]
    public void SelectedMicrophone_RoundTripsThroughAppSettings_AndNullMeansSystemDefault()
    {
        using var dataRoot = new TempDataRoot();

        Assert.Null(new AppSettings().SpeechMicrophoneDevice);
        Assert.Null(SpeechMicrophones.LoadSelectedDeviceId());

        SpeechMicrophones.SaveSelectedDeviceId("mic-a");
        Assert.Equal("mic-a", SpeechMicrophones.LoadSelectedDeviceId());
        Assert.Contains("\"SpeechMicrophoneDevice\": \"mic-a\"", File.ReadAllText(AppPaths.SettingsPath));

        SpeechMicrophones.SaveSelectedDeviceId("  system default  ");
        Assert.Null(SpeechMicrophones.LoadSelectedDeviceId());

        SpeechMicrophones.SaveSelectedDeviceId("{0.0.1.00000000}.{fake}");
        Assert.Equal("{0.0.1.00000000}.{fake}", SpeechMicrophones.LoadSelectedDeviceId());
    }

    [Fact]
    public void SettingsStore_NormalizesLegacyOrBlankMicrophoneValuesOnLoad()
    {
        using var dataRoot = new TempDataRoot();
        File.WriteAllText(AppPaths.SettingsPath, "{ \"SpeechMicrophoneDevice\": \"  none  \" }");
        Assert.Null(SettingsStore.Load().SpeechMicrophoneDevice);

        File.WriteAllText(AppPaths.SettingsPath, "{ \"SpeechMicrophoneDevice\": \"  mic-a  \" }");
        Assert.Equal("mic-a", SettingsStore.Load().SpeechMicrophoneDevice);

        File.WriteAllText(AppPaths.SettingsPath, "{}");
        Assert.Null(SettingsStore.Load().SpeechMicrophoneDevice);
    }

    private sealed class TempDataRoot : IDisposable
    {
        private readonly string? _previous;

        public TempDataRoot()
        {
            Root = Path.Combine(Path.GetTempPath(), "hexvoice-mics-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Root);
            _previous = Environment.GetEnvironmentVariable("HEXVOICE_DATA_ROOT");
            Environment.SetEnvironmentVariable("HEXVOICE_DATA_ROOT", Root);
        }

        public string Root { get; }

        public void Dispose()
        {
            Environment.SetEnvironmentVariable("HEXVOICE_DATA_ROOT", _previous);
            try { Directory.Delete(Root, recursive: true); } catch { }
        }
    }
}
