using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Management;
using NAudio.CoreAudioApi;

namespace Nexora.Windows;

public sealed class SystemControl
{
    public void Lock() => Native.LockWorkStation();
    public void Sleep() => Native.SetSuspendState(false, true, false);
    public void SignOut() => Native.ExitWindowsEx(0, 0);

    /// <summary>Выключение с задержкой: у пользователя есть время отменить (AbortShutdown).</summary>
    public void Shutdown(int delaySeconds = 10) => RunShutdown($"/s /t {Math.Clamp(delaySeconds, 5, 120)}");
    public void Restart(int delaySeconds = 10) => RunShutdown($"/r /t {Math.Clamp(delaySeconds, 5, 120)}");
    public void AbortShutdown() => RunShutdown("/a");

    private static void RunShutdown(string args) =>
        Process.Start(new ProcessStartInfo("shutdown.exe", args) { CreateNoWindow = true, UseShellExecute = false });

    private static MMDevice Device()
    {
        using var e = new MMDeviceEnumerator();
        return e.GetDefaultAudioEndpoint(DataFlow.Render, NAudio.CoreAudioApi.Role.Multimedia);
    }

    public int GetVolume() => (int)Math.Round(Device().AudioEndpointVolume.MasterVolumeLevelScalar * 100);
    public void SetVolume(int level) => Device().AudioEndpointVolume.MasterVolumeLevelScalar = Math.Clamp(level, 0, 100) / 100f;
    public bool GetMute() => Device().AudioEndpointVolume.Mute;

    public void ToggleMute()
    {
        var v = Device().AudioEndpointVolume;
        v.Mute = !v.Mute;
    }

    /// <summary>Яркость 0–100 или null, если экран не поддерживает программную регулировку (обычно только ноутбуки).</summary>
    public int? GetBrightness()
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(@"root\WMI", "SELECT CurrentBrightness FROM WmiMonitorBrightness");
            foreach (ManagementObject o in searcher.Get())
                return Convert.ToInt32(o["CurrentBrightness"]);
        }
        catch { }
        return null;
    }

    public bool SetBrightness(int level)
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(@"root\WMI", "SELECT * FROM WmiMonitorBrightnessMethods");
            foreach (ManagementObject o in searcher.Get())
            {
                o.InvokeMethod("WmiSetBrightness", new object[] { (uint)1, (byte)Math.Clamp(level, 0, 100) });
                return true;
            }
        }
        catch { }
        return false;
    }

    public string Screenshot()
    {
        int x = Native.GetSystemMetrics(76), y = Native.GetSystemMetrics(77);
        int w = Native.GetSystemMetrics(78), h = Native.GetSystemMetrics(79);
        using var bmp = new Bitmap(w, h);
        using (var g = Graphics.FromImage(bmp)) g.CopyFromScreen(x, y, 0, 0, new Size(w, h));

        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "NEXORA");
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, $"screenshot-{DateTime.Now:yyyyMMdd-HHmmss}.png");
        bmp.Save(path, ImageFormat.Png);
        return path;
    }

    public void OpenExplorer(string? path)
    {
        if (!string.IsNullOrWhiteSpace(path) && Directory.Exists(path))
            Process.Start(new ProcessStartInfo("explorer.exe", "\"" + path + "\"") { UseShellExecute = true });
        else
            Process.Start(new ProcessStartInfo("explorer.exe") { UseShellExecute = true });
    }

    public void OpenTaskManager() => Process.Start(new ProcessStartInfo("taskmgr.exe") { UseShellExecute = true });
}
