using System.Windows;
using System.Windows.Controls;
using Nexora.Desktop.Services;

namespace Nexora.Desktop.Views;

public sealed record ActionRow(Guid Id, string Name, string Info);

public partial class ActionsView : UserControl
{
    public ActionsView()
    {
        InitializeComponent();
        Loaded += (_, _) => Reload();
    }

    private void Reload()
    {
        var rows = AppServices.Actions.GetAll()
            .Select(a => new ActionRow(a.Id, a.Name, $"Операций: {a.Steps.Count}" +
                (string.IsNullOrWhiteSpace(a.Description) ? "" : "  •  " + a.Description)))
            .ToList();
        ActionList.ItemsSource = rows;
        EmptyText.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: Guid id }) return;
        var answer = MessageBox.Show("Удалить действие из библиотеки?", "NEXORA",
            MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes) return;
        AppServices.Actions.Delete(id);
        Reload();
    }
}
