using System.Globalization;
using SmartFormat;
using SmartFormat.Core.Parsing;
using SmartFormat.Core.Settings;

namespace GakumasRpcLocalization;

internal sealed record TranslationDictionary(string Code, string NativeName, IReadOnlyDictionary<string, string> Strings);

public sealed class Locale
{
    private readonly SmartFormatter formatter = Smart.CreateDefaultSmartFormat();
    private readonly Dictionary<string, (Format Format, CultureInfo Culture)> formats = new(StringComparer.Ordinal);
    private readonly object sync = new();

    public string Code { get; }
    public string NativeName { get; }
    public CultureInfo Culture { get; }
    public IReadOnlyCollection<string> Keys => formats.Keys;

    internal Locale(string code, TranslationDictionary activity, TranslationDictionary app)
    {
        Code = code;
        NativeName = app.Code.Equals(code, StringComparison.OrdinalIgnoreCase) ? app.NativeName : activity.NativeName;
        Culture = CultureInfo.GetCultureInfo(code);
        formatter.Settings.Parser.ErrorAction = ParseErrorAction.ThrowError;
        formatter.Settings.Formatter.ErrorAction = FormatErrorAction.ThrowError;
        foreach (var dictionary in new[] { activity, app })
        {
            var culture = CultureInfo.GetCultureInfo(dictionary.Code);
            foreach (var (key, value) in dictionary.Strings)
                formats.Add(key, (formatter.Parser.ParseFormat(value), culture));
        }
    }

    public string Get(string key) => Format(key, new Dictionary<string, object?>());

    public string Format(string key, object arguments)
    {
        lock (sync)
        {
            var (format, culture) = formats[key];
            return formatter.Format(culture, format, arguments);
        }
    }
}
