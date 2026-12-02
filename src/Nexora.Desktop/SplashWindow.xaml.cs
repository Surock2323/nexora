using System.Windows;
using System.Windows.Media.Animation;

namespace Nexora.Desktop;

public partial class SplashWindow : Window
{
    public SplashWindow()
    {
        InitializeComponent();
        Loaded += (_, _) => Play();
    }

    private void Play()
    {
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };

        Logo.BeginAnimation(OpacityProperty,
            new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(900)) { EasingFunction = ease });

        var scale = new DoubleAnimation(0.82, 1.0, TimeSpan.FromMilliseconds(1400)) { EasingFunction = ease };
        LogoScale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleXProperty, scale);
        LogoScale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty, scale);

        var glow = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(1200))
        {
            BeginTime = TimeSpan.FromMilliseconds(300),
            AutoReverse = true,
            EasingFunction = new SineEase()
        };
        Glow.BeginAnimation(OpacityProperty, glow);

        Brand.BeginAnimation(OpacityProperty,
            new DoubleAnimation(0, 0.9, TimeSpan.FromMilliseconds(900))
            { BeginTime = TimeSpan.FromMilliseconds(900), EasingFunction = ease });
    }
}
