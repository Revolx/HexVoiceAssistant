using System.Drawing;
using System.Reflection;
using System.Windows.Forms;
using Xunit;

namespace HexVoiceAssistant.Tests.Ui;

/// <summary>
/// 0.55: throwing icon sources/loaders and throwing row providers must fall back to the semantic glyph or initial
/// tile, mark the row resolved (so the provider/loader is not called again on every paint/visibility change), leave
/// OnVisibleChanged/OnPaint safe, and log COMMAND_ICON_FALLBACK with the exception type only (no paths/messages).
/// These tests write AppLog through a temporary HEXVOICE_DATA_ROOT so the real app data is never touched.
/// </summary>
[Collection(SettingsStoreCollection.Name)]
public sealed class IconResilienceTests
{
    private static ThemePalette Dark => ThemeCatalog.Resolve("Dark", true);

    private static CommandMapping Map(string name, string target = "x") =>
        new(name, target, Array.Empty<string>(), Array.Empty<string>());

    private static void WithDataRoot(Action<string> body)
    {
        var previous = Environment.GetEnvironmentVariable("HEXVOICE_DATA_ROOT");
        var root = Path.Combine(Path.GetTempPath(), "hexvoice-icon-resilience-test-" + Guid.NewGuid().ToString("N"));
        Environment.SetEnvironmentVariable("HEXVOICE_DATA_ROOT", root);
        try
        {
            Directory.CreateDirectory(root);
            body(root);
        }
        finally
        {
            Environment.SetEnvironmentVariable("HEXVOICE_DATA_ROOT", previous);
            try { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); } catch { }
        }
    }

    private sealed class FakeSource : IAppIconSource
    {
        private readonly Dictionary<string, string> _keys = new(StringComparer.OrdinalIgnoreCase);

        public FakeSource(params (string Name, string Key)[] entries)
        {
            foreach (var (name, key) in entries) _keys[name] = key;
        }

        public int Calls { get; private set; }

        public string? FindApplicationIconKey(CommandMapping mapping)
        {
            Calls++;
            return _keys.TryGetValue(mapping.Name, out var key) ? key : null;
        }
    }

    /// <summary>Throws an exception type that the old narrow filters did not list (NullReferenceException).</summary>
    private sealed class ThrowingSource : IAppIconSource
    {
        private readonly Exception _error;
        public ThrowingSource(Exception error) { _error = error; }
        public int Calls { get; private set; }
        public string? FindApplicationIconKey(CommandMapping mapping) { Calls++; throw _error; }
    }

    private sealed class ThrowingProvider : ICommandIconProvider
    {
        private readonly Exception _error;
        public ThrowingProvider(Exception error) { _error = error; }
        public int Calls { get; private set; }
        public CommandIconVisual Resolve(CommandMapping mapping) { Calls++; throw _error; }
    }

    private static void InvokeOnPaint(CommandRowPanel row, Graphics graphics)
    {
        var onPaint = typeof(CommandRowPanel).GetMethod("OnPaint", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(onPaint);
        onPaint!.Invoke(row, new object[] { new PaintEventArgs(graphics, new Rectangle(0, 0, 420, 72)) });
    }

    [Fact]
    public void ThrowingIconSource_FallsBackToGlyphAndIsCached_WithoutCallingTheLoader()
    {
        WithDataRoot(root =>
        {
            var trace = Path.Combine(root, "icons.tsv");
            var source = new ThrowingSource(new NullReferenceException("source exploded at C:\\Users\\secret\\Taskmgr.exe"));
            var loads = 0;
            using var cache = new AppIconCache(source, (_, _) => { loads++; return new Bitmap(8, 8); }, trace);
            var mapping = Map("Task Manager", "taskmgr");

            var first = cache.Resolve(mapping);
            var second = cache.Resolve(mapping);

            Assert.Equal(CommandIconKind.Glyph, first.Kind);
            Assert.Equal(CommandGlyph.TaskManager, first.Glyph);
            Assert.Null(first.Image);
            Assert.Same(first, second); // cached, so a fallback icon is not re-resolved on every repaint
            Assert.Equal(1, source.Calls);
            Assert.Equal(0, loads);

            var log = File.ReadAllText(AppPaths.ActivityLogPath);
            Assert.Contains("COMMAND_ICON_FALLBACK: stage=resolve; type=NullReferenceException", log);
            Assert.DoesNotContain("secret", log); // type only: never the message/path
            Assert.Contains("Task Manager\tGlyph\t", File.ReadAllText(trace));
        });
    }

    [Fact]
    public void ThrowingIconSource_ForAnUnknownCommand_FallsBackToTheInitialTile()
    {
        WithDataRoot(_ =>
        {
            var source = new ThrowingSource(new InvalidCastException("bad source data"));
            using var cache = new AppIconCache(source, (_, _) => new Bitmap(8, 8));

            var first = cache.Resolve(Map("Qwerty", "qwerty"));
            var again = cache.Resolve(Map("Qwerty", "qwerty"));

            Assert.Equal(CommandIconKind.Initial, first.Kind);
            Assert.Equal("Q", first.Initial);
            Assert.Null(first.Image);
            Assert.Same(first, again);
            Assert.Equal(1, source.Calls);
            Assert.Contains("COMMAND_ICON_FALLBACK: stage=resolve; type=InvalidCastException", File.ReadAllText(AppPaths.ActivityLogPath));
        });
    }

    [Fact]
    public void ThrowingIconLoader_FallsBackToInitial_IsNotRetried_AndLogsTypeOnly()
    {
        WithDataRoot(_ =>
        {
            var source = new FakeSource(("Chrome", @"C:\Fake\chrome.exe"));
            var loads = 0;
            using var cache = new AppIconCache(source, (_, _) =>
            {
                loads++;
                throw new NullReferenceException("loader exploded for C:\\Users\\secret\\chrome.exe");
            });

            var first = cache.Resolve(Map("Chrome", "chrome"));
            var second = cache.Resolve(Map("Chrome", "chrome"));

            Assert.Equal(CommandIconKind.Initial, first.Kind);
            Assert.Equal("C", first.Initial);
            Assert.Null(first.Image);
            Assert.Same(first, second);
            Assert.Equal(1, loads); // one failed attempt remembered - repaint/visibility must not retry the shell load
            Assert.Equal(1, source.Calls);

            var log = File.ReadAllText(AppPaths.ActivityLogPath);
            Assert.Contains("COMMAND_ICON_FALLBACK: stage=loader; type=NullReferenceException", log);
            Assert.DoesNotContain("secret", log);
        });
    }

    [Fact]
    public void ThrowingIconLoader_ForAKnownAction_FallsBackToItsSemanticGlyph()
    {
        WithDataRoot(_ =>
        {
            var source = new FakeSource(("Task Manager", "taskmgr.exe"));
            using var cache = new AppIconCache(source, (_, _) => throw new NotSupportedException("no shell here"));

            var visual = cache.Resolve(Map("Task Manager", "taskmgr"));

            Assert.Equal(CommandIconKind.Glyph, visual.Kind);
            Assert.Equal(CommandGlyph.TaskManager, visual.Glyph);
            Assert.Contains("COMMAND_ICON_FALLBACK: stage=loader; type=NotSupportedException", File.ReadAllText(AppPaths.ActivityLogPath));
        });
    }

    [Fact]
    public void RowWithAThrowingProvider_FallsBackAndIsResolvedOnlyOnce()
    {
        WithDataRoot(_ =>
        {
            var provider = new ThrowingProvider(new NullReferenceException("provider exploded at C:\\Users\\secret"));
            using var row = new CommandRowPanel(Map("Task Manager", "taskmgr"), Dark, _ => { }, _ => { }, provider);

            var first = row.IconVisual;
            var second = row.IconVisual;

            Assert.Equal(CommandIconKind.Glyph, first.Kind);
            Assert.Equal(CommandGlyph.TaskManager, first.Glyph);
            Assert.Null(first.Image);
            Assert.Same(first, second);
            Assert.Equal(1, provider.Calls); // resolution is marked done - a failed provider is not retried per paint

            var log = File.ReadAllText(AppPaths.ActivityLogPath);
            Assert.Contains("COMMAND_ICON_FALLBACK: stage=row; type=NullReferenceException", log);
            Assert.DoesNotContain("secret", log);
        });
    }

    [Fact]
    public void OnVisibleChanged_IsSafeWhenTheProviderThrows_AndKeepsTheFallbackOnceResolved()
    {
        WithDataRoot(_ =>
        {
            var provider = new ThrowingProvider(new InvalidOperationException("provider exploded"));
            using var row = new CommandRowPanel(Map("Qwerty", "qwerty"), Dark, _ => { }, _ => { }, provider);

            // Showing the row is what resolves the icon in the real app (OnVisibleChanged). It must not throw.
            var exception = Record.Exception(() =>
            {
                row.Visible = false;
                row.Visible = true;
            });

            Assert.Null(exception);
            Assert.Equal(1, provider.Calls);
            var visual = row.IconVisual;
            Assert.Equal(CommandIconKind.Initial, visual.Kind);
            Assert.Equal("Q", visual.Initial);
            Assert.Equal(1, provider.Calls); // already resolved: showing again does not call the throwing provider

            row.Visible = false;
            row.Visible = true;
            Assert.Equal(1, provider.Calls);
            Assert.Contains("COMMAND_ICON_FALLBACK: stage=row; type=InvalidOperationException", File.ReadAllText(AppPaths.ActivityLogPath));
        });
    }

    [Fact]
    public void OnPaint_IsSafeWhenTheProviderThrows()
    {
        WithDataRoot(_ =>
        {
            var provider = new ThrowingProvider(new NullReferenceException("provider exploded"));
            using var row = new CommandRowPanel(Map("Qwerty", "qwerty"), Dark, _ => { }, _ => { }, provider);
            row.Size = new Size(420, 72);
            using var bitmap = new Bitmap(420, 72);
            using var graphics = Graphics.FromImage(bitmap);

            var exception = Record.Exception(() => InvokeOnPaint(row, graphics));

            Assert.Null(exception);
            Assert.Equal(1, provider.Calls);
            Assert.Equal(CommandIconKind.Initial, row.IconVisual.Kind);
            Assert.Equal("Q", row.IconVisual.Initial);
        });
    }

    [Fact]
    public void OnPaint_RecoversToTheInitialTileWhenAnApplicationBitmapBecomesUnusable()
    {
        WithDataRoot(_ =>
        {
            var source = new FakeSource(("Chrome", @"C:\Fake\chrome.exe"));
            var cache = new AppIconCache(source, (_, _) => new Bitmap(16, 16));
            using var row = new CommandRowPanel(Map("Chrome", "chrome"), Dark, _ => { }, _ => { }, cache);
            var resolved = row.IconVisual;
            Assert.Equal(CommandIconKind.Application, resolved.Kind);
            Assert.NotNull(resolved.Image);

            // Disposing the shared cache releases its bitmaps while the row still holds the visual (a stale row).
            cache.Dispose();
            using var bitmap = new Bitmap(420, 72);
            using var graphics = Graphics.FromImage(bitmap);

            var exception = Record.Exception(() => InvokeOnPaint(row, graphics));

            Assert.Null(exception);
            Assert.Equal(CommandIconKind.Initial, row.IconVisual.Kind);
            Assert.Equal("C", row.IconVisual.Initial);
            var log = File.ReadAllText(AppPaths.ActivityLogPath);
            Assert.Contains("COMMAND_ICON_FALLBACK: stage=paint; type=", log);
        });
    }

    [Fact]
    public void UiResilience_DescribeIsSingleLineBoundedAndKeepsOnlyTheTypeForEmptyMessages()
    {
        var described = UiResilience.Describe(new InvalidOperationException("line one\r\nline two\t" + new string('x', 500)));
        Assert.DoesNotContain("\r", described);
        Assert.DoesNotContain("\n", described);
        Assert.StartsWith("InvalidOperationException: line one  line two", described);
        Assert.True(described.Length <= 340); // type name + bounded (<=300 char) single-line message
        Assert.Equal("InvalidOperationException", UiResilience.Describe(new InvalidOperationException("")));
    }

    [Fact]
    public void UiResilience_LeavesFatalExceptionsToTheRuntime()
    {
        Assert.True(UiResilience.IsNonFatal(new InvalidOperationException()));
        Assert.True(UiResilience.IsNonFatal(new NullReferenceException()));
        Assert.False(UiResilience.IsNonFatal(new OutOfMemoryException()));
        Assert.False(UiResilience.IsNonFatal(new AccessViolationException()));
    }
}
