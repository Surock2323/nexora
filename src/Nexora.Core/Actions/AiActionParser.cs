using System.Text.Json;

namespace Nexora.Core.Actions;

public sealed record AiParseResult(ActionDefinition? Draft, ValidationResult Validation);

/// <summary>
/// Превращает JSON от DeepSeek в ЧЕРНОВИК действия. Ничего не выполняет.
/// Ожидаемый формат:
/// { "name": "...", "description": "...", "icon": "...", "color": "#RRGGBB",
///   "steps": [ { "op": "OpenApp", "params": { "name": "Steam" }, "delayAfterMs": 2000 } ] }
/// </summary>
public static class AiActionParser
{
    public const int MaxJsonLength = 64 * 1024;

    /// <summary>Операции, которые AI создавать не вправе (произвольный код).</summary>
    public static readonly HashSet<OperationType> ForbiddenForAi = new()
        { OperationType.PowerShell, OperationType.RunScript, OperationType.RunExe };

    private static readonly System.Text.RegularExpressions.Regex AppNameRx =
        new(@"^[\p{L}\p{N} ._+\-]{1,60}$", System.Text.RegularExpressions.RegexOptions.Compiled);

    public static AiParseResult Parse(string raw)
    {
        var v = new ValidationResult();

        if (string.IsNullOrWhiteSpace(raw))
        {
            v.Add(null, "Пустой ответ AI.");
            return new AiParseResult(null, v);
        }
        if (raw.Length > MaxJsonLength)
        {
            v.Add(null, "Ответ AI слишком большой.");
            return new AiParseResult(null, v);
        }

        JsonDocument doc;
        try { doc = JsonDocument.Parse(StripFences(raw)); }
        catch (JsonException)
        {
            v.Add(null, "AI вернул некорректный JSON.");
            return new AiParseResult(null, v);
        }

        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                v.Add(null, "Ожидался JSON-объект.");
                return new AiParseResult(null, v);
            }

            var draft = new ActionDefinition
            {
                Id = Guid.NewGuid(),
                Name = GetString(root, "name") ?? "",
                Description = GetString(root, "description") ?? "",
                Icon = GetString(root, "icon") ?? "bolt",
                ColorHex = GetString(root, "color") ?? "#6020E0",
                IsAiDraft = true
            };

            if (GetString(root, "error") is { Length: > 0 } aiError)
                v.Add(null, "AI: " + aiError);

            if (root.TryGetProperty("steps", out var steps) && steps.ValueKind == JsonValueKind.Array)
            {
                int index = 0;
                foreach (var s in steps.EnumerateArray())
                {
                    ParseStep(s, index, draft, v);
                    index++;
                    if (index >= ActionValidator.MaxSteps + 1) break;
                }
            }
            else
            {
                v.Add(null, "В ответе нет массива steps.");
            }

            var check = ActionValidator.Validate(draft);
            foreach (var e in check.Errors) v.Errors.Add(e);
            v.MaxDanger = check.MaxDanger;

            return new AiParseResult(draft, v);
        }
    }

    private static void ParseStep(JsonElement s, int index, ActionDefinition draft, ValidationResult v)
    {
        if (s.ValueKind != JsonValueKind.Object)
        {
            v.Add(index, "Операция должна быть объектом.");
            return;
        }

        var opName = GetString(s, "op");
        if (opName == null
            || int.TryParse(opName, out _)
            || !Enum.TryParse<OperationType>(opName, true, out var op)
            || !Enum.IsDefined(op))
        {
            v.Add(index, $"Неизвестная операция '{opName}'.");
            return;
        }

        if (ForbiddenForAi.Contains(op))
        {
            v.Add(index, $"AI не может создавать операцию '{op}'. Её может добавить только пользователь.");
            return;
        }

        var step = new ActionStep { Operation = op };

        if (s.TryGetProperty("delayAfterMs", out var d))
        {
            if (d.ValueKind == JsonValueKind.Number && d.TryGetInt32(out var ms)) step.DelayAfterMs = ms;
            else v.Add(index, "delayAfterMs должен быть целым числом.");
        }

        if (s.TryGetProperty("params", out var ps))
        {
            if (ps.ValueKind != JsonValueKind.Object)
            {
                v.Add(index, "params должен быть объектом.");
            }
            else
            {
                foreach (var prop in ps.EnumerateObject())
                {
                    if (prop.Name.Equals("args", StringComparison.OrdinalIgnoreCase))
                    {
                        v.Add(index, "AI не может задавать аргументы запуска ('args').");
                        continue;
                    }
                    var val = ValueToString(prop.Value);
                    if (val == null) v.Add(index, $"Параметр '{prop.Name}' имеет недопустимый тип.");
                    else step.Parameters[prop.Name] = val;
                }
            }
        }

        if (op is OperationType.OpenApp or OperationType.CloseApp or OperationType.RestartApp
            && step.Parameters.TryGetValue("name", out var appName) && !AppNameRx.IsMatch(appName))
        {
            v.Add(index, "Имя приложения может содержать только буквы, цифры, пробел и . _ + -");
            return;
        }

        draft.Steps.Add(step);
    }

    private static string? GetString(JsonElement e, string name) =>
        e.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;

    private static string? ValueToString(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.String => e.GetString(),
        JsonValueKind.Number => e.GetRawText(),
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        _ => null
    };

    private static string StripFences(string s)
    {
        s = s.Trim();
        if (!s.StartsWith("```")) return s;
        int firstNl = s.IndexOf('\n');
        if (firstNl < 0) return s;
        s = s[(firstNl + 1)..];
        int end = s.LastIndexOf("```", StringComparison.Ordinal);
        return (end >= 0 ? s[..end] : s).Trim();
    }
}
