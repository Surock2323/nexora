using System.Text.RegularExpressions;

namespace Nexora.Core.Actions;

/// <summary>
/// Разбор коротких голосовых команд (русский и английский) в безопасные действия.
/// Опасные операции (выключение, перезагрузка, закрытие программ, скрипты) отсюда создать нельзя.
/// </summary>
public static class VoiceCommands
{
    private static readonly string[] WakeWords =
        { "нексора", "нэксора", "нексара", "нэксара", "некзора", "nexora", "nexsora", "nexara" };

    private static readonly Regex DomainRx = new(@"^[a-z0-9\-]+(\.[a-z0-9\-]+)*\.[a-z]{2,}$", RegexOptions.Compiled);
    private static readonly Regex AppRx = new(@"^[\p{L}\p{N} ._+\-]{1,60}$", RegexOptions.Compiled);

    public static string Normalize(string text)
    {
        var s = text.ToLowerInvariant().Replace('ё', 'е');
        s = Regex.Replace(s, @"[,!?;:""«»]", " ");   // точки не трогаем: они нужны в адресах сайтов
        s = Regex.Replace(s, @"\s+", " ").Trim().TrimEnd('.');
        return s.Trim();
    }

    /// <summary>Если фраза начинается со слова активации — возвращает остаток, иначе null.</summary>
    public static string? StripWakeWord(string text)
    {
        var s = Normalize(text);
        if (s.StartsWith("эй ")) s = s[3..];
        if (s.StartsWith("hey ")) s = s[4..];
        foreach (var w in WakeWords)
        {
            if (s == w) return "";
            if (s.StartsWith(w + " ")) return s[(w.Length + 1)..].Trim();
        }
        return null;
    }

    private static ActionDefinition Make(string title, OperationType op, params (string Key, string Value)[] p)
    {
        var step = new ActionStep { Operation = op };
        foreach (var (k, v) in p) step.Parameters[k] = v;
        return new ActionDefinition { Name = title.Length > 60 ? title[..60] : title, Steps = { step } };
    }

    private static readonly (Regex Rx, Func<Match, ActionDefinition?> Build)[] Rules =
    {
        (new Regex(@"^(?:сделай |поставь |установи |set )?(?:громкость|звук|volume)(?: на| to)? (\d{1,3})(?: ?(?:процентов|процента|процент|%|percent))?$", RegexOptions.Compiled),
            m => Make("Громкость " + m.Groups[1].Value + "%", OperationType.SetVolume, ("level", Math.Min(100, int.Parse(m.Groups[1].Value)).ToString()))),

        (new Regex(@"^(?:яркость|brightness)(?: на| to)? (\d{1,3})(?: ?(?:процентов|процента|процент|%|percent))?$", RegexOptions.Compiled),
            m => Make("Яркость " + m.Groups[1].Value + "%", OperationType.SetBrightness, ("level", Math.Min(100, int.Parse(m.Groups[1].Value)).ToString()))),

        (new Regex(@"^(?:выключи звук|отключи звук|включи звук|верни звук|без звука|mute|unmute|toggle mute)$", RegexOptions.Compiled),
            _ => Make("Звук вкл/выкл", OperationType.ToggleMute)),

        (new Regex(@"^(?:пауза|поставь на паузу|останови|останови музыку|играй|продолжи|продолжай|воспроизведи|включи музыку|play|pause|resume|play music)$", RegexOptions.Compiled),
            _ => Make("Пауза / играть", OperationType.MediaPlayPause)),

        (new Regex(@"^(?:следующий|следующая|следующую|дальше|следующий трек|следующая песня|следующую песню|включи следующий трек|next|next track|skip)$", RegexOptions.Compiled),
            _ => Make("Следующий трек", OperationType.MediaNext)),

        (new Regex(@"^(?:предыдущий|предыдущая|предыдущую|назад|предыдущий трек|предыдущая песня|предыдущую песню|previous|previous track|back)$", RegexOptions.Compiled),
            _ => Make("Предыдущий трек", OperationType.MediaPrevious)),

        (new Regex(@"^(?:сделай )?(?:скриншот|снимок экрана|screenshot|take a screenshot)$", RegexOptions.Compiled),
            _ => Make("Скриншот", OperationType.Screenshot)),

        (new Regex(@"^(?:заблокируй|заблокировать|блокировка|lock)(?: компьютер| пк| экран| computer| pc| screen)?$", RegexOptions.Compiled),
            _ => Make("Заблокировать ПК", OperationType.LockPc)),

        (new Regex(@"^(?:отмени выключение|отмена выключения|cancel shutdown)$", RegexOptions.Compiled),
            _ => Make("Отменить выключение", OperationType.CancelShutdown)),

        (new Regex(@"^(?:открой|запусти|включи|open|launch|start) (?:диспетчер задач|task manager)$", RegexOptions.Compiled),
            _ => Make("Диспетчер задач", OperationType.OpenTaskManager)),

        (new Regex(@"^(?:открой|запусти|open|launch|start) (?:проводник|explorer|file explorer)$", RegexOptions.Compiled),
            _ => Make("Проводник", OperationType.OpenExplorer)),

        (new Regex(@"^(?:открой|запусти|open|launch|start) (?:сайт|site|website) (.+)$", RegexOptions.Compiled),
            m =>
            {
                var d = m.Groups[1].Value.Replace(" точка ", ".").Replace(" dot ", ".").Replace(" ", "");
                return DomainRx.IsMatch(d) ? Make("Сайт " + d, OperationType.OpenUrl, ("url", "https://" + d)) : null;
            }),

        (new Regex(@"^(?:открой|запусти|open|launch|start) (?:приложение |программу |app |application )?(.+)$", RegexOptions.Compiled),
            m => AppRx.IsMatch(m.Groups[1].Value)
                ? Make("Открыть " + m.Groups[1].Value, OperationType.OpenApp, ("name", m.Groups[1].Value))
                : null),
    };

