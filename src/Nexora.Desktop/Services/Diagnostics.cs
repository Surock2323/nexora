using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace Nexora.Desktop.Services;

public static class Diagnostics
{
    /// <summary>Текстовый отчёт для поддержки. Не содержит API-ключей, ключей устройств и содержимого действий.</summary>
    public static string BuildReport()
    {
        var sb = new StringBuilder();
        sb.AppendLine("NEXORA — отчёт диагностики");
        sb.AppendLine($"Дата: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        sb.AppendLine($"Версия: {Assembly.GetEntryAssembly()?.GetName().Version}");
        sb.AppendLine($"Система: {RuntimeInformation.OSDescription} ({RuntimeInformation.OSArchitecture})");
        sb.AppendLine($"Среда: {RuntimeInformation.FrameworkDescription}");
        sb.AppendLine();
        sb.AppendLine("Подключение");
        sb.AppendLine($"  Wi-Fi/LAN: {AppServices.Lan.StartError ?? "сервер запущен"}");
        sb.AppendLine($"  Bluetooth: {AppServices.Ble.Status}");
        foreach (var s in AppServices.Host.Sessions)
            sb.AppendLine($"  Сессия: {s.PeerName} / {s.TransportName} / с {s.ConnectedAt.ToLocalTime():HH:mm:ss}");
        sb.AppendLine($"  Доверенных устройств: {AppServices.Devices.GetAll().Count(d => !d.Revoked)}");
        sb.AppendLine();
        sb.AppendLine("Данные");
        sb.AppendLine($"  Действий: {AppServices.Actions.GetAll().Count}, панелей: {AppServices.Panels.GetAll().Count}");
        sb.AppendLine($"  Ключ DeepSeek задан: {HasKey()}");
        sb.AppendLine();
        sb.AppendLine("Настройки");
        var st = AppServices.Settings;
        sb.AppendLine($"  Тема: {st.Theme}, акцент: {st.Accent}, микрофон: {st.MicMode}, голос: {st.VoiceEnabled}");
        sb.AppendLine($"  Подтверждение опасных действий: {st.ConfirmDangerous}");
        sb.AppendLine();
        sb.AppendLine("--- nexora.log (конец) ---");
        sb.AppendLine(Log.Tail(Log.FilePath, 6000));
        sb.AppendLine("--- crash.log (конец) ---");
        sb.AppendLine(Log.Tail(Path.Combine(Log.Dir, "crash.log"), 4000));
        return sb.ToString();
    }

    private static bool HasKey()
    {
        try { return !string.IsNullOrEmpty(AppServices.Secrets.LoadText("deepseek-key")); }
        catch { return false; }
    }
}
