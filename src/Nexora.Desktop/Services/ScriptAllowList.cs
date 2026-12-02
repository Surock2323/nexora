using System.Security.Cryptography;
using System.Text.Json;

namespace Nexora.Desktop.Services;

public sealed record AllowedScript(string FilePath, string Sha256);

/// <summary>
/// Список разрешённых пользовательских скриптов. Скрипт запускается, только если он добавлен в список
/// и его содержимое не менялось с момента добавления (проверка SHA-256).
/// </summary>
public sealed class ScriptAllowList
{
    private const string Key = "allowedScripts";

    public List<AllowedScript> Items
    {
        get
        {
            try { return JsonSerializer.Deserialize<List<AllowedScript>>(AppServices.Settings.GetRaw(Key) ?? "[]") ?? new(); }
            catch { return new(); }
        }
    }

    private static string Hash(string path)
    {
        using var fs = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(fs));
    }

    private static void Save(List<AllowedScript> items) =>
        AppServices.Settings.SetRaw(Key, JsonSerializer.Serialize(items));

    public void Add(string path)
    {
        var full = Path.GetFullPath(path);
        var items = Items;
        items.RemoveAll(i => i.FilePath.Equals(full, StringComparison.OrdinalIgnoreCase));
        items.Add(new AllowedScript(full, Hash(full)));
        Save(items);
    }

    public void Remove(string path)
    {
        var items = Items;
        items.RemoveAll(i => i.FilePath.Equals(path, StringComparison.OrdinalIgnoreCase));
        Save(items);
    }

    public bool IsAllowed(string path)
    {
        try
        {
            var full = Path.GetFullPath(path);
            var item = Items.FirstOrDefault(i => i.FilePath.Equals(full, StringComparison.OrdinalIgnoreCase));
            return item != null && item.Sha256 == Hash(full);
        }
        catch { return false; }
    }
}
