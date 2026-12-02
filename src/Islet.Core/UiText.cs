using System.Globalization;

namespace Islet.Core;

// User-facing text produced by Core. The app plugs in its resource lookup (App/Strings); with no lookup, or a key
// missing from the resources, the English default is used, which keeps Core and its tests free of the app.
public static class UiText
{
    public static Func<string, string?>? Lookup { get; set; }

    public static string Get(string key, string english) => Lookup?.Invoke(key) ?? english;

    public static string Format(string key, string english, params object?[] args) =>
        string.Format(CultureInfo.CurrentCulture, Get(key, english), args);
}
