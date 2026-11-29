using GakumasRpcLocalization;
using Microsoft.Win32;

namespace GakumasRpcStartup;

internal sealed class StartupRegistration(string keyPath)
{
    public static StartupRegistration CurrentUser { get; } = new(@"Software\Microsoft\Windows\CurrentVersion\Run");
    private const string Name = "Gakumas RPC DMM";

    public bool IsEnabled(string launcher)
    {
        using var key = Registry.CurrentUser.OpenSubKey(keyPath);
        return IsOwned(key?.GetValue(Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames), [launcher]);
    }

    public void SetEnabled(string launcher, bool enabled)
    {
        if (enabled)
        {
            if (!File.Exists(launcher))
                throw new IOException(Text.Get("startup.missingLauncher"));
            Update([launcher], launcher, addIfMissing: true);
        }
        else
            Remove([launcher]);
    }

    public void Update(IEnumerable<string> launchers, string launcher, bool addIfMissing)
    {
        using var key = Registry.CurrentUser.OpenSubKey(keyPath, writable: true);
        var existing = key?.GetValue(Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        if (existing is null && !addIfMissing)
            return;
        if (existing is not null && !IsOwned(existing, launchers))
            throw new IOException(Text.Get("startup.conflict"));

        var command = Command(launcher);
        if (string.Equals(existing as string, command, StringComparison.OrdinalIgnoreCase))
            return;
        if (command.Length > 260)
            throw new IOException(Text.Get("startup.pathTooLong"));
        if (key is not null)
            key.SetValue(Name, command, RegistryValueKind.String);
        else
        {
            using var created = Registry.CurrentUser.CreateSubKey(keyPath)
                ?? throw new IOException(Text.Get("startup.openFailed"));
            created.SetValue(Name, command, RegistryValueKind.String);
        }
    }

    public void Remove(IEnumerable<string> launchers)
    {
        using var key = Registry.CurrentUser.OpenSubKey(keyPath, writable: true);
        if (key is not null && IsOwned(key.GetValue(Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames), launchers))
            key.DeleteValue(Name, throwOnMissingValue: false);
    }

    private static bool IsOwned(object? value, IEnumerable<string> launchers) => value is string command &&
        launchers.Any(path => string.Equals(Command(path), command, StringComparison.OrdinalIgnoreCase));

    private static string Command(string launcher) => $"\"{launcher}\"";
}
