using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Islet.Core.Settings;

public static class SettingsSerializer
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        // Keeps "Ctrl+Alt+M" readable in the file instead of "Ctrl\u002BAlt\u002BM".
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public static string Serialize(AppSettings settings) => JsonSerializer.Serialize(settings, Options);

    // A hand-edited file with a typo must not take the app down; fall back to defaults and report why.
    public static AppSettings Deserialize(string json, out string? error)
    {
        error = null;
        try
        {
            return Sanitize(JsonSerializer.Deserialize<AppSettings>(json, Options) ?? new AppSettings());
        }
        catch (JsonException e)
        {
            error = e.Message;
            return new AppSettings();
        }
    }

    private static AppSettings Sanitize(AppSettings s) => s with
    {
        GlassTint = float.IsFinite(s.GlassTint) ? Math.Clamp(s.GlassTint, 0f, 1f) : new AppSettings().GlassTint,
        Huds = s.Huds ?? new HudSettings(),
        Rules = s.Rules?.Where(r => !string.IsNullOrWhiteSpace(r?.Process)).ToList() ?? [],
        MicrophoneMuteHotkey = s.MicrophoneMuteHotkey ?? "",
        ClipboardHotkey = s.ClipboardHotkey ?? "",
    };
}
