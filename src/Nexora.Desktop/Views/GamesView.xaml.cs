using System.Windows;
using System.Windows.Controls;
using Nexora.Core.Actions;
using Nexora.Desktop.Services;
using Nexora.Windows;

namespace Nexora.Desktop.Views;

public partial class GamesView : UserControl
{
    public GamesView()
    {
        InitializeComponent();
        Loaded += (_, _) => Scan_Click(this, new RoutedEventArgs());
    }

    private async void Scan_Click(object sender, RoutedEventArgs e)
    {
        StatusText.Text = "Ищу игры…";
        var games = await Task.Run(GameScanner.Scan);
        GameList.ItemsSource = games;
        StatusText.Text = games.Count == 0
            ? "Игры не найдены (поддерживаются Steam и Epic Games)."
            : $"Найдено игр: {games.Count}";
    }

    private static ActionDefinition Build(GameInfo g)
    {
        var step = new ActionStep();
        if (g.Launcher == "Steam")
        {
            step.Operation = OperationType.LaunchSteamGame;
            step.Parameters["appId"] = g.Id;
        }
        else
        {
            step.Operation = OperationType.LaunchEpicGame;
            step.Parameters["appName"] = g.Id;
        }
        return new ActionDefinition
        {
            Name = g.Name.Length > 60 ? g.Name[..60] : g.Name,
            Description = "Запуск игры из " + g.Launcher,
            Icon = "gamepad",
            ColorHex = g.Launcher == "Steam" ? "#1C7ED6" : "#2B2BFF",
            Steps = { step }
        };
    }

    private async void Run_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: GameInfo g }) return;
        StatusText.Text = $"Запускаю «{g.Name}»…";
        var r = await AppServices.Executor.RunAsync(Build(g));
        StatusText.Text = (r.Success ? "✓ " : "✗ ") + r.Message;
    }

    private void Create_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: GameInfo g }) return;
        try
        {
            AppServices.Actions.Save(Build(g));
            StatusText.Text = $"✓ Кнопка «{g.Name}» добавлена в библиотеку. Перетащите её в сетку на вкладке «Панели».";
        }
        catch (Exception ex)
        {
            StatusText.Text = "✗ " + ex.Message;
        }
    }
}
