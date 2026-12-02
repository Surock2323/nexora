using System.Diagnostics;

namespace Nexora.Windows;

public sealed record DiskInfo(string Name, long TotalGb, long FreeGb);

public sealed record StatsSnapshot(int CpuPercent, int RamPercent, long RamTotalMb,
    List<DiskInfo> Disks, int? BatteryPercent, bool? Charging, int? TemperatureC = null);

public sealed class SystemStats : IDisposable
{
    private PerformanceCounter? _cpu;

    public SystemStats()
    {
        try
        {
            _cpu = new PerformanceCounter("Processor", "% Processor Time", "_Total");
            _cpu.NextValue();
        }
        catch { _cpu = null; }
    }

    public StatsSnapshot Read()
    {
        int cpu = 0;
        try { cpu = _cpu == null ? 0 : (int)Math.Round(_cpu.NextValue()); } catch { }

        var mem = new Native.MEMORYSTATUSEX { dwLength = (uint)System.Runtime.InteropServices.Marshal.SizeOf<Native.MEMORYSTATUSEX>() };
        int ram = 0;
        long totalMb = 0;
        if (Native.GlobalMemoryStatusEx(ref mem))
        {
            ram = (int)mem.dwMemoryLoad;
            totalMb = (long)(mem.ullTotalPhys / (1024 * 1024));
        }

        var disks = new List<DiskInfo>();
        foreach (var d in DriveInfo.GetDrives())
        {
            try
            {
                if (d.DriveType == DriveType.Fixed && d.IsReady)
                    disks.Add(new DiskInfo(d.Name.TrimEnd('\\'), d.TotalSize / (1L << 30), d.AvailableFreeSpace / (1L << 30)));
            }
            catch { }
        }

        int? battery = null;
        bool? charging = null;
        if (Native.GetSystemPowerStatus(out var ps) && ps.BatteryFlag != 128 && ps.BatteryLifePercent <= 100)
        {
            battery = ps.BatteryLifePercent;
            charging = ps.ACLineStatus == 1;
        }

        return new StatsSnapshot(Math.Clamp(cpu, 0, 100), ram, totalMb, disks, battery, charging, ThermalReader.ReadCelsius());
    }

    public void Dispose() => _cpu?.Dispose();
}
