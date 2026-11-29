using System.Globalization;
using System.Text.Json;

namespace GakumasRpcLocalization;

public sealed class LanguageSettings(string path)
{
    private sealed record Settings(string Language);
    public static LanguageSettings CurrentUser { get; } = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Gakumas RPC DMM", "settings.json"));
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public Locale Read()
    {
        if (!File.Exists(path))
            return LocaleCatalog.Embedded.ForCulture(CultureInfo.CurrentUICulture);
        try
        {
            var settings = JsonSerializer.Deserialize<Settings>(File.ReadAllBytes(path), JsonOptions);
            if (settings?.Language is not { } code || !LocaleCatalog.Embedded.Contains(code))
                throw new InvalidDataException();
            return LocaleCatalog.Embedded[code];
        }
        catch (Exception error) when (error is JsonException or InvalidDataException)
        {
            throw new InvalidDataException(Text.Format("ui.invalidSettings", new { path }), error);
        }
    }

    public void Save(Locale locale)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        Directory.CreateDirectory(directory);
        var temp = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, new Settings(locale.Code), JsonOptions);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temp, path, overwrite: true);
        }
        finally { File.Delete(temp); }
    }

    public void Delete()
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        if (!Directory.Exists(directory))
            return;
        File.Delete(path);
        foreach (var temp in Directory.EnumerateFiles(directory, "*.tmp"))
            if (Guid.TryParseExact(Path.GetFileNameWithoutExtension(temp), "N", out _))
                File.Delete(temp);
        if (!Directory.EnumerateFileSystemEntries(directory).Any())
            Directory.Delete(directory);
    }
}
