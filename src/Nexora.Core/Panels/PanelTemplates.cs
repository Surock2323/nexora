using Nexora.Core.Actions;

namespace Nexora.Core.Panels;

public enum ModeTemplate { Presentation, Games, Work, Media }

/// <summary>Готовые режимы: набор реальных действий из белого списка + панель с ними.</summary>
public static class PanelTemplates
{
    public static string Title(ModeTemplate t) => t switch
    {
        ModeTemplate.Presentation => "Презентация",
        ModeTemplate.Games => "Игры",
        ModeTemplate.Work => "Работа",
        _ => "Мультимедиа"
    };

    private static ActionStep S(OperationType op, params (string Key, string Value)[] p)
    {
        var s = new ActionStep { Operation = op };
        foreach (var (k, v) in p) s.Parameters[k] = v;
        return s;
    }

    private static ActionDefinition A(string name, string icon, string color, params ActionStep[] steps) =>
        new() { Name = name, Icon = icon, ColorHex = color, Steps = steps.ToList() };

    public static (List<ActionDefinition> Actions, PanelDefinition Panel) Create(ModeTemplate t)
    {
        var (name, layout, actions) = t switch
        {
            ModeTemplate.Presentation => ("Режим: Презентация", GridLayout.Grid3x2, new List<ActionDefinition>
            {
                A("Начать показ", "play", "#2B8A3E", S(OperationType.KeyPress, ("key", "F5"))),
                A("Дальше", "rocket", "#2B2BFF", S(OperationType.KeyPress, ("key", "Right"))),
                A("Назад", "star", "#6A35FF", S(OperationType.KeyPress, ("key", "Left"))),
                A("Чёрный экран", "moon", "#495057", S(OperationType.KeyPress, ("key", "B"))),
                A("Завершить показ", "power", "#C92A2A", S(OperationType.KeyPress, ("key", "Esc"))),
                A("Звук вкл/выкл", "volume", "#E8590C", S(OperationType.ToggleMute)),
            }),
            ModeTemplate.Games => ("Режим: Игры", GridLayout.Grid3x2, new List<ActionDefinition>
            {
                A("Steam", "gamepad", "#1C7ED6", S(OperationType.OpenApp, ("name", "Steam"))),
                A("Discord", "chat", "#5F3DC4", S(OperationType.OpenApp, ("name", "Discord"))),
                A("Скриншот", "camera", "#0CA678", S(OperationType.Screenshot)),
                A("Звук вкл/выкл", "volume", "#E8590C", S(OperationType.ToggleMute)),
                A("Громкость 40%", "music", "#9C36B5", S(OperationType.SetVolume, ("level", "40"))),
                A("Диспетчер задач", "screen", "#495057", S(OperationType.OpenTaskManager)),
            }),
            ModeTemplate.Work => ("Режим: Работа", GridLayout.Grid3x2, new List<ActionDefinition>
            {
                A("Браузер", "globe", "#1C7ED6", S(OperationType.OpenUrl, ("url", "https://www.google.com"))),
                A("Проводник", "folder", "#F08C00", S(OperationType.OpenExplorer)),
                A("Диспетчер задач", "screen", "#495057", S(OperationType.OpenTaskManager)),
                A("Скриншот", "camera", "#0CA678", S(OperationType.Screenshot)),
                A("Калькулятор", "work", "#6A35FF", S(OperationType.OpenApp, ("name", "calc"))),
                A("Заблокировать ПК", "lock", "#C92A2A", S(OperationType.LockPc)),
            }),
            _ => ("Режим: Мультимедиа", GridLayout.Grid4x2, new List<ActionDefinition>
            {
                A("Пауза / играть", "play", "#2B8A3E", S(OperationType.MediaPlayPause)),
                A("Предыдущий", "music", "#6A35FF", S(OperationType.MediaPrevious)),
                A("Следующий", "music", "#6A35FF", S(OperationType.MediaNext)),
                A("Звук вкл/выкл", "volume", "#E8590C", S(OperationType.ToggleMute)),
                A("Громкость 30%", "volume", "#9C36B5", S(OperationType.SetVolume, ("level", "30"))),
                A("Громкость 60%", "volume", "#9C36B5", S(OperationType.SetVolume, ("level", "60"))),
                A("Громкость 100%", "volume", "#9C36B5", S(OperationType.SetVolume, ("level", "100"))),
                A("YouTube Music", "music", "#C92A2A", S(OperationType.OpenUrl, ("url", "https://music.youtube.com"))),
            }),
        };

        var panel = new PanelDefinition { Name = name, Layout = layout };
        for (int i = 0; i < actions.Count; i++)
            panel.Pages[0].Cells.Add(new PanelCell { Index = i, ActionId = actions[i].Id });
        return (actions, panel);
    }
}
