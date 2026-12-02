using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using Nexora.Desktop.Services;

namespace Nexora.Desktop.Views;

public sealed record ScriptRow(string FilePath);
public sealed record HotkeyRow(string Combo, string Target);

public partial class SettingsView : UserControl
{
    private bool _ready;

    public SettingsView()
    {
        InitializeComponent();
        var s = AppServices.Settings;

        DarkRadio.IsChecked = s.Theme == "dark";
        LightRadio.IsChecked = s.Theme == "light";
        WindowSlider.Value = s.WindowOpacity;
        PanelSlider.Value = s.PanelOpacity;
        WindowValue.Text = $"{(int)Math.Round(WindowSlider.Value * 100)}%";
        PanelValue.Text = $"{(int)Math.Round(PanelSlider.Value * 100)}%";
        SoundsCheck.IsChecked = s.SoundsEnabled;
        ConfirmCheck.IsChecked = s.ConfirmDangerous;
        VoiceCheck.IsChecked = s.VoiceEnabled;
        SpeakCheck.IsChecked = s.SpeakReplies;
        MicOff.IsChecked = s.MicMode == "off";
        MicPtt.IsChecked = s.MicMode == "ptt";
        MicAlways.IsChecked = s.MicMode == "always";
        LogPathText.Text = "Журнал: " + Log.FilePath;
        VersionText.Text = "Установленная версия: " + UpdateService.Current;
        UpdateUrlBox.Text = s.UpdateUrl;

        BuildAccents();
        BuildCultures();
        RefreshSounds();
        RefreshScripts();
        RefreshHotkeys();
        HotkeyActions.ItemsSource = AppServices.Actions.GetAll()
            .Select(a => new ActionItem(a.Id, IconCatalog_Emoji(a.Icon) + "  " + a.Name)).ToList();
        _ready = true;
    }

    private static string IconCatalog_Emoji(string key) => Nexora.Core.Actions.IconCatalog.Emoji(key);

