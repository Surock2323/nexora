using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Nexora.Core.Store;

namespace Nexora.Desktop.Services;

/// <summary>Реальный каталог приложений Windows через официальный менеджер пакетов winget.</summary>
public sealed class WingetService : IDisposable
{
    private static readonly Regex IdRx = new(@"^[A-Za-z0-9][A-Za-z0-9._+\-]{1,100}$", RegexOptions.Compiled);
    private Timer? _timer;

    public static bool IsValidId(string id) => IdRx.IsMatch(id);

    public async Task<(int Code, string Output)> RunAsync(IEnumerable<string> args, CancellationToken ct = default)
    {
        var psi = new ProcessStartInfo("winget")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        foreach (var a in args) psi.ArgumentList.Add(a);

        using var p = Process.Start(psi) ?? throw new InvalidOperationException("Не удалось запустить winget.");
        var outTask = p.StandardOutput.ReadToEndAsync(ct);
        var errTask = p.StandardError.ReadToEndAsync(ct);
        await p.WaitForExitAsync(ct);
        return (p.ExitCode, await outTask + await errTask);
    }

    public async Task<bool> IsAvailableAsync()
    {
        try { return (await RunAsync(new[] { "--version" })).Code == 0; }
        catch { return false; }
    }

    private static readonly string[] Common = { "--accept-source-agreements", "--disable-interactivity" };

    public async Task<List<WingetPackage>> SearchAsync(string query)
    {
        query = query.Trim();
        if (query.Length is 0 or > 100 || query.Any(char.IsControl)) return new();
        var r = await RunAsync(new[] { "search", query, "--source", "winget" }.Concat(Common));
        return WingetOutputParser.Parse(r.Output);
    }

    public async Task<List<WingetPackage>> SearchByTagAsync(string tag)
    {
        if (!Regex.IsMatch(tag, "^[a-z0-9\\-]{2,30}$")) return new();
        var r = await RunAsync(new[] { "search", "--tag", tag, "--source", "winget" }.Concat(Common));
        return WingetOutputParser.Parse(r.Output);
    }

    public async Task<List<WingetPackage>> ListInstalledAsync() =>
        WingetOutputParser.Parse((await RunAsync(new[] { "list" }.Concat(Common))).Output);

    public async Task<List<WingetPackage>> UpgradesAsync() =>
        WingetOutputParser.Parse((await RunAsync(new[] { "upgrade", "--source", "winget" }.Concat(Common))).Output);

    private static void CheckId(string id)
    {
        if (!IsValidId(id)) throw new ArgumentException("Недопустимый идентификатор пакета.");
    }

    public Task<(int Code, string Output)> InstallAsync(string id)
    {
        CheckId(id);
        return RunAsync(new[] { "install", "--id", id, "-e", "--source", "winget", "--silent",
            "--accept-package-agreements" }.Concat(Common));
    }

    public Task<(int Code, string Output)> UpgradeAsync(string id)
    {
        CheckId(id);
        return RunAsync(new[] { "upgrade", "--id", id, "-e", "--source", "winget", "--silent",
            "--accept-package-agreements" }.Concat(Common));
    }

    public Task<(int Code, string Output)> UninstallAsync(string id)
    {
        CheckId(id);
        return RunAsync(new[] { "uninstall", "--id", id, "-e", "--silent" }.Concat(Common));
    }

    /// <summary>Раз в 6 часов проверяет обновления и присылает уведомление (на ПК и на телефон).</summary>
    public void StartUpdateChecker()
    {
        _timer = new Timer(async _ => await CheckUpdatesAsync(), null, TimeSpan.FromMinutes(2), TimeSpan.FromHours(6));
    }

    private async Task CheckUpdatesAsync()
    {
        try
        {
            if (!AppServices.Settings.NotificationEnabled(NotificationCategories.Update)) return;
            var list = await UpgradesAsync();
            if (list.Count == 0) return;
            var sig = string.Join(";", list.Select(p => p.Id + "=" + p.Available));
            if (AppServices.Settings.GetRaw("lastUpdateSig") == sig) return;
            AppServices.Settings.SetRaw("lastUpdateSig", sig);
            AppServices.Notifications.Notify(NotificationCategories.Update, 0,
                $"Доступно обновлений: {list.Count}",
                string.Join(", ", list.Take(5).Select(p => p.Name)) + (list.Count > 5 ? " и др." : ""));
        }
        catch { /* winget может отсутствовать — это не ошибка */ }
    }

    public void Dispose() => _timer?.Dispose();
}
