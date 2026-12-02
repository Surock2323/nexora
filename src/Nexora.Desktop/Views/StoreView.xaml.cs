using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Nexora.Core.Store;
using Nexora.Desktop.Services;

namespace Nexora.Desktop.Views;

public sealed record PkgRow(string Name, string Id, string Info, string ButtonText, Visibility ButtonVisibility);

public partial class StoreView : UserControl
{
    private string _tab = "search";
    private List<WingetPackage> _packages = new();
    private bool _busy;

    public StoreView()
    {
        InitializeComponent();
        Loaded += async (_, _) =>
        {
            if (!await AppServices.Winget.IsAvailableAsync())
                StatusText.Text = "winget не найден. Установите «Установщик приложений» из Microsoft Store.";
        };
    }

    private async void Tab_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton { Tag: string tab }) return;
        _tab = tab;
        SearchBar.Visibility = tab == "search" ? Visibility.Visible : Visibility.Collapsed;
        ResultList.ItemsSource = null;
        StatusText.Text = "";
        if (tab == "installed") await LoadAsync("Загружаю список установленных…", () => AppServices.Winget.ListInstalledAsync());
        else if (tab == "updates") await LoadAsync("Проверяю обновления…", () => AppServices.Winget.UpgradesAsync());
        else if (tab == "history") ShowHistory();
    }

    private void QueryBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) Search_Click(sender, e);
    }

    private async void Search_Click(object sender, RoutedEventArgs e)
    {
        var q = QueryBox.Text.Trim();
        if (q.Length < 2) { StatusText.Text = "Введите минимум 2 символа."; return; }
        await LoadAsync("Ищу в каталоге winget…", () => AppServices.Winget.SearchAsync(q));
    }

    private async void Category_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag })
            await LoadAsync("Ищу в каталоге winget…", () => AppServices.Winget.SearchByTagAsync(tag));
    }

    private async Task LoadAsync(string message, Func<Task<List<WingetPackage>>> loader)
    {
        if (_busy) return;
        _busy = true;
        StatusText.Text = message;
        try
        {
            _packages = await loader();
            Render();
            StatusText.Text = _packages.Count == 0 ? "Ничего не найдено." : $"Найдено: {_packages.Count}";
        }
        catch (Exception ex)
        {
            StatusText.Text = "✗ " + ex.Message;
        }
        finally { _busy = false; }
    }

    private void Render()
    {
        string button = _tab switch { "installed" => "Удалить", "updates" => "Обновить", _ => "Установить" };
        ResultList.ItemsSource = _packages.Select(p => new PkgRow(
            p.Name, p.Id,
            p.Id + "  •  " + p.Version + (p.Available.Length > 0 ? "  →  " + p.Available : ""),
            button, Visibility.Visible)).ToList();
    }

    private void ShowHistory()
    {
        var rows = AppServices.History.Recent(200)
            .Where(h => h.ActionName.StartsWith("Установка:") || h.ActionName.StartsWith("Удаление:") || h.ActionName.StartsWith("Обновление:"))
            .Select(h => new PkgRow(h.ActionName, "",
                $"{h.Time.ToLocalTime():dd.MM.yyyy HH:mm}  •  " + (h.Success ? "успешно" : "ошибка"), "", Visibility.Collapsed))
            .ToList();
        ResultList.ItemsSource = rows;
        StatusText.Text = rows.Count == 0 ? "История установок пуста." : "";
    }

    private async void Item_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || sender is not Button { Tag: string id }) return;
        var pkg = _packages.FirstOrDefault(p => p.Id == id);
        if (pkg == null) return;

        string verb = _tab switch { "installed" => "Удалить", "updates" => "Обновить", _ => "Установить" };
        var ask = MessageBox.Show($"{verb} «{pkg.Name}»?\n\n{pkg.Id}", "NEXORA", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (ask != MessageBoxResult.Yes) return;

        _busy = true;
        StatusText.Text = $"{verb}… это может занять несколько минут.";
        try
        {
            (int Code, string Output) r = _tab switch
            {
                "installed" => await AppServices.Winget.UninstallAsync(id),
                "updates" => await AppServices.Winget.UpgradeAsync(id),
                _ => await AppServices.Winget.InstallAsync(id)
            };
            string prefix = _tab switch { "installed" => "Удаление: ", "updates" => "Обновление: ", _ => "Установка: " };
            bool ok = r.Code == 0;
            AppServices.History.Add(prefix + pkg.Name, ok, ok ? "" : $"код {r.Code}");
            StatusText.Text = ok ? $"✓ {pkg.Name}: готово." : $"✗ {pkg.Name}: winget вернул код {r.Code}.";
            AppServices.Notifications.Notify(NotificationCategories.Misc, 0,
                ok ? $"{prefix.TrimEnd(' ', ':')} завершено" : $"{prefix.TrimEnd(' ', ':')}: ошибка", pkg.Name);
        }
        catch (Exception ex)
        {
            StatusText.Text = "✗ " + ex.Message;
        }
        finally { _busy = false; }
    }
}
