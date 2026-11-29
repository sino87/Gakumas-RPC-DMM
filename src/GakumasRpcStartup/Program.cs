using System.ComponentModel;
using GakumasRpcStartup;
using GakumasInstallation;

var bridge = AppContext.BaseDirectory;
var managed = Path.GetFullPath(Path.Combine(bridge, "..", "..", "..", "..", ".."));
var gameRoot = Path.GetDirectoryName(managed)!;
var executable = Path.Combine(bridge, "GakumasDiscordPresence.exe");
if (!File.Exists(Path.Combine(gameRoot, "gakumas.exe")) || !File.Exists(executable))
    return;

try
{
    using var installLock = InstallationLock.TryAcquire(gameRoot);
    if (installLock is null)
        return;
    RpcProcess.Start(gameRoot, executable);
}
catch (Exception error) when (error is IOException or UnauthorizedAccessException or Win32Exception) { }
