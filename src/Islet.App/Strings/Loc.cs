using System.Globalization;

namespace Islet.App;

internal static class Loc
{
    public static readonly string[] Supported = ["en", "hi"];

    private static readonly CultureInfo SystemCulture = CultureInfo.CurrentUICulture;

    public static string F(string format, params object?[] args) => string.Format(CultureInfo.CurrentCulture, format, args);

    // "" follows the Windows display language. Strings.Culture makes every lookup use it, on any thread, from the next frame on.
    public static void Apply(string language)
    {
        var culture = language.Length > 0 && Supported.Contains(language) ? CultureInfo.GetCultureInfo(language) : SystemCulture;
        Strings.Culture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        CultureInfo.CurrentUICulture = culture;
        Core.UiText.Lookup ??= key => Strings.ResourceManager.GetString(key, Strings.Culture);
    }
}
