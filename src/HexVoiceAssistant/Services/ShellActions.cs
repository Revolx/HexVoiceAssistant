using System.Runtime.InteropServices;

namespace HexVoiceAssistant;

public static class ShellActions
{
    public static void MinimizeAll()
    {
        var shell = CreateShell();
        try
        {
            dynamic api = shell;
            api.MinimizeAll();
        }
        finally
        {
            Release(shell);
        }
    }

    public static void RestoreAll()
    {
        var shell = CreateShell();
        try
        {
            dynamic api = shell;
            api.UndoMinimizeALL();
        }
        finally
        {
            Release(shell);
        }
    }

    private static object CreateShell()
    {
        var shellType = Type.GetTypeFromProgID("Shell.Application")
            ?? throw new InvalidOperationException("The Windows shell automation API is not available.");
        return Activator.CreateInstance(shellType)
            ?? throw new InvalidOperationException("The Windows shell automation API could not be created.");
    }

    private static void Release(object instance)
    {
        if (Marshal.IsComObject(instance)) Marshal.FinalReleaseComObject(instance);
    }
}
