using System.Globalization;
using System.Text.Json;

namespace GakumasRpcLocalization;

public sealed class LocaleCatalog
{
    private sealed record LocaleDocument(string NativeName, Dictionary<string, string> Strings);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly Dictionary<string, Locale> locales;
    public IReadOnlyCollection<Locale> Locales => locales.Values;
    public Locale this[string code] => locales[code];
    public bool Contains(string code) => locales.ContainsKey(code);
    public static LocaleCatalog Embedded { get; } = ReadEmbedded();

    public Locale ForCulture(CultureInfo culture)
    {
        for (var candidate = culture; candidate.Name.Length > 0; candidate = candidate.Parent)
        {
            if (locales.TryGetValue(candidate.Name, out var locale))
                return locale;
            if (candidate.Name == "zh-Hans" && locales.TryGetValue("zh-CN", out var simplifiedChinese))
                return simplifiedChinese;
        }
        return locales["en"];
    }

    private LocaleCatalog(IEnumerable<Locale> values) =>
        locales = values.ToDictionary(value => value.Code, StringComparer.OrdinalIgnoreCase);

    public static LocaleCatalog ReadDirectory(string path) =>
        Create(ReadCategoryDirectory(Path.Combine(path, "activity")), ReadCategoryDirectory(Path.Combine(path, "app")));

    private static Dictionary<string, TranslationDictionary> ReadCategoryDirectory(string path) =>
        Directory.EnumerateFiles(path, "*.json").Order(StringComparer.Ordinal).Select(file =>
        {
            using var stream = File.OpenRead(file);
            return Read(Path.GetFileNameWithoutExtension(file), stream);
        }).ToDictionary(dictionary => dictionary.Code, StringComparer.OrdinalIgnoreCase);

    private static LocaleCatalog Create(
        IReadOnlyDictionary<string, TranslationDictionary> activity, IReadOnlyDictionary<string, TranslationDictionary> app) => new(
        activity.Keys.Union(app.Keys, StringComparer.OrdinalIgnoreCase).Select(code => new Locale(code,
            activity.GetValueOrDefault(code, activity["en"]), app.GetValueOrDefault(code, app["en"]))));

    private static LocaleCatalog ReadEmbedded()
    {
        var assembly = typeof(LocaleCatalog).Assembly;
        Dictionary<string, TranslationDictionary> ReadCategory(string category)
        {
            var prefix = $"locales.{category}.";
            return assembly.GetManifestResourceNames().Where(name => name.StartsWith(prefix, StringComparison.Ordinal))
                .Order(StringComparer.Ordinal).Select(name =>
                {
                    using var stream = assembly.GetManifestResourceStream(name)!;
                    return Read(name[prefix.Length..^".json".Length], stream);
                }).ToDictionary(dictionary => dictionary.Code, StringComparer.OrdinalIgnoreCase);
        }
        return Create(ReadCategory("activity"), ReadCategory("app"));
    }

    private static TranslationDictionary Read(string code, Stream stream)
    {
        // Dictionary structure and templates are validated by the build tool before embedding.
        var document = JsonSerializer.Deserialize<LocaleDocument>(stream, JsonOptions)!;
        return new(code, document.NativeName, document.Strings);
    }
}
