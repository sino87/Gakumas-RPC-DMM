using System.Text;
using GakumasInstallation;
using GakumasRpcLocalization;
using GakumasRpcSetup;
using GakumasRpcStartup;

Console.InputEncoding = Encoding.UTF8;
Console.OutputEncoding = Encoding.UTF8;
var language = new SetupLanguageAdapter();
try
{
    if (args is not ["--verify-package"])
        Text.Current = LanguageSettings.CurrentUser.Read();
    var root = AppContext.BaseDirectory;
    var package = ReleasePackage.Read(root, "rpc");
    if (args is ["--verify-package"])
    {
        package.Verify(Path.Combine(root, "payload"));
        return 0;
    }
    SetupInstallation Create(string gameRoot, bool startup = true) => new(gameRoot, root, package,
        startup ? StartupRegistration.CurrentUser : null, StartMenuShortcut.CurrentUser, LanguageSettings.CurrentUser, RpcProcess.Start);
    if (args is ["--install" or "--uninstall", _] or ["--install" or "--uninstall", _, "--no-startup"])
    {
        var setup = Create(args[1], args.Length == 2);
        if (args[0] == "--install")
        {
            if (setup.Install() is { } warning)
                Console.WriteLine(warning);
        }
        else
            setup.Uninstall();
        return 0;
    }
    if (args.Length != 0 || Console.IsInputRedirected || Console.IsOutputRedirected)
        return 2;
    SetupMenu.Run(package, gameRoot =>
    {
        var setup = Create(gameRoot);
        return new(setup.Inspect, setup.Install, setup.Uninstall, null);
    }, language);
    return 0;
}
catch (Exception error) when (SetupMenu.IsError(error))
{
    Console.Error.WriteLine(SetupMenu.ErrorMessage(error, language));
    if (args.Length == 0 && !Console.IsInputRedirected)
        Console.ReadKey(intercept: true);
    return 1;
}

internal sealed class SetupLanguageAdapter : ISetupLanguage
{
    public string Code => Text.Current.Code;
    public IReadOnlyList<SetupLanguage> Languages => LocaleCatalog.Embedded.Locales.OrderBy(locale => locale.Code)
        .Select(locale => new SetupLanguage(locale.Code, locale.NativeName)).ToArray();
    public string Get(string key, object? values = null) => values is null ? Text.Get(key) : Text.Format(key, values);
    public void Select(string code)
    {
        var locale = LocaleCatalog.Embedded[code];
        LanguageSettings.CurrentUser.Save(locale);
        Text.Current = locale;
    }
}
