using System.Management;

namespace Nexora.Windows;

/// <summary>
/// Температура по ACPI-датчикам Windows (WMI). На части ПК эти данные недоступны или неточны —
/// тогда возвращается null и функция просто не используется.
/// </summary>
public static class ThermalReader
{
    private static readonly object Gate = new();
    private static DateTime _at = DateTime.MinValue;
    private static int? _cached;

    public static int? ReadCelsius()
    {
        lock (Gate)
        {
            if (DateTime.UtcNow - _at < TimeSpan.FromSeconds(5)) return _cached;
            _at = DateTime.UtcNow;
            _cached = Query();
            return _cached;
        }
    }

    private static int? Query()
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(@"root\WMI", "SELECT CurrentTemperature FROM MSAcpi_ThermalZoneTemperature");
            double max = double.MinValue;
            bool any = false;
            foreach (ManagementObject o in searcher.Get())
            {
                var celsius = Convert.ToDouble(o["CurrentTemperature"]) / 10.0 - 273.15; // десятые доли кельвина
                if (celsius is > 0 and < 150)
                {
                    any = true;
                    max = Math.Max(max, celsius);
                }
            }
            return any ? (int)Math.Round(max) : null;
        }
        catch { return null; }
    }
}
