using System.Windows;
using Nexora.Core.Actions;
using Nexora.Transport;

namespace Nexora.Desktop.Services;

public static class Dialogs
{
    public static Task<bool> ConfirmActionAsync(ActionDefinition a, DangerLevel level)
    {
        if (level == DangerLevel.Confirm && !AppServices.Settings.ConfirmDangerous)
            return Task.FromResult(true);

        return Application.Current.Dispatcher.InvokeAsync(() =>
        {
            var dangerous = a.Steps
                .Where(s => OperationCatalog.Get(s.Operation).Danger != DangerLevel.Safe)
                .Select(s => "• " + OperationLabels.Get(s.Operation))
                .Distinct();
            var text = $"Выполнить действие «{a.Name}»?\n\nОпасные операции:\n{string.Join("\n", dangerous)}";
            if (level == DangerLevel.Critical)
                text += "\n\nЭто системное действие. Подтверждайте, только если запускали его сами.";
            var r = MessageBox.Show(text, "NEXORA — подтверждение", MessageBoxButton.YesNo,
                level == DangerLevel.Critical ? MessageBoxImage.Warning : MessageBoxImage.Question,
                MessageBoxResult.No);
            return r == MessageBoxResult.Yes;
        }).Task;
    }

    public static Task<bool> ConfirmPairingAsync(PairingRequest request) =>
        Application.Current.Dispatcher.InvokeAsync(() =>
        {
            var w = new PairingWindow(request.DeviceName, request.Code);
            return w.ShowDialog() == true;
        }).Task;
}
