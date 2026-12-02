using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using Nexora.Core.Actions;
using Nexora.Desktop.Services;
using ValidationResult = Nexora.Core.Actions.ValidationResult;

namespace Nexora.Desktop;

public sealed record LibItem(OperationType Type, string Label, string Category, string Badge);

public sealed class StepVm : INotifyPropertyChanged
{
    public StepVm(ActionStep step) => Step = step;

    public ActionStep Step { get; }
    public int Number { get; set; }
    public string Title => $"{Number}. {OperationLabels.Get(Step.Operation)}";
    public string Badge => OperationCatalog.Get(Step.Operation).Danger != DangerLevel.Safe ? "⚠" : "";

    public string Summary
    {
        get
        {
            var parts = Step.Parameters.Where(kv => !string.IsNullOrEmpty(kv.Value))
                .Select(kv => kv.Key + " = " + (kv.Value.Length > 40 ? kv.Value[..40] + "…" : kv.Value).Replace("\n", " ⏎ "));
            var s = string.Join(", ", parts);
            if (Step.DelayAfterMs > 0) s += (s.Length > 0 ? "   •   " : "") + $"пауза {Step.DelayAfterMs} мс";
            return s.Length == 0 ? "параметры не заданы" : s;
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public void Refresh() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
}

public partial class ActionEditorWindow : Window
{
    private readonly ObservableCollection<StepVm> _steps = new();
    private readonly ActionDefinition _original;
    private Point _dragStart;
    private StepVm? _dragItem;
    private bool _loading = true;

    /// <summary>Сохранённое действие (null, если окно закрыто без сохранения).</summary>
    public ActionDefinition? Saved { get; private set; }

    public ActionEditorWindow(ActionDefinition? existing = null)
    {
        InitializeComponent();
        _original = existing ?? new ActionDefinition { Name = "Новое действие" };

        NameBox.Text = _original.Name;
        DescBox.Text = _original.Description;
        ColorBox.Text = _original.ColorHex;
        foreach (var s in _original.Steps) _steps.Add(new StepVm(CloneStep(s)));
        StepsList.ItemsSource = _steps;
        Renumber();

        var items = OperationCatalog.All
            .Select(s => new LibItem(s.Type, OperationLabels.Get(s.Type), CategoryRu(s.Category),
                s.Danger != DangerLevel.Safe ? "⚠" : ""))
            .ToList();
        var view = new ListCollectionView(items);
        view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(LibItem.Category)));
        Library.ItemsSource = view;

        IconList.ItemsSource = IconCatalog.Icons;
        IconList.SelectedValue = IconCatalog.Icons.ContainsKey(_original.Icon) ? _original.Icon : "bolt";

        _steps.CollectionChanged += (_, _) => Validate();
        _loading = false;
        UpdateColorPreview();
        Validate();
        if (_steps.Count > 0) StepsList.SelectedIndex = 0;
    }

    private static string CategoryRu(string c) => c switch
    {
        "Apps" => "Приложения",
        "Internet" => "Интернет",
        "System" => "Управление компьютером",
        "Media" => "Мультимедиа",
        "Mouse" => "Мышь",
        "Keyboard" => "Клавиатура",
        "Commands" => "Системные команды",
        _ => c
    };

    private static ActionStep CloneStep(ActionStep s) => new()
    {
        Id = s.Id,
        Operation = s.Operation,
        DelayAfterMs = s.DelayAfterMs,
        Parameters = new Dictionary<string, string>(s.Parameters, StringComparer.OrdinalIgnoreCase)
    };

    // ---------- библиотека ----------
    private void Library_DoubleClick(object sender, MouseButtonEventArgs e) => AddSelected();
    private void AddSelected_Click(object sender, RoutedEventArgs e) => AddSelected();

    private void AddSelected()
    {
        if (Library.SelectedItem is not LibItem item) return;
        var step = new ActionStep { Operation = item.Type };
        switch (item.Type)
        {
            case OperationType.SetVolume: step.Parameters["level"] = "50"; break;
            case OperationType.MouseClick: step.Parameters["button"] = "left"; step.Parameters["count"] = "1"; break;
            case OperationType.MouseScroll: step.Parameters["amount"] = "-3"; break;
        }
        if (item.Type is OperationType.OpenApp or OperationType.RestartApp or OperationType.RunExe
            or OperationType.LaunchSteamGame or OperationType.OpenUrl or OperationType.OpenUrls)
            step.DelayAfterMs = 2000;

        var vm = new StepVm(step);
        _steps.Add(vm);
        Renumber();
        StepsList.SelectedItem = vm;
    }

    // ---------- шаги ----------
    private void Renumber()
    {
        for (int i = 0; i < _steps.Count; i++)
        {
            _steps[i].Number = i + 1;
            _steps[i].Refresh();
        }
    }

    private void MoveUp_Click(object sender, RoutedEventArgs e) => MoveSelected(-1);
    private void MoveDown_Click(object sender, RoutedEventArgs e) => MoveSelected(1);