    // ---------- внешний вид ----------
    private void BuildAccents()
    {
        foreach (var (key, (name, a, b)) in ThemeService.Accents)
        {
            var rb = new RadioButton
            {
                GroupName = "Accent",
                Margin = new Thickness(0, 0, 12, 6),
                Foreground = (Brush)FindResource("TextBrush"),
                IsChecked = key == AppServices.Settings.Accent,
                Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Children =
                    {
                        new Border
                        {
                            Width = 22, Height = 22, CornerRadius = new CornerRadius(11), Margin = new Thickness(0, 0, 6, 0),
                            Background = new LinearGradientBrush((Color)ColorConverter.ConvertFromString(a),
                                (Color)ColorConverter.ConvertFromString(b), 135)
                        },
                        new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center }
                    }
                }
            };
            var k = key;
            rb.Checked += (_, _) =>
            {
                if (!_ready) return;
                AppServices.Settings.Accent = k;
                ThemeService.Apply(AppServices.Settings.Theme, AppServices.Settings.PanelOpacity);
            };
            AccentPanel.Children.Add(rb);
        }
    }

    private void Theme_Checked(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        AppServices.Settings.Theme = LightRadio.IsChecked == true ? "light" : "dark";
        ThemeService.Apply(AppServices.Settings.Theme, AppServices.Settings.PanelOpacity);
    }

    private void WindowSlider_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_ready) return;
        AppServices.Settings.WindowOpacity = e.NewValue;
        WindowValue.Text = $"{(int)Math.Round(e.NewValue * 100)}%";
        if (Window.GetWindow(this) is Window w) w.Opacity = AppServices.Settings.WindowOpacity;
    }

    private void PanelSlider_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_ready) return;
        AppServices.Settings.PanelOpacity = e.NewValue;
        PanelValue.Text = $"{(int)Math.Round(e.NewValue * 100)}%";
        ThemeService.Apply(AppServices.Settings.Theme, AppServices.Settings.PanelOpacity);
    }

    // ---------- звуки ----------
    private void RefreshSounds()
    {
        var s = AppServices.Settings;
        ConnectSoundText.Text = string.IsNullOrWhiteSpace(s.ConnectSound) ? "системный" : s.ConnectSound;
        DisconnectSoundText.Text = string.IsNullOrWhiteSpace(s.DisconnectSound) ? "системный" : s.DisconnectSound;
    }

    private void Sounds_Click(object sender, RoutedEventArgs e) =>
        AppServices.Settings.SoundsEnabled = SoundsCheck.IsChecked == true;

    private void SoundPick_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string which }) return;
        var dlg = new OpenFileDialog { Filter = "Звук WAV (*.wav)|*.wav" };
        if (dlg.ShowDialog() != true) return;
        if (which == "connect") AppServices.Settings.ConnectSound = dlg.FileName;
        else AppServices.Settings.DisconnectSound = dlg.FileName;
        RefreshSounds();
    }

    private void SoundReset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string which }) return;
        if (which == "connect") AppServices.Settings.ConnectSound = null;
        else AppServices.Settings.DisconnectSound = null;
        RefreshSounds();
    }

    private void SoundTest_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string which }) return;
        var path = which == "connect" ? AppServices.Settings.ConnectSound : AppServices.Settings.DisconnectSound;
        try
        {
            if (!string.IsNullOrWhiteSpace(path) && File.Exists(path)) new System.Media.SoundPlayer(path).Play();
            else if (which == "connect") System.Media.SystemSounds.Asterisk.Play();
            else System.Media.SystemSounds.Exclamation.Play();
        }
        catch { }
    }

    // ---------- безопасность ----------
    private void Confirm_Click(object sender, RoutedEventArgs e) =>
        AppServices.Settings.ConfirmDangerous = ConfirmCheck.IsChecked == true;

    private void RefreshScripts()
    {
        var items = AppServices.ScriptAllow.Items;
        ScriptList.ItemsSource = items.Select(i => new ScriptRow(i.FilePath)).ToList();
        NoScriptsText.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void AddScript_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Filter = "Скрипты (*.ps1;*.bat;*.cmd)|*.ps1;*.bat;*.cmd" };
        if (dlg.ShowDialog() != true) return;
        var ok = MessageBox.Show($"Разрешить запуск этого скрипта из действий NEXORA?\n\n{dlg.FileName}\n\nСкрипт будет выполняться с вашими правами. Добавляйте только файлы, которым доверяете.",
            "NEXORA", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
        if (ok != MessageBoxResult.Yes) return;
        try { AppServices.ScriptAllow.Add(dlg.FileName); }
        catch (Exception ex) { MessageBox.Show(ex.Message, "NEXORA"); }
        RefreshScripts();
    }

    private void RemoveScript_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string path }) return;
        AppServices.ScriptAllow.Remove(path);
        RefreshScripts();
    }

    // ---------- горячие клавиши ----------
    private void RefreshHotkeys()
    {
        var actions = AppServices.Actions.GetAll().ToDictionary(a => a.Id);
        HotkeyList.ItemsSource = AppServices.Hotkeys.Bindings.Select(b => new HotkeyRow(b.Combo,
            b.Kind == "voice" ? "голосовой ввод"
            : b.ActionId is Guid id && actions.TryGetValue(id, out var a) ? a.Name : "(действие удалено)")).ToList();
    }

    private void AddHotkeyAction_Click(object sender, RoutedEventArgs e)
    {
        if (HotkeyActions.SelectedItem is not ActionItem item)
        {
            HotkeyStatus.Text = "Выберите действие из списка.";
            return;
        }
        var err = AppServices.Hotkeys.Add(HotkeyBox.Text, item.Id, "action");
        HotkeyStatus.Text = err ?? "✓ Назначено.";
        if (err == null) HotkeyBox.Clear();
        RefreshHotkeys();
    }

    private void RemoveHotkey_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string combo }) return;
        AppServices.Hotkeys.Remove(combo);
        RefreshHotkeys();
    }

    // ---------- голос ----------
    private void BuildCultures()
    {
        var cultures = VoiceService.InstalledCultures();
        if (cultures.Count == 0)
            CulturePanel.Children.Add(new TextBlock { Text = "Языки распознавания речи не установлены.", Style = (Style)FindResource("Muted") });
        foreach (var c in cultures)
        {
            var rb = new RadioButton
            {
                Content = c,
                GroupName = "Culture",
                Margin = new Thickness(0, 2, 0, 2),
                Foreground = (Brush)FindResource("TextBrush"),
                IsChecked = c.Equals(AppServices.Settings.VoiceCulture, StringComparison.OrdinalIgnoreCase)
            };
            rb.Checked += (_, _) =>
            {
                if (!_ready) return;
                AppServices.Settings.VoiceCulture = c;
                AppServices.Voice.ApplyMicMode();
            };
            CulturePanel.Children.Add(rb);
        }
    }

    private void Voice_Click(object sender, RoutedEventArgs e)
    {
        AppServices.Settings.VoiceEnabled = VoiceCheck.IsChecked == true;
        AppServices.Voice.ApplyMicMode();
    }

    private void Speak_Click(object sender, RoutedEventArgs e) =>
        AppServices.Settings.SpeakReplies = SpeakCheck.IsChecked == true;

    private void Mic_Checked(object sender, RoutedEventArgs e)
    {
        if (!_ready || sender is not RadioButton { Tag: string mode }) return;
        AppServices.Settings.MicMode = mode;
        AppServices.Voice.ApplyMicMode();
    }

    // ---------- диагностика ----------
    private void OpenDataDir_Click(object sender, RoutedEventArgs e)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", "\"" + Log.Dir + "\"") { UseShellExecute = true }); }
        catch { }
    }

    private void SaveReport_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog { Filter = "Текст (*.txt)|*.txt", FileName = $"nexora-report-{DateTime.Now:yyyyMMdd-HHmm}.txt" };
        if (dlg.ShowDialog() != true) return;
        File.WriteAllText(dlg.FileName, Diagnostics.BuildReport());
    }

    // ---------- обновления ----------
    private void UpdateUrl_LostFocus(object sender, RoutedEventArgs e) =>
        AppServices.Settings.UpdateUrl = UpdateUrlBox.Text.Trim();

    private async void CheckUpdates_Click(object sender, RoutedEventArgs e)
    {
        AppServices.Settings.UpdateUrl = UpdateUrlBox.Text.Trim();
        UpdateStatus.Text = "Проверяю…";
        UpdateStatus.Text = await AppServices.Updates.CheckAsync();
        OpenUpdateButton.Visibility = AppServices.Updates.Available != null ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OpenUpdate_Click(object sender, RoutedEventArgs e)
    {
        var info = AppServices.Updates.Available;
        if (info == null || !Uri.TryCreate(info.Url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps) return;
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true }); }
        catch { }
    }
}
