using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using UniversalSoundboard.Models;
using UniversalSoundboard.Pages;
using Windows.UI;
using Windows.UI.ViewManagement;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Media.Animation;

namespace UniversalSoundboard.Components
{
    public sealed partial class PackGrid : UserControl
    {
        private const double MinCardWidth = 170;
        private const float CardHoverScale = 1.02f;
        private const float IconHoverScale = 1.08f;
        private static readonly TimeSpan HoverDuration = TimeSpan.FromMilliseconds(200);

        private readonly UISettings uiSettings = new();

        public static readonly DependencyProperty PacksProperty = DependencyProperty.Register(
            nameof(Packs), typeof(StarterPack[]), typeof(PackGrid), new PropertyMetadata(null));

        public StarterPack[] Packs
        {
            get => (StarterPack[])GetValue(PacksProperty);
            set => SetValue(PacksProperty, value);
        }

        public PackGrid()
        {
            InitializeComponent();
        }

        public static Brush CoverBrush(string packId)
        {
            Color color = packId switch
            {
                "Reactions" => Color.FromArgb(255, 0xF4, 0xC5, 0x52),
                "Gaming" => Color.FromArgb(255, 0x6F, 0xD1, 0x9A),
                "Audience" => Color.FromArgb(255, 0xF5, 0x9A, 0x7C),
                "Quiz" => Color.FromArgb(255, 0x82, 0xB7, 0xFB),
                "Horror" => Color.FromArgb(255, 0xB3, 0xA4, 0xF7),
                "Streamer" => Color.FromArgb(255, 0xF0, 0xA3, 0xCB),
                "Tabletop" => Color.FromArgb(255, 0xD8, 0xB4, 0x8A),
                "Cinematic" => Color.FromArgb(255, 0xB9, 0xC3, 0xD6),
                "WhiteNoisePlus" => Color.FromArgb(255, 0xA5, 0xD4, 0x8A),
                _ => Color.FromArgb(255, 0x8E, 0xD3, 0xDA)
            };
            // Let the card shine through, so the tint suits the light and the dark theme.
            return new SolidColorBrush(color) { Opacity = 0.38 };
        }

        public static string Samples(IReadOnlyList<PackTrack> tracks) =>
            string.Join(", ", tracks.Take(3).Select(track => track.Title));

        private void PackList_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (PackList.ItemsPanelRoot is not ItemsWrapGrid panel || Packs is not { Length: > 0 }) return;
            double width = e.NewSize.Width - PackList.Padding.Left - PackList.Padding.Right;
            int columns = Math.Clamp((int)(width / MinCardWidth), 1, Packs.Length);
            // Avoid a last row with a single card.
            if (columns > 1 && Packs.Length % columns == 1) columns--;
            panel.ItemWidth = Math.Floor(width / columns);
        }

        private void Card_PointerEntered(object sender, PointerRoutedEventArgs e) =>
            SetHover((FrameworkElement)sender, true);

        private void Card_PointerExited(object sender, PointerRoutedEventArgs e) =>
            SetHover((FrameworkElement)sender, false);

        private void SetHover(FrameworkElement card, bool hover)
        {
            // Without animations in Windows, only the veil appears, and it does so at once.
            bool animate = uiSettings.AnimationsEnabled;
            var veil = (UIElement)card.FindName("HoverVeil");
            veil.OpacityTransition = animate ? new ScalarTransition { Duration = HoverDuration } : null;
            veil.Opacity = hover ? 1 : 0;

            bool grow = hover && animate;
            card.CenterPoint = new Vector3((float)card.ActualWidth / 2, (float)card.ActualHeight / 2, 0);
            SetScale(card, grow ? CardHoverScale : 1, animate);
            SetScale((UIElement)card.FindName("CoverIcon"), grow ? IconHoverScale : 1, animate);
        }

        private static void SetScale(UIElement element, float scale, bool animate)
        {
            element.ScaleTransition = animate ? new Vector3Transition { Duration = HoverDuration } : null;
            element.Scale = new Vector3(scale);
        }

        private void PackList_ItemClick(object sender, ItemClickEventArgs e) =>
            MainPage.NavigateToPage(typeof(StorePackPage), ((StarterPack)e.ClickedItem).Id,
                new DrillInNavigationTransitionInfo());
    }
}
