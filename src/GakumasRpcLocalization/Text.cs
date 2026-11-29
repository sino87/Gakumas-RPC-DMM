namespace GakumasRpcLocalization;

public static class Text
{
    private static Locale current = LocaleCatalog.Embedded["en"];
    public static Locale Current
    {
        get => Volatile.Read(ref current);
        set => Volatile.Write(ref current, value);
    }

    public static string Get(string key) => Current.Get(key);
    public static string Format(string key, object arguments) => Current.Format(key, arguments);
}
