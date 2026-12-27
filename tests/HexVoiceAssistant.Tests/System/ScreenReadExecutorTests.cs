using System.Drawing;
using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

/// <summary>
/// 0.53 on-device screen reading orchestration through SystemCommandExecutor with injectable fakes: source picker,
/// active-window snapshot, capture, Windows OCR, result dialog, clipboard and temp-file cleanup. No test reads the
/// real screen, shows a real dialog, runs real OCR or touches the real clipboard.
/// </summary>
public class ScreenReadExecutorTests
{
    private const string DefaultOcrText = "CONFIDENTIAL OCR TOKEN 98765\nsecond line";

    private sealed class FakeActions : ISystemActions
    {
        public bool TryReadVolume(out VolumeState state) { state = new VolumeState(0, false); return false; }
        public bool TrySetVolume(int percent) => false;
        public bool TryAdjustVolume(int deltaPercent, out int newPercent) { newPercent = 0; return false; }
        public bool TrySetMute(bool muted) => false;
        public bool SendMediaKey(MediaKey key) => false;
        public bool Sleep() => false;
        public bool SignOut() => false;
        public bool Restart() => false;
        public bool ShutDown() => false;
        public bool CancelShutdown() => false;
        public bool Hibernate() => false;
        public bool EmptyRecycleBin() => false;
        public bool OpenTarget(string target) => false;
        public bool TurnOffScreen() => false;
        public bool ScheduleShutdown(int seconds) => false;
        public bool ScheduleRestart(int seconds) => false;
        public string? SaveScreenshot() => null;
        public string? SaveScreenshotAllMonitors() => null;
        public string? SaveScreenshotOfScreen(int screenIndex) => null;
        public bool CopyScreenshotToClipboard() => false;
        public bool CopyScreenshotOfScreenToClipboard(int screenIndex) => false;
        public bool CopyAllMonitorsScreenshotToClipboard() => false;
        public bool LaunchShareXRegion(string path, out string? error) { error = null; return false; }
    }

    private sealed class FakeOcr : IScreenReadOcrEngine
    {
        private readonly Rig _rig;
        public FakeOcr(Rig rig) => _rig = rig;

        public Task<ScreenReadOcrResult> RecognizeAsync(string imagePath, CancellationToken token)
        {
            _rig.OcrPaths.Add(imagePath);
            _rig.OcrFileExistedAtCall.Add(File.Exists(imagePath));
            return _rig.OcrHandler(imagePath, token);
        }
    }

    private sealed class Rig : IDisposable
    {
        private readonly List<string> _createdFiles = new();
        public readonly List<string> Logs = new();
        public readonly List<string> Notifications = new();
        public readonly List<(string Result, bool Success, string? Detail)> Records = new();
        public readonly List<ScreenReadPromptRequest> PromptRequests = new();
        public readonly List<ScreenReadTarget> CaptureTargets = new();
        public readonly List<IntPtr> RestoredForeground = new();
        public readonly List<(string Text, string SourceLabel)> DialogShows = new();
        public readonly List<string> ClipboardWrites = new();
        public readonly List<string> OcrPaths = new();
        public readonly List<bool> OcrFileExistedAtCall = new();

        public bool DryRun;
        public bool CaptureFails;
        public bool CopySucceeds = true;
        public string? LastCapturedPath;
        public int CleanupCalls;
        public Action<string?>? CleanupHandler;
        public Action<IntPtr>? RestoreHandler;
        public Func<string, bool>? CopyHandler;

        public Func<ScreenReadPromptChoice> Choice { get; set; } = () => ScreenReadPromptChoice.ForScreen(0);
        public Func<IReadOnlyList<ScreenshotPromptScreen>> Screens { get; set; } = TwoScreens;
        public Func<ActiveWindowSnapshot?> ActiveWindow { get; set; } =
            () => new ActiveWindowSnapshot(new IntPtr(4321), new Rectangle(100, 50, 800, 600));
        public Func<string, CancellationToken, Task<ScreenReadOcrResult>> OcrHandler { get; set; } =
            (_, _) => Task.FromResult(ScreenReadOcrResult.SuccessResult(DefaultOcrText, false, 1200, 800));
        public Func<string, string, CancellationToken, ScreenReadDialogOutcome> DialogHandler { get; set; } =
            (_, _, _) => ScreenReadDialogOutcome.Closed();

