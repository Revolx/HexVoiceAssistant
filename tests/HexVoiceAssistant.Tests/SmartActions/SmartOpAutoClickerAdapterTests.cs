using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class SmartOpAutoClickerAdapterTests
{
    private const string Seed = "click_interval_ms=200;random_offset_ms=40;repeat_count=1;cursor_x=0;cursor_y=0;mouse_button=Left;click_type=Single";

    private static string ReadValue(FakeOpAutoClickerAdapter adapter, string id)
    {
        var result = adapter.Read(id);
        Assert.True(result.Ok, result.Error);
        return result.Value!;
    }

    [Fact]
    public void Fake_SeededFromHarnessSpec_ReadsEveryAllowlistedSetting()
    {
        var adapter = FakeOpAutoClickerAdapter.Parse(Seed);
        Assert.Equal(SmartActionCatalog.OpAutoClickerAppId, adapter.AppId);
        Assert.Equal("200", ReadValue(adapter, "click_interval_ms"));
        Assert.Equal("40", ReadValue(adapter, "random_offset_ms"));
        Assert.Equal("1", ReadValue(adapter, "repeat_count"));
        Assert.Equal("0", ReadValue(adapter, "cursor_x"));
        Assert.Equal("0", ReadValue(adapter, "cursor_y"));
        Assert.Equal("Left", ReadValue(adapter, "mouse_button"));
        Assert.Equal("Single", ReadValue(adapter, "click_type"));
    }

    [Fact]
    public void Fake_DefaultSeed_IsValidForEveryOpSetting()
    {
        var adapter = new FakeOpAutoClickerAdapter();
        foreach (var setting in SmartActionCatalog.SettingsForApp(SmartActionCatalog.OpAutoClickerAppId))
        {
            var value = ReadValue(adapter, setting.Id);
            Assert.True(SmartActionValues.IsValidCanonical(setting, value), setting.Id + "=" + value);
        }
    }

    [Fact]
    public void Fake_Apply_UpdatesValue_AndReadBackReflectsIt()
    {
        var adapter = FakeOpAutoClickerAdapter.Parse(Seed);
        var result = adapter.Apply("click_interval_ms", "300");
        Assert.True(result.Ok, result.Error);
        Assert.Equal("300", ReadValue(adapter, "click_interval_ms"));
        Assert.Equal("300", adapter.Snapshot["click_interval_ms"]);
        // Everything else is untouched.
        Assert.Equal("40", ReadValue(adapter, "random_offset_ms"));
        Assert.Equal("Left", ReadValue(adapter, "mouse_button"));
    }

    [Fact]
    public void Fake_Apply_AllSevenSettings_RoundTrip()
    {
        var adapter = FakeOpAutoClickerAdapter.Parse(Seed);
        var changes = new Dictionary<string, string>
        {
            ["click_interval_ms"] = "300",
            ["random_offset_ms"] = "50",
            ["repeat_count"] = "1000",
            ["cursor_x"] = "123",
            ["cursor_y"] = "456",
            ["mouse_button"] = "Right",
            ["click_type"] = "Double",
        };
        foreach (var pair in changes)
            Assert.True(adapter.Apply(pair.Key, pair.Value).Ok, pair.Key);
        foreach (var pair in changes)
            Assert.Equal(pair.Value, ReadValue(adapter, pair.Key));
    }

    [Fact]
    public void Fake_Apply_RejectsInvalidValues_AndLeavesSettingUnchanged()
    {
        var adapter = FakeOpAutoClickerAdapter.Parse(Seed);
        foreach (var (id, value) in new[]
                 {
                     ("click_interval_ms", "1000"), ("click_interval_ms", "300 ms"), ("repeat_count", "0"),
                     ("cursor_x", "-1"), ("mouse_button", "Purple"), ("click_type", "Triple"),
                 })
        {
            var result = adapter.Apply(id, value);
            Assert.False(result.Ok, id + "=" + value);
            Assert.False(string.IsNullOrWhiteSpace(result.Error));
        }
        Assert.Equal("200", ReadValue(adapter, "click_interval_ms"));
        Assert.Equal("1", ReadValue(adapter, "repeat_count"));
        Assert.Equal("0", ReadValue(adapter, "cursor_x"));
        Assert.Equal("Left", ReadValue(adapter, "mouse_button"));
        Assert.Equal("Single", ReadValue(adapter, "click_type"));
    }

    [Fact]
    public void Fake_UnknownSetting_IsRefused()
    {
        var adapter = FakeOpAutoClickerAdapter.Parse(Seed);
        var read = adapter.Read("start_hotkey");
        Assert.False(read.Ok);
        Assert.False(string.IsNullOrWhiteSpace(read.Error));
        var apply = adapter.Apply("start_button", "true");
        Assert.False(apply.Ok);
        Assert.False(string.IsNullOrWhiteSpace(apply.Error));
    }

    [Fact]
    public void Fake_Seed_CanonicalisesAndIgnoresUnknownOrInvalidParts()
    {
        var adapter = FakeOpAutoClickerAdapter.Parse("click_interval_ms=1,000;repeat_count=0;mouse_button=right click;click_type=DOUBLE;unknown=1;garbage;cursor_x=12 ms;cursor_y=77");
        // 1,000 is out of range for click interval -> ignored -> default 100 remains.
        Assert.Equal("100", ReadValue(adapter, "click_interval_ms"));
        // 0 is out of range for repeat count -> ignored -> default 1 remains.
        Assert.Equal("1", ReadValue(adapter, "repeat_count"));
        // Aliases and case canonicalise; a unit on a non-ms setting is rejected.
        Assert.Equal("Right", ReadValue(adapter, "mouse_button"));
        Assert.Equal("Double", ReadValue(adapter, "click_type"));
        Assert.Equal("0", ReadValue(adapter, "cursor_x"));
        Assert.Equal("77", ReadValue(adapter, "cursor_y"));
    }

    [Fact]
    public void Fake_InstancesAreIndependent()
    {
        var first = FakeOpAutoClickerAdapter.Parse(Seed);
        var second = FakeOpAutoClickerAdapter.Parse(Seed);
        first.Apply("click_interval_ms", "300");
        Assert.Equal("300", ReadValue(first, "click_interval_ms"));
        Assert.Equal("200", ReadValue(second, "click_interval_ms"));
    }

    [Fact]
    public void Fake_SnapshotIsACopy()
    {
        var adapter = FakeOpAutoClickerAdapter.Parse(Seed);
        var snapshot = adapter.Snapshot;
        adapter.Apply("click_interval_ms", "300");
        Assert.Equal("200", snapshot["click_interval_ms"]);
        Assert.Equal("300", ReadValue(adapter, "click_interval_ms"));
    }

    [Fact]
    public void Fake_SeamVariableName_IsTheAgreedHarnessContract()
    {
        Assert.Equal("HEXVOICE_E2E_SMART_OP_VALUES", OpAutoClickerAdapter.FakeValuesVariable);
    }

    [Theory]
    [InlineData("AutoClicker", true)]
    [InlineData("AutoClicker.exe", true)]
    [InlineData("auto-clicker", true)]
    [InlineData("OP Auto Clicker", true)]
    [InlineData("AutoClickerHelper", true)]
    [InlineData("notepad", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void AutoClickerProcessNameMatching_ToleratesVariants(string? name, bool expected)
    {
        Assert.Equal(expected, OpAutoClickerAdapter.IsAutoClickerProcessName(name));
    }
}
