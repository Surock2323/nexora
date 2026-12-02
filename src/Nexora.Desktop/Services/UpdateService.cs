using System.Net.Http;
using System.Reflection;
using Nexora.Core.Update;

namespace Nexora.Desktop.Services;

/// <summary>Проверка новой версии NEXORA по адресу из настроек. Только сообщает и открывает страницу загрузки.</summary>
public sealed class UpdateService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };

    public static Version Current => Assembly.GetEntryAssembly()?.GetName().Version ?? new Version(0, 1, 0);

    public UpdateInfo? Available { get; private set; }

    public async Task<string> CheckAsync()
    {
        var url = AppServices.Settings.UpdateUrl;
        if (string.IsNullOrWhiteSpace(url)) return "Адрес проверки обновлений не задан.";
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            return "Нужен адрес вида https://…";
        try
        {
            var text = await Http.GetStringAsync(uri);
            var info = UpdateChecker.Parse(text);
            if (info == null) return "Файл обновлений имеет неверный формат.";
            if (UpdateChecker.IsNewer(Current, info))
            {
                Available = info;
                return $"Доступна версия {info.Version} (у вас {Current}). {info.Notes}".Trim();
            }
            Available = null;
            return $"У вас последняя версия ({Current}).";
        }
        catch (Exception ex)
        {
            return "Не удалось проверить обновления: " + ex.Message;
        }
    }

    /// <summary>Раз в сутки проверяет обновления и присылает уведомление (если адрес задан).</summary>
    public async Task AutoCheckAsync()
    {
        try
        {
            if (string.IsNullOrWhiteSpace(AppServices.Settings.UpdateUrl)) return;
            var last = AppServices.Settings.GetRaw("lastUpdateCheck");
            if (long.TryParse(last, out var ms) && DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - ms < 24L * 3600 * 1000) return;
            AppServices.Settings.SetRaw("lastUpdateCheck", DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString());
            await CheckAsync();
            if (Available != null)
                AppServices.Notifications.Notify(NotificationCategories.Misc, 1,
                    "Доступно обновление NEXORA " + Available.Version, "Откройте Настройки → Обновления.");
        }
        catch { }
    }
}
