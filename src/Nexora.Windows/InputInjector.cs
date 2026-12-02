using System.Runtime.InteropServices;

namespace Nexora.Windows;

/// <summary>Эмуляция мыши и клавиатуры через SendInput. Принимает только заранее проверенные значения.</summary>
public sealed class InputInjector
{
    private const uint INPUT_MOUSE = 0, INPUT_KEYBOARD = 1;
    private const uint KEYEVENTF_EXTENDEDKEY = 0x0001, KEYEVENTF_KEYUP = 0x0002, KEYEVENTF_UNICODE = 0x0004;
    private const uint MOUSEEVENTF_MOVE = 0x0001, LEFTDOWN = 0x0002, LEFTUP = 0x0004, RIGHTDOWN = 0x0008,
        RIGHTUP = 0x0010, MIDDLEDOWN = 0x0020, MIDDLEUP = 0x0040, WHEEL = 0x0800;

    private static readonly Dictionary<string, (ushort Vk, bool Ext)> Keys = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Enter"] = (0x0D, false), ["Esc"] = (0x1B, false), ["Tab"] = (0x09, false), ["Space"] = (0x20, false),
        ["Backspace"] = (0x08, false), ["Delete"] = (0x2E, true),
        ["Up"] = (0x26, true), ["Down"] = (0x28, true), ["Left"] = (0x25, true), ["Right"] = (0x27, true),
        ["Home"] = (0x24, true), ["End"] = (0x23, true), ["PageUp"] = (0x21, true), ["PageDown"] = (0x22, true),
        ["Ctrl"] = (0xA2, false), ["Shift"] = (0xA0, false), ["Alt"] = (0xA4, false), ["Win"] = (0x5B, true),
    };

    private static readonly Dictionary<string, ushort> MediaKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        ["playpause"] = 0xB3, ["next"] = 0xB0, ["prev"] = 0xB1, ["mute"] = 0xAD, ["volup"] = 0xAF, ["voldown"] = 0xAE,
    };

    private static (ushort Vk, bool Ext) Resolve(string key)
    {
        key = key.Trim();
        if (Keys.TryGetValue(key, out var k)) return k;
        if (key.Length >= 2 && (key[0] == 'F' || key[0] == 'f') && int.TryParse(key[1..], out var n) && n is >= 1 and <= 12)
            return ((ushort)(0x70 + n - 1), false);
        if (key.Length == 1 && char.IsAsciiLetterOrDigit(key[0]))
            return ((ushort)char.ToUpperInvariant(key[0]), false);
        throw new ArgumentException($"Неизвестная клавиша: {key}");
    }

    private static void Send(params Native.INPUT[] inputs)
    {
        if (inputs.Length == 0) return;
        uint sent = Native.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Native.INPUT>());
        if (sent != inputs.Length) throw new InvalidOperationException("Windows отклонил ввод (возможно, активно окно с повышенными правами).");
    }

    private static Native.INPUT Mouse(uint flags, int dx = 0, int dy = 0, uint data = 0) => new()
    {
        type = INPUT_MOUSE,
        U = new Native.InputUnion { mi = new Native.MOUSEINPUT { dx = dx, dy = dy, mouseData = data, dwFlags = flags } }
    };

    private static Native.INPUT Key(ushort vk, bool ext, bool up) => new()
    {
        type = INPUT_KEYBOARD,
        U = new Native.InputUnion
        {
            ki = new Native.KEYBDINPUT
            {
                wVk = vk,
                dwFlags = (ext ? KEYEVENTF_EXTENDEDKEY : 0) | (up ? KEYEVENTF_KEYUP : 0)
            }
        }
    };

    private static Native.INPUT Unicode(char c, bool up) => new()
    {
        type = INPUT_KEYBOARD,
        U = new Native.InputUnion
        {
            ki = new Native.KEYBDINPUT { wScan = c, dwFlags = KEYEVENTF_UNICODE | (up ? KEYEVENTF_KEYUP : 0) }
        }
    };

    // ---- мышь ----
    public void MoveBy(int dx, int dy) => Send(Mouse(MOUSEEVENTF_MOVE, dx, dy));
    public void MoveTo(int x, int y) => Native.SetCursorPos(x, y);

    private static (uint Down, uint Up) Buttons(string button) => button.ToLowerInvariant() switch
    {
        "right" => (RIGHTDOWN, RIGHTUP),
        "middle" => (MIDDLEDOWN, MIDDLEUP),
        _ => (LEFTDOWN, LEFTUP)
    };

    public void ButtonDown(string button) => Send(Mouse(Buttons(button).Down));
    public void ButtonUp(string button) => Send(Mouse(Buttons(button).Up));

    public void Click(string button, int count = 1)
    {
        var (down, up) = Buttons(button);
        for (int i = 0; i < Math.Clamp(count, 1, 2); i++)
            Send(Mouse(down), Mouse(up));
    }

    public void Scroll(int amount) => Send(Mouse(WHEEL, 0, 0, unchecked((uint)(amount * 120))));

    // ---- клавиатура ----
    public void KeyPress(string key)
    {
        var (vk, ext) = Resolve(key);
        Send(Key(vk, ext, false), Key(vk, ext, true));
    }

    public void KeyCombo(string combo)
    {
        var keys = combo.Split('+', StringSplitOptions.TrimEntries).Select(Resolve).ToList();
        var inputs = new List<Native.INPUT>();
        foreach (var (vk, ext) in keys) inputs.Add(Key(vk, ext, false));
        for (int i = keys.Count - 1; i >= 0; i--) inputs.Add(Key(keys[i].Vk, keys[i].Ext, true));
        Send(inputs.ToArray());
    }

    public void TypeText(string text)
    {
        var batch = new List<Native.INPUT>();
        foreach (char c in text)
        {
            if (c == '\r') continue;
            if (c == '\n')
            {
                batch.Add(Key(0x0D, false, false));
                batch.Add(Key(0x0D, false, true));
            }
            else
            {
                batch.Add(Unicode(c, false));
                batch.Add(Unicode(c, true));
            }
            if (batch.Count >= 100)
            {
                Send(batch.ToArray());
                batch.Clear();
            }
        }
        Send(batch.ToArray());
    }

    /// <summary>playpause | next | prev | mute | volup | voldown</summary>
    public void MediaKey(string name)
    {
        if (!MediaKeys.TryGetValue(name, out var vk)) throw new ArgumentException("Неизвестная медиа-клавиша.");
        Send(Key(vk, true, false), Key(vk, true, true));
    }
}
