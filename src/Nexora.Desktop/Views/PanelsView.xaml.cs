using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using Nexora.Core.Actions;
using Nexora.Core.Panels;
using Nexora.Desktop.Services;

namespace Nexora.Desktop.Views;

public sealed record ActionItem(Guid Id, string Text);
public sealed record RuleRow(string Process);

public partial class PanelsView : UserControl
{
    private readonly List<PanelDefinition> _panels = new();
    private Dictionary<Guid, ActionDefinition> _actions = new();
    private PanelDefinition? _cur;
    private int _page;
    private bool _loading;
    private Point _dragStart;
    private ActionItem? _dragItem;

    public PanelsView()
    {
        InitializeComponent();
        Loaded += (_, _) => Reload();
    }

    // ---------- загрузка ----------
    private void Reload()
    {
        _actions = AppServices.Actions.GetAll().ToDictionary(a => a.Id);
        ActionList.ItemsSource = _actions.Values
            .Select(a => new ActionItem(a.Id, IconCatalog.Emoji(a.Icon) + "  " + a.Name)).ToList();

        _panels.Clear();
        _panels.AddRange(AppServices.Panels.GetAll());
        RefreshPanelList(_panels.FirstOrDefault());
    }

    private void RefreshPanelList(PanelDefinition? select)
    {
        _loading = true;
        PanelList.ItemsSource = null;
        PanelList.ItemsSource = _panels.ToList();
        PanelList.SelectedItem = select;
        _loading = false;
        Select(select);
    }

