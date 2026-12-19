using System.Runtime.InteropServices;

namespace HexVoiceAssistant;

public static class ShortcutService
{
    public static void Create(string shortcutPath, string targetPath, string? arguments, string workingDirectory, string description)
    {
        var directory = Path.GetDirectoryName(shortcutPath);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

        var shellType = Type.GetTypeFromProgID("WScript.Shell")
            ?? throw new InvalidOperationException("Windows Script Host is not available.");

        object? shell = null;
        object? shortcut = null;
        try
        {
            shell = Activator.CreateInstance(shellType)
                ?? throw new InvalidOperationException("Could not create the Windows shortcut helper.");
            dynamic shellApi = shell;
            shortcut = shellApi.CreateShortcut(shortcutPath);
            dynamic link = shortcut;
            link.TargetPath = targetPath;
            link.Arguments = arguments ?? string.Empty;
            link.WorkingDirectory = workingDirectory;
            link.Description = description;
            if (File.Exists(targetPath)) link.IconLocation = targetPath + ",0";
            link.Save();
        }
        finally
        {
            if (shortcut is not null && Marshal.IsComObject(shortcut)) Marshal.FinalReleaseComObject(shortcut);
            if (shell is not null && Marshal.IsComObject(shell)) Marshal.FinalReleaseComObject(shell);
        }
    }

    public static void DeleteIfExists(string shortcutPath)
    {
        if (File.Exists(shortcutPath)) File.Delete(shortcutPath);
    }
}
