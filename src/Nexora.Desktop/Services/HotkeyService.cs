using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows.Interop;

namespace Nexora.Desktop.Services;

/// <summary>Kind: "action" — запустить действие из библиотеки; "voice" — начать голосовой ввод.</summary>
public sealed record HotkeyBinding(string Combo, Guid? ActionId, string Kind);

/// <summary>Глобальные горячие клавиши Windows (работают, даже когда окно NEXORA свёрнуто).</summary>
public sealed class HotkeyService : IDisposable
{
    private const string Key = "hotkeys";
    private const int WM_HOTKEY = 0x0312;
    private const uint MOD_NOREPEAT = 0x4000;

    [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private HwndSource? _source;
    private readonly Dictionary<int, HotkeyBinding> _registered = new();

    public List<HotkeyBinding> Bindings
    {
        get
        {
            var raw = AppServices.Settings.GetRaw(Key);
            if (raw == null) return new() { new HotkeyBinding("Ctrl+Alt+N", null, "voice") };
            try { return JsonSerializer.Deserialize<List<HotkeyBinding>>(raw) ?? new(); }
            catch { return new(); }
        }
    }

    private static void Save(List<HotkeyBinding> list) =>
        AppServices.Settings.SetRaw(Key, JsonSerializer.Serialize(list));

    public void Start()
    {
        var p = new HwndSourceParameters("NexoraHotkeys")
        {
            Width = 0,
            Height = 0,
            ParentWindow = new IntPtr(-3), // HWND_MESSAGE: окно только для сообщений
            WindowStyle = 0
        };
        _source = new HwndSource(p);
        _source.AddHook(WndProc);
        Reload();
    }

    /// <summary>Перерегистрирует все сочетания. Возвращает те, что занять не удалось.</summary>
    public List<string> Reload()
    {
        var failed = new List<string>();
        if (_source == null) return failed;
        foreach (var id in _registered.Keys) UnregisterHotKey(_source.Handle, id);
        _registered.Clear();

        int nextId = 1;
        foreach (var b in Bindings)
        {
            if (TryParse(b.Combo, out var mods, out var vk) && RegisterHotKey(_source.Handle, nextId, mods | MOD_NOREPEAT, vk))
                _registered[nextId++] = b;
            else
                failed.Add(b.Combo);
        }
        return failed;
    }

    /// <summary>Добавляет сочетание. Возвращает текст ошибки или null.</summary>
    public string? Add(string combo, Guid? actionId, string kind)
    {
        combo = combo.Trim();
        if (!TryParse(combo, out _, out _))
            return "Формат: модификатор + клавиша, например Ctrl+Alt+1 или Ctrl+Shift+F5.";
        var list = Bindings;
        if (list.Any(b => b.Combo.Equals(combo, StringComparison.OrdinalIgnoreCase)))
            return "Это сочетание уже назначено.";
        list.Add(new HotkeyBinding(combo, actionId, kind));
        Save(list);
        var failed = Reload();
        if (failed.Contains(combo, StringComparer.OrdinalIgnoreCase))
        {
            list.RemoveAll(b => b.Combo.Equals(combo, StringComparison.OrdinalIgnoreCase));
            Save(list);
            Reload();
            return "Сочетание занято другим приложением или Windows.";
        }
        return null;
    }

    public void Remove(string combo)
    {
        var list = Bindings;
        list.RemoveAll(b => b.Combo.Equals(combo, StringComparison.OrdinalIgnoreCase));
        Save(list);
        Reload();
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY && _registered.TryGetValue(wParam.ToInt32(), out var b))
        {
            handled = true;
            Fire(b);
        }
        return IntPtr.Zero;
    }

    private static void Fire(HotkeyBinding b)
    {
        if (b.Kind == "voice")
        {
            _ = AppServices.Voice.ListenOnceAndHandleAsync();
            return;
        }
        if (b.ActionId is Guid id)
        {
            var action = AppServices.Actions.Get(id);
            if (action != null) _ = Task.Run(() => AppServices.Executor.RunAsync(action));
        }
    }

    public static bool TryParse(string combo, out uint mods, out uint vk)
    {
        mods = 0;
        vk = 0;
        var parts = combo.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2) return false;
        bool haveKey = false;
        foreach (var part in parts)
        {
            switch (part.ToLowerInvariant())
            {
                case "ctrl": mods |= 2; continue;
                case "alt": mods |= 1; continue;
                case "shift": mods |= 4; continue;
                case "win": mods |= 8; continue;
            }
            if (haveKey) return false;
            var k = KeyCode(part);
            if (k == 0) return false;
            vk = k;
            haveKey = true;
        }
        return haveKey && mods != 0;
    }

    private static uint KeyCode(string key)
    {
        if (key.Length == 1 && char.IsAsciiLetterOrDigit(key[0])) return char.ToUpperInvariant(key[0]);
        if (key.Length is 2 or 3 && (key[0] == 'F' || key[0] == 'f') && int.TryParse(key[1..], out var n) && n is >= 1 and <= 12)
            return (uint)(0x70 + n - 1);
        return key.ToLowerInvariant() switch
        {
            "space" => 0x20, "enter" => 0x0D, "esc" => 0x1B, "tab" => 0x09,
            "up" => 0x26, "down" => 0x28, "left" => 0x25, "right" => 0x27,
            "home" => 0x24, "end" => 0x23, "pageup" => 0x21, "pagedown" => 0x22, "delete" => 0x2E,
            _ => 0u
        };
    }

    public void Dispose()
    {
        if (_source != null)
        {
            foreach (var id in _registered.Keys) UnregisterHotKey(_source.Handle, id);
            _source.Dispose();
        }
    }
}
