using System.Windows;
using System.Windows.Controls;
using Nexora.Desktop.Services;
using Nexora.Desktop.Views;

namespace Nexora.Desktop;

public partial class MainWindow : Window
{
    private readonly Dictionary<string, Func<UserControl>> _views;

    public MainWindow()
    {
        InitializeComponent();
        Opacity = AppServices.Settings.WindowOpacity;

        _views = new Dictionary<string, Func<UserControl>>
        {
            ["Home"] = () => { var h = new HomeView(); h.NavigateRequested += Navigate; return h; },
            ["Devices"] = () => new DevicesView(),
            ["Actions"] = () => new ActionsView(),
            ["Panels"] = () => new PanelsView(),
            ["AI"] = () => new AiStudioView(),
            ["Notifications"] = () => new NotificationsView(),
            ["Store"] = () => new StoreView(),
            ["Games"] = () => new GamesView(),
            ["Journal"] = () => new JournalView(),
            ["Settings"] = () => new SettingsView(),
        };

        AppServices.Connection.Changed += () => Dispatcher.Invoke(UpdateConnection);
        AppServices.Router.AiDraftReceived += (prompt, result) => Dispatcher.Invoke(() =>
        {
            Navigate("AI");
            (Host.Content as AiStudioView)?.ShowExternalResult(prompt, result);
        });

        AppServices.Executor.ShutdownScheduled += (kind, seconds) =>
            Dispatcher.Invoke(() => new ShutdownCountdownWindow(kind, seconds).Show());
        AppServices.Voice.NavigateRequested += key => Dispatcher.Invoke(() =>
        {
            Show();
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Navigate(key);
        });

        UpdateConnection();
        Navigate("Home");
    }

    private void Nav_Click(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { Tag: string key }) Navigate(key);
    }

    public void Navigate(string key)
    {
        foreach (var rb in Nav.Children.OfType<RadioButton>())
            rb.IsChecked = (string?)rb.Tag == key;
        if (_views.TryGetValue(key, out var factory))
            Host.Content = factory();
    }

    private void UpdateConnection()
    {
        var c = AppServices.Connection;
        ConnText.Text = c.IsConnected ? (c.DeviceName ?? "Телефон подключён") : "Телефон не подключён";
        ConnDot.Fill = c.IsConnected
            ? (System.Windows.Media.Brush)FindResource("AccentBrush")
            : (System.Windows.Media.Brush)FindResource("MutedBrush");
    }
}