    private void PanelList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        Select(PanelList.SelectedItem as PanelDefinition);
    }

    private void Select(PanelDefinition? p)
    {
        _cur = p;
        _page = 0;
        Editor.Visibility = p == null ? Visibility.Collapsed : Visibility.Visible;
        EmptyHint.Visibility = p == null ? Visibility.Visible : Visibility.Collapsed;
        if (p == null) return;

        _loading = true;
        NameBox.Text = p.Name;
        Layout22.IsChecked = p.Layout == GridLayout.Grid2x2;
        Layout32.IsChecked = p.Layout == GridLayout.Grid3x2;
        Layout42.IsChecked = p.Layout == GridLayout.Grid4x2;
        _loading = false;
        RefreshPages();
        RefreshRules();
        StatusText.Text = "";
    }

    // ---------- страницы ----------
    private void RefreshPages()
    {
        if (_cur == null) return;
        _loading = true;
        PageTabs.ItemsSource = Enumerable.Range(1, _cur.Pages.Count).Select(i => i.ToString()).ToList();
        _page = Math.Clamp(_page, 0, _cur.Pages.Count - 1);
        PageTabs.SelectedIndex = _page;
        _loading = false;
        RebuildGrid();
    }

    private void PageTabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || PageTabs.SelectedIndex < 0) return;
        _page = PageTabs.SelectedIndex;
        RebuildGrid();
    }

    private void AddPage_Click(object sender, RoutedEventArgs e)
    {
        if (_cur == null) return;
        if (_cur.Pages.Count >= PanelValidator.MaxPages) { StatusText.Text = "Достигнут максимум страниц."; return; }
        _cur.Pages.Add(new PanelPage { Title = (_cur.Pages.Count + 1).ToString() });
        _page = _cur.Pages.Count - 1;
        RefreshPages();
    }

    private void RemovePage_Click(object sender, RoutedEventArgs e)
    {
        if (_cur == null || _cur.Pages.Count <= 1) { StatusText.Text = "Должна остаться хотя бы одна страница."; return; }
        _cur.Pages.RemoveAt(_page);
        _page = Math.Max(0, _page - 1);
        RefreshPages();
    }

    // ---------- сетка ----------
    private static Brush Tint(string hex)
    {
        try
        {
            var c = (Color)ColorConverter.ConvertFromString(hex);
            return new SolidColorBrush(Color.FromArgb(0x55, c.R, c.G, c.B));
        }
        catch { return Brushes.Transparent; }
    }

    private PanelCell? CellAt(int index) => _cur?.Pages[_page].Cells.FirstOrDefault(c => c.Index == index);

    private void RebuildGrid()
    {
        GridHost.Children.Clear();
        if (_cur == null) return;
        GridHost.Columns = GridLayoutInfo.Columns(_cur.Layout);
        GridHost.Rows = GridLayoutInfo.Rows(_cur.Layout);

        for (int i = 0; i < GridLayoutInfo.Capacity(_cur.Layout); i++)
        {
            int index = i;
            var cell = CellAt(i);
            ActionDefinition? action = null;
            if (cell?.ActionId is Guid id) _actions.TryGetValue(id, out action);

            var color = !string.IsNullOrWhiteSpace(cell?.ColorOverride) ? cell!.ColorOverride! : action?.ColorHex ?? "#FFFFFF";
            var label = !string.IsNullOrWhiteSpace(cell?.LabelOverride) ? cell!.LabelOverride! : action?.Name ?? "";
            var icon = !string.IsNullOrWhiteSpace(cell?.IconOverride) ? cell!.IconOverride! : action?.Icon ?? "bolt";

            var content = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            if (action == null)
            {
                content.Children.Add(new TextBlock { Text = "Пусто", Style = (Style)FindResource("Muted"), HorizontalAlignment = HorizontalAlignment.Center });
                content.Children.Add(new TextBlock { Text = "перетащите действие", Style = (Style)FindResource("Muted"), FontSize = 11, Opacity = 0.7, HorizontalAlignment = HorizontalAlignment.Center });
            }
            else
            {
                content.Children.Add(new TextBlock { Text = IconCatalog.Emoji(icon), FontSize = 32, HorizontalAlignment = HorizontalAlignment.Center });
                content.Children.Add(new TextBlock
                {
                    Text = label,
                    Style = (Style)FindResource("Body"),
                    TextAlignment = TextAlignment.Center,
                    FontWeight = FontWeights.SemiBold,
                    Margin = new Thickness(8, 6, 8, 0)
                });
            }

            var border = new Border
            {
                Margin = new Thickness(6),
                MinHeight = 110,
                CornerRadius = new CornerRadius(14),
                BorderThickness = new Thickness(1),
                BorderBrush = (Brush)FindResource("GlassBorderBrush"),
                Background = action == null ? (Brush)FindResource("InputBrush") : Tint(color),
                AllowDrop = true,
                Child = content
            };
            border.DragOver += (_, ev) =>
            {
                ev.Effects = ev.Data.GetDataPresent("NexoraAction") ? DragDropEffects.Copy : DragDropEffects.None;
                ev.Handled = true;
            };
            border.Drop += (_, ev) =>
            {
                if (ev.Data.GetData("NexoraAction") is string s && Guid.TryParse(s, out var gid)) SetCell(index, gid);
            };

            var menu = new ContextMenu();
            var clear = new MenuItem { Header = "Очистить ячейку" };
            clear.Click += (_, _) => ClearCell(index);
            var rename = new MenuItem { Header = "Переименовать кнопку…" };
            rename.Click += (_, _) => RenameCell(index);
            var reicon = new MenuItem { Header = "Изменить иконку…" };
            reicon.Click += (_, _) => ReiconCell(index);
            var recolor = new MenuItem { Header = "Изменить цвет…" };
            recolor.Click += (_, _) => RecolorCell(index);
            menu.Items.Add(rename);
            menu.Items.Add(reicon);
            menu.Items.Add(recolor);
            menu.Items.Add(clear);
            border.ContextMenu = menu;

            GridHost.Children.Add(border);
        }
    }

    private void SetCell(int index, Guid actionId)
    {
        if (_cur == null) return;
        var cells = _cur.Pages[_page].Cells;
        cells.RemoveAll(c => c.Index == index);
        cells.Add(new PanelCell { Index = index, ActionId = actionId });
        StatusText.Text = "Есть несохранённые изменения.";
        RebuildGrid();
    }

    private void ClearCell(int index)
    {
        if (_cur == null) return;
        _cur.Pages[_page].Cells.RemoveAll(c => c.Index == index);
        StatusText.Text = "Есть несохранённые изменения.";
        RebuildGrid();
    }

    private void RenameCell(int index)
    {
        var cell = CellAt(index);
        if (cell == null) return;
        var v = InputWindow.Ask(Window.GetWindow(this), "Название кнопки", "Название на телефоне (пусто — как у действия):", cell.LabelOverride ?? "");
        if (v == null) return;
        cell.LabelOverride = string.IsNullOrWhiteSpace(v) ? null : v.Trim();
        StatusText.Text = "Есть несохранённые изменения.";
        RebuildGrid();
    }

    private void ReiconCell(int index)
    {
        var cell = CellAt(index);
        if (cell == null) return;
        var v = InputWindow.Ask(Window.GetWindow(this), "Иконка кнопки",
            "Иконка: " + string.Join(", ", IconCatalog.Icons.Keys) + "\n(пусто — как у действия):", cell.IconOverride ?? "");
        if (v == null) return;
        v = v.Trim().ToLowerInvariant();
        if (v.Length > 0 && !IconCatalog.Icons.ContainsKey(v))
        {
            StatusText.Text = "Неизвестная иконка. Выберите из списка.";
            return;
        }
        cell.IconOverride = v.Length == 0 ? null : v;
        StatusText.Text = "Есть несохранённые изменения.";
        RebuildGrid();
    }

    private void RecolorCell(int index)
    {
        var cell = CellAt(index);
        if (cell == null) return;
        var v = InputWindow.Ask(Window.GetWindow(this), "Цвет кнопки", "Цвет в формате #RRGGBB (пусто — как у действия):", cell.ColorOverride ?? "");
        if (v == null) return;
        v = v.Trim();
        if (v.Length > 0 && !System.Text.RegularExpressions.Regex.IsMatch(v, "^#[0-9A-Fa-f]{6}$"))
        {
            StatusText.Text = "Неверный формат цвета.";
            return;
        }
        cell.ColorOverride = v.Length == 0 ? null : v;
        StatusText.Text = "Есть несохранённые изменения.";
        RebuildGrid();
    }

    // ---------- размер сетки / имя ----------
    private void Layout_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading || _cur == null || sender is not RadioButton { Tag: string tag }) return;
        if (!Enum.TryParse<GridLayout>(tag, out var layout) || layout == _cur.Layout) return;
        _cur.Layout = layout;
        int cap = GridLayoutInfo.Capacity(layout), removed = 0;
        foreach (var pg in _cur.Pages) removed += pg.Cells.RemoveAll(c => c.Index >= cap);
        StatusText.Text = removed > 0 ? $"Размер сетки изменён. Удалено кнопок, не поместившихся в сетку: {removed}." : "Размер сетки изменён.";
        RebuildGrid();
    }

    private void NameBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_loading || _cur == null) return;
        _cur.Name = NameBox.Text;
    }

    // ---------- панели: создание, копия, удаление ----------
    private void NewPanel_Click(object sender, RoutedEventArgs e)
    {
        var p = new PanelDefinition { Name = $"Панель {_panels.Count + 1}", Layout = GridLayout.Grid3x2 };
        _panels.Add(p);
        RefreshPanelList(p);
        StatusText.Text = "Новая панель. Нажмите «Сохранить», чтобы она появилась на телефоне.";
    }

    private void CopyPanel_Click(object sender, RoutedEventArgs e)
    {
        if (_cur == null) return;
        var copy = _cur.Copy(_cur.Name + " (копия)");
        _panels.Add(copy);
        RefreshPanelList(copy);
    }

    private async void DeletePanel_Click(object sender, RoutedEventArgs e)
    {
        if (_cur == null) return;
        var ok = MessageBox.Show($"Удалить панель «{_cur.Name}»?", "NEXORA", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (ok != MessageBoxResult.Yes) return;
        AppServices.Panels.Delete(_cur.Id);
        _panels.Remove(_cur);
        RefreshPanelList(_panels.FirstOrDefault());
        await AppServices.Router.SendPanelsAsync();
    }

    // ---------- действия ----------
    private void NewAction_Click(object sender, RoutedEventArgs e)
    {
        var w = new ActionEditorWindow { Owner = Window.GetWindow(this) };
        if (w.ShowDialog() == true) ReloadActionsOnly();
    }

    private void EditAction_Click(object sender, RoutedEventArgs e) => EditSelectedAction();
    private void ActionList_DoubleClick(object sender, MouseButtonEventArgs e) => EditSelectedAction();

    private void EditSelectedAction()
    {
        if (ActionList.SelectedItem is not ActionItem item || !_actions.TryGetValue(item.Id, out var a)) return;
        var w = new ActionEditorWindow(a) { Owner = Window.GetWindow(this) };
        if (w.ShowDialog() == true) ReloadActionsOnly();
    }

    private void ReloadActionsOnly()
    {
        _actions = AppServices.Actions.GetAll().ToDictionary(a => a.Id);
        ActionList.ItemsSource = _actions.Values
            .Select(a => new ActionItem(a.Id, IconCatalog.Emoji(a.Icon) + "  " + a.Name)).ToList();
        RebuildGrid();
    }

    private void ActionList_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _dragStart = e.GetPosition(null);
        var d = e.OriginalSource as DependencyObject;
        while (d != null && d is not ListBoxItem)
            d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
        _dragItem = (d as ListBoxItem)?.DataContext as ActionItem;
    }

    private void ActionList_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _dragItem == null) return;
        var diff = e.GetPosition(null) - _dragStart;
        if (Math.Abs(diff.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(diff.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        var item = _dragItem;
        _dragItem = null;
        DragDrop.DoDragDrop(ActionList, new DataObject("NexoraAction", item.Id.ToString()), DragDropEffects.Copy);
    }

    // ---------- сохранение, экспорт, импорт ----------
    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        if (_cur == null) return;
        _cur.Name = NameBox.Text.Trim();
        foreach (var pg in _cur.Pages) pg.Cells.RemoveAll(c => c.ActionId is Guid id && !_actions.ContainsKey(id));
        try
        {
            AppServices.Panels.Save(_cur, _actions.Keys.ToHashSet());
        }
        catch (InvalidOperationException ex)
        {
            StatusText.Text = "✗ " + ex.Message;
            return;
        }
        var cur = _cur;
        RefreshPanelList(cur);
        await AppServices.Router.SendPanelsAsync();
        StatusText.Text = AppServices.Host.Sessions.Count > 0
            ? "✓ Сохранено и отправлено на телефон."
            : "✓ Сохранено. Панель придёт на телефон при подключении.";
    }

    private void Export_Click(object sender, RoutedEventArgs e)
    {
        if (_cur == null) return;
        var dlg = new SaveFileDialog { Filter = "Панель NEXORA (*.nexpanel.json)|*.nexpanel.json", FileName = _cur.Name + ".nexpanel.json" };
        if (dlg.ShowDialog() != true) return;
        File.WriteAllText(dlg.FileName, PanelSerializer.ToJson(_cur));
        StatusText.Text = "✓ Экспортировано. Файл содержит только расположение кнопок; сами действия переносятся отдельно.";
    }

    private void Import_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Filter = "Панель NEXORA (*.json)|*.json" };
        if (dlg.ShowDialog() != true) return;
        try
        {
            var p = PanelSerializer.FromJson(File.ReadAllText(dlg.FileName));
            p.Id = Guid.NewGuid();
            int removed = 0;
            foreach (var pg in p.Pages)
                removed += pg.Cells.RemoveAll(c => c.ActionId is Guid id && !_actions.ContainsKey(id));
            _panels.Add(p);
            RefreshPanelList(p);
            StatusText.Text = removed > 0
                ? $"Импортировано. Не найдено действий в вашей библиотеке: {removed} (кнопки пропущены)."
                : "✓ Импортировано. Нажмите «Сохранить».";
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException)
        {
            StatusText.Text = "✗ " + ex.Message;
        }
    }

    // ---------- автопереключение и шаблоны режимов ----------
    private void RefreshRules()
    {
        if (_cur == null) return;
        var id = _cur.Id;
        RuleList.ItemsSource = AppServices.AutoSwitch.Rules.Where(r => r.PanelId == id).Select(r => new RuleRow(r.Process)).ToList();
    }

    private void AddRule_Click(object sender, RoutedEventArgs e)
    {
        if (_cur == null) return;
        var proc = RuleBox.Text.Trim().ToLowerInvariant();
        if (proc.EndsWith(".exe")) proc = proc[..^4];
        if (!System.Text.RegularExpressions.Regex.IsMatch(proc, @"^[a-z0-9 ._\-]{1,60}$"))
        {
            StatusText.Text = "Имя процесса: латиница, цифры, пробел, . _ -";
            return;
        }
        if (!AppServices.Panels.GetAll().Any(p => p.Id == _cur.Id))
        {
            StatusText.Text = "Сначала сохраните панель.";
            return;
        }
        AppServices.AutoSwitch.Add(proc, _cur.Id);
        RuleBox.Clear();
        RefreshRules();
        StatusText.Text = "✓ Правило добавлено.";
    }

    private void RemoveRule_Click(object sender, RoutedEventArgs e)
    {
        if (_cur == null || sender is not Button { Tag: string proc }) return;
        AppServices.AutoSwitch.Remove(proc, _cur.Id);
        RefreshRules();
    }

    private async void Template_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string tag } || !Enum.TryParse<ModeTemplate>(tag, out var template)) return;
        var (actions, panel) = PanelTemplates.Create(template);
        try
        {
            foreach (var a in actions) AppServices.Actions.Save(a);
            var ids = actions.Select(a => a.Id).Concat(_actions.Keys).ToHashSet();
            AppServices.Panels.Save(panel, ids);
        }
        catch (InvalidOperationException ex)
        {
            StatusText.Text = "✗ " + ex.Message;
            return;
        }
        Reload();
        RefreshPanelList(_panels.FirstOrDefault(p => p.Id == panel.Id));
        await AppServices.Router.SendPanelsAsync();
        StatusText.Text = $"✓ Создан режим «{PanelTemplates.Title(template)}»: действия появились в библиотеке.";
    }
}
