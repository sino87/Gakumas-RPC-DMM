using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using SmartFormat;
using SmartFormat.Core.Parsing;
using SmartFormat.Core.Settings;

internal sealed record Translation(Format Format, HashSet<string> Arguments);
internal sealed record ValidatedLocale(string Category, string Code, string NativeName, SmartFormatter Formatter,
    CultureInfo Culture, Dictionary<string, Translation> Translations);

internal static class LocaleValidator
{
    public static IReadOnlyList<ValidatedLocale> ReadDirectory(string directory)
    {
        var result = new List<ValidatedLocale>();
        foreach (var category in new[] { "activity", "app" })
            result.AddRange(ReadCategory(Path.Combine(directory, category), category));
        foreach (var group in result.GroupBy(locale => locale.Code, StringComparer.OrdinalIgnoreCase))
            if (group.Select(locale => locale.NativeName).Distinct(StringComparer.Ordinal).Count() != 1)
                throw new InvalidDataException($"{group.Key}: nativeName differs between activity and app.");
        return result;
    }

    private static IEnumerable<ValidatedLocale> ReadCategory(string directory, string category)
    {
        var locales = Directory.EnumerateFiles(directory, "*.json").Order(StringComparer.Ordinal)
            .Select(path => Read(path, category)).ToDictionary(locale => locale.Code, StringComparer.OrdinalIgnoreCase);
        if (!locales.TryGetValue("en", out var baseline))
            throw new InvalidDataException($"{category}: en.json is required.");
        var keys = baseline.Translations.Keys.ToHashSet(StringComparer.Ordinal);
        foreach (var locale in locales.Values)
        {
            if (!keys.SetEquals(locale.Translations.Keys))
                throw new InvalidDataException($"{category}/{locale.Code}: translation keys differ from en.json.");
            foreach (var (key, translation) in locale.Translations)
            {
                if (!baseline.Translations[key].Arguments.SetEquals(translation.Arguments))
                    throw new InvalidDataException($"{locale.Code}: argument names differ for {key}.");
                foreach (var count in new[] { 0, 1, 2, 5, 21 })
                {
                    var arguments = translation.Arguments.ToDictionary(name => name,
                        name => name == "count" ? (object)count : "Example", StringComparer.Ordinal);
                    _ = locale.Formatter.Format(locale.Culture, translation.Format, arguments);
                }
            }
        }
        return locales.Values;
    }

    private static ValidatedLocale Read(string path, string category)
    {
        var code = Path.GetFileNameWithoutExtension(path);
        if (!Regex.IsMatch(code, @"\A[a-z]{2,3}(?:-[A-Za-z0-9]{2,8})*\z"))
            throw new InvalidDataException($"Invalid language code: {code}.");
        using var document = JsonDocument.Parse(File.ReadAllBytes(path));
        var root = UniqueProperties(document.RootElement);
        if (root.Count != 2 || !root.TryGetValue("nativeName", out var nativeName) ||
            !root.TryGetValue("strings", out var strings) || nativeName.ValueKind != JsonValueKind.String ||
            string.IsNullOrWhiteSpace(nativeName.GetString()) || nativeName.GetString()!.Any(char.IsControl))
            throw new InvalidDataException($"{code}: expected nativeName and strings.");
        var formatter = Smart.CreateDefaultSmartFormat();
        formatter.Settings.Parser.ErrorAction = ParseErrorAction.ThrowError;
        formatter.Settings.Formatter.ErrorAction = FormatErrorAction.ThrowError;
        var translations = new Dictionary<string, Translation>(StringComparer.Ordinal);
        foreach (var (key, value) in UniqueProperties(strings))
        {
            if (!Regex.IsMatch(key, @"\A[a-z][a-zA-Z0-9]*(?:\.[a-zA-Z][a-zA-Z0-9]*)+\z") ||
                value.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(value.GetString()))
                throw new InvalidDataException($"{code}: invalid translation entry {key}.");
            if (key.StartsWith("activity.", StringComparison.Ordinal) != (category == "activity"))
                throw new InvalidDataException($"{category}/{code}: translation key belongs to the other category: {key}.");
            var format = formatter.Parser.ParseFormat(value.GetString()!);
            var names = new HashSet<string>(StringComparer.Ordinal);
            CollectArguments(format, names);
            translations.Add(key, new(format, names));
        }
        return new(category, code, nativeName.GetString()!, formatter, CultureInfo.GetCultureInfo(code), translations);
    }

    private static void CollectArguments(Format format, HashSet<string> names)
    {
        foreach (var placeholder in format.Items.OfType<Placeholder>())
        {
            var selectors = placeholder.GetSelectors().ToArray();
            if (selectors.Length > 1)
                throw new InvalidDataException("Use simple named arguments in translation templates.");
            if (selectors.Length == 1)
                names.Add(selectors[0].RawText);
            if (placeholder.FormatterName is not ("" or "plural"))
                throw new InvalidDataException("Only plain arguments and plural formatters are supported.");
            if (placeholder.Format is { } nested)
                CollectArguments(nested, names);
        }
    }

    private static Dictionary<string, JsonElement> UniqueProperties(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Expected a JSON object.");
        var values = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var property in element.EnumerateObject())
            if (!values.TryAdd(property.Name, property.Value))
                throw new InvalidDataException($"Duplicate JSON key: {property.Name}.");
        return values;
    }
}
