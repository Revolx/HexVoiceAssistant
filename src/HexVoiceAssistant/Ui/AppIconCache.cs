using System.Drawing;
using System.Runtime.InteropServices;

namespace HexVoiceAssistant;

/// <summary>Supplies the visual for one Commands row. Implemented by <see cref="AppIconCache"/>.</summary>
internal interface ICommandIconProvider
{
    CommandIconVisual Resolve(CommandMapping mapping);
}

/// <summary>The resolved visual for a command row: a cached application bitmap, a semantic glyph, or an initial.</summary>
internal sealed class CommandIconVisual
{
    private CommandIconVisual(CommandIconKind kind, Image? image, CommandGlyph glyph, string? initial, string? sourceKey)
    {
        Kind = kind;
        Image = image;
        Glyph = glyph;
        Initial = initial;
        SourceKey = sourceKey;
    }

    public CommandIconKind Kind { get; }

    /// <summary>A cache-owned bitmap; it must never be disposed by a row or a caller.</summary>
    public Image? Image { get; }

    public CommandGlyph Glyph { get; }

    public string? Initial { get; }

    /// <summary>EXE/shortcut path or shell:AppsFolder target the bitmap came from (diagnostics and tests).</summary>
    public string? SourceKey { get; }

    public static CommandIconVisual FromChoice(CommandIconChoice choice)
    {
        if (choice.Kind == CommandIconKind.Glyph) return new CommandIconVisual(CommandIconKind.Glyph, null, choice.Glyph, null, null);
        if (choice.Kind == CommandIconKind.Initial) return new CommandIconVisual(CommandIconKind.Initial, null, CommandGlyph.None, choice.Initial ?? "?", null);
        return new CommandIconVisual(CommandIconKind.Initial, null, CommandGlyph.None, "?", null);
    }

    public static CommandIconVisual ForApplication(Image image, string sourceKey) =>
        new(CommandIconKind.Application, image, CommandGlyph.None, null, sourceKey);

    /// <summary>0.55: always-available fallback tile (no resolver, no image) used when icon resolution itself fails.</summary>
    public static CommandIconVisual ForInitial(string? initial) =>
        new(CommandIconKind.Initial, null, CommandGlyph.None, string.IsNullOrEmpty(initial) ? "?" : initial, null);
}

/// <summary>
/// Resolves and caches Commands-row icons. Icon discovery is scanned once per instance and each bitmap is loaded
/// once, then reused across row rebuilds and repaints; every bitmap is owned here and disposed with the cache.
/// </summary>
internal sealed class AppIconCache : ICommandIconProvider, IDisposable
{
    /// <summary>Icons are fetched a little larger than the 30px row slot so downscaling stays crisp at 125-150% DPI.</summary>
    internal const int IconPixelSize = 64;

    private readonly object _gate = new();
    private readonly IAppIconSource _source;
    private readonly Func<string, int, Bitmap?> _loader;
    private readonly string? _tracePath;
    private readonly Dictionary<string, CommandIconVisual> _visuals = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Bitmap?> _images = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<Bitmap> _ownedImages = new();
    private bool _disposed;

    public AppIconCache() : this(new SystemAppIconSource(), IconLoader.Load, ReadTracePath())
    {
    }

    /// <summary>Test seam: a fake app source and icon loader keep these tests independent of this machine.</summary>
    internal AppIconCache(IAppIconSource source, Func<string, int, Bitmap?> loader, string? tracePath = null)
    {
        _source = source;
        _loader = loader;
        _tracePath = string.IsNullOrWhiteSpace(tracePath) ? null : tracePath;
    }

    public CommandIconVisual Resolve(CommandMapping mapping)
    {
        ArgumentNullException.ThrowIfNull(mapping);
        lock (_gate)
        {
            if (_disposed) return FallbackVisual(mapping);

            var key = (mapping.Name ?? string.Empty) + "\u001f" + (mapping.Target ?? string.Empty);
            if (_visuals.TryGetValue(key, out var cached)) return cached;

            // 0.55: icon resolution must never throw into the row's OnVisibleChanged/OnPaint or abort a page switch.
            // Any non-fatal failure (from the app source, the shell loader or the fallback decision itself) logs
            // COMMAND_ICON_FALLBACK (stage + exception type only: no paths or messages) and uses the semantic
            // glyph / initial tile instead. The result is cached below, so a broken icon is not retried on repaint.
            CommandIconVisual visual;
            try
            {
                CommandIconChoice choice;
                try
                {
                    choice = AppIconResolver.Resolve(mapping, _source);
                }
                catch (Exception ex) when (UiResilience.IsNonFatal(ex))
                {
                    LogIconFallback("resolve", ex);
                    choice = SafeFallbackChoice(mapping);
                }

                visual = BuildVisual(choice, mapping);
            }
            catch (Exception ex) when (UiResilience.IsNonFatal(ex))
            {
                LogIconFallback("resolve", ex);
                visual = FallbackVisual(mapping);
            }

            _visuals[key] = visual;
            WriteTrace(mapping, visual);
            return visual;
        }
    }