        public string Meta(string sourceTag = "screen=1") =>
            "source=" + sourceTag + " lines=" + ScreenReadText.CountLines(DefaultOcrText) + " chars=" + DefaultOcrText.Length;

        public ScreenReadDependencies BuildDependencies() => new()
        {
            Prompt = request =>
            {
                PromptRequests.Add(request);
                return Choice();
            },
            Screens = () => Screens(),
            ActiveWindow = () => ActiveWindow(),
            RestoreForeground = handle =>
            {
                RestoredForeground.Add(handle);
                RestoreHandler?.Invoke(handle);
            },
            Capture = target =>
            {
                CaptureTargets.Add(target);
                if (CaptureFails) return null;
                var path = NewTempImage();
                _createdFiles.Add(path);
                LastCapturedPath = path;
                return path;
            },
            Cleanup = path =>
            {
                CleanupCalls++;
                var ok = ScreenReadCapture.TryDeleteTempFile(path);
                CleanupHandler?.Invoke(path);
                return ok;
            },
            Ocr = new FakeOcr(this),
            ShowResult = (text, sourceLabel, token) =>
            {
                DialogShows.Add((text, sourceLabel));
                return DialogHandler(text, sourceLabel, token);
            },
            CopyText = text =>
            {
                ClipboardWrites.Add(text);
                return CopySucceeds && (CopyHandler?.Invoke(text) ?? true);
            },
            PostPromptSettleDelay = TimeSpan.Zero,
        };

        public Task RunAsync(SystemCommandKind kind, CancellationToken token = default)
        {
            var executor = new SystemCommandExecutor(
                new FakeActions(), DryRun, catalog: null, confirm: null,
                logInfo: Logs.Add, logWarn: Logs.Add, notify: Notifications.Add,
                record: (result, success, detail) => Records.Add((result, success, detail)),
                setState: (_, _) => { },
                screenRead: BuildDependencies());
            return executor.ExecuteAsync(new SystemCommand(kind), token);
        }

        public void Dispose()
        {
            foreach (var path in _createdFiles) ScreenReadCapture.TryDeleteTempFile(path);
        }
    }

    private static IReadOnlyList<ScreenshotPromptScreen> TwoScreens() => new[]
    {
        new ScreenshotPromptScreen(0, "Screen 1 (Primary) - 1920 x 1080", true, 1920, 1080),
        new ScreenshotPromptScreen(1, "Screen 2 - 1280 x 720", false, 1280, 720),
    };