    /// <summary>Возвращает проверенное действие или null, если фраза не распознана.</summary>
    public static ActionDefinition? Parse(string text)
    {
        var s = Normalize(text);
        if (s.Length == 0 || s.Length > 120) return null;
        foreach (var (rx, build) in Rules)
        {
            var m = rx.Match(s);
            if (!m.Success) continue;
            var action = build(m);
            if (action == null) continue;
            var v = ActionValidator.Validate(action);
            if (v.IsValid && !v.RequiresConfirmation) return action;
            return null;
        }
        return null;
    }

    /// <summary>Фраза просит создать кнопку/действие (отправляется в AI).</summary>
    public static bool IsCreateRequest(string text)
    {
        var s = Normalize(text);
        return s.StartsWith("создай ") || s.StartsWith("создать ") || s.StartsWith("сделай кнопку")
               || s.StartsWith("сделай действие") || s.StartsWith("create ") || s.StartsWith("make a button");
    }

    private static readonly (string[] Words, string Section)[] Sections =
    {
        (new[] { "главн", "home" }, "Home"),
        (new[] { "устройств", "devices" }, "Devices"),
        (new[] { "действи", "actions" }, "Actions"),
        (new[] { "панел", "panels" }, "Panels"),
        (new[] { "ai студи", "ai studio", "студи" }, "AI"),
        (new[] { "уведомлен", "notifications" }, "Notifications"),
        (new[] { "магазин", "store" }, "Store"),
        (new[] { "журнал", "статистик", "journal" }, "Journal"),
        (new[] { "игр", "games" }, "Games"),
        (new[] { "настройк", "settings" }, "Settings"),
    };

    /// <summary>«Открой настройки», «перейди в магазин»… → ключ раздела приложения.</summary>
    public static string? NavigationTarget(string text)
    {
        var s = Normalize(text);
        string? rest = null;
        foreach (var p in new[] { "открой раздел ", "перейди в раздел ", "перейди в ", "перейди на ", "покажи раздел ", "покажи ", "открой ", "go to ", "show " })
            if (s.StartsWith(p)) { rest = s[p.Length..]; break; }
        if (rest == null) return null;
        foreach (var (words, section) in Sections)
            if (words.Any(w => rest.StartsWith(w))) return section;
        return null;
    }
}
