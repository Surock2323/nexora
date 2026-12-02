using System.Threading;
using Nexora.Core.Protocol;
using Nexora.Data;

namespace Nexora.Desktop.Services;

public static class NotificationCategories
{
    public const string Update = "update";
    public const string Disk = "disk";
    public const string Connection = "connection";
    public const string Download = "download";
    public const string Temperature = "temperature";
    public const string Action = "action";
    public const string Misc = "system";

    public static readonly IReadOnlyList<(string Key, string Title)> All = new[]
    {
        (Update, "Обновления программ"),
        (Disk, "Мало места на диске"),
        (Connection, "Подключение телефона"),
        (Download, "Завершённые загрузки"),
        (Temperature, "Перегрев ПК"),
        (Action, "Ошибки выполнения действий"),
        (Misc, "Системные сообщения"),
    };
}

/// <summary>Уведомления ПК → телефон: сохраняются в истории, фильтруются по категориям, отправляются на подключённые телефоны.</summary>
public sealed class NotificationService : IDisposable
{
    private readonly NotificationRepository _repo;
    private readonly Timer _diskTimer;
    private readonly HashSet<string> _lowDisks = new();

    public NotificationService(NotificationRepository repo)
    {
        _repo = repo;
        _diskTimer = new Timer(_ => { CheckDisks(); CheckTemperature(); }, null, TimeSpan.FromSeconds(20), TimeSpan.FromMinutes(1));
    }

    private FileSystemWatcher? _downloads;
    private readonly Dictionary<string, DateTime> _recentDownloads = new();
    private static readonly string[] TempExtensions = { ".crdownload", ".part", ".tmp", ".download", ".opdownload", ".partial" };

    public event Action? Added;

    /// <summary>Следит за папкой «Загрузки»: браузеры переименовывают временный файл (.crdownload, .part…) в готовый.</summary>
    public void StartDownloadWatcher()
    {
        try
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
            if (!Directory.Exists(dir)) return;
            _downloads = new FileSystemWatcher(dir) { NotifyFilter = NotifyFilters.FileName, EnableRaisingEvents = true };
            _downloads.Renamed += (_, e) =>
            {
                var oldExt = Path.GetExtension(e.OldName ?? "").ToLowerInvariant();
                var newExt = Path.GetExtension(e.Name ?? "").ToLowerInvariant();
                if (TempExtensions.Contains(oldExt) && !TempExtensions.Contains(newExt)) DownloadDone(e.Name ?? "");
            };
        }
        catch { /* необязательная функция */ }
    }

    private void DownloadDone(string name)
    {
        lock (_recentDownloads)
        {
            if (_recentDownloads.TryGetValue(name, out var t) && DateTime.UtcNow - t < TimeSpan.FromSeconds(10)) return;
            _recentDownloads[name] = DateTime.UtcNow;
        }
        Notify(NotificationCategories.Download, 0, "Загрузка завершена", name);
    }

    /// <summary>priority: 0 — обычное, 1 — важное, 2 — срочное.</summary>
    public void Notify(string category, int priority, string title, string body)
    {
        if (!AppServices.Settings.NotificationEnabled(category)) return;
        _repo.Add(category, priority, title, body);
        try { Added?.Invoke(); } catch { }
        _ = AppServices.Host.BroadcastAsync(MessageType.Notification, new
        {
            category,
            priority,
            title,
            body,
            ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
        });
    }

    private DateTime _lastTempAlert = DateTime.MinValue;

    private void CheckTemperature()
    {
        try
        {
            var t = AppServices.Stats.Read().TemperatureC;
            if (t is >= 90 && DateTime.UtcNow - _lastTempAlert > TimeSpan.FromMinutes(10))
            {
                _lastTempAlert = DateTime.UtcNow;
                Notify(NotificationCategories.Temperature, 2, "Перегрев ПК", $"Температура {t}°C (по данным ACPI-датчика).");
            }
        }
        catch { }
    }

    private void CheckDisks()
    {
        try
        {
            foreach (var d in AppServices.Stats.Read().Disks)
            {
                bool low = d.FreeGb < 10 || (d.TotalGb > 0 && d.FreeGb * 100 / d.TotalGb < 8);
                if (low && _lowDisks.Add(d.Name))
                    Notify(NotificationCategories.Disk, 2, "Мало места на диске " + d.Name,
                        $"Свободно {d.FreeGb} ГБ из {d.TotalGb} ГБ.");
                else if (!low) _lowDisks.Remove(d.Name);
            }
        }
        catch { }
    }

    public void Dispose()
    {
        _diskTimer.Dispose();
        _downloads?.Dispose();
    }
}
