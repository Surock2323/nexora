using System.ComponentModel;
using System.Diagnostics;
using System.Text.RegularExpressions;

namespace Nexora.Windows;

/// <summary>Запуск и закрытие приложений. Никаких произвольных команд: только имя из ярлыка меню «Пуск», известный протокол или простое имя.</summary>
public sealed class AppLauncher
{
    private static readonly Regex NameRx = new(@"^[\p{L}\p{N} ._+\-]{1,100}$", RegexOptions.Compiled);

    private static readonly Dictionary<string, string> Aliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["steam"] = "steam://open/main",
        ["discord"] = "discord://",
        ["spotify"] = "spotify:",
        ["telegram"] = "tg://",
        ["youtube music"] = "https://music.youtube.com",
    };

    private static readonly Dictionary<string, string> Browsers = new(StringComparer.OrdinalIgnoreCase)
    {
        ["chrome"] = "chrome", ["edge"] = "msedge", ["msedge"] = "msedge", ["firefox"] = "firefox",
        ["opera"] = "opera", ["brave"] = "brave", ["vivaldi"] = "vivaldi",
    };

    private static void Shell(string target, string? args = null) =>
        Process.Start(new ProcessStartInfo(target) { UseShellExecute = true, Arguments = args ?? "" });

    public void Open(string name, string? args = null)
    {
        name = name.Trim();
        if (Aliases.TryGetValue(name, out var target)) { Shell(target); return; }
        if (!NameRx.IsMatch(name)) throw new InvalidOperationException("Недопустимое имя приложения.");

        var lnk = FindShortcut(name);
        if (lnk != null) { Shell(lnk, args); return; }

        try { Shell(name, args); }
        catch (Win32Exception) { throw new FileNotFoundException($"Приложение «{name}» не найдено."); }
    }

    private static string? FindShortcut(string name)
    {
        var opts = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };
        var roots = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu),
            Environment.GetFolderPath(Environment.SpecialFolder.StartMenu)
        };
        var all = roots.Where(Directory.Exists).SelectMany(r => Directory.EnumerateFiles(r, "*.lnk", opts)).ToList();
        return all.FirstOrDefault(f => Path.GetFileNameWithoutExtension(f).Equals(name, StringComparison.OrdinalIgnoreCase))
               ?? all.FirstOrDefault(f => Path.GetFileNameWithoutExtension(f).Contains(name, StringComparison.OrdinalIgnoreCase));
    }

    public void OpenEpicGame(string appName)
    {
        if (!System.Text.RegularExpressions.Regex.IsMatch(appName, @"^[A-Za-z0-9_.\-]{2,100}$"))
            throw new InvalidOperationException("Недопустимый идентификатор игры Epic.");
        Shell($"com.epicgames.launcher://apps/{Uri.EscapeDataString(appName)}?action=launch&silent=true");
    }

    public void OpenSteamGame(int appId) => Shell($"steam://rungameid/{appId}");

    public void OpenUrl(string url, string? browser)
    {
        var u = new Uri(url).AbsoluteUri;
        if (string.IsNullOrWhiteSpace(browser)) { Shell(u); return; }
        if (!Browsers.TryGetValue(browser.Trim(), out var exe))
            throw new InvalidOperationException("Поддерживаются браузеры: chrome, edge, firefox, opera, brave, vivaldi.");
        Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true, Arguments = "\"" + u + "\"" });
    }

    public int Close(string name)
    {
        var procName = Path.GetFileNameWithoutExtension(name.Trim());
        if (!NameRx.IsMatch(procName)) throw new InvalidOperationException("Недопустимое имя приложения.");
        var procs = Process.GetProcessesByName(procName);
        foreach (var p in procs)
        {
            try
            {
                p.CloseMainWindow();
                if (!p.WaitForExit(3000)) p.Kill();
            }
            catch (InvalidOperationException) { /* уже завершился */ }
        }
        return procs.Length;
    }

    public void Restart(string name)
    {
        var procName = Path.GetFileNameWithoutExtension(name.Trim());
        if (!NameRx.IsMatch(procName)) throw new InvalidOperationException("Недопустимое имя приложения.");
        string? path = null;
        foreach (var p in Process.GetProcessesByName(procName))
        {
            try { path ??= p.MainModule?.FileName; } catch (Win32Exception) { }
        }
        Close(procName);
        if (path != null) Shell(path); else Open(name);
    }
}
