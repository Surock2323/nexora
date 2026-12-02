using System.Text.Json;
using System.Threading;
using System.Windows;
using Nexora.AI;
using Nexora.Core.Actions;
using Nexora.Core.Panels;
using Nexora.Core.Protocol;
using Nexora.Transport;

namespace Nexora.Desktop.Services;

/// <summary>
/// Принимает сообщения телефона. Телефон может запускать ТОЛЬКО сохранённые действия по id и
/// подавать простые команды ввода; всё проверяется по белому списку.
/// </summary>
public sealed class CommandRouter
{
    private readonly Dictionary<Guid, DateTime> _lastRun = new();
    private readonly Queue<Guid> _seenIds = new();
    private readonly HashSet<Guid> _seenSet = new();
    private readonly object _lock = new();
    private Timer? _statsTimer;
    private int _mediaPending;
    private volatile bool _dragging;
    private int _dropped;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, (Limiter Input, Limiter Cmd)> _limits = new();

    /// <summary>Не более N событий в секунду: защита от флуда командами с телефона.</summary>
    private sealed class Limiter
    {
        private readonly int _max;
        private readonly Queue<long> _times = new();
        public Limiter(int max) => _max = max;

        public bool Allow()
        {
            var now = Environment.TickCount64;
            lock (_times)
            {
                while (_times.Count > 0 && now - _times.Peek() > 1000) _times.Dequeue();
                if (_times.Count >= _max) return false;
                _times.Enqueue(now);
                return true;
            }
        }
    }

    private bool Allow(PeerSession s, MessageType type)
    {
        var (input, cmd) = _limits.GetOrAdd(s.Id, _ => (new Limiter(150), new Limiter(8)));
        bool ok = type switch
        {
            MessageType.TouchMove or MessageType.TouchScroll or MessageType.TouchClick or MessageType.TouchDrag
                or MessageType.KeyEvent or MessageType.TextInput => input.Allow(),
            MessageType.ActionRun or MessageType.MediaCommand or MessageType.AiRequest or MessageType.VoiceCommand => cmd.Allow(),
            _ => true
        };
        if (!ok && Interlocked.Increment(ref _dropped) > 2000)
        {
            Interlocked.Exchange(ref _dropped, 0);
            Log.Write($"Телефон {s.PeerName} отключён: слишком много команд.");
            _ = s.CloseAsync();
        }
        return ok;
    }

    public void RaiseAiDraft(string prompt, AiResult result) => AiDraftReceived?.Invoke(prompt, result);

    public CommandRouter()
    {
        var host = AppServices.Host;
        host.MessageReceived += OnMessage;
        host.SessionConnected += OnConnected;
        host.SessionClosed += OnClosed;
        host.Log += _ => { };
        AppServices.Media.Changed += OnMediaChanged;
    }

    /// <summary>Запрос на создание действия от телефона: (текст запроса, результат). Вызывается не в UI-потоке.</summary>
    public event Action<string, AiResult>? AiDraftReceived;

