using System.Windows;
using System.Windows.Media;

namespace Nexora.Desktop.Services;

/// <summary>Палитры NEXORA: чёрный/графит + акценты логотипа (синий → фиолетовый).</summary>
public static class ThemeService
{
    public static readonly IReadOnlyDictionary<string, (string Name, string A, string B)> Accents =
        new Dictionary<string, (string Name, string A, string B)>
        {
            ["violet"] = ("Фиолетовый", "#2B2BFF", "#8B3DFF"),
            ["teal"] = ("Бирюзовый", "#0CA678", "#1C7ED6"),
            ["orange"] = ("Оранжевый", "#F59F00", "#E8590C"),
            ["pink"] = ("Розовый", "#D6336C", "#9C36B5"),
            ["green"] = ("Зелёный", "#2B8A3E", "#82C91E"),
        };

    public static void Apply(string theme, double panelOpacity)
    {
        bool dark = theme != "light";
        var res = Application.Current.Resources;

        static Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);
        static SolidColorBrush B(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
        static Color WithAlpha(Color c, double a) =>
            Color.FromArgb((byte)Math.Round(Math.Clamp(a, 0, 1) * 255), c.R, c.G, c.B);

        var pick = Accents.TryGetValue(AppServices.Settings.Accent, out var ac) ? ac : Accents["violet"];
        var mid = C(pick.B);
        var accent = new LinearGradientBrush(C(pick.A), C(pick.B), 135);
        accent.Freeze();
        res["AccentBrush"] = accent;
        res["AccentColor"] = mid;

        if (dark)
        {
            var bg = new LinearGradientBrush(C("#050508"), C("#14141C"), 120);
            bg.Freeze();
            res["BgBrush"] = bg;
            res["SidebarBrush"] = B(WithAlpha(C("#000000"), 0.55));
            res["GlassBrush"] = B(WithAlpha(C("#23232F"), panelOpacity));
            res["GlassBorderBrush"] = B(WithAlpha(C("#FFFFFF"), 0.12));
            res["TextBrush"] = B(C("#F5F5FA"));
            res["MutedBrush"] = B(C("#9A9AB0"));
            res["HoverBrush"] = B(WithAlpha(C("#FFFFFF"), 0.07));
            res["ActiveBrush"] = B(WithAlpha(mid, 0.30));
            res["InputBrush"] = B(WithAlpha(C("#FFFFFF"), 0.07));
        }
        else
        {
            var bg = new LinearGradientBrush(C("#F4F4F9"), C("#E2E2EE"), 120);
            bg.Freeze();
            res["BgBrush"] = bg;
            res["SidebarBrush"] = B(WithAlpha(C("#FFFFFF"), 0.55));
            res["GlassBrush"] = B(WithAlpha(C("#FFFFFF"), panelOpacity));
            res["GlassBorderBrush"] = B(WithAlpha(C("#000000"), 0.10));
            res["TextBrush"] = B(C("#14141C"));
            res["MutedBrush"] = B(C("#5C5C70"));
            res["HoverBrush"] = B(WithAlpha(C("#000000"), 0.06));
            res["ActiveBrush"] = B(WithAlpha(mid, 0.18));
            res["InputBrush"] = B(WithAlpha(C("#000000"), 0.05));
        }
    }
}
