using System;
using Windows.UI.ViewManagement;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Automation;
using Windows.UI.Xaml.Automation.Peers;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media.Animation;

namespace UniversalSoundboard.Components
{
    /// <summary>Shows its content as a pulsing placeholder while the real content is loading.</summary>
    public sealed partial class Skeleton : ContentControl
    {
        private readonly Storyboard pulse = new() { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever };
        private bool isLoading;

        public bool IsLoading
        {
            get => isLoading;
            set
            {
                // Setting the same value again must not restart the running animation
                if (isLoading == value) return;
                isLoading = value;
                Visibility = value ? Visibility.Visible : Visibility.Collapsed;
                UpdatePulse();
            }
        }

        public Skeleton()
        {
            Visibility = Visibility.Collapsed;
            HorizontalContentAlignment = HorizontalAlignment.Stretch;
            IsTabStop = false;
            IsHitTestVisible = false;
            AutomationProperties.SetAccessibilityView(this, AccessibilityView.Raw);

            var animation = new DoubleAnimation
            {
                From = 1,
                To = 0.45,
                Duration = TimeSpan.FromMilliseconds(800),
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
            };
            Storyboard.SetTarget(animation, this);
            Storyboard.SetTargetProperty(animation, "Opacity");
            pulse.Children.Add(animation);

            Loaded += (_, _) => UpdatePulse();
            Unloaded += (_, _) => pulse.Stop();
        }

        private void UpdatePulse()
        {
            if (isLoading && IsLoaded && new UISettings().AnimationsEnabled) pulse.Begin();
            else pulse.Stop();
        }
    }
}
