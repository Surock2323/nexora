using System.Text.Json;
using System.Threading;
using Nexora.Windows;

namespace Nexora.Desktop.Services;

public sealed record AutoRule(string Process, Guid PanelId);

/// <summary>Автопереключение панелей: когда на ПК активно приложение из правила, телефон показывает нужную панель.</summary>
public sealed class AutoSwitchService : IDisposable
{
    private const string Key = "autoSwitchRules";
    private Timer? _timer;
    private string? _last;

    public List<AutoRule> Rules
    {
        get
        {
            try { return JsonSerializer.Deserialize<List<AutoRule>>(AppServices.Settings.GetRaw(Key) ?? "[]") ?? new(); }
            catch { return new(); }
        }
    }

    private static void Save(List<AutoRule> rules) =>
        AppServices.Settings.SetRaw(Key, JsonSerializer.Serialize(rules));

    public void Add(string process, Guid panelId)
    {
        var rules = Rules;
        rules.RemoveAll(r => r.Process.Equals(process, StringComparison.OrdinalIgnoreCase));
        rules.Add(new AutoRule(process, panelId));
        Save(rules);
    }

    public void Remove(string process, Guid panelId)
    {
        var rules = Rules;
        rules.RemoveAll(r => r.PanelId == panelId && r.Process.Equals(process, StringComparison.OrdinalIgnoreCase));
        Save(rules);
    }

    public void Start() => _timer = new Timer(_ => Tick(), null, TimeSpan.FromSeconds(2), TimeSpan.FromMilliseconds(1500));

    private void Tick()
    {
        try
        {
            if (AppServices.Host.Sessions.Count == 0) return;
            var name = ForegroundWatcher.GetProcessName();
            if (name == null || name == _last) return;
            _last = name;
            var rule = Rules.FirstOrDefault(r => r.Process.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (rule != null) _ = AppServices.Router.SendPanelSwitchAsync(rule.PanelId);
        }
        catch { }
    }

    public void Dispose() => _timer?.Dispose();
}