    public void StartBackground()
    {
        _statsTimer = new Timer(_ => SendStats(), null, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5));
    }

    // ---------- подключение ----------
    private void OnConnected(PeerSession s)
    {
        AppServices.Connection.Set(true, s.PeerName, s.TransportName);
        PlaySound(true);
        _ = SendPanelsAsync(s);
        _ = SendMediaAsync(s);
        _ = SendStatsAsync(s);
    }

    private void OnClosed(PeerSession s)
    {
        if (_dragging) { try { AppServices.Input.ButtonUp("left"); } catch { } _dragging = false; }
        var remaining = AppServices.Host.Sessions.FirstOrDefault(x => !x.IsClosed && x != s);
        if (remaining != null) AppServices.Connection.Set(true, remaining.PeerName, remaining.TransportName);
        else AppServices.Connection.Set(false, null, null);
        PlaySound(false);
        AppServices.Notifications.Notify(NotificationCategories.Connection, 1, "Телефон отключился", s.PeerName);
    }

    private static void PlaySound(bool connected)
    {
        if (!AppServices.Settings.SoundsEnabled) return;
        try
        {
            var custom = connected ? AppServices.Settings.ConnectSound : AppServices.Settings.DisconnectSound;
            if (!string.IsNullOrWhiteSpace(custom) && File.Exists(custom) && custom.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
                new System.Media.SoundPlayer(custom).Play();
            else if (connected) System.Media.SystemSounds.Asterisk.Play();
            else System.Media.SystemSounds.Exclamation.Play();
        }
        catch { }
    }

    // ---------- входящие сообщения ----------
    private static int Int(JsonElement p, string name, int def = 0) =>
        p.ValueKind == JsonValueKind.Object && p.TryGetProperty(name, out var v)
        && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) ? i : def;

    private static string? Str(JsonElement p, string name) =>
        p.ValueKind == JsonValueKind.Object && p.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString() : null;

    private bool FirstTime(Guid id)
    {
        lock (_lock)
        {
            if (!_seenSet.Add(id)) return false;
            _seenIds.Enqueue(id);
            while (_seenIds.Count > 500) _seenSet.Remove(_seenIds.Dequeue());
            return true;
        }
    }

    private void OnMessage(PeerSession s, Envelope e)
    {
        try
        {
            if (!Allow(s, e.Type)) return;
            var p = e.Payload;
            var input = AppServices.Input;
            switch (e.Type)
            {
                case MessageType.Hello:
                    if (Int(p, "battery", -1) is >= 0 and <= 100 and var b)
                    {
                        AppServices.Connection.BatteryPercent = b;
                        AppServices.Connection.RaiseChanged();
                    }
                    break;

                case MessageType.TouchMove:
                    input.MoveBy(Math.Clamp(Int(p, "dx"), -400, 400), Math.Clamp(Int(p, "dy"), -400, 400));
                    break;

                case MessageType.TouchClick:
                {
                    var button = Str(p, "button")?.ToLowerInvariant();
                    if (button is "left" or "right" or "middle") input.Click(button, Math.Clamp(Int(p, "count", 1), 1, 2));
                    break;
                }

                case MessageType.TouchScroll:
                    input.Scroll(Math.Clamp(Int(p, "amount"), -100, 100));
                    break;

                case MessageType.TouchDrag:
                    if (Str(p, "state") == "start") { input.ButtonDown("left"); _dragging = true; }
                    else if (Str(p, "state") == "end") { input.ButtonUp("left"); _dragging = false; }
                    break;

                case MessageType.KeyEvent:
                {
                    var key = Str(p, "key");
                    var combo = Str(p, "keys");
                    if (key != null && ActionValidator.IsKey(key)) input.KeyPress(key);
                    else if (combo != null && ActionValidator.IsKeyCombo(combo)) input.KeyCombo(combo);
                    break;
                }

                case MessageType.TextInput:
                {
                    var text = Str(p, "text");
                    if (!string.IsNullOrEmpty(text) && text.Length <= 1000 && FirstTime(e.Id)) input.TypeText(text);
                    break;
                }

                case MessageType.MediaCommand:
                    _ = HandleMediaCommandAsync(p);
                    break;

                case MessageType.ActionRun:
                    if (Guid.TryParse(Str(p, "actionId"), out var actionId) && FirstTime(e.Id))
                        _ = RunActionAsync(s, actionId);
                    break;

                case MessageType.VoiceCommand:
                    _ = HandleVoiceCommandAsync(s, Str(p, "text") ?? "");
                    break;

                case MessageType.AiRequest:
                    _ = HandleAiRequestAsync(s, Str(p, "text") ?? "");
                    break;
            }
        }
        catch { /* некорректная команда не должна ронять приложение */ }
    }

    private async Task HandleMediaCommandAsync(JsonElement p)
    {
        var cmd = Str(p, "cmd");
        var media = AppServices.Media;
        var input = AppServices.Input;
        var sys = AppServices.Sys;
        try
        {
            switch (cmd)
            {
                case "playpause": if (!await media.TogglePlayPauseAsync()) input.MediaKey("playpause"); break;
                case "next": if (!await media.NextAsync()) input.MediaKey("next"); break;
                case "prev": if (!await media.PreviousAsync()) input.MediaKey("prev"); break;
                case "volume": sys.SetVolume(Int(p, "level", sys.GetVolume())); break;
                case "mute": sys.ToggleMute(); break;
                case "brightness": sys.SetBrightness(Int(p, "level", 50)); break;
            }
        }
        catch { }
        await SendMediaAsync(null);
    }

    private async Task RunActionAsync(PeerSession s, Guid id)
    {
        lock (_lock)
        {
            if (_lastRun.TryGetValue(id, out var t) && DateTime.UtcNow - t < TimeSpan.FromMilliseconds(700)) return;
            _lastRun[id] = DateTime.UtcNow;
        }

        var action = AppServices.Actions.Get(id);
        if (action == null)
        {
            await SafeSend(s, MessageType.ActionResult, new { actionId = id, success = false, message = "Действие не найдено на ПК." });
            return;
        }

        var result = await AppServices.Executor.RunAsync(action);
        await SafeSend(s, MessageType.ActionResult, new { actionId = id, success = result.Success, message = result.Message });
        if (!result.Success)
            AppServices.Notifications.Notify(NotificationCategories.Action, 1, "Действие не выполнено: " + action.Name, result.Message);
    }

    private async Task HandleVoiceCommandAsync(PeerSession s, string text)
    {
        var phrase = VoiceCommands.StripWakeWord(text) ?? text;
        var action = VoiceCommands.Parse(phrase);
        if (action == null)
        {
            await SafeSend(s, MessageType.VoiceResult, new
            {
                ok = false,
                message = "Команда не распознана. Скажите, например: «громкость 40», «пауза», «следующий трек», «открой Discord» — или создайте кнопку через AI."
            });
            return;
        }
        var res = await AppServices.Executor.RunAsync(action);
        await SafeSend(s, MessageType.VoiceResult, new { ok = res.Success, message = res.Success ? "Выполнено: " + action.Name : res.Message });
    }

    private async Task HandleAiRequestAsync(PeerSession s, string text)
    {
        var result = await AppServices.AI.CreateActionDraftAsync(text);
        try { AppServices.AiHistory.Add(text, result.Ok, result.RawContent, result.Error); } catch { }
        await SafeSend(s, MessageType.AiResult, new
        {
            ok = result.Ok,
            message = result.Ok
                ? "Черновик создан. Проверьте его на компьютере и сохраните."
                : (result.Error ?? "Не удалось создать действие.")
        });
        try { AiDraftReceived?.Invoke(text, result); } catch { }
    }

    private static async Task SafeSend(PeerSession s, MessageType type, object payload)
    {
        try { await s.SendAsync(type, payload); } catch { }
    }

    // ---------- отправка данных на телефон ----------
    public async Task SendPanelsAsync(PeerSession? only = null)
    {
        var map = AppServices.Actions.GetAll().ToDictionary(a => a.Id);
        var confirm = map.ToDictionary(kv => kv.Key,
            kv => ActionValidator.Validate(kv.Value).MaxDanger >= DangerLevel.Confirm);

        var panels = AppServices.Panels.GetAll().Select(p => new
        {
            id = p.Id,
            name = p.Name,
            layout = p.Layout.ToString(),
            columns = GridLayoutInfo.Columns(p.Layout),
            rows = GridLayoutInfo.Rows(p.Layout),
            pages = p.Pages.Select(pg => new
            {
                title = pg.Title,
                cells = pg.Cells
                    .Where(c => c.ActionId is Guid id && map.ContainsKey(id))
                    .Select(c =>
                    {
                        var a = map[c.ActionId!.Value];
                        return new
                        {
                            index = c.Index,
                            actionId = a.Id,
                            label = string.IsNullOrWhiteSpace(c.LabelOverride) ? a.Name : c.LabelOverride,
                            icon = string.IsNullOrWhiteSpace(c.IconOverride) ? a.Icon : c.IconOverride,
                            color = string.IsNullOrWhiteSpace(c.ColorOverride) ? a.ColorHex : c.ColorOverride,
                            confirm = confirm[a.Id]
                        };
                    }).ToList()
            }).ToList()
        }).ToList();

        if (only != null) await SafeSend(only, MessageType.PanelSync, new { panels });
        else await AppServices.Host.BroadcastAsync(MessageType.PanelSync, new { panels });
    }

    public Task SendPanelSwitchAsync(Guid panelId) =>
        AppServices.Host.BroadcastAsync(MessageType.PanelSwitch, new { panelId });

    private async void OnMediaChanged()
    {
        if (Interlocked.Exchange(ref _mediaPending, 1) == 1) return;
        await Task.Delay(400); // объединяем частые события
        Interlocked.Exchange(ref _mediaPending, 0);
        await SendMediaAsync(null);
    }

    public async Task SendMediaAsync(PeerSession? only)
    {
        if (AppServices.Host.Sessions.Count == 0) return;
        var info = await AppServices.Media.GetCurrentAsync();
        int volume = 0; bool muted = false; int? brightness = null;
        try { volume = AppServices.Sys.GetVolume(); muted = AppServices.Sys.GetMute(); } catch { }
        try { brightness = AppServices.Sys.GetBrightness(); } catch { }
        var payload = new
        {
            available = info != null,
            title = info?.Title ?? "",
            artist = info?.Artist ?? "",
            app = info?.App ?? "",
            playing = info?.Playing ?? false,
            cover = info?.CoverBase64,
            volume,
            muted,
            brightness
        };
        if (only != null) await SafeSend(only, MessageType.MediaState, payload);
        else await AppServices.Host.BroadcastAsync(MessageType.MediaState, payload);
    }

    private void SendStats() => _ = SendStatsAsync(null);

    public async Task SendStatsAsync(PeerSession? only)
    {
        if (AppServices.Host.Sessions.Count == 0) return;
        var st = AppServices.Stats.Read();
        var payload = new
        {
            cpu = st.CpuPercent,
            ram = st.RamPercent,
            ramTotalMb = st.RamTotalMb,
            disks = st.Disks.Select(d => new { name = d.Name, totalGb = d.TotalGb, freeGb = d.FreeGb }),
            battery = st.BatteryPercent,
            charging = st.Charging,
            temp = st.TemperatureC
        };
        if (only != null) await SafeSend(only, MessageType.SystemStats, payload);
        else await AppServices.Host.BroadcastAsync(MessageType.SystemStats, payload);
    }
}
