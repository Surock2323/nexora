using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Nexora.Desktop.Services;

namespace Nexora.Desktop.Views;

public partial class HomeView : UserControl
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(3) };
    private bool _refreshing;

    public event Action<string>? NavigateRequested;

    public HomeView()
    {
        InitializeComponent();
        Loaded += (_, _) => { Refresh(); _timer.Start(); };
        Unloaded += (_, _) => _timer.Stop();
        _timer.Tick += (_, _) => Refresh();
    }

    private async void Refresh()
    {
        if (_refreshing) return;
        _refreshing = true;
        try
        {
            var c = AppServices.Connection;
            if (c.IsConnected)
            {
                StatusDot.Fill = (Brush)FindResource("AccentBrush");
                StatusText.Text = c.DeviceName ?? "Телефон подключён";
                DetailText.Text = $"Соединение: {c.Transport ?? "—"}   •   Заряд телефона: " +
                                  (c.BatteryPercent is int p ? p + "%" : "недоступен");
            }
            else
            {
                StatusDot.Fill = (Brush)FindResource("MutedBrush");
                StatusText.Text = "Телефон не подключён";
                DetailText.Text = "Откройте NEXORA на телефоне: ПК найдётся по Wi-Fi или Bluetooth.";
            }

            var recent = AppServices.History.Recent(8)
                .Select(h => $"{h.Time.ToLocalTime():HH:mm}   {h.ActionName}   —   {(h.Success ? "выполнено" : "ошибка: " + h.Message)}")
                .ToList();
            RecentList.ItemsSource = recent;
            EmptyHistory.Visibility = recent.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            var notifs = AppServices.NotificationLog.Recent(3);
            NotifText.Text = notifs.Count == 0
                ? "Новых уведомлений нет."
                : string.Join("\n", notifs.Select(n => $"{n.Time.ToLocalTime():HH:mm}  {n.Title}"));

            var media = await AppServices.Media.GetCurrentAsync();
            MediaTitle.Text = media == null ? "Ничего не играет" : (media.Playing ? "▶ " : "⏸ ") + media.Title;
            MediaArtist.Text = media?.Artist ?? "";

            var st = await Task.Run(() => AppServices.Stats.Read());
            var lines = new List<string> { $"Процессор: {st.CpuPercent}%", $"Память: {st.RamPercent}% из {st.RamTotalMb / 1024} ГБ" };
            lines.AddRange(st.Disks.Select(d => $"Диск {d.Name}: свободно {d.FreeGb} из {d.TotalGb} ГБ"));
            if (st.BatteryPercent is int b) lines.Add($"Батарея: {b}%" + (st.Charging == true ? " (заряжается)" : ""));
            StatsText.Text = string.Join("\n", lines);
        }
        catch { /* обновление главной не должно ронять окно */ }
        finally { _refreshing = false; }
    }

    private void SetupPhone_Click(object sender, RoutedEventArgs e) => NavigateRequested?.Invoke("Devices");
}
