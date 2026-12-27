namespace HexVoiceAssistant;

internal sealed partial class MainForm
{
    /// <summary>Wiring for the self-contained screen-reading prompt/result dialogs (no MainForm layout/resize changes).</summary>
    internal ThemePalette ScreenReadPalette => _palette;
}
