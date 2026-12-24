using System.Text;
using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

/// <summary>
/// 0.44 Sounds &amp; notifications: settings defaults/normalisation, the pure style chooser, custom WAV validation,
/// the in-memory preset WAVs and the quiet-harness mute hooks. Runs in the non-parallel SettingsStore collection
/// because the settings path and the mute environment variables are process-wide.
/// </summary>
[Collection(SettingsStoreCollection.Name)]
public class AppSoundsTests
{
    [Fact]
    public void Defaults_AreOnWithWindowsDefaultStyle()
    {
        var settings = new AppSettings();
        Assert.True(settings.SoundsEnabled);
        Assert.Equal(SoundStyles.Default, settings.SoundStyle);
        Assert.Equal("Default", settings.SoundStyle);
        Assert.Null(settings.CustomSoundPath);
        Assert.True(settings.ShowTrayNotifications);
    }

    [Fact]
    public void LegacySettings_WithoutSoundFields_KeepSoundsAndTrayPopupsOn()
    {
        WithTempDataRoot(root =>
        {
            File.WriteAllText(Path.Combine(root, "app-settings.json"), "{\"Theme\":\"Dark\",\"MinimizeToTray\":false}");
            var loaded = SettingsStore.Load();
            Assert.True(loaded.SoundsEnabled);
            Assert.Equal("Default", loaded.SoundStyle);
            Assert.Null(loaded.CustomSoundPath);
            Assert.True(loaded.ShowTrayNotifications);
            Assert.Equal("Dark", loaded.Theme);
            Assert.False(loaded.MinimizeToTray);
        });
    }

    [Fact]
    public void SoundSettings_RoundTripAndNormalizeThroughTheStore()
    {
        WithTempDataRoot(root =>
        {
            var path = Path.Combine(root, "app-settings.json");
            File.WriteAllText(path, "{\"SoundsEnabled\":false,\"SoundStyle\":\"  CHIME \",\"CustomSoundPath\":\"  C:/sounds/ding.wav  \",\"ShowTrayNotifications\":false}");
            var loaded = SettingsStore.Load();
            Assert.False(loaded.SoundsEnabled);
            Assert.Equal("Chime", loaded.SoundStyle);
            Assert.Equal("C:/sounds/ding.wav", loaded.CustomSoundPath);
            Assert.False(loaded.ShowTrayNotifications);

            // Unknown style -> Default; a whitespace-only path -> null. Other fields are preserved.
            loaded.SoundStyle = "  bogus  ";
            loaded.CustomSoundPath = "   ";
            loaded.Theme = "Light";
            SettingsStore.Save(loaded);
            var reloaded = SettingsStore.Load();
            Assert.Equal("Default", reloaded.SoundStyle);
            Assert.Null(reloaded.CustomSoundPath);
            Assert.False(reloaded.SoundsEnabled);
            Assert.False(reloaded.ShowTrayNotifications);
            Assert.Equal("Light", reloaded.Theme);

            // Chime and Custom survive a save/reload unchanged.
            reloaded.SoundStyle = "custom";
            reloaded.CustomSoundPath = "C:/sounds/ding.wav";
            SettingsStore.Save(reloaded);
            var roundTrip = SettingsStore.Load();
            Assert.Equal("Custom", roundTrip.SoundStyle);
            Assert.Equal("C:/sounds/ding.wav", roundTrip.CustomSoundPath);
            var json = File.ReadAllText(path);
            Assert.Contains("\"SoundStyle\": \"Custom\"", json);
            Assert.Contains("\"ShowTrayNotifications\": false", json);
        });
    }

    [Theory]
    [InlineData(null, "Default")]
    [InlineData("", "Default")]
    [InlineData("   ", "Default")]
    [InlineData("Default", "Default")]
    [InlineData("soft", "Soft")]
    [InlineData("  CHIME ", "Chime")]
    [InlineData("custom", "Custom")]
    [InlineData("nonsense", "Default")]
    public void SoundStyles_Normalize(string? raw, string expected)
    {
        Assert.Equal(expected, SoundStyles.Normalize(raw));
    }

    [Fact]
    public void SoundStyles_AllIsTheOrderedSettingsList()
    {
        Assert.Equal(new[] { "Default", "Soft", "Chime", "Custom" }, SoundStyles.All);
        Assert.True(SoundStyles.IsCustom("custom"));
        Assert.False(SoundStyles.IsCustom("Chime"));
        Assert.False(SoundStyles.IsCustom(null));
    }

