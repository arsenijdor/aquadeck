using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace AquaDeck.App.Views;

/// <summary>Уся верстка вікна — окремим UserControl, щоб її можна було рендерити в PNG для перевірки.</summary>
public partial class ShellView : UserControl
{
    public ShellView()
    {
        InitializeComponent();

        // Перемикання секцій: вміст не підміняється ривком, а проявляється,
        // трохи виїжджаючи знизу. Та сама анімація на всі три вкладки.
        foreach (FrameworkElement section in new FrameworkElement[]
                 {
                     CatalogSection, ConnectSection, CreatorSection,
                 })
        {
            section.IsVisibleChanged += OnSectionVisibleChanged;
        }
    }

    private static void OnSectionVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is not FrameworkElement section || e.NewValue is not true) return;

        var slide = new TranslateTransform(0, 10);
        section.RenderTransform = slide;
        section.Opacity = 0;

        var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        };
        var move = new DoubleAnimation(10, 0, TimeSpan.FromMilliseconds(230))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        };

        section.BeginAnimation(OpacityProperty, fade);
        slide.BeginAnimation(TranslateTransform.YProperty, move);
    }
}
