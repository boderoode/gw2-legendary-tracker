using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Gw2LegendaryTracker.App.Views;

public partial class BoonLesson : UserControl
{
    private bool _outside;
    public BoonLesson() => InitializeComponent();

    private void TogglePosition(object sender, RoutedEventArgs e)
    {
        _outside = !_outside;
        var target = _outside ? 98 : 0;
        var animation = new DoubleAnimation(PlayerOffset.X, target, TimeSpan.FromMilliseconds(400))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseInOut }
        };
        PlayerOffset.BeginAnimation(TranslateTransform.XProperty, animation);
        Move.Content = _outside ? "Return to group" : "Move out of range";
        Replay(sender, e);
    }

    private void Replay(object sender, RoutedEventArgs e)
    {
        var duration = TimeSpan.FromMilliseconds(850);
        Ring.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0, 1, duration));
        Ring.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0, 1, duration));
        Pulse.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0, duration));
        Other.Text = _outside ? "G2 · D ✓" : "G2 · D";
        Result.Text = _outside
            ? "You miss the boon. The support and three group 1 allies are in range. Group 2 fills the remaining spot."
            : "Your group gets the boon. The fifth spot goes to you, even with a nearby player from group 2.";
    }
}