    [Fact]
    public void ResolvePlayback_ChoosesTheSavedStyle_AndIsSilentWhenSoundsAreOff()
    {
        Assert.False(AppSounds.ResolvePlayback(null).Enabled);
        Assert.False(AppSounds.ResolvePlayback(new AppSettings { SoundsEnabled = false, SoundStyle = "Soft" }).Enabled);

        var byDefault = AppSounds.ResolvePlayback(new AppSettings());
        Assert.True(byDefault.Enabled);
        Assert.Equal("Default", byDefault.Style);
        Assert.False(byDefault.FallbackToDefault);
        Assert.Null(byDefault.CustomFilePath);

        foreach (var style in new[] { "Soft", "Chime" })
        {
            var resolved = AppSounds.ResolvePlayback(new AppSettings { SoundStyle = style });
            Assert.True(resolved.Enabled);
            Assert.Equal(style, resolved.Style);
            Assert.False(resolved.FallbackToDefault);
        }
    }

    [Fact]
    public void ResolvePlayback_Custom_MissingOrInvalid_FallsBackToDefault_WithAReason()
    {
        var missing = AppSounds.ResolvePlayback(new AppSettings { SoundStyle = "Custom", CustomSoundPath = "C:/definitely/missing/ding.wav" });
        Assert.True(missing.Enabled);
        Assert.Equal("Default", missing.Style);
        Assert.True(missing.FallbackToDefault);
        Assert.Null(missing.CustomFilePath);
        Assert.False(string.IsNullOrWhiteSpace(missing.FallbackReason));

        var noPath = AppSounds.ResolvePlayback(new AppSettings { SoundStyle = "Custom", CustomSoundPath = null });
        Assert.Equal("Default", noPath.Style);
        Assert.True(noPath.FallbackToDefault);

        WithTempDirectory(dir =>
        {
            var wrongExtension = Path.Combine(dir, "ding.mp3");
            File.WriteAllBytes(wrongExtension, AppSounds.BuildWav(new short[] { 0, 500, -500, 0 }));
            var invalid = AppSounds.ResolvePlayback(new AppSettings { SoundStyle = "Custom", CustomSoundPath = wrongExtension });
            Assert.Equal("Default", invalid.Style);
            Assert.True(invalid.FallbackToDefault);

            var valid = Path.Combine(dir, "ding.wav");
            File.WriteAllBytes(valid, AppSounds.BuildWav(new short[] { 0, 500, -500, 0 }));
            var ok = AppSounds.ResolvePlayback(new AppSettings { SoundStyle = "Custom", CustomSoundPath = valid });
            Assert.True(ok.Enabled);
            Assert.Equal("Custom", ok.Style);
            Assert.False(ok.FallbackToDefault);
            Assert.Equal(Path.GetFullPath(valid), ok.CustomFilePath);
        });
    }

    [Fact]
    public void ValidateCustomSound_AcceptsARealWav_AndReturnsOnlyTheFileNameForUi()
    {
        WithTempDirectory(dir =>
        {
            var wav = Path.Combine(dir, "ding.wav");
            File.WriteAllBytes(wav, AppSounds.BuildWav(new short[] { 0, 1000, -1000, 0 }));
            var ok = AppSounds.ValidateCustomSound("  " + wav + "  ");
            Assert.True(ok.IsValid);
            Assert.Equal("ding.wav", ok.FileName);
            Assert.Equal(Path.GetFullPath(wav), ok.FullPath);
            Assert.Null(ok.Error);
            Assert.True(AppSounds.IsValidCustomSound(wav));
        });
    }

