using System.Windows.Controls;

namespace Nexora.Desktop.Views;

/// <summary>Честная заглушка раздела: показывает, на каком этапе он будет реализован. Никаких фиктивных кнопок.</summary>
public partial class PlaceholderView : UserControl
{
    public PlaceholderView(string title, string stage, string description)
    {
        InitializeComponent();
        TitleText.Text = title;
        StageText.Text = "Раздел в разработке: " + stage;
        BodyText.Text = description;
    }
}
