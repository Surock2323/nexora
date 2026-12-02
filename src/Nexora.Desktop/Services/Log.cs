using System.Text;

namespace Nexora.Desktop.Services;

/// <summary>Простой файловый журнал приложения (%APPDATA%\Nexora\nexora.log, ротация при 1 МБ).</summary>
public static class Log
{
    private static readonly object Gate = new();

    public static string Dir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Nexora");

    public static string FilePath => Path.Combine(Dir, "nexora.log");

    public static void Write(string message)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(Dir);
                var fi = new FileInfo(FilePath);
                if (fi.Exists && fi.Length > 1_000_000) File.Move(FilePath, FilePath + ".1", true);
                File.AppendAllText(FilePath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}\r\n", Encoding.UTF8);
            }
        }
        catch { /* журнал не должен ронять приложение */ }
    }

    public static string Tail(string path, int maxChars)
    {
        try
        {
            if (!File.Exists(path)) return "(нет файла)";
            var text = File.ReadAllText(path);
            return text.Length <= maxChars ? text : text[^maxChars..];
        }
        catch (Exception ex) { return "(не удалось прочитать: " + ex.Message + ")"; }
    }
}
