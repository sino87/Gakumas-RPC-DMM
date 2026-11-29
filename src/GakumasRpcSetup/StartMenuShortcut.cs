using System.Runtime.InteropServices;

namespace GakumasRpcSetup;

internal sealed class StartMenuShortcut(string programsDirectory)
{
    public static StartMenuShortcut CurrentUser { get; } = new(Environment.GetFolderPath(Environment.SpecialFolder.Programs));
    private string ShortcutPath => Path.Combine(programsDirectory, "Gakumas RPC DMM.lnk");

    public void Update(string launcher)
    {
        Directory.CreateDirectory(programsDirectory);
        object? shell = null;
        object? shortcut = null;
        try
        {
            shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", throwOnError: true)!);
            shortcut = ((dynamic)shell!).CreateShortcut(ShortcutPath);
            dynamic link = shortcut;
            link.TargetPath = launcher;
            link.Arguments = "";
            link.WorkingDirectory = Path.GetDirectoryName(launcher)!;
            link.IconLocation = launcher + ",0";
            link.Save();
        }
        catch (COMException error)
        {
            throw new IOException(error.Message, error);
        }
        finally
        {
            if (shortcut is not null)
                Marshal.FinalReleaseComObject(shortcut);
            if (shell is not null)
                Marshal.FinalReleaseComObject(shell);
        }
    }

    public void Remove() => File.Delete(ShortcutPath);
}