    /// <summary>0.55: logs the fallback with the exception type only - never the message (which can hold paths or
    /// user-specific details). The row still falls back to a semantic glyph or initial tile.</summary>
    private static void LogIconFallback(string stage, Exception ex)
    {
        AppLog.Warn("COMMAND_ICON_FALLBACK: stage=" + stage + "; type=" + UiResilience.TypeName(ex));
    }

    /// <summary>Glyph/initial decision that itself cannot throw: falls back to the command's first letter, then '?'.</summary>
    private static CommandIconChoice SafeFallbackChoice(CommandMapping mapping)
    {
        try
        {
            return AppIconResolver.Resolve(mapping, null);
        }
        catch (Exception ex) when (UiResilience.IsNonFatal(ex))
        {
            LogIconFallback("fallback", ex);
            return CommandIconChoice.Letter(SafeInitial(mapping));
        }
    }

    /// <summary>Always-available initial visual (never throws).</summary>
    public static CommandIconVisual FallbackVisual(CommandMapping mapping)
    {
        var choice = SafeFallbackChoice(mapping);
        if (choice.Kind == CommandIconKind.Initial && !string.IsNullOrEmpty(choice.Initial)) return CommandIconVisual.ForInitial(choice.Initial);
        if (choice.Kind == CommandIconKind.Glyph)
        {
            try { return CommandIconVisual.FromChoice(choice); }
            catch (Exception ex) when (UiResilience.IsNonFatal(ex)) { LogIconFallback("fallback", ex); }
        }
        return CommandIconVisual.ForInitial(SafeInitial(mapping));
    }

    private static string SafeInitial(CommandMapping mapping)
    {
        try { return AppIconResolver.InitialFor(mapping); }
        catch (Exception ex) when (UiResilience.IsNonFatal(ex))
        {
            LogIconFallback("initial", ex);
            return "?";
        }
    }

    private CommandIconVisual BuildVisual(CommandIconChoice choice, CommandMapping mapping)
    {
        if (choice.Kind != CommandIconKind.Application || string.IsNullOrWhiteSpace(choice.Key)) return CommandIconVisual.FromChoice(choice);
        var iconKey = choice.Key!;
        if (!_images.TryGetValue(iconKey, out var image))
        {
            Bitmap? loaded = null;
            try
            {
                loaded = _loader(iconKey, IconPixelSize);
            }
            catch (Exception ex) when (UiResilience.IsNonFatal(ex))
            {
                LogIconFallback("loader", ex);
                loaded = null;
            }
            image = loaded;
            _images[iconKey] = image;
            if (image is not null) _ownedImages.Add(image);
        }
        if (image is null)
        {
            // Nothing usable was found: behave exactly as if the app had not been discovered (glyph, then initial).
            return FallbackVisual(mapping);
        }
        return CommandIconVisual.ForApplication(image, iconKey);
    }

