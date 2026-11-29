using System.Text.RegularExpressions;

try
{
    var directory = args switch
    {
        [] => "locales",
        [var path] => path,
        _ => throw new ArgumentException("Usage: ValidateLocales [locales directory]"),
    };
    var catalog = LocaleValidator.ReadDirectory(directory);
    var source = Path.Combine(Path.GetFullPath(directory), "..", "src");
    var known = catalog.Where(locale => locale.Code == "en").SelectMany(locale => locale.Translations.Keys)
        .ToHashSet(StringComparer.Ordinal);
    foreach (var file in Directory.EnumerateFiles(source, "*.cs", SearchOption.AllDirectories))
    {
        if (Path.GetRelativePath(source, file).Split(Path.DirectorySeparatorChar).Any(part => part is "bin" or "obj"))
            continue;
        foreach (Match match in Regex.Matches(File.ReadAllText(file),
            "\"((?:activity|ui|tray|rpc|status|setup|package|file|startup)\\.[a-zA-Z][a-zA-Z0-9.]*)\""))
            if (!known.Contains(match.Groups[1].Value))
                throw new InvalidDataException($"Unknown translation key {match.Groups[1].Value} in {file}.");
    }
    foreach (var locale in catalog)
        Console.WriteLine($"OK {locale.Category}/{locale.Code} ({locale.NativeName}): {locale.Translations.Count} keys");
    return 0;
}
catch (Exception error)
{
    Console.Error.WriteLine(error.Message);
    return 1;
}