    [Fact]
    public void ValidateCustomSound_RejectsMissingWrongExtensionTooSmallBadHeaderAndTooLarge()
    {
        Assert.False(AppSounds.ValidateCustomSound(null).IsValid);
        Assert.False(AppSounds.ValidateCustomSound("   ").IsValid);
        Assert.False(AppSounds.ValidateCustomSound(" ").IsValid);

        WithTempDirectory(dir =>
        {
            var missing = AppSounds.ValidateCustomSound(Path.Combine(dir, "missing.wav"));
            Assert.False(missing.IsValid);
            Assert.Equal("missing.wav", missing.FileName);
            Assert.Contains("not found", missing.Error, StringComparison.OrdinalIgnoreCase);

            var wrongExt = Path.Combine(dir, "ding.mp3");
            File.WriteAllBytes(wrongExt, AppSounds.BuildWav(new short[] { 0, 500, -500, 0 }));
            var ext = AppSounds.ValidateCustomSound(wrongExt);
            Assert.False(ext.IsValid);
            Assert.Contains(".wav", ext.Error);

            var small = Path.Combine(dir, "small.wav");
            File.WriteAllBytes(small, new byte[20]);
            Assert.Contains("too small", AppSounds.ValidateCustomSound(small).Error, StringComparison.OrdinalIgnoreCase);

            var bad = Path.Combine(dir, "bad.wav");
            File.WriteAllBytes(bad, new byte[128]); // right size, no RIFF/WAVE header
            Assert.Contains("not a valid WAV", AppSounds.ValidateCustomSound(bad).Error, StringComparison.OrdinalIgnoreCase);

            var tooBig = Path.Combine(dir, "huge.wav");
            using (var stream = File.Create(tooBig)) stream.SetLength(AppSounds.MaxCustomWavBytes + 1);
            Assert.Contains("too large", AppSounds.ValidateCustomSound(tooBig).Error, StringComparison.OrdinalIgnoreCase);
        });
    }

    [Fact]
    public void SoftTone_IsAnInMemoryMonoPcmWav_EmptyAtTheFadesAndGentle()
    {
        var bytes = AppSounds.BuildSoftToneWav();
        var samples = ReadPcmSamples(bytes, out var sampleRate, out var channels, out var bits);
        Assert.Equal(44100, sampleRate);
        Assert.Equal(1, channels);
        Assert.Equal(16, bits);
        Assert.Equal("RIFF", Encoding.ASCII.GetString(bytes, 0, 4));
        Assert.Equal("WAVE", Encoding.ASCII.GetString(bytes, 8, 4));
        Assert.Equal("fmt ", Encoding.ASCII.GetString(bytes, 12, 4));
        Assert.Equal("data", Encoding.ASCII.GetString(bytes, 36, 4));
        Assert.InRange(samples.Length, 5000, 7000); // about 140 ms
        Assert.Equal(0, samples[0]); // fades in from silence, no click
        Assert.Equal(0, samples[^1]); // fades out to silence, no click
        var peak = samples.Max(s => Math.Abs((int)s));
        Assert.True(peak > 1000); // audible
        Assert.True(peak < (int)(short.MaxValue * 0.6)); // gentle, never near clipping
    }

    [Fact]
    public void Chime_IsAnInMemoryWav_WithTwoNonSilentNotesSeparatedByAShortGap()
    {
        var bytes = AppSounds.BuildChimeWav();
        var samples = ReadPcmSamples(bytes, out var sampleRate, out var channels, out var bits);
        Assert.Equal(44100, sampleRate);
        Assert.Equal(1, channels);
        Assert.Equal(16, bits);
        Assert.InRange(samples.Length, 12000, 24000); // two notes, still under half a second
        Assert.Equal(0, samples[0]);
        Assert.Equal(0, samples[^1]);
        Assert.True(samples.Max(s => Math.Abs((int)s)) < (int)(short.MaxValue * 0.6));

        // Walk the samples: voiced note #1 -> a zero gap -> voiced note #2.
        var firstNote = false;
        var gapRun = 0;
        var gap = false;
        var secondNote = false;
        foreach (var sample in samples)
        {
            var voiced = Math.Abs((int)sample) > 100;
            if (!firstNote)
            {
                if (voiced) firstNote = true;
            }
            else if (!gap)
            {
                if (voiced) gapRun = 0;
                else if (++gapRun >= 200) gap = true;
            }
            else if (voiced)
            {
                secondNote = true;
                break;
            }
        }
        Assert.True(firstNote);
        Assert.True(gap);
        Assert.True(secondNote);
    }

    [Fact]
    public void MuteAll_MakesCuesAndNotificationsSilent_AndLogsTheMute()
    {
        WithTempDataRoot(root =>
        {
            // A missing custom WAV would otherwise log a fallback and try the Windows sound; muted runs must not.
            SettingsStore.Save(new AppSettings { SoundsEnabled = true, SoundStyle = SoundStyles.Custom, CustomSoundPath = Path.Combine(root, "missing.wav") });
            WithSoundEnvironment(allMuted: "1", timerMuted: null, () =>
            {
                AppSounds.PlayCue();
                AppSounds.PlayNotification();
                var log = ReadActivityLog();
                Assert.Contains("SOUND_MUTED: kind=cue", log);
                Assert.Contains("SOUND_MUTED: kind=notification", log);
                Assert.DoesNotContain("SOUND_FALLBACK", log);
                Assert.DoesNotContain("SOUND_PLAY", log);
            });
        });
    }

