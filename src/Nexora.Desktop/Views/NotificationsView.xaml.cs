using System.Windows;
using System.Windows.Controls;
using Nexora.Desktop.Services;

namespace Nexora.Desktop.Views;

public sealed record NotificationRow(string Title, string Body, string Info);

public partial class NotificationsView : UserControl
{
    private readonly Action _onAdded;

    public NotificationsView()
    {
        InitializeComponent();
        _onAdded = () => Dispatcher.Invoke(Reload);

        foreach (var (key, title) in NotificationCategories.All)
        {
            var cb = new CheckBox
            {
                Content = title,
                Margin = new Thickness(0, 4, 0, 4),
                Foreground = (System.Windows.Media.Brush)FindResource("TextBrush"),
                IsChecked = AppServices.Settings.NotificationEnabled(key)
            };
            var k = key;
            cb.Click += (_, _) => AppServices.Settings.SetNotificationEnabled(k, cb.IsChecked == true);
            CategoriesPanel.Children.Add(cb);
        }

        Loaded += (_, _) => { AppServices.Notifications.Added += _onAdded; Reload(); };
        Unloaded += (_, _) => AppServices.Notifications.Added -= _onAdded;
    }

    private static string CategoryTitle(string key) =>
        NotificationCategories.All.FirstOrDefault(c => c.Key == key).Title ?? key;

    private static string PriorityText(int p) => p switch { >= 2 => "срочно", 1 => "важно", _ => "обычное" };

    private void Reload()
    {
        var rows = AppServices.NotificationLog.Recent(100)
            .Select(n => new NotificationRow(n.Title, n.Body,
                $"{n.Time.ToLocalTime():dd.MM.yyyy HH:mm:ss}  •  {CategoryTitle(n.Category)}  •  {PriorityText(n.Priority)}"))
            .ToList();
        HistoryList.ItemsSource = rows;
        EmptyText.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Test_Click(object sender, RoutedEventArgs e)
    {
        bool phone = AppServices.Host.Sessions.Count > 0;
        AppServices.Notifications.Notify(NotificationCategories.Misc, 0, "Проверка связи", "Тестовое уведомление от NEXORA");
        StatusText.Text = phone ? "✓ Отправлено на телефон." : "Телефон не подключён: уведомление сохранено только в истории.";
    }

    private void Clear_Click(object sender, RoutedEventArgs e)
    {
        AppServices.NotificationLog.Clear();
        Reload();
    }
}
