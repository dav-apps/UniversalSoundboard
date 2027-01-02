using UniversalSoundboard.Common;
using UniversalSoundboard.DataAccess;
using UniversalSoundboard.Models;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace UniversalSoundboard.Components
{
    public sealed partial class SoundListItemTemplate : UserControl
    {
        public Sound Sound { get => DataContext as Sound; }
        private SoundItem soundItem;
        private readonly SoundPreview preview;

        public SoundListItemTemplate()
        {
            InitializeComponent();
            ContentRoot.DataContext = FileManager.itemViewHolder;
            preview = new SoundPreview(SoundListItemImage, WaveformPath);

            Loaded += (sender, args) =>
            {
                ContentRoot.DataContext = FileManager.itemViewHolder;
                FileManager.itemViewHolder.PropertyChanged += ItemViewHolder_PropertyChanged;
                RequestedTheme = FileManager.GetRequestedTheme();
                UpdateSound();
            };
            Unloaded += (sender, args) =>
            {
                FileManager.itemViewHolder.PropertyChanged -= ItemViewHolder_PropertyChanged;
                // Ends the subscriptions of the bindings
                ContentRoot.DataContext = null;
                preview.SetSound(null);
            };
            DataContextChanged += (sender, args) =>
            {
                soundItem = null;
                if (IsLoaded) UpdateSound();
            };
        }

        private void UpdateSound()
        {
            preview.SetSound(Sound);
            if (Sound == null) return;
            Bindings.Update();
            SearchHighlight.Apply(SoundListItemName, Sound.Name);
        }

        private void ItemViewHolder_PropertyChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == ItemViewHolder.CurrentThemeKey)
            {
                RequestedTheme = FileManager.GetRequestedTheme();
                preview.UpdateTheme();
            }
        }

        private void ContentRoot_RightTapped(object sender, Windows.UI.Xaml.Input.RightTappedRoutedEventArgs e)
        {
            (soundItem ??= new SoundItem(Sound)).ShowFlyout(sender, e.GetPosition(sender as UIElement));
        }

        private void ContentRoot_Holding(object sender, Windows.UI.Xaml.Input.HoldingRoutedEventArgs e)
        {
            (soundItem ??= new SoundItem(Sound)).ShowFlyout(sender, e.GetPosition(sender as UIElement));
        }
    }
}
