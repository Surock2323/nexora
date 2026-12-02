using System.Text;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using Nexora.Data;
using Nexora.Desktop.Services;

namespace Nexora.Desktop.Views;

public sealed record JournalRow(string Title, string Info);
public sealed record TopRow(string Name, string Info);

public partial class JournalView : UserControl
{
    private List<HistoryEntry> _all = new();

    public JournalView()
    {
        InitializeComponent();
        Loaded += (_, _) => Reload();
    }

    private void Reload()
    {
        _all = AppServices.History.Recent(1000);

        var top = AppServices.History.Top(10);
        TopList.ItemsSource = top.Select(t => new TopRow(t.Name,
            $"{t.Total} раз" + (t.Failures > 0 ? $"  •  ошибок: {t.Failures}" : ""))).ToList();
        var total = AppServices.History.Count();
        var fails = _all.Count(h => !h.Success);
        SummaryText.Text = total == 0 ? "Пока нет данных." : $"Всего записей: {total}. Ошибок среди последних {_all.Count}: {fails}.";
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        var q = FilterBox.Text.Trim();
        var rows = _all
            .Where(h => q.Length == 0 || h.ActionName.Contains(q, StringComparison.CurrentCultureIgnoreCase)
                                       || h.Message.Contains(q, StringComparison.CurrentCultureIgnoreCase))
            .Take(500)
            .Select(h => new JournalRow(h.ActionName,
                $"{h.Time.ToLocalTime():dd.MM.yyyy HH:mm:ss}  •  " + (h.Success ? "выполнено" : "ошибка: " + h.Message)))
            .ToList();
        HistoryList.ItemsSource = rows;
        EmptyText.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Filter_Changed(object sender, TextChangedEventArgs e)
    {
        if (IsLoaded) ApplyFilter();
    }

    private static string Csv(string s) => "\"" + s.Replace("\"", "\"\"") + "\"";

    private void Export_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog { Filter = "CSV (*.csv)|*.csv", FileName = $"nexora-journal-{DateTime.Now:yyyyMMdd}.csv" };
        if (dlg.ShowDialog() != true) return;
        var sb = new StringBuilder("Время;Действие;Результат;Сообщение\r\n");
        foreach (var h in _all)
            sb.Append(Csv(h.Time.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss"))).Append(';')
              .Append(Csv(h.ActionName)).Append(';')
              .Append(Csv(h.Success ? "успешно" : "ошибка")).Append(';')
              .Append(Csv(h.Message)).Append("\r\n");
        File.WriteAllText(dlg.FileName, sb.ToString(), new UTF8Encoding(true));
    }

    private void Clear_Click(object sender, RoutedEventArgs e)
    {
        var ok = MessageBox.Show("Очистить весь журнал и статистику?", "NEXORA", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (ok != MessageBoxResult.Yes) return;
        AppServices.History.Clear();
        Reload();
    }
}
