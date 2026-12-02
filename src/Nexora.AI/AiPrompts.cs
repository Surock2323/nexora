using System.Text;
using Nexora.Core.Actions;

namespace Nexora.AI;

public static class AiPrompts
{
    /// <summary>Системный промпт строится из белого списка операций, поэтому всегда совпадает с тем, что приложение умеет.</summary>
    public static string BuildSystem()
    {
        var sb = new StringBuilder();
        sb.AppendLine("You are the action planner of NEXORA, an app that controls a Windows PC from a phone.");
        sb.AppendLine("Convert the user's request (any language) into ONE action made of ordered steps.");
        sb.AppendLine("Reply with ONLY a JSON object. No markdown, no comments, no extra text.");
        sb.AppendLine("Format: {\"name\": string (max 60 chars, in the user's language), \"description\": string, " +
                      "\"icon\": one of [" + string.Join(", ", IconCatalog.Icons.Keys) + "], \"color\": \"#RRGGBB\", " +
                      "\"steps\": [{\"op\": string, \"params\": {\"paramName\": \"string value\"}, \"delayAfterMs\": integer 0..60000}]}");
        sb.AppendLine();
        sb.AppendLine("Allowed operations (a param marked with ? is optional; ALL param values must be JSON strings):");
        foreach (var s in OperationCatalog.All.Where(s => !AiActionParser.ForbiddenForAi.Contains(s.Type)))
        {
            sb.Append("- ").Append(s.Type).Append('(')
              .Append(string.Join(", ", s.Params.Select(p => p.Name + (p.Required ? "" : "?") + ": " + Hint(p))))
              .Append(')');
            if (s.Danger != DangerLevel.Safe) sb.Append("  [dangerous: needs user confirmation]");
            sb.AppendLine();
        }
        sb.AppendLine();
        sb.AppendLine("Rules:");
        sb.AppendLine("- Use ONLY the operations listed above. Never invent operations or params. Never pass launch arguments.");
        sb.AppendLine("- After a step that starts a program, set delayAfterMs (3000-8000) so the next step runs after it has loaded.");
        sb.AppendLine("- Steam: OpenApp with name \"Steam\". A Steam game: LaunchSteamGame with its appId (CS2=730, Dota 2=570, GTA V=271590, PUBG=578080).");
        sb.AppendLine("- YouTube Music: OpenUrl with \"https://music.youtube.com\". Spotify: OpenApp with name \"Spotify\". Discord: OpenApp with name \"Discord\".");
        sb.AppendLine("- To start playback after opening a music service, add MediaPlayPause after a delay.");
        sb.AppendLine("- URLs must be complete https URLs.");
        sb.AppendLine("- Do NOT add Shutdown, Restart, Sleep, SignOut or CloseApp unless the user explicitly asks for it.");
        sb.AppendLine("- If the request cannot be done with these operations, return {\"name\":\"\",\"description\":\"\",\"icon\":\"bolt\",\"color\":\"#6020E0\",\"steps\":[],\"error\":\"short explanation in the user's language\"}.");
        sb.AppendLine();
        sb.AppendLine("Example request: \"open Steam, launch CS2 and turn on YouTube Music\"");
        sb.AppendLine("Example answer: {\"name\":\"CS2 и музыка\",\"description\":\"Steam, CS2 и YouTube Music\",\"icon\":\"gamepad\",\"color\":\"#6020E0\",\"steps\":[" +
                      "{\"op\":\"OpenApp\",\"params\":{\"name\":\"Steam\"},\"delayAfterMs\":5000}," +
                      "{\"op\":\"LaunchSteamGame\",\"params\":{\"appId\":\"730\"},\"delayAfterMs\":2000}," +
                      "{\"op\":\"OpenUrl\",\"params\":{\"url\":\"https://music.youtube.com\"},\"delayAfterMs\":6000}," +
                      "{\"op\":\"MediaPlayPause\",\"params\":{},\"delayAfterMs\":0}]}");
        return sb.ToString();
    }

    private static string Hint(ParamSpec p) => p.Kind switch
    {
        ParamKind.Text => "text",
        ParamKind.Url => "https URL",
        ParamKind.UrlList => "https URLs separated by newline",
        ParamKind.ExePath => "full path to .exe",
        ParamKind.ScriptPath => "full path to script",
        ParamKind.Int => $"integer {p.Min}..{p.Max}",
        ParamKind.MouseButton => "left|right|middle",
        ParamKind.Key => "key name (Enter, Esc, Tab, Space, F1-F12, A-Z, 0-9...)",
        ParamKind.KeyCombo => "keys joined by +, e.g. Ctrl+Shift+Esc",
        _ => "value"
    };
}
