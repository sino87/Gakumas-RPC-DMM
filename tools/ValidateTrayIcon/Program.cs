using System.Reflection;

try
{
    if (args is not [var bridgeDirectory])
        throw new ArgumentException("Usage: ValidateTrayIcon <bridge directory>");
    var assembly = Assembly.LoadFrom(Path.Combine(Path.GetFullPath(bridgeDirectory), "GakumasDiscordPresence.dll"));
    var tray = assembly.GetType("GakumasDiscordPresence.PresenceTray", throwOnError: true)!;
    var load = tray.GetMethod("LoadIcon", BindingFlags.Static | BindingFlags.NonPublic)!;
    using var icon = (System.Drawing.Icon)load.Invoke(null, null)!;
    using var bitmap = icon.ToBitmap();
    Console.WriteLine($"OK tray icon: {bitmap.Width} x {bitmap.Height}");
    return 0;
}
catch (Exception error)
{
    Console.Error.WriteLine(error.GetBaseException().Message);
    return 1;
}
