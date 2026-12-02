using System.Windows;
using System.Windows.Threading;
using Nexora.Desktop.Services;

namespace Nexora.Desktop;

/// <summary>Обратный отсчёт перед выключением/перезагрузкой с кнопкой отмены — защита от случайного нажатия.</summary>
public partial class ShutdownCountdownWindow : Window
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private int _left;

    public ShutdownCountdownWindow(string kind, int seconds)
    {
        InitializeComponent();
        _left = seconds;
        TitleText.Text = kind == "restart" ? "Компьютер перезагрузится через" : "Компьютер выключится через";
        UpdateText();
        Loaded += (_, _) =>
        {
            var area = SystemParameters.WorkArea;
            Left = area.Right - Width - 16;
            Top = area.Bottom - Height - 16;
        };
        _timer.Tick += (_, _) =>
        {
            _left--;
            if (_left <= 0)
            {
                _timer.Stop();
                CountText.Text = "Выполняется…";
                CancelButton.IsEnabled = false;
                return;
            }
            UpdateText();
        };
        _timer.Start();
    }

    private void UpdateText() => CountText.Text = $"{_left} с";

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        try { AppServices.Sys.AbortShutdown(); } catch { }
        _timer.Stop();
        Close();
    }
}
