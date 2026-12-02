using System.Diagnostics;

namespace Nexora.Windows;

public static class ForegroundWatcher
{
    /// <summary>Имя процесса активного окна (без .exe) или null.</summary>
    public static string? GetProcessName()
    {
        var h = Native.GetForegroundWindow();
        if (h == IntPtr.Zero) return null;
        Native.GetWindowThreadProcessId(h, out var pid);
        if (pid == 0) return null;
        try { return Process.GetProcessById((int)pid).ProcessName; }
        catch { return null; }
    }
}