    private void MoveSelected(int delta)
    {
        if (StepsList.SelectedItem is not StepVm vm) return;
        int from = _steps.IndexOf(vm), to = from + delta;
        if (to < 0 || to >= _steps.Count) return;
        _steps.Move(from, to);
        Renumber();
        StepsList.SelectedItem = vm;
    }

    private void RemoveStep_Click(object sender, RoutedEventArgs e)
    {
        if (StepsList.SelectedItem is not StepVm vm) return;
        int idx = _steps.IndexOf(vm);
        _steps.Remove(vm);
        Renumber();
        if (_steps.Count > 0) StepsList.SelectedIndex = Math.Min(idx, _steps.Count - 1);
        else BuildParams(null);
    }

    private void Steps_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
        BuildParams(StepsList.SelectedItem as StepVm);

    // ---------- перетаскивание шагов ----------
    private static T? FindAncestor<T>(DependencyObject? d) where T : DependencyObject
    {
        while (d != null)
        {
            if (d is T t) return t;
            d = d is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(d)
                : LogicalTreeHelper.GetParent(d);
        }
        return null;
    }

    private void Steps_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _dragStart = e.GetPosition(null);
        _dragItem = FindAncestor<ListBoxItem>(e.OriginalSource as DependencyObject)?.DataContext as StepVm;
    }

    private void Steps_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _dragItem == null) return;
        var d = e.GetPosition(null) - _dragStart;
        if (Math.Abs(d.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(d.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        var item = _dragItem;
        _dragItem = null;
        DragDrop.DoDragDrop(StepsList, item, DragDropEffects.Move);
    }

    private void Steps_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(typeof(StepVm)) is not StepVm dragged) return;
        var target = FindAncestor<ListBoxItem>(e.OriginalSource as DependencyObject)?.DataContext as StepVm;
        int from = _steps.IndexOf(dragged);
        int to = target == null ? _steps.Count - 1 : _steps.IndexOf(target);
        if (from < 0 || to < 0 || from == to) return;
        _steps.Move(from, to);
        Renumber();
        StepsList.SelectedItem = dragged;
    }

    // ---------- параметры выбранного шага ----------
    private static string Hint(ParamSpec p) => p.Kind switch
    {
        ParamKind.Text => "текст",
        ParamKind.Url => "ссылка http/https",
        ParamKind.UrlList => "ссылки, по одной в строке",
        ParamKind.ExePath => "полный путь к .exe",
        ParamKind.ScriptPath => "полный путь к .ps1 / .bat / .cmd",
        ParamKind.Int => $"число от {p.Min} до {p.Max}",
        ParamKind.MouseButton => "left, right или middle",
        ParamKind.Key => "например Enter, Esc, F5, A",
        ParamKind.KeyCombo => "например Ctrl+Shift+Esc",
        _ => ""
    };

    private static string ParamTitle(string name) => name switch
    {
        "name" => "Название приложения",
        "args" => "Аргументы запуска",
        "path" => "Путь",
        "appId" => "ID игры в Steam (CS2 = 730)",
        "appName" => "Идентификатор игры Epic (AppName)",
        "url" => "Адрес сайта",
        "urls" => "Адреса сайтов",
        "browser" => "Браузер (chrome, edge, firefox…)",
        "level" => "Громкость, %",
        "x" => "X (пиксели)",
        "y" => "Y (пиксели)",
        "button" => "Кнопка мыши",
        "count" => "Количество нажатий",
        "amount" => "Прокрутка (минус — вниз)",
        "text" => "Текст",
        "key" => "Клавиша",
        "keys" => "Комбинация клавиш",
        "script" => "Скрипт PowerShell",
        _ => name
    };

    private void BuildParams(StepVm? vm)
    {
        ParamsPanel.Children.Clear();
        if (vm == null) return;

        var spec = OperationCatalog.Get(vm.Step.Operation);
        ParamsPanel.Children.Add(new TextBlock
        {
            Text = OperationLabels.Get(vm.Step.Operation),
            Style = (Style)FindResource("Body"),
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 0, 0, 10)
        });
        if (spec.Danger != DangerLevel.Safe)
            ParamsPanel.Children.Add(new TextBlock
            {
                Text = "⚠ Опасная операция: перед запуском потребуется подтверждение.",
                Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xB3, 0x47)),
                TextWrapping = TextWrapping.Wrap,
                FontSize = 12,
                Margin = new Thickness(0, 0, 0, 10)
            });

        foreach (var p in spec.Params)
        {
            var optional = p.Required ? "" : " (необязательно)";
            ParamsPanel.Children.Add(new TextBlock
            {
                Text = ParamTitle(p.Name) + optional,
                Style = (Style)FindResource("Muted")
            });
            var hint = Hint(p);
            if (hint.Length > 0)
                ParamsPanel.Children.Add(new TextBlock { Text = hint, Style = (Style)FindResource("Muted"), FontSize = 11, Opacity = 0.75 });

            bool multiline = p.Kind == ParamKind.UrlList || (p.Kind == ParamKind.Text && p.Max > 300);
            var tb = new TextBox
            {
                Style = (Style)FindResource("Input"),
                Margin = new Thickness(0, 4, 0, 12),
                Text = vm.Step.Parameters.TryGetValue(p.Name, out var cur) ? cur : "",
                AcceptsReturn = multiline,
                TextWrapping = multiline ? TextWrapping.Wrap : TextWrapping.NoWrap,
                MinHeight = multiline ? 80 : 0
            };
            var name = p.Name;
            tb.TextChanged += (_, _) =>
            {
                if (string.IsNullOrEmpty(tb.Text)) vm.Step.Parameters.Remove(name);
                else vm.Step.Parameters[name] = tb.Text;
                vm.Refresh();
                Validate();
            };
            ParamsPanel.Children.Add(tb);

            if (p.Kind is ParamKind.ExePath or ParamKind.ScriptPath)
            {
                var browse = new Button { Content = "Обзор…", Style = (Style)FindResource("GhostButton"), Margin = new Thickness(0, -6, 0, 12), HorizontalAlignment = HorizontalAlignment.Left };
                var kind = p.Kind;
                browse.Click += (_, _) =>
                {
                    var dlg = new OpenFileDialog
                    {
                        Filter = kind == ParamKind.ExePath
                            ? "Программы (*.exe)|*.exe"
                            : "Скрипты (*.ps1;*.bat;*.cmd)|*.ps1;*.bat;*.cmd"
                    };
                    if (dlg.ShowDialog(this) == true) tb.Text = dlg.FileName;
                };
                ParamsPanel.Children.Add(browse);
            }
        }

        ParamsPanel.Children.Add(new TextBlock { Text = "Пауза после шага, мс", Style = (Style)FindResource("Muted") });
        var delay = new TextBox
        {
            Style = (Style)FindResource("Input"),
            Margin = new Thickness(0, 4, 0, 12),
            Text = vm.Step.DelayAfterMs.ToString()
        };
        delay.TextChanged += (_, _) =>
        {
            vm.Step.DelayAfterMs = int.TryParse(delay.Text, out var ms) ? ms : 0;
            vm.Refresh();
            Validate();
        };
        ParamsPanel.Children.Add(delay);
    }

    // ---------- поля действия ----------
    private void Field_Changed(object sender, TextChangedEventArgs e)
    {
        if (_loading) return;
        UpdateColorPreview();
        Validate();
    }

    private void Field_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        Validate();
    }

    private void UpdateColorPreview()
    {
        try { ColorPreview.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(ColorBox.Text.Trim())); }
        catch { ColorPreview.Background = Brushes.Transparent; }
    }

    private ActionDefinition Build()
    {
        var a = new ActionDefinition
        {
            Id = _original.Id,
            Name = NameBox.Text.Trim(),
            Description = DescBox.Text.Trim(),
            Icon = IconList.SelectedValue as string ?? "bolt",
            ColorHex = ColorBox.Text.Trim()
        };
        foreach (var vm in _steps) a.Steps.Add(vm.Step);
        return a;
    }

    private ValidationResult Validate()
    {
        var a = Build();
        var r = ActionValidator.Validate(a);
        if (r.IsValid)
        {
            ValidationText.Foreground = (Brush)FindResource("MutedBrush");
            ValidationText.Text = r.RequiresConfirmation
                ? "✓ Действие корректно. Содержит опасные операции — перед запуском потребуется подтверждение."
                : "✓ Действие корректно.";
        }
        else
        {
            ValidationText.Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0x6B, 0x6B));
            ValidationText.Text = string.Join("\n", r.Errors.Select(e =>
                (e.StepIndex is int i ? $"Шаг {i + 1}: " : "") + e.Message));
        }
        return r;
    }

    // ---------- кнопки ----------
    private async void Test_Click(object sender, RoutedEventArgs e)
    {
        var a = Build();
        var r = Validate();
        if (!r.IsValid) { StatusText.Text = "Исправьте ошибки перед тестом."; return; }

        var ask = MessageBox.Show(this, "Тест РЕАЛЬНО выполнит действие на этом компьютере. Продолжить?", "NEXORA",
            MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
        if (ask != MessageBoxResult.Yes) return;

        StatusText.Text = "Выполняется…";
        var res = await AppServices.Executor.RunAsync(a);
        StatusText.Text = (res.Success ? "✓ " : "✗ ") + res.Message;
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var a = Build();
        var r = Validate();
        if (!r.IsValid) { StatusText.Text = "Исправьте ошибки перед сохранением."; return; }
        try
        {
            AppServices.Actions.Save(a);
            Saved = a;
            DialogResult = true;
        }
        catch (Exception ex)
        {
            StatusText.Text = "Не удалось сохранить: " + ex.Message;
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
