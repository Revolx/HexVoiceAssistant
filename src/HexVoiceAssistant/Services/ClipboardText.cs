using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>Copies plain recognized text to the clipboard. Worker-thread callers get a short-lived STA thread (like the screenshot clipboard path); UI-thread callers use the current STA thread.</summary>
internal static class ClipboardText
{
    public static bool TrySetText(string? text)
    {
        if (string.IsNullOrEmpty(text)) return false;
        if (Thread.CurrentThread.GetApartmentState() == ApartmentState.STA) return SetOnCurrentThread(text);

        var copied = false;
        var thread = new Thread(() => { copied = SetOnCurrentThread(text); });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        if (!thread.Join(4000)) return false;
        return copied;
    }

    private static bool SetOnCurrentThread(string text)
    {
        for (var attempt = 0; attempt < 4; attempt++)
        {
            try
            {
                Clipboard.SetDataObject(text, true, 2, 60);
                return true;
            }
            catch (Exception ex) when (ex is ExternalException or ThreadStateException or ArgumentException)
            {
                Thread.Sleep(80);
            }
        }
        return false;
    }
}
