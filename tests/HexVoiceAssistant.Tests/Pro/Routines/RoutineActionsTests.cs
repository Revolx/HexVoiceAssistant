using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class RoutineActionsTests
{
    [Fact]
    public void Presets_AreCuratedUniqueAndNonEmpty()
    {
        Assert.InRange(RoutineActions.Presets.Count, 35, 80);
        Assert.NotEmpty(RoutineActions.Presets.Select(p => p.Category).Distinct());
        Assert.Equal(RoutineActions.Presets.Count, RoutineActions.Presets.Select(p => p.Label).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal(RoutineActions.Presets.Count, RoutineActions.Presets.Select(p => p.Phrase).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(RoutineActions.Presets, preset =>
        {
            Assert.False(string.IsNullOrWhiteSpace(preset.Category));
            Assert.False(string.IsNullOrWhiteSpace(preset.Label));
            Assert.False(string.IsNullOrWhiteSpace(preset.Phrase));
            Assert.InRange(preset.Phrase.Length, 1, RoutineLimits.MaxStepLength);
            Assert.DoesNotContain('\n', preset.Phrase);
            Assert.DoesNotContain('\r', preset.Phrase);
            Assert.False(string.IsNullOrWhiteSpace(VoiceCommandText.Normalize(preset.Phrase)));
        });
        Assert.Contains(RoutineActions.Presets, p => p.Phrase == "lock computer");
        Assert.Contains(RoutineActions.Presets, p => p.Phrase == "sleep");
        Assert.Contains(RoutineActions.Presets, p => p.Phrase == "play");
        Assert.Contains(RoutineActions.Presets, p => p.Phrase == "set volume to 30");
        Assert.Contains(RoutineActions.Presets, p => p.Phrase == "open downloads");
        Assert.Contains(RoutineActions.Presets, p => p.Phrase == "open windows settings");
        Assert.Contains(RoutineActions.Presets, p => p.Phrase == "take a screenshot");
    }

    [Fact]
    public void EveryPresetPhrase_IsRecognisedByTheExistingBuiltInParsers()
    {
        var catalog = TestSupport.Catalog;
        foreach (var preset in RoutineActions.Presets)
        {
            var recognised = SystemCommandParser.TryParse(preset.Phrase, out _)
                || TimerCommandParser.TryParse(preset.Phrase, out _)
                || VoiceCommandParser.Parse(preset.Phrase, catalog).Kind != VoiceActionKind.Unmatched;
            Assert.True(recognised, $"Preset '{preset.Category}: {preset.Label}' phrase '{preset.Phrase}' is not recognised by the command pipeline.");

            // Every preset is also a structurally valid routine step on its own.
            Assert.True(RoutineValidator.TryValidate(RoutineFixtures.Valid(steps: new[] { preset.Phrase }), out var stepError), stepError);
        }
    }

    [Fact]
    public void PickerLabel_IsCategoryColonLabel()
    {
        var preset = new RoutineActionPreset("Power", "Lock computer", "lock computer");
        Assert.Equal("Power: Lock computer", RoutineActions.PickerLabel(preset));
    }

    [Fact]
    public void OpenApplicationPhrase_UsesTheLaunchPrefix()
    {
        Assert.Equal("launch Notepad", RoutineActions.OpenApplicationPhrase("Notepad"));
        Assert.Equal("launch Fake Brave", RoutineActions.OpenApplicationPhrase("  Fake Brave  "));
        Assert.Equal("launch ", RoutineActions.OpenApplicationPhrase(""));
    }

    [Fact]
    public void LaunchPhrase_ResolvesEveryConfiguredApp_EvenNamesThatPlainOpenWouldSendToABuiltin()
    {
        // A user can configure Notepad, Settings or Sleep to their own executable. Plain "open Notepad" would be
        // captured by SystemCommandParser (Windows Notepad / settings page / sleep), so the picker uses "launch <name>".
        var json = "{\"applications\":{\"Notepad\":\"C:\\\\Custom\\\\notepadpp.exe\",\"Settings\":\"C:\\\\Custom\\\\settings.exe\",\"Sleep\":\"C:\\\\Custom\\\\sleep.exe\",\"Fake Brave\":\"C:\\\\Program Files\\\\Brave\\\\brave.exe\"},\"aliases\":{},\"processes\":{}}";
        var config = ConfigStore.ParseConfig(json);
        var catalog = new AppCatalog(config);

        foreach (var appName in new[] { "Notepad", "Settings", "Sleep", "Fake Brave" })
        {
            var phrase = RoutineActions.OpenApplicationPhrase(appName);
            Assert.False(TimerCommandParser.TryParse(phrase, out _), appName + " should not be a timer");
            Assert.False(SystemCommandParser.TryParse(phrase, out _), appName + " should not be captured by a system built-in");
            Assert.False(CalculatorCommandParser.TryParse(phrase, out _), appName + " should not be a calculation");
            Assert.False(WebSearchCommandParser.TryParse(phrase, out _), appName + " should not be a web search");

            var action = VoiceCommandParser.Parse(phrase, catalog);
            Assert.Equal(VoiceActionKind.OpenApplication, action.Kind);
            Assert.NotNull(action.App);
            Assert.Equal(appName, action.App!.Name);
            Assert.Equal(config.Applications[appName], action.App.Target);
        }
    }

    [Fact]
    public void LaunchPhrase_ResolvesEveryShippedCatalogApp_ToItsOwnEntry()
    {
        var catalog = TestSupport.Catalog;
        foreach (var entry in catalog.Entries)
        {
            var phrase = RoutineActions.OpenApplicationPhrase(entry.Name);
            Assert.False(TimerCommandParser.TryParse(phrase, out _), entry.Name);
            Assert.False(SystemCommandParser.TryParse(phrase, out _), entry.Name);
            Assert.False(CalculatorCommandParser.TryParse(phrase, out _), entry.Name);
            Assert.False(WebSearchCommandParser.TryParse(phrase, out _), entry.Name);
            var action = VoiceCommandParser.Parse(phrase, catalog);
            Assert.Equal(VoiceActionKind.OpenApplication, action.Kind);
            Assert.NotNull(action.App);
            Assert.Equal(entry.Name, action.App!.Name);
            Assert.Equal(entry.Target, action.App.Target);
        }
    }

    [Fact]
    public void PlainOpenPhrase_IsNotUsedBecauseBuiltinsCanCaptureIt()
    {
        // Documents why the picker inserts "launch <name>": these plain forms are consumed before VoiceCommandParser.
        Assert.True(SystemCommandParser.TryParse("open notepad", out _));
        Assert.True(SystemCommandParser.TryParse("open windows settings", out _));
        Assert.True(SystemCommandParser.TryParse("open documents", out _));
    }
}
