using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Nexora.Windows;

public sealed record GameInfo(string Name, string Launcher, string Id);

/// <summary>Находит установленные игры Steam и Epic Games (по манифестам лаунчеров). Ничего не запускает.</summary>
public static class GameScanner
{
    private static readonly string[] SteamNoise =
        { "Steamworks Common Redistributables", "Steam Linux Runtime", "Proton", "Steam Controller Configs" };

    public static List<GameInfo> Scan()
    {
        var list = new List<GameInfo>();
        try { list.AddRange(Steam()); } catch { }
        try { list.AddRange(Epic()); } catch { }
        return list.OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    private static List<GameInfo> Steam()
    {
        var result = new List<GameInfo>();
        var steamPath = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;
        if (string.IsNullOrEmpty(steamPath)) return result;

        var libs = new List<string> { steamPath.Replace('/', '\\') };
        var vdf = Path.Combine(libs[0], "steamapps", "libraryfolders.vdf");
        if (File.Exists(vdf))
            foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
                libs.Add(m.Groups[1].Value.Replace("\\\\", "\\"));

        foreach (var lib in libs.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var apps = Path.Combine(lib, "steamapps");
            if (!Directory.Exists(apps)) continue;
            foreach (var file in Directory.EnumerateFiles(apps, "appmanifest_*.acf"))
            {
                try
                {
                    var text = File.ReadAllText(file);
                    var id = Regex.Match(text, "\"appid\"\\s+\"(\\d+)\"").Groups[1].Value;
                    var name = Regex.Match(text, "\"name\"\\s+\"([^\"]+)\"").Groups[1].Value;
                    if (id.Length == 0 || name.Length == 0) continue;
                    if (SteamNoise.Any(n => name.StartsWith(n, StringComparison.OrdinalIgnoreCase))) continue;
                    result.Add(new GameInfo(name, "Steam", id));
                }
                catch { }
            }
        }
        return result;
    }

    private static List<GameInfo> Epic()
    {
        var result = new List<GameInfo>();
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "Epic", "EpicGamesLauncher", "Data", "Manifests");
        if (!Directory.Exists(dir)) return result;
        foreach (var file in Directory.EnumerateFiles(dir, "*.item"))
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(file));
                var root = doc.RootElement;
                var name = root.TryGetProperty("DisplayName", out var n) ? n.GetString() : null;
                var app = root.TryGetProperty("AppName", out var a) ? a.GetString() : null;
                if (!string.IsNullOrWhiteSpace(name) && !string.IsNullOrWhiteSpace(app)
                    && Regex.IsMatch(app, @"^[A-Za-z0-9_.\-]{2,100}$"))
                    result.Add(new GameInfo(name, "Epic", app));
            }
            catch { }
        }
        return result;
    }
}