    [Fact]
    public void TimerOnlyMute_StillLogsTimerSoundMuted_ForTheExistingTimerHarness()
    {
        WithTempDataRoot(_ =>
        {
            SettingsStore.Save(new AppSettings { SoundsEnabled = true, SoundStyle = SoundStyles.Default });
            WithSoundEnvironment(allMuted: null, timerMuted: "1", () =>
            {
                AppSounds.PlayNotification();
                var log = ReadActivityLog();
                Assert.Contains("TIMER_SOUND muted=true", log);
                Assert.DoesNotContain("SOUND_PLAY", log);
            });
        });
    }

    [Fact]
    public void SoundsOff_SkipsBothKindsWithoutThrowingOrPlaying()
    {
        WithTempDataRoot(_ =>
        {
            SettingsStore.Save(new AppSettings { SoundsEnabled = false, SoundStyle = SoundStyles.Soft });
            WithSoundEnvironment(allMuted: null, timerMuted: null, () =>
            {
                AppSounds.PlayCue();
                AppSounds.PlayNotification();
                var log = ReadActivityLog();
                Assert.Contains("SOUND_SKIPPED: kind=cue; soundsEnabled=false", log);
                Assert.Contains("SOUND_SKIPPED: kind=notification; soundsEnabled=false", log);
                Assert.DoesNotContain("SOUND_PLAY", log);
            });
        });
    }

    private static short[] ReadPcmSamples(byte[] wav, out int sampleRate, out int channels, out int bits)
    {
        Assert.True(wav.Length >= 44);
        Assert.Equal(1, BitConverter.ToInt16(wav, 20)); // PCM format tag
        channels = BitConverter.ToInt16(wav, 22);
        sampleRate = BitConverter.ToInt32(wav, 24);
        bits = BitConverter.ToInt16(wav, 34);
        var dataBytes = BitConverter.ToInt32(wav, 40);
        Assert.Equal(wav.Length - 44, dataBytes);
        var samples = new short[dataBytes / 2];
        for (var i = 0; i < samples.Length; i++) samples[i] = BitConverter.ToInt16(wav, 44 + (i * 2));
        return samples;
    }

    private static string ReadActivityLog()
    {
        try { return File.Exists(AppPaths.ActivityLogPath) ? File.ReadAllText(AppPaths.ActivityLogPath) : string.Empty; }
        catch (Exception) { return string.Empty; }
    }

    private static void WithSoundEnvironment(string? allMuted, string? timerMuted, Action test)
    {
        var previousAll = Environment.GetEnvironmentVariable(AppSounds.MuteAllEnvironmentVariable);
        var previousTimer = Environment.GetEnvironmentVariable(AppSounds.MuteTimerEnvironmentVariable);
        Environment.SetEnvironmentVariable(AppSounds.MuteAllEnvironmentVariable, allMuted);
        Environment.SetEnvironmentVariable(AppSounds.MuteTimerEnvironmentVariable, timerMuted);
        try { test(); }
        finally
        {
            Environment.SetEnvironmentVariable(AppSounds.MuteAllEnvironmentVariable, previousAll);
            Environment.SetEnvironmentVariable(AppSounds.MuteTimerEnvironmentVariable, previousTimer);
        }
    }

    private static void WithTempDataRoot(Action<string> test)
    {
        const string variable = "HEXVOICE_DATA_ROOT";
        var root = Path.Combine(Path.GetTempPath(), "hexvoice-sounds-test-" + Guid.NewGuid().ToString("N"));
        var previous = Environment.GetEnvironmentVariable(variable);
        Directory.CreateDirectory(root);
        Environment.SetEnvironmentVariable(variable, root);
        try { test(root); }
        finally
        {
            Environment.SetEnvironmentVariable(variable, previous);
            try { Directory.Delete(root, recursive: true); } catch { }
        }
    }

    private static void WithTempDirectory(Action<string> test)
    {
        var root = Path.Combine(Path.GetTempPath(), "hexvoice-sound-files-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try { test(root); }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch { }
        }
    }
}
