using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using QRCoder;
using Nexora.Desktop.Services;
using Nexora.Transport;

namespace Nexora.Desktop.Views;

public sealed record DeviceRow(Guid Id, string Name, string Info, bool CanRevoke);
public sealed record SessionRow(Guid Id, string Name, string Info);

public partial class DevicesView : UserControl
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(2) };

    public DevicesView()
    {
        InitializeComponent();
        Loaded += (_, _) => { Reload(); _timer.Start(); };
        Unloaded += (_, _) => _timer.Stop();
        _timer.Tick += (_, _) => Reload();
    }

    private string? _qrFor;

    private static string? BestAddress(IReadOnlyList<string> ips) =>
        ips.FirstOrDefault(a => a.StartsWith("192.168.")) ?? ips.FirstOrDefault(a => a.StartsWith("10."))
        ?? ips.FirstOrDefault(a => a.StartsWith("172.")) ?? ips.FirstOrDefault();

    private void UpdateQr(IReadOnlyList<string> ips)
    {
        var ip = BestAddress(ips);
        if (ip == null) { QrImage.Source = null; QrText.Text = "Нет сети — QR-код недоступен."; _qrFor = null; return; }
        if (ip == _qrFor) return;
        try
        {
            var text = $"nexora://connect?host={ip}&port={LanServer.Port}&name={Uri.EscapeDataString(AppServices.LocalName)}";
            using var gen = new QRCodeGenerator();
            using var data = gen.CreateQrCode(text, QRCodeGenerator.ECCLevel.M);
            var png = new PngByteQRCode(data).GetGraphic(8);
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.StreamSource = new MemoryStream(png);
            bmp.EndInit();
            bmp.Freeze();
            QrImage.Source = bmp;
            QrText.Text = $"{ip}:{LanServer.Port}";
            _qrFor = ip;
        }
        catch (Exception ex)
        {
            QrText.Text = "Не удалось создать QR-код: " + ex.Message;
        }
    }

    private void Reload()
    {
        var ips = LanServer.LocalAddresses();
        PcInfo.Text = $"Имя: {AppServices.LocalName}\nАдреса: {(ips.Count > 0 ? string.Join(", ", ips) : "нет сети")}";
        LanStatus.Text = AppServices.Lan.StartError == null
            ? $"Wi-Fi/LAN: сервер запущен (порт {LanServer.Port}), автопоиск включён"
            : "Wi-Fi/LAN: " + AppServices.Lan.StartError;
        BleStatus.Text = AppServices.Ble.Status;
        UpdateQr(ips);

        var sessions = AppServices.Host.Sessions
            .Select(s => new SessionRow(s.Id, s.PeerName,
                $"{s.TransportName}  •  {s.Endpoint}  •  с {s.ConnectedAt.ToLocalTime():HH:mm:ss}"))
            .ToList();
        SessionList.ItemsSource = sessions;
        NoSessions.Visibility = sessions.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        var rows = AppServices.Devices.GetAll()
            .Select(d => new DeviceRow(d.Id, d.Name,
                $"Добавлено {d.AddedUtc.ToLocalTime():dd.MM.yyyy HH:mm}" + (d.Revoked ? "  •  доверие отозвано" : ""),
                !d.Revoked))
            .ToList();
        DeviceList.ItemsSource = rows;
        EmptyText.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void Disconnect_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: Guid id }) return;
        var s = AppServices.Host.Sessions.FirstOrDefault(x => x.Id == id);
        if (s != null) await s.CloseAsync();
        Reload();
    }

    private async void Revoke_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: Guid id }) return;
        var answer = MessageBox.Show("Отозвать доверие к этому устройству? Оно будет отключено, а для повторного подключения потребуется новое сопряжение.",
            "NEXORA", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes) return;

        var dev = AppServices.Devices.GetAll().FirstOrDefault(d => d.Id == id);
        AppServices.Devices.Revoke(id);
        if (dev != null) await AppServices.Host.DisconnectAsync(dev.PublicKey);
        Reload();
    }
}
