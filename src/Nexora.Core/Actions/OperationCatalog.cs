namespace Nexora.Core.Actions;

public enum OperationType
{
    // Приложения
    OpenApp, CloseApp, RestartApp, RunExe, LaunchSteamGame, LaunchEpicGame,
    // Интернет
    OpenUrl, OpenUrls,
    // Управление компьютером
    LockPc, Sleep, SignOut, Shutdown, Restart, CancelShutdown, SetBrightness,
    SetVolume, ToggleMute, Screenshot, OpenExplorer, OpenTaskManager,
    // Мультимедиа
    MediaPlayPause, MediaNext, MediaPrevious,
    // Мышь
    MouseMove, MouseClick, MouseScroll,
    // Клавиатура
    TypeText, KeyPress, KeyCombo,
    // Системные команды (только пользователь, не AI)
    RunScript, PowerShell
}

public enum DangerLevel { Safe = 0, Confirm = 1, Critical = 2 }

public enum ParamKind { Text, Url, UrlList, ExePath, ScriptPath, Int, MouseButton, Key, KeyCombo }

public sealed record ParamSpec(string Name, ParamKind Kind, bool Required = true, int Min = 0, int Max = 0);

public sealed record OperationSpec(OperationType Type, string Category, DangerLevel Danger, ParamSpec[] Params);

/// <summary>Белый список операций. Всё, чего здесь нет, выполнить нельзя.</summary>
public static class OperationCatalog
{
    private static readonly Dictionary<OperationType, OperationSpec> Specs = Build();

    public static OperationSpec Get(OperationType type) => Specs[type];
    public static IReadOnlyCollection<OperationSpec> All => Specs.Values;

    private static ParamSpec P(string name, ParamKind kind, bool required = true, int min = 0, int max = 0)
        => new(name, kind, required, min, max);

    private static OperationSpec S(OperationType t, string cat, DangerLevel d, params ParamSpec[] p)
        => new(t, cat, d, p);

    private static Dictionary<OperationType, OperationSpec> Build()
    {
        var list = new[]
        {
            S(OperationType.OpenApp, "Apps", DangerLevel.Safe, P("name", ParamKind.Text), P("args", ParamKind.Text, false)),
            S(OperationType.CloseApp, "Apps", DangerLevel.Confirm, P("name", ParamKind.Text)),
            S(OperationType.RestartApp, "Apps", DangerLevel.Confirm, P("name", ParamKind.Text)),
            S(OperationType.RunExe, "Apps", DangerLevel.Safe, P("path", ParamKind.ExePath), P("args", ParamKind.Text, false)),
            S(OperationType.LaunchSteamGame, "Apps", DangerLevel.Safe, P("appId", ParamKind.Int, true, 1, 99999999)),
            S(OperationType.LaunchEpicGame, "Apps", DangerLevel.Safe, P("appName", ParamKind.Text)),

            S(OperationType.OpenUrl, "Internet", DangerLevel.Safe, P("url", ParamKind.Url), P("browser", ParamKind.Text, false)),
            S(OperationType.OpenUrls, "Internet", DangerLevel.Safe, P("urls", ParamKind.UrlList), P("browser", ParamKind.Text, false)),

            S(OperationType.LockPc, "System", DangerLevel.Safe),
            S(OperationType.Sleep, "System", DangerLevel.Confirm),
            S(OperationType.SignOut, "System", DangerLevel.Confirm),
            S(OperationType.Shutdown, "System", DangerLevel.Critical),
            S(OperationType.Restart, "System", DangerLevel.Critical),
            S(OperationType.CancelShutdown, "System", DangerLevel.Safe),
            S(OperationType.SetBrightness, "System", DangerLevel.Safe, P("level", ParamKind.Int, true, 0, 100)),
            S(OperationType.SetVolume, "System", DangerLevel.Safe, P("level", ParamKind.Int, true, 0, 100)),
            S(OperationType.ToggleMute, "System", DangerLevel.Safe),
            S(OperationType.Screenshot, "System", DangerLevel.Safe),
            S(OperationType.OpenExplorer, "System", DangerLevel.Safe, P("path", ParamKind.Text, false)),
            S(OperationType.OpenTaskManager, "System", DangerLevel.Safe),

            S(OperationType.MediaPlayPause, "Media", DangerLevel.Safe),
            S(OperationType.MediaNext, "Media", DangerLevel.Safe),
            S(OperationType.MediaPrevious, "Media", DangerLevel.Safe),

            S(OperationType.MouseMove, "Mouse", DangerLevel.Safe, P("x", ParamKind.Int, true, 0, 20000), P("y", ParamKind.Int, true, 0, 20000)),
            S(OperationType.MouseClick, "Mouse", DangerLevel.Safe, P("button", ParamKind.MouseButton), P("count", ParamKind.Int, false, 1, 2)),
            S(OperationType.MouseScroll, "Mouse", DangerLevel.Safe, P("amount", ParamKind.Int, true, -100, 100)),

            S(OperationType.TypeText, "Keyboard", DangerLevel.Safe, P("text", ParamKind.Text, true, 0, 1000)),
            S(OperationType.KeyPress, "Keyboard", DangerLevel.Safe, P("key", ParamKind.Key)),
            S(OperationType.KeyCombo, "Keyboard", DangerLevel.Safe, P("keys", ParamKind.KeyCombo)),

            S(OperationType.RunScript, "Commands", DangerLevel.Critical, P("path", ParamKind.ScriptPath), P("args", ParamKind.Text, false)),
            S(OperationType.PowerShell, "Commands", DangerLevel.Critical, P("script", ParamKind.Text, true, 0, 4000)),
        };
        return list.ToDictionary(s => s.Type);
    }
}
