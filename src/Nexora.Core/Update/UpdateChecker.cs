using System.Text.Json;

namespace Nexora.Core.Update;

public sealed record UpdateInfo(Version Version, string Url, string Notes);

/// <summary>
/// Формат файла обновлений: { "version": "0.2.0", "url": "https://…/страница-загрузки", "notes": "что нового" }.
/// NEXORA ничего не скачивает и не запускает сама: она только сообщает о новой версии и открывает страницу загрузки.
/// </summary>
public static class UpdateChecker
{
    public const int MaxJsonLength = 64 * 1024;

    public static UpdateInfo? Parse(string json)
    {
        if (string.IsNullOrWhiteSpace(json) || json.Length > MaxJsonLength) return null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            if (!root.TryGetProperty("version", out var v) || v.ValueKind != JsonValueKind.String) return null;
            if (!root.TryGetProperty("url", out var u) || u.ValueKind != JsonValueKind.String) return null;
            if (!Version.TryParse(v.GetString(), out var version)) return null;
            var url = u.GetString() ?? "";
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps) return null;
            var notes = root.TryGetProperty("notes", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() ?? "" : "";
            return new UpdateInfo(version, uri.AbsoluteUri, notes.Length > 500 ? notes[..500] : notes);
        }
        catch (JsonException) { return null; }
    }

    public static bool IsNewer(Version current, UpdateInfo info) => info.Version > current;
}
