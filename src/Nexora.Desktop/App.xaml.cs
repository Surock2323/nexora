using System.Windows;
using System.Windows.Threading;
using Nexora.Desktop.Services;

namespace Nexora.Desktop;

public partial class App : Application
{
    private static void LogCrash(Exception? ex)
    {
        try
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Nexora");
            Directory.CreateDirectory(dir);
            File.AppendAllText(Path.Combine(dir, "crash.log"),
                $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {ex}\r\n\r\n");
        }
        catch { /* логирование не должно падать */ }
    }

    private static async Task StartNetworkSafe()
    {
        try { await AppServices.StartNetworkAsync(); }
        catch (Exception ex) { LogCrash(ex); }
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException += (_, ev) =>
        {
            LogCrash(ev.Exception);
            MessageBox.Show("Ошибка NEXORA:\n\n" + ev.Exception, "NEXORA", MessageBoxButton.OK, MessageBoxImage.Error);
            ev.Handled = true;
            Shutdown();
        };
        AppDomain.CurrentDomain.UnhandledException += (_, ev) => LogCrash(ev.ExceptionObject as Exception);

        try
        {
            AppServices.Init();
        }
        catch (Exception ex)
        {
            LogCrash(ex);
            MessageBox.Show("Не удалось запустить NEXORA:\n\n" + ex, "NEXORA",
                MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown();
            return;
        }

        ThemeService.Apply(AppServices.Settings.Theme, AppServices.Settings.PanelOpacity);

        var splash = new SplashWindow();
        splash.Show();

        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2600) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            var main = new MainWindow();
            main.Closed += (_, _) => Shutdown();
            MainWindow = main;
            main.Show();
            splash.Close();
            try { AppServices.Hotkeys.Start(); AppServices.Voice.ApplyMicMode(); } catch (Exception ex) { LogCrash(ex); }
            Log.Write("NEXORA запущена");
            _ = StartNetworkSafe();
        };
        timer.Start();
    }
}
