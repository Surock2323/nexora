using System.Text.RegularExpressions;

namespace Nexora.Core.Actions;

public sealed record ValidationIssue(int? StepIndex, string Message);

public sealed class ValidationResult
{
    public List<ValidationIssue> Errors { get; } = new();
    public DangerLevel MaxDanger { get; set; } = DangerLevel.Safe;
    public bool IsValid => Errors.Count == 0;
    public bool RequiresConfirmation => MaxDanger >= DangerLevel.Confirm;
    public void Add(int? step, string message) => Errors.Add(new ValidationIssue(step, message));
}

public static class ActionValidator
{
    public const int MaxSteps = 50;
    public const int MaxDelayMs = 60_000;

    private static readonly Regex ColorRx = new("^#[0-9A-Fa-f]{6}$", RegexOptions.Compiled);
    private static readonly Regex EpicRx = new("^[A-Za-z0-9_.\\-]{2,100}$", RegexOptions.Compiled);
    private static readonly Regex FKeyRx = new("^F([1-9]|1[0-2])$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly HashSet<string> Modifiers = new(StringComparer.OrdinalIgnoreCase)
        { "Ctrl", "Shift", "Alt", "Win" };

    private static readonly HashSet<string> NamedKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "Enter", "Esc", "Tab", "Space", "Backspace", "Delete",
        "Up", "Down", "Left", "Right", "Home", "End", "PageUp", "PageDown",
        "Ctrl", "Shift", "Alt", "Win"
    };

    public static ValidationResult Validate(ActionDefinition action)
    {
        var r = new ValidationResult();

        if (string.IsNullOrWhiteSpace(action.Name) || action.Name.Length > 60)
            r.Add(null, "Название должно быть от 1 до 60 символов.");
        if (action.Description.Length > 500)
            r.Add(null, "Описание слишком длинное (макс. 500).");
        if (action.Icon.Length is 0 or > 40)
            r.Add(null, "Не задана иконка.");
        if (!ColorRx.IsMatch(action.ColorHex))
            r.Add(null, "Цвет должен быть в формате #RRGGBB.");
        if (action.Steps.Count == 0)
            r.Add(null, "В действии нет ни одной операции.");
        if (action.Steps.Count > MaxSteps)
            r.Add(null, $"Слишком много операций (макс. {MaxSteps}).");

        for (int i = 0; i < action.Steps.Count && i < MaxSteps; i++)
            ValidateStep(action.Steps[i], i, r);

        return r;
    }

    private static void ValidateStep(ActionStep step, int index, ValidationResult r)
    {
        if (!Enum.IsDefined(step.Operation))
        {
            r.Add(index, "Неизвестная операция.");
            return;
        }

        var spec = OperationCatalog.Get(step.Operation);
        if (spec.Danger > r.MaxDanger) r.MaxDanger = spec.Danger;

        if (step.DelayAfterMs < 0 || step.DelayAfterMs > MaxDelayMs)
            r.Add(index, $"Задержка должна быть от 0 до {MaxDelayMs} мс.");

        foreach (var key in step.Parameters.Keys)
            if (!spec.Params.Any(p => p.Name.Equals(key, StringComparison.OrdinalIgnoreCase)))
                r.Add(index, $"Лишний параметр '{key}'.");

        foreach (var p in spec.Params)
        {
            step.Parameters.TryGetValue(p.Name, out var value);
            if (string.IsNullOrEmpty(value))
            {
                if (p.Required) r.Add(index, $"Не задан параметр '{p.Name}'.");
                continue;
            }
            var err = CheckParam(p, value, step.Operation);
            if (err != null) r.Add(index, err);
        }
    }

    private static string? CheckParam(ParamSpec p, string value, OperationType op)
    {
        switch (p.Kind)
        {
            case ParamKind.Text:
            {
                int max = p.Max > 0 ? p.Max : 260;
                if (value.Length > max) return $"'{p.Name}' слишком длинный (макс. {max}).";
                bool multiline = op is OperationType.TypeText or OperationType.PowerShell;
                foreach (char c in value)
                    if (char.IsControl(c) && !(multiline && (c == '\n' || c == '\t')))
                        return $"'{p.Name}' содержит недопустимые управляющие символы.";
                if (op == OperationType.LaunchEpicGame && !EpicRx.IsMatch(value))
                    return $"'{p.Name}': только латиница, цифры и . _ -";
                return null;
            }
            case ParamKind.Url:
                return IsHttpUrl(value) ? null : $"'{p.Name}': разрешены только http/https-ссылки.";
            case ParamKind.UrlList:
            {
                var urls = value.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                if (urls.Length is 0 or > 10) return $"'{p.Name}': от 1 до 10 ссылок.";
                return urls.All(IsHttpUrl) ? null : $"'{p.Name}': разрешены только http/https-ссылки.";
            }
            case ParamKind.ExePath:
                return IsSafeFilePath(value, ".exe") ? null : $"'{p.Name}': нужен полный путь к .exe без '..'.";
            case ParamKind.ScriptPath:
                return IsSafeFilePath(value, ".ps1", ".bat", ".cmd") ? null : $"'{p.Name}': нужен полный путь к .ps1/.bat/.cmd без '..'.";
            case ParamKind.Int:
            {
                if (!int.TryParse(value, out var n)) return $"'{p.Name}' должен быть числом.";
                return n >= p.Min && n <= p.Max ? null : $"'{p.Name}' должен быть от {p.Min} до {p.Max}.";
            }
            case ParamKind.MouseButton:
                return (value.ToLowerInvariant() is "left" or "right" or "middle") ? null : $"'{p.Name}': left, right или middle.";
            case ParamKind.Key:
                return IsKey(value) ? null : $"'{p.Name}': неизвестная клавиша.";
            case ParamKind.KeyCombo:
                return IsKeyCombo(value) ? null : $"'{p.Name}': от 2 до 4 известных клавиш через '+', минимум одна не-модификатор.";
            default:
                return "Неподдерживаемый тип параметра.";
        }
    }

    private static bool IsHttpUrl(string s) =>
        s.Length <= 2048 &&
        Uri.TryCreate(s, UriKind.Absolute, out var u) &&
        (u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps);

    private static bool IsSafeFilePath(string path, params string[] extensions)
    {
        if (path.Length > 260 || path.IndexOfAny(Path.GetInvalidPathChars()) >= 0) return false;
        if (!Path.IsPathFullyQualified(path)) return false;
        if (path.Split('\\', '/').Any(seg => seg == "..")) return false;
        var ext = Path.GetExtension(path);
        return extensions.Any(e => e.Equals(ext, StringComparison.OrdinalIgnoreCase));
    }

    public static bool IsKey(string k) =>
        NamedKeys.Contains(k) ||
        FKeyRx.IsMatch(k) ||
        (k.Length == 1 && char.IsAsciiLetterOrDigit(k[0]));

    public static bool IsKeyCombo(string value)
    {
        var parts = value.Split('+', StringSplitOptions.TrimEntries);
        return parts.Length is >= 2 and <= 4 && parts.All(IsKey) && !parts.All(Modifiers.Contains);
    }
}
