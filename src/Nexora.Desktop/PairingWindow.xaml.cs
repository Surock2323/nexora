using System.Windows;

namespace Nexora.Desktop;

public partial class PairingWindow : Window
{
    public PairingWindow(string deviceName, string code)
    {
        InitializeComponent();
        DeviceText.Text = $"Устройство «{deviceName}» хочет управлять этим компьютером.";
        CodeText.Text = code;
    }

    private void Accept_Click(object sender, RoutedEventArgs e) => DialogResult = true;
    private void Reject_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
