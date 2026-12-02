namespace Nexora.Core.Actions;

public static class OperationLabels
{
    private static readonly Dictionary<OperationType, string> Labels = new()
    {
        [OperationType.OpenApp] = "Открыть приложение",
        [OperationType.CloseApp] = "Закрыть приложение",
        [OperationType.RestartApp] = "Перезапустить приложение",
        [OperationType.RunExe] = "Запустить EXE-файл",
        [OperationType.LaunchSteamGame] = "Запустить игру Steam",
        [OperationType.LaunchEpicGame] = "Запустить игру Epic Games",
        [OperationType.CancelShutdown] = "Отменить выключение",
        [OperationType.SetBrightness] = "Изменить яркость экрана",
        [OperationType.OpenUrl] = "Открыть сайт",
        [OperationType.OpenUrls] = "Открыть несколько сайтов",
        [OperationType.LockPc] = "Заблокировать ПК",
        [OperationType.Sleep] = "Спящий режим",
        [OperationType.SignOut] = "Выйти из системы",
        [OperationType.Shutdown] = "Выключить ПК",
        [OperationType.Restart] = "Перезагрузить ПК",
        [OperationType.SetVolume] = "Изменить громкость",
        [OperationType.ToggleMute] = "Включить/выключить звук",
        [OperationType.Screenshot] = "Сделать скриншот",
        [OperationType.OpenExplorer] = "Открыть проводник",
        [OperationType.OpenTaskManager] = "Диспетчер задач",
        [OperationType.MediaPlayPause] = "Музыка: пауза/воспроизведение",
        [OperationType.MediaNext] = "Следующий трек",
        [OperationType.MediaPrevious] = "Предыдущий трек",
        [OperationType.MouseMove] = "Переместить курсор",
        [OperationType.MouseClick] = "Клик мыши",
        [OperationType.MouseScroll] = "Прокрутка",
        [OperationType.TypeText] = "Отправить текст",
        [OperationType.KeyPress] = "Нажать клавишу",
        [OperationType.KeyCombo] = "Комбинация клавиш",
        [OperationType.RunScript] = "Запустить скрипт",
        [OperationType.PowerShell] = "Выполнить PowerShell",
    };

    public static string Get(OperationType t) => Labels.TryGetValue(t, out var s) ? s : t.ToString();
}

public static class IconCatalog
{
    public static readonly IReadOnlyDictionary<string, string> Icons = new Dictionary<string, string>
    {
        ["bolt"] = "⚡", ["gamepad"] = "🎮", ["music"] = "🎵", ["globe"] = "🌐", ["power"] = "⏻",
        ["lock"] = "🔒", ["camera"] = "📷", ["folder"] = "📁", ["keyboard"] = "⌨", ["mouse"] = "🖱",
        ["work"] = "💼", ["play"] = "▶", ["volume"] = "🔊", ["rocket"] = "🚀", ["screen"] = "🖥",
        ["moon"] = "🌙", ["star"] = "⭐", ["chat"] = "💬"
    };

    public static string Emoji(string key) => Icons.TryGetValue(key, out var e) ? e : Icons["bolt"];
}
