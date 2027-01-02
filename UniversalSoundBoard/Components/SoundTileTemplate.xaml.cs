using System;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;
using CommunityToolkit.WinUI.Animations;
using Windows.Foundation;
using System.Threading.Tasks;
using UniversalSoundboard.Models;
using UniversalSoundboard.DataAccess;
using UniversalSoundboard.Common;
using System.Numerics;

namespace UniversalSoundboard.Components
{
    public sealed partial class SoundTileTemplate : UserControl
    {
        Sound Sound { get; set; }
        SoundItem soundItem;
        private readonly SoundPreview preview;
        private double visibleNameMarginBottom = 0;
        double soundTileNameContainerHeight = 0;
        int soundTileNameLines = 0;
        double soundTileWidth = 200;

        public SoundTileTemplate()
        {
            InitializeComponent();
            ContentRoot.DataContext = FileManager.itemViewHolder;

            preview = new SoundPreview(TileImage, WaveformPath);
            DataContextChanged += SoundTileTemplate_DataContextChanged;
            Unloaded += (sender, args) =>
            {
                FileManager.itemViewHolder.PropertyChanged -= ItemViewHolder_PropertyChanged;
                FileManager.itemViewHolder.SoundTileSizeChanged -= ItemViewHolder_SoundTileSizeChanged;
                // Ends the subscriptions of the bindings
                ContentRoot.DataContext = null;
                preview.SetSound(null);
            };
        }

        private void UserControl_Loaded(object sender, RoutedEventArgs e)
        {
            ContentRoot.DataContext = FileManager.itemViewHolder;
            FileManager.itemViewHolder.PropertyChanged += ItemViewHolder_PropertyChanged;
            FileManager.itemViewHolder.SoundTileSizeChanged += ItemViewHolder_SoundTileSizeChanged;
            UpdateSizes();
            SetThemeColors();
            preview.SetSound(Sound);
        }

        private async void SoundTileTemplate_DataContextChanged(FrameworkElement sender, DataContextChangedEventArgs args)
        {
            Sound = DataContext as Sound;
            soundItem = null;
            if (IsLoaded) preview.SetSound(Sound);
            if (Sound == null) return;

            Bindings.Update();

            await Task.Delay(1);
            SetupNameAnimations();
        }

        private void ItemViewHolder_PropertyChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName.Equals(ItemViewHolder.CurrentThemeKey))
            {
                SetThemeColors();
                preview.UpdateTheme();
            }
        }

        private void ItemViewHolder_SoundTileSizeChanged(object sender, SizeChangedEventArgs e)
        {
            UpdateSizes();
        }

        private void UpdateSizes()
        {
            if (
                FileManager.itemViewHolder.SoundTileWidth < 0
                || double.IsInfinity(FileManager.itemViewHolder.SoundTileWidth)
            ) return;

            SetupNameAnimations();
            UserControlClipRect.Rect = new Rect(0, 0, FileManager.itemViewHolder.SoundTileWidth, 200);
            soundTileWidth = FileManager.itemViewHolder.SoundTileWidth;
            Bindings.Update();
        }

        private void SetupNameAnimations()
        {
            soundTileNameContainerHeight = SoundTileName.ActualHeight;
            Bindings.Update();

            // Calculate the margin that the text needs to move up to be completely visible
            double lineHeight = 26.6015625;
            soundTileNameLines = Convert.ToInt32(SoundTileName.ActualHeight / lineHeight);
            visibleNameMarginBottom = -(soundTileNameLines - 1) * lineHeight;

            SoundTileNameContainer.Margin = new Thickness(0, 0, 0, visibleNameMarginBottom);
            ShowNameStoryboardAnimation.To = visibleNameMarginBottom;
        }

        private void SetThemeColors()
        {
            RequestedTheme = FileManager.GetRequestedTheme();
            SoundTileNameContainerAcrylicBrush.TintColor = FileManager.GetApplicationThemeColor();
        }

        private void ContentRoot_RightTapped(object sender, RightTappedRoutedEventArgs e)
        {
            (soundItem ??= new SoundItem(Sound)).ShowFlyout(sender, e.GetPosition(sender as UIElement));
        }

        private void ContentRoot_Holding(object sender, HoldingRoutedEventArgs e)
        {
            (soundItem ??= new SoundItem(Sound)).ShowFlyout(sender, e.GetPosition(sender as UIElement));
        }

        private async void ContentRoot_PointerEntered(object sender, PointerRoutedEventArgs e)
        {
            // Show the animation of the name
            ShowNameStoryboard.Begin();

            // Scale the image
            await AnimationBuilder.Create()
                .Scale(
                    to: new Vector2(1.15f),
                    duration: TimeSpan.FromMilliseconds(200),
                    easingType: EasingType.Quartic
                )
                .Translation(
                    to: new Vector2(Convert.ToInt32(SoundTileImage.ActualWidth * -0.075), Convert.ToInt32(SoundTileImage.ActualHeight * -0.075)),
                    duration: TimeSpan.FromMilliseconds(200),
                    easingType: EasingType.Quartic
                )
                .StartAsync(SoundTileImage);
        }

        private async void ContentRoot_PointerExited(object sender, PointerRoutedEventArgs e)
        {
            // Show the animation of the name
            HideNameStoryboard.Begin();

            // Scale the image
            await AnimationBuilder.Create()
                .Scale(
                    to: new Vector2(1),
                    duration: TimeSpan.FromMilliseconds(200),
                    easingType: EasingType.Quartic
                )
                .Translation(
                    to: new Vector2(0, 0),
                    duration: TimeSpan.FromMilliseconds(200),
                    easingType: EasingType.Quartic
                )
                .StartAsync(SoundTileImage);
        }
    }
}