    /// <summary>Resolves the icon shown beside an installed app in the command editor's app picker.</summary>
    public CommandIconVisual ResolveInstalledApp(InstalledAppChoice choice)
    {
        ArgumentNullException.ThrowIfNull(choice);
        return Resolve(new CommandMapping(choice.Name, choice.Target, choice.Aliases, Array.Empty<string>()));
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            foreach (var image in _ownedImages)
            {
                try { image.Dispose(); }
                catch (Exception ex) when (UiResilience.IsNonFatal(ex)) { }
            }
            _ownedImages.Clear();
            _images.Clear();
            _visuals.Clear();
        }
    }

    private static string? ReadTracePath()
    {
        var value = Environment.GetEnvironmentVariable("HEXVOICE_ICON_TRACE");
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    /// <summary>Test/diagnostic trace only: one TSV line per resolved row when HEXVOICE_ICON_TRACE points at a file.</summary>
    private void WriteTrace(CommandMapping mapping, CommandIconVisual visual)
    {
        if (_tracePath is null) return;
        try
        {
            var detail = visual.Kind switch
            {
                CommandIconKind.Application => visual.SourceKey ?? string.Empty,
                CommandIconKind.Glyph => "U+" + ((int)AppIconResolver.GlyphCharacter(visual.Glyph)).ToString("X4") + " " + AppIconResolver.GlyphName(visual.Glyph),
                _ => visual.Initial ?? "?",
            };
            var line = Clean(mapping.Name) + "\t" + visual.Kind + "\t" + Clean(detail) + Environment.NewLine;
            File.AppendAllText(_tracePath, line);
        }
        catch (Exception ex) when (UiResilience.IsNonFatal(ex))
        {
            // Diagnostic trace only; never let it affect icon resolution.
        }
    }

    private static string Clean(string? value) =>
        (value ?? string.Empty).Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');

    /// <summary>Loads shell icons without leaking HICON/HBITMAP handles, falling back from the shell image factory to ExtractAssociatedIcon and SHGetFileInfo.</summary>
    private static class IconLoader
    {
        private const uint ShgfiIcon = 0x000000100;
        private const uint ShgfiLargeIcon = 0x000000000;
        private const int SiigbfIconOnly = 0x000000004;
        private static readonly Guid ShellItemImageFactoryId = new("bcc18b79-ba16-442f-80c4-8a59c30c463b");

        public static Bitmap? Load(string key, int size)
        {
            if (string.IsNullOrWhiteSpace(key)) return null;
            var image = TryShellImage(key, size);
            if (image is not null) return image;
            if (key.StartsWith("shell:", StringComparison.OrdinalIgnoreCase)) return null;
            image = TryExtractAssociatedIcon(key);
            if (image is not null) return image;
            return TryShellFileIcon(key);
        }

        private static Bitmap? TryShellImage(string path, int size)
        {
            IShellItemImageFactory? factory = null;
            try
            {
                var iid = ShellItemImageFactoryId;
                var hr = SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out factory);
                if (hr != 0 || factory is null) return null;
                hr = factory.GetImage(new Size(size, size), SiigbfIconOnly, out var hBitmap);
                if (hr != 0 || hBitmap == IntPtr.Zero) return null;
                try
                {
                    return Image.FromHbitmap(hBitmap);
                }
                finally
                {
                    DeleteObject(hBitmap);
                }
            }
            catch (Exception ex) when (ex is ExternalException or ArgumentException or InvalidOperationException or NotSupportedException or System.Security.SecurityException)
            {
                return null;
            }
            finally
            {
                if (factory is not null && Marshal.IsComObject(factory))
                {
                    try { Marshal.FinalReleaseComObject(factory); }
                    catch (ArgumentException) { }
                }
            }
        }

        private static Bitmap? TryExtractAssociatedIcon(string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                using var icon = Icon.ExtractAssociatedIcon(path);
                return icon?.ToBitmap();
            }
            catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or ExternalException or InvalidOperationException or NotSupportedException or System.Security.SecurityException)
            {
                return null;
            }
        }

        private static Bitmap? TryShellFileIcon(string path)
        {
            try
            {
                var info = new ShellFileInfo();
                var result = SHGetFileInfo(path, 0, ref info, (uint)Marshal.SizeOf<ShellFileInfo>(), ShgfiIcon | ShgfiLargeIcon);
                if (result == IntPtr.Zero || info.hIcon == IntPtr.Zero) return null;
                try
                {
                    using var icon = Icon.FromHandle(info.hIcon);
                    return icon.ToBitmap();
                }
                finally
                {
                    DestroyIcon(info.hIcon);
                }
            }
            catch (Exception ex) when (ex is ArgumentException or ExternalException or InvalidOperationException or NotSupportedException or System.Security.SecurityException or UnauthorizedAccessException)
            {
                return null;
            }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct ShellFileInfo
        {
            public IntPtr hIcon;
            public int iIcon;
            public uint dwAttributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szDisplayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string szTypeName;
        }

        [ComImport]
        [Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItemImageFactory
        {
            [PreserveSig]
            int GetImage(Size size, int flags, out IntPtr phbm);
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
        private static extern int SHCreateItemFromParsingName(string pszPath, IntPtr pbc, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory? ppv);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
        private static extern IntPtr SHGetFileInfo(string pszPath, uint dwFileAttributes, ref ShellFileInfo psfi, uint cbFileInfo, uint uFlags);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr hObject);

        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr hIcon);
    }
}
