using System.Diagnostics;

namespace GakumasRpcStartup;

internal static class RpcProcess
{
    private const string ApplicationId = "1493398919126974484";

    public static void Start(string gameRoot, string executable)
    {
        using var process = Process.Start(new ProcessStartInfo(executable)
        {
            CreateNoWindow = true,
            WorkingDirectory = Path.GetDirectoryName(executable)!,
            ArgumentList = { gameRoot, "--discord", ApplicationId, "--tray" },
        });
    }
}
