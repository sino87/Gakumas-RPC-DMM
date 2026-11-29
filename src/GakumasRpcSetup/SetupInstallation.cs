using GakumasInstallation;
using GakumasRpcLocalization;
using GakumasRpcStartup;

namespace GakumasRpcSetup;

internal sealed class SetupInstallation(string gameRoot, string packageRoot, ReleasePackage package,
    StartupRegistration? startup, StartMenuShortcut shortcut, LanguageSettings settings, Action<string, string> start)
{
    private readonly Installation installation = new(gameRoot, packageRoot, package);
    public InstallationStatus Inspect() => installation.Inspect();

    public string? Install()
    {
        string? warning = null;
        installation.Install(activation =>
        {
            var launcher = Path.Combine(Path.GetDirectoryName(activation.EntryPoint)!, "GakumasRpcStartup.exe");
            shortcut.Update(launcher);
            if (startup is null)
                return;
            try { startup.Update(activation.PreviousEntryPoints.Append(launcher), launcher, activation.FirstInstall); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                warning = Text.Format("setup.startupWarning", new { message = error.Message });
            }
        });
        installation.Launch(executable => start(installation.GameRoot, executable));
        return warning;
    }

    public void Uninstall()
    {
        installation.Uninstall(launchers =>
        {
            shortcut.Remove();
            startup?.Remove(launchers);
        });
        settings.Delete();
    }

}
