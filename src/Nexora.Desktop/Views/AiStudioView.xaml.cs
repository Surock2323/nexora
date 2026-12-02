using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Nexora.AI;
using Nexora.Core.Actions;
using Nexora.Desktop.Services;
using ValidationResult = Nexora.Core.Actions.ValidationResult;

namespace Nexora.Desktop.Views;

public sealed record AiHistoryRow(string Prompt, string Info);

public partial class AiStudioView : UserControl
{
    private ActionDefinition? _draft;

    public AiStudioView()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            RefreshKeyStatus();
            RefreshHistory();
        };
        MicButton.Visibility = AppServices.Settings.VoiceEnabled ? Visibility.Visible : Visibility.Collapsed;
    }

    private void RefreshKeyStatus()
    {
        bool has = false;
        try { has = !string.IsNullOrEmpty(AppServices.Secrets.LoadText("deepseek-key")); } catch { }
        KeyStatus.Text = has ? "✓ Ключ сохранён." : "Ключ не задан. Получите его на platform.deepseek.com и вставьте ниже.";
    }

    private void RefreshHistory()
    {
        var rows = AppServices.AiHistory.Recent(15)
            .Select(h => new AiHistoryRow(h.Prompt,
                $"{h.Time.ToLocalTime():dd.MM HH:mm}  •  " + (h.Ok ? "черновик создан" : h.Error ?? "ошибка")))
            .ToList();
        HistoryList.ItemsSource = rows;
        EmptyHistory.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SaveKey_Click(object sender, RoutedEventArgs e)
    {
        var key = KeyBox.Password.Trim();
        if (key.Length < 10) { StatusText.Text = "Похоже, ключ введён неверно."; return; }
        AppServices.Secrets.SaveText("deepseek-key", key);
        KeyBox.Clear();
        RefreshKeyStatus();
        StatusText.Text = "";
    }

    private void DeleteKey_Click(object sender, RoutedEventArgs e)
    {
        AppServices.Secrets.Delete("deepseek-key");
        RefreshKeyStatus();
    }

    private async void Create_Click(object sender, RoutedEventArgs e)
    {
        var prompt = PromptBox.Text.Trim();
        CreateButton.IsEnabled = false;
        StatusText.Text = "AI думает…";
        try
        {
            var r = await AppServices.AI.CreateActionDraftAsync(prompt);
            try { AppServices.AiHistory.Add(prompt, r.Ok, r.RawContent, r.Error); } catch { }
            ShowResult(r);
        }
        finally
        {
            CreateButton.IsEnabled = true;
            RefreshHistory();
        }
    }

    /// <summary>Показывает результат запроса, пришедшего с телефона.</summary>
    public void ShowExternalResult(string prompt, AiResult r)
    {
        PromptBox.Text = prompt;
        ShowResult(r);
        RefreshHistory();
    }

    private void ShowResult(AiResult r)
    {
        var draft = r.Parse?.Draft;
        if (draft == null)
        {
            _draft = null;
            PreviewCard.Visibility = Visibility.Collapsed;
            StatusText.Text = "✗ " + (r.Error ?? "Не удалось создать действие.");
            return;
        }

        _draft = draft;
        var v = r.Parse!.Validation;
        StatusText.Text = r.Ok ? "Готово — проверьте результат ниже." : "✗ " + r.Error;
        PreviewName.Text = string.IsNullOrWhiteSpace(draft.Name) ? "(без названия)" : IconCatalog.Emoji(draft.Icon) + "  " + draft.Name;
        PreviewDesc.Text = draft.Description;
        PreviewSteps.ItemsSource = draft.Steps.Select((s, i) =>
            $"{i + 1}. {OperationLabels.Get(s.Operation)}" +
            (s.Parameters.Count > 0 ? "  —  " + string.Join(", ", s.Parameters.Select(kv => kv.Key + " = " + kv.Value)) : "") +
            (s.DelayAfterMs > 0 ? $"  (пауза {s.DelayAfterMs} мс)" : "")).ToList();

        if (!v.IsValid)
        {
            PreviewIssues.Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0x6B, 0x6B));
            PreviewIssues.Text = "Нужно исправить:\n" + string.Join("\n", v.Errors.Select(x =>
                (x.StepIndex is int i ? $"Шаг {i + 1}: " : "") + x.Message));
        }
        else if (v.RequiresConfirmation)
        {
            PreviewIssues.Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xB3, 0x47));
            PreviewIssues.Text = "⚠ Содержит опасные операции: перед запуском потребуется подтверждение.";
        }
        else
        {
            PreviewIssues.Foreground = (Brush)FindResource("MutedBrush");
            PreviewIssues.Text = "✓ Проверка пройдена.";
        }

        SaveButton.IsEnabled = v.IsValid;
        PreviewCard.Visibility = Visibility.Visible;
    }

    private void OpenEditor_Click(object sender, RoutedEventArgs e)
    {
        if (_draft == null) return;
        var win = new ActionEditorWindow(_draft) { Owner = Window.GetWindow(this) };
        if (win.ShowDialog() == true) OnSaved();
    }

    private void SaveDirect_Click(object sender, RoutedEventArgs e)
    {
        if (_draft == null) return;
        try
        {
            AppServices.Actions.Save(_draft);
            OnSaved();
        }
        catch (Exception ex)
        {
            StatusText.Text = "✗ " + ex.Message;
        }
    }

    private void OnSaved()
    {
        _draft = null;
        PreviewCard.Visibility = Visibility.Collapsed;
        StatusText.Text = "✓ Действие добавлено в библиотеку. Перетащите его в сетку во вкладке «Панели».";
        if (AppServices.Settings.SpeakReplies) VoiceService.Speak("Действие создано");
    }

    private async void Mic_Click(object sender, RoutedEventArgs e)
    {
        MicButton.IsEnabled = false;
        StatusText.Text = "Слушаю… говорите.";
        try
        {
            var text = await VoiceService.ListenOnceAsync(AppServices.Settings.VoiceCulture);
            if (string.IsNullOrWhiteSpace(text)) StatusText.Text = "Ничего не расслышал. Попробуйте ещё раз.";
            else
            {
                PromptBox.Text = text;
                StatusText.Text = "Распознано. Нажмите «Создать действие».";
            }
        }
        catch (Exception ex)
        {
            StatusText.Text = "✗ " + ex.Message;
        }
        finally { MicButton.IsEnabled = true; }
    }

    private void Reuse_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string prompt }) PromptBox.Text = prompt;
    }
}
