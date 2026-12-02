using System.Globalization;
using Nexora.Data;

namespace Nexora.Desktop.Services;

public sealed class SettingsService
{
    private readonly SettingsRepository _repo;
    public SettingsService(SettingsRepository repo) => _repo = repo;

    public string Theme
    {
        get => _repo.Get("theme") == "light" ? "light" : "dark";
        set => _repo.Set("theme", value == "light" ? "light" : "dark");
    }

    public double WindowOpacity
    {
        get => GetDouble("windowOpacity", 1.0, 0.6, 1.0);
        set => _repo.Set("windowOpacity", Clamp(value, 0.6, 1.0).ToString(CultureInfo.InvariantCulture));
    }

    public double PanelOpacity
    {
        get => GetDouble("panelOpacity", 0.65, 0.2, 1.0);
        set => _repo.Set("panelOpacity", Clamp(value, 0.2, 1.0).ToString(CultureInfo.InvariantCulture));
    }

    public bool SoundsEnabled
    {
        get => _repo.Get("sounds") != "0";
        set => _repo.Set("sounds", value ? "1" : "0");
    }

    public string Accent
    {
        get => _repo.Get("accent") ?? "violet";
        set => _repo.Set("accent", value);
    }

    /// <summary>Адрес файла с описанием последней версии (https). Пусто — проверка выключена.</summary>
    public string UpdateUrl
    {
        get => _repo.Get("updateUrl") ?? "";
        set => _repo.Set("updateUrl", value);
    }

    public string? ConnectSound
    {
        get => _repo.Get("soundConnect");
        set => _repo.Set("soundConnect", value ?? "");
    }

    public string? DisconnectSound
    {
        get => _repo.Get("soundDisconnect");
        set => _repo.Set("soundDisconnect", value ?? "");
    }

    /// <summary>off — выключен; ptt — по горячей клавише/кнопке; always — слушать слово активации «NEXORA».</summary>
    public string MicMode
    {
        get => _repo.Get("micMode") ?? "ptt";
        set => _repo.Set("micMode", value);
    }

    public bool VoiceEnabled
    {
        get => _repo.Get("voice") != "0";
        set => _repo.Set("voice", value ? "1" : "0");
    }

    public bool SpeakReplies
    {
        get => _repo.Get("speak") == "1";
        set => _repo.Set("speak", value ? "1" : "0");
    }

    public string VoiceCulture
    {
        get => _repo.Get("voiceCulture") ?? "ru-RU";
        set => _repo.Set("voiceCulture", value);
    }

    /// <summary>Подтверждать на ПК действия уровня Confirm (закрытие программ, сон, выход). Critical подтверждаются всегда.</summary>
    public bool ConfirmDangerous
    {
        get => _repo.Get("confirmDangerous") != "0";
        set => _repo.Set("confirmDangerous", value ? "1" : "0");
    }

    public string? GetRaw(string key) => _repo.Get(key);
    public void SetRaw(string key, string value) => _repo.Set(key, value);

    public bool NotificationEnabled(string category) => _repo.Get("notif." + category) != "0";
    public void SetNotificationEnabled(string category, bool on) => _repo.Set("notif." + category, on ? "1" : "0");

    private double GetDouble(string key, double def, double min, double max)
    {
        var s = _repo.Get(key);
        return s != null && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v)
            ? Clamp(v, min, max) : def;
    }

    private static double Clamp(double v, double min, double max) => Math.Min(max, Math.Max(min, v));
}