    private static string NewTempImage()
    {
        Directory.CreateDirectory(ScreenReadCapture.TempDirectory);
        var path = Path.Combine(ScreenReadCapture.TempDirectory, "screen-read-test-" + Guid.NewGuid().ToString("N") + ".png");
        File.WriteAllBytes(path, new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A });
        return path;
    }

    private static string AllText(Rig rig) =>
        string.Join("\n", rig.Logs.Concat(rig.Notifications).Concat(rig.Records.Select(r => (r.Result + " " + (r.Detail ?? string.Empty)))));

    // ----- read mode -----

    [Fact]
    public async Task Read_WithPrimaryScreen_ShowsResult_LogsCountsOnly_AndDeletesTheTempFile()
    {
        using var rig = new Rig();
        await rig.RunAsync(SystemCommandKind.ScreenRead);

        var request = Assert.Single(rig.PromptRequests);
        Assert.Equal(2, request.Screens.Count);
        Assert.True(request.ActiveWindowAvailable);
        Assert.False(request.CopyToClipboard);

        var target = Assert.Single(rig.CaptureTargets);
        Assert.Equal(ScreenReadSourceKind.Screen, target.Kind);
        Assert.Equal(0, target.ScreenIndex);
        Assert.Equal("screen=1", target.SourceTag);
        Assert.Equal(new IntPtr(4321), Assert.Single(rig.RestoredForeground));

        var ocrPath = Assert.Single(rig.OcrPaths);
        Assert.Equal(rig.LastCapturedPath, ocrPath);
        Assert.True(Assert.Single(rig.OcrFileExistedAtCall));
        Assert.StartsWith(Path.Combine(Path.GetTempPath(), "HexVoiceAssistant", "ocr"), ocrPath);

        var shown = Assert.Single(rig.DialogShows);
        Assert.Equal(DefaultOcrText, shown.Text);
        Assert.Equal("Screen 1 (Primary) - 1920 x 1080", shown.SourceLabel);
        Assert.Empty(rig.ClipboardWrites);

        Assert.Equal(("Read screen text", true, rig.Meta()), rig.Records[^1]);
        Assert.Contains("SCREEN_READ_OCR_OK " + rig.Meta(), rig.Logs);
        Assert.Contains("SCREEN_READ_SHOWN " + rig.Meta(), rig.Logs);
        Assert.True(File.Exists(rig.LastCapturedPath!) == false, "the OCR temp image must be deleted after the run");
        Assert.Equal(1, rig.CleanupCalls);

        // Privacy: recognized text never reaches logs, notifications or history details.
        Assert.DoesNotContain("CONFIDENTIAL", AllText(rig));
        Assert.DoesNotContain("TOKEN 98765", AllText(rig));
        Assert.DoesNotContain("second line", AllText(rig));
    }

    [Fact]
    public async Task Read_WhenTheDialogCopies_RecordsCopiedMetadataAndNotifiesWithoutTouchingTheExecutorClipboardSeam()
    {
        using var rig = new Rig { DialogHandler = (_, _, _) => ScreenReadDialogOutcome.Closed(copied: true) };
        await rig.RunAsync(SystemCommandKind.ScreenRead);

        Assert.Equal(("Read screen text", true, rig.Meta() + " copied=true"), rig.Records[^1]);
        Assert.Contains("SCREEN_READ_SHOWN " + rig.Meta() + " copied=true", rig.Logs);
        Assert.Equal(ScreenReadMessages.CopiedNotification, Assert.Single(rig.Notifications));
        Assert.Empty(rig.ClipboardWrites); // the result dialog performs its own UI-thread copy
        Assert.False(File.Exists(rig.LastCapturedPath!));
    }

    [Fact]
    public async Task Read_WhenTheDialogCannotBeShown_RecordsFailure_Notifies_AndCleansUp()
    {
        using var rig = new Rig { DialogHandler = (_, _, _) => ScreenReadDialogOutcome.UnavailableDialog };
        await rig.RunAsync(SystemCommandKind.ScreenRead);

        Assert.Equal(("Couldn't show screen text", false, "stage=dialog reason=dialog-unavailable source=screen=1"), rig.Records[^1]);
        Assert.Equal(ScreenReadMessages.DialogUnavailableNotification, Assert.Single(rig.Notifications));
        Assert.Contains("SCREEN_READ_FAILED stage=dialog reason=dialog-unavailable source=screen=1", rig.Logs);
        Assert.False(File.Exists(rig.LastCapturedPath!));
        Assert.Equal(1, rig.CleanupCalls);
    }

    [Fact]
    public async Task Read_WhenTheDialogIsCancelledByTheAssistantToken_RecordsCancelled_NotAReadSuccess()
    {
        using var rig = new Rig { DialogHandler = (_, _, _) => ScreenReadDialogOutcome.TokenCancelled };
        await rig.RunAsync(SystemCommandKind.ScreenRead);

        Assert.Equal(("Screen reading cancelled", true, (string?)null), rig.Records[^1]);
        Assert.DoesNotContain(rig.Records, r => r.Result == "Read screen text");
        Assert.Contains("SCREEN_READ_CANCELLED stage=dialog", rig.Logs);
        Assert.Equal(ScreenReadMessages.CancelledNotification, Assert.Single(rig.Notifications));
        Assert.False(File.Exists(rig.LastCapturedPath!));
    }

    [Fact]
    public async Task Read_WhenShowingTheDialogThrows_RecordsFailure_AndCleansUp()
    {
        using var rig = new Rig { DialogHandler = (_, _, _) => throw new InvalidOperationException("dialog boom") };
        await rig.RunAsync(SystemCommandKind.ScreenRead);

        Assert.Equal(("Couldn't show screen text", false, "stage=dialog reason=dialog-error source=screen=1 detail=InvalidOperationException"), rig.Records[^1]);
        Assert.Equal(ScreenReadMessages.DialogUnavailableNotification, Assert.Single(rig.Notifications));
        Assert.DoesNotContain("dialog boom", AllText(rig));
        Assert.False(File.Exists(rig.LastCapturedPath!));
    }

    // ----- copy mode -----

    [Fact]
    public async Task Copy_WithSecondScreen_CopiesToClipboard_NoDialog_ConciseNotification_AndCleansUp()
    {
        using var rig = new Rig { Choice = () => ScreenReadPromptChoice.ForScreen(1) };
        await rig.RunAsync(SystemCommandKind.ScreenReadCopy);

        var request = Assert.Single(rig.PromptRequests);
        Assert.True(request.CopyToClipboard);
        var target = Assert.Single(rig.CaptureTargets);
        Assert.Equal(1, target.ScreenIndex);
        Assert.Equal("screen=2", target.SourceTag);

        Assert.Equal(DefaultOcrText, Assert.Single(rig.ClipboardWrites));
        Assert.Empty(rig.DialogShows);
        Assert.Equal(ScreenReadMessages.CopiedNotification, Assert.Single(rig.Notifications));
        Assert.Equal("Text copied to clipboard.", rig.Notifications[^1]);
        Assert.Equal(("Screen text copied", true, rig.Meta("screen=2")), rig.Records[^1]);
        Assert.Contains("SCREEN_READ_COPIED " + rig.Meta("screen=2"), rig.Logs);
        Assert.False(File.Exists(rig.LastCapturedPath!));
        Assert.DoesNotContain("CONFIDENTIAL", AllText(rig));
        Assert.DoesNotContain("second line", AllText(rig));
    }

    [Fact]
    public async Task Copy_WhenTheClipboardRefuses_RecordsFailure_Notifies_AndCleansUp()
    {
        using var rig = new Rig { CopySucceeds = false };
        await rig.RunAsync(SystemCommandKind.ScreenReadCopy);

        Assert.Equal(("Couldn't copy screen text", false, "stage=clipboard reason=clipboard-busy source=screen=1"), rig.Records[^1]);
        Assert.Equal(ScreenReadMessages.ClipboardFailedNotification, Assert.Single(rig.Notifications));
        Assert.Contains("SCREEN_READ_FAILED stage=clipboard reason=clipboard-busy source=screen=1", rig.Logs);
        Assert.DoesNotContain(rig.Logs, l => l.StartsWith("SCREEN_READ_COPIED", StringComparison.Ordinal));
        Assert.False(File.Exists(rig.LastCapturedPath!));
        Assert.Equal(1, rig.CleanupCalls);
    }

    [Fact]
    public async Task Copy_WhenTheClipboardThrows_IsHandledAsAFailure_NotACrash()
    {
        using var rig = new Rig { CopyHandler = _ => throw new InvalidOperationException("clipboard exploded") };
        await rig.RunAsync(SystemCommandKind.ScreenReadCopy);

        Assert.Equal("Couldn't copy screen text", rig.Records[^1].Result);
        Assert.False(rig.Records[^1].Success);
        Assert.Equal(ScreenReadMessages.ClipboardFailedNotification, Assert.Single(rig.Notifications));
        Assert.DoesNotContain("clipboard exploded", AllText(rig));
        Assert.False(File.Exists(rig.LastCapturedPath!));
    }

    // ----- active window source -----

    [Fact]
    public async Task ActiveWindow_UsesThePrePromptSnapshot_RestoresForeground_AndLabelsTheDialog()
    {
        using var rig = new Rig
        {
            Choice = () => ScreenReadPromptChoice.ActiveWindow,
            ActiveWindow = () => new ActiveWindowSnapshot(new IntPtr(777), new Rectangle(100, 50, 800, 600)),
        };
        await rig.RunAsync(SystemCommandKind.ScreenRead);

        Assert.True(Assert.Single(rig.PromptRequests).ActiveWindowAvailable);
        var target = Assert.Single(rig.CaptureTargets);
        Assert.Equal(ScreenReadSourceKind.ActiveWindow, target.Kind);
        Assert.Equal(-1, target.ScreenIndex);
        Assert.Equal("Active window", target.Label);
        Assert.Equal(new Rectangle(100, 50, 800, 600), target.Bounds);
        Assert.Equal(new IntPtr(777), Assert.Single(rig.RestoredForeground));
        Assert.Equal("Active window", Assert.Single(rig.DialogShows).SourceLabel);
        Assert.Equal(("Read screen text", true, rig.Meta("activeWindow")), rig.Records[^1]);
        Assert.Contains("SCREEN_READ_SHOWN " + rig.Meta("activeWindow"), rig.Logs);
        Assert.False(File.Exists(rig.LastCapturedPath!));
    }

    [Fact]
    public async Task ActiveWindow_UsesTheForegroundRestoreBeforeCapture_ButARestoreFailureDoesNotBlockReading()
    {
        using var rig = new Rig
        {
            Choice = () => ScreenReadPromptChoice.ActiveWindow,
            RestoreHandler = _ => throw new InvalidOperationException("foreground restore refused"),
        };
        await rig.RunAsync(SystemCommandKind.ScreenRead);

        Assert.Single(rig.CaptureTargets);
        Assert.Equal(DefaultOcrText, Assert.Single(rig.DialogShows).Text);
        Assert.Equal("Read screen text", rig.Records[^1].Result);
    }

    [Fact]
    public async Task ActiveWindow_WhenNoSnapshotExists_RecordsNoActiveWindow_NoCapture()
    {
        using var rig = new Rig { ActiveWindow = () => null, Choice = () => ScreenReadPromptChoice.ActiveWindow };
        await rig.RunAsync(SystemCommandKind.ScreenRead);

        Assert.False(Assert.Single(rig.PromptRequests).ActiveWindowAvailable);
        Assert.Empty(rig.CaptureTargets);
        Assert.Empty(rig.RestoredForeground);
        Assert.Equal(("No active window to read", false, "stage=source reason=active-window-unavailable"), rig.Records[^1]);
        Assert.Equal(ScreenReadMessages.ActiveWindowUnavailableNotification, Assert.Single(rig.Notifications));
    }

    // ----- picker / cancellation / stale source -----

    [Fact]
    public async Task PickerCancellation_DoesNothing_LogsAndRecordsCancelled()
    {
        using var rig = new Rig { Choice = () => ScreenReadPromptChoice.Cancelled };
        await rig.RunAsync(SystemCommandKind.ScreenRead);

        Assert.Empty(rig.CaptureTargets);
        Assert.Empty(rig.OcrPaths);
        Assert.Empty(rig.DialogShows);
        Assert.Empty(rig.ClipboardWrites);
        Assert.Empty(rig.RestoredForeground);
        Assert.Contains("SCREEN_READ_CANCELLED stage=picker", rig.Logs);
        Assert.Equal(ScreenReadMessages.CancelledNotification, Assert.Single(rig.Notifications));
        Assert.Equal(("Screen reading cancelled", true, (string?)null), rig.Records[^1]);
        Assert.Equal(0, rig.CleanupCalls);
    }

    [Fact]
    public async Task TokenAlreadyCancelled_SkipsThePickerAndRecordsCancelled()
    {
        using var rig = new Rig();
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await rig.RunAsync(SystemCommandKind.ScreenRead, cts.Token);

        Assert.Empty(rig.PromptRequests);
        Assert.Empty(rig.CaptureTargets);
        Assert.Contains("SCREEN_READ_CANCELLED stage=start", rig.Logs);
        Assert.Equal(ScreenReadMessages.CancelledNotification, Assert.Single(rig.Notifications));
        Assert.Equal(("Screen reading cancelled", true, (string?)null), rig.Records[^1]);
    }

    [Fact]
    public async Task OcrCancellation_CancelsTheRun_CleansTheTempFile_AndNeverShowsTheDialog()
    {
        using var rig = new Rig();
        using var cts = new CancellationTokenSource();
        rig.OcrHandler = (_, _) =>
        {
            cts.Cancel();
            throw new OperationCanceledException(cts.Token);
        };
        await rig.RunAsync(SystemCommandKind.ScreenRead, cts.Token);

        Assert.Contains("SCREEN_READ_CANCELLED stage=ocr", rig.Logs);
        Assert.Empty(rig.DialogShows);
        Assert.Equal(("Screen reading cancelled", true, (string?)null), rig.Records[^1]);
        Assert.False(File.Exists(rig.LastCapturedPath!));
        Assert.Equal(1, rig.CleanupCalls);
    }

    [Fact]
    public async Task StaleSelectedScreen_AfterTheListChanges_RecordsSourceUnavailable_NoCapture()
    {
        using var rig = new Rig();
        var calls = 0;
        rig.Screens = () =>
        {
            calls++;
            return calls == 1 ? TwoScreens() : new[] { TwoScreens()[0] };
        };
        rig.Choice = () => ScreenReadPromptChoice.ForScreen(1);
        await rig.RunAsync(SystemCommandKind.ScreenRead);

        Assert.Equal(2, calls);
        Assert.Empty(rig.CaptureTargets);
        Assert.Empty(rig.RestoredForeground);
        Assert.Equal(("That screen is no longer available", false, "stage=source reason=screen-unavailable"), rig.Records[^1]);
        Assert.Equal(ScreenReadMessages.ScreenUnavailableNotification, Assert.Single(rig.Notifications));
        Assert.Contains("SCREEN_READ_FAILED stage=source reason=screen-unavailable", rig.Logs);
    }

    [Fact]
    public async Task NoScreensAndNoActiveWindow_FailsBeforeThePicker()
    {
        using var rig = new Rig
        {
            Screens = () => Array.Empty<ScreenshotPromptScreen>(),
            ActiveWindow = () => null,
        };
        await rig.RunAsync(SystemCommandKind.ScreenRead);

        Assert.Empty(rig.PromptRequests);
        Assert.Empty(rig.CaptureTargets);
        Assert.Equal(("Couldn't find a screen to read", false, "stage=source reason=no-sources"), rig.Records[^1]);
        Assert.Equal(ScreenReadMessages.NoSourcesNotification, Assert.Single(rig.Notifications));
        Assert.Contains("SCREEN_READ_FAILED stage=source reason=no-sources", rig.Logs);
    }

    [Fact]
    public async Task ScreenListFailure_RecordsFailure_NoPicker_AndLogsOnlyTheExceptionType()
    {
        using var rig = new Rig { Screens = () => throw new InvalidOperationException("screen list broke") };
        await rig.RunAsync(SystemCommandKind.ScreenRead);

        Assert.Empty(rig.PromptRequests);
        Assert.Equal(("Couldn't list the screens", false, "stage=screens reason=screen-list detail=InvalidOperationException"), rig.Records[^1]);
        Assert.Equal(ScreenReadMessages.ScreenListFailedNotification, Assert.Single(rig.Notifications));
        Assert.DoesNotContain("screen list broke", AllText(rig));
    }

    [Fact]
    public async Task PickerFailure_RecordsFailure_NoCapture()
    {
        using var rig = new Rig();
        rig.Choice = () => throw new InvalidOperationException("prompt broke");
        await rig.RunAsync(SystemCommandKind.ScreenRead);

        Assert.Empty(rig.CaptureTargets);
        Assert.Equal(("Screen reading prompt failed", false, "stage=picker reason=prompt-error detail=InvalidOperationException"), rig.Records[^1]);
        Assert.Equal(ScreenReadMessages.PromptFailedNotification, Assert.Single(rig.Notifications));
        Assert.DoesNotContain("prompt broke", AllText(rig));
    }

    // ----- capture / OCR outcomes -----

    [Fact]
    public async Task CaptureFailure_RecordsFailure_Notifies_NoOcr_AndNoCleanup()
    {
        using var rig = new Rig { CaptureFails = true };
        await rig.RunAsync(SystemCommandKind.ScreenRead);

        Assert.Empty(rig.OcrPaths);
        Assert.Empty(rig.DialogShows);
        Assert.Equal(("Couldn't capture the screen", false, "stage=capture reason=capture-failed source=screen=1"), rig.Records[^1]);
        Assert.Equal(ScreenReadMessages.CaptureFailedNotification, Assert.Single(rig.Notifications));
        Assert.Contains("SCREEN_READ_FAILED stage=capture reason=capture-failed source=screen=1", rig.Logs);
        Assert.Equal(0, rig.CleanupCalls);
    }

    [Theory]
    [InlineData(SystemCommandKind.ScreenRead)]
    [InlineData(SystemCommandKind.ScreenReadCopy)]
    public async Task NoText_Notifies_NoDialogOrClipboard_RecordsNotSuccess_AndCleansUp(SystemCommandKind kind)
    {
        using var rig = new Rig { OcrHandler = (_, _) => Task.FromResult(ScreenReadOcrResult.NoTextResult(false, 1200, 800)) };
        await rig.RunAsync(kind);

        Assert.Empty(rig.DialogShows);
        Assert.Empty(rig.ClipboardWrites);
        Assert.Equal(("No text found on screen", false, "source=screen=1"), rig.Records[^1]);
        Assert.Equal(ScreenReadMessages.NoTextNotification, Assert.Single(rig.Notifications));
        Assert.Contains("SCREEN_READ_NO_TEXT source=screen=1", rig.Logs);
        Assert.False(File.Exists(rig.LastCapturedPath!));
        Assert.Equal(1, rig.CleanupCalls);
    }

    [Fact]
    public async Task WhitespaceOnlyOcrText_IsTreatedAsNoText_NotAsSuccess()
    {
        using var rig = new Rig { OcrHandler = (_, _) => Task.FromResult(ScreenReadOcrResult.SuccessResult("  \n \n", false, 1200, 800)) };
        await rig.RunAsync(SystemCommandKind.ScreenRead);

        Assert.Empty(rig.DialogShows);
        Assert.Equal(("No text found on screen", false, "source=screen=1"), rig.Records[^1]);
        Assert.Equal(ScreenReadMessages.NoTextNotification, Assert.Single(rig.Notifications));
        Assert.False(File.Exists(rig.LastCapturedPath!));
    }

    [Theory]
    [InlineData("LanguageUnavailable", "language-unavailable", ScreenReadMessages.LanguageUnavailableNotification, "Screen reading unavailable (language pack needed)")]
    [InlineData("EngineUnavailable", "ocr-unavailable", ScreenReadMessages.EngineUnavailableNotification, "Screen reading unavailable")]
    [InlineData("Failed", "ocr-failed", ScreenReadMessages.ReadFailedNotification, "Couldn't read the screen text")]
    public async Task OcrUnavailableOrFailed_NotifiesWithFriendlyWording_RecordsMetadata_AndCleansUp(
        string statusName, string reason, string expectedNotification, string expectedResult)
    {
        var status = Enum.Parse<ScreenReadOcrStatus>(statusName);
        using var rig = new Rig { OcrHandler = (_, _) => Task.FromResult(ScreenReadOcrResult.Failure(status, "detail-code")) };
        await rig.RunAsync(SystemCommandKind.ScreenRead);

        Assert.Empty(rig.DialogShows);
        var expectedDetail = "stage=ocr reason=" + reason + " source=screen=1 detail=detail-code";
        Assert.Equal((expectedResult, false, expectedDetail), rig.Records[^1]);
        Assert.Equal(expectedNotification, Assert.Single(rig.Notifications));
        Assert.Contains("SCREEN_READ_FAILED " + expectedDetail, rig.Logs);
        Assert.False(File.Exists(rig.LastCapturedPath!));
        Assert.Equal(1, rig.CleanupCalls);
    }

    [Fact]
    public async Task OcrException_IsHandled_AsAFailure_WithOnlyTheExceptionTypeLogged_AndTheTempFileCleaned()
    {
        using var rig = new Rig
        {
            OcrHandler = (_, _) => Task.FromException<ScreenReadOcrResult>(new InvalidOperationException("sensitive boom text")),
        };
        await rig.RunAsync(SystemCommandKind.ScreenRead);

        Assert.Empty(rig.DialogShows);
        Assert.Equal(("Couldn't read the screen text", false, "stage=ocr reason=ocr-error source=screen=1 detail=InvalidOperationException"), rig.Records[^1]);
        Assert.Equal(ScreenReadMessages.ReadFailedNotification, Assert.Single(rig.Notifications));
        Assert.DoesNotContain("sensitive boom text", AllText(rig));
        Assert.False(File.Exists(rig.LastCapturedPath!));
        Assert.Equal(1, rig.CleanupCalls);
    }

    // ----- temp cleanup failure + dry run -----

    [Fact]
    public async Task TempCleanupFailure_IsLoggedAsMetadataOnly_WithoutFailingTheCompletedRead()
    {
        using var rig = new Rig();
        rig.CleanupHandler = _ => throw new IOException("delete refused");
        await rig.RunAsync(SystemCommandKind.ScreenRead);

        Assert.Equal("Read screen text", rig.Records[^1].Result);
        Assert.True(rig.Records[^1].Success);
        Assert.Contains("SCREEN_READ_TEMP_CLEANUP_FAILED", rig.Logs);
        Assert.DoesNotContain("delete refused", AllText(rig));
        ScreenReadCapture.TryDeleteTempFile(rig.LastCapturedPath);
    }

    [Theory]
    [InlineData(SystemCommandKind.ScreenRead, "screenRead", "mode=read", ScreenReadMessages.DryRunReadNotification, "Screen reading planned (dry run)")]
    [InlineData(SystemCommandKind.ScreenReadCopy, "screenReadCopy", "mode=copy", ScreenReadMessages.DryRunCopyNotification, "Screen text copy planned (dry run)")]
    public async Task DryRun_SkipsEveryOsSeam_LogsThePlannedAction_AndNotifies(
        SystemCommandKind kind, string action, string mode, string expectedNotification, string expectedResult)
    {
        using var rig = new Rig { DryRun = true };
        await rig.RunAsync(kind);

        Assert.Empty(rig.PromptRequests);
        Assert.Empty(rig.CaptureTargets);
        Assert.Empty(rig.OcrPaths);
        Assert.Empty(rig.DialogShows);
        Assert.Empty(rig.ClipboardWrites);
        Assert.Empty(rig.RestoredForeground);
        Assert.Contains("SYSTEM_ACTION_DRY_RUN: action=" + action, rig.Logs);
        Assert.Contains("SCREEN_READ_DRY_RUN " + mode, rig.Logs);
        Assert.Equal((expectedResult, true, (string?)null), rig.Records[^1]);
        Assert.Equal(expectedNotification, Assert.Single(rig.Notifications));
        Assert.Equal(0, rig.CleanupCalls);
    }
}
