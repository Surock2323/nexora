using System.Windows;

namespace Nexora.Desktop;

public partial class InputWindow : Window
{
    public string? Result { get; private set; }

    public InputWindow(string title, string prompt, string initial)
    {
        InitializeComponent();
        Title = title;
        PromptText.Text = prompt;
        ValueBox.Text = initial;
        Loaded += (_, _) => { ValueBox.Focus(); ValueBox.SelectAll(); };
    }

    private void Ok_Click(object sender, RoutedEventArgs e) { Result = ValueBox.Text; DialogResult = true; }
    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;

    public static string? Ask(Window? owner, string title, string prompt, string initial)
    {
        var w = new InputWindow(title, prompt, initial) { Owner = owner };
        return w.ShowDialog() == true ? w.Result : null;
    }
}
