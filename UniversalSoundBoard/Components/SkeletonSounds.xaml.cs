using UniversalSoundboard.DataAccess;
using UniversalSoundboard.Pages;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace UniversalSoundboard.Components
{
    /// <summary>Placeholders in the shape of the sounds on the soundboard, as list or as tiles.</summary>
    public sealed partial class SkeletonSounds : UserControl
    {
        private const double HeaderHeight = 100;
        private const double HeaderWithTabsHeight = 139;
        // The gap between the header and the first sound
        private const double SoundsTop = 6;
        // Enough to fill a high window
        private const int SoundCount = 40;
        private static readonly double[] nameWidths = { 136, 88, 160, 112, 72, 144 };

        public bool IsLoading
        {
            get => Placeholder.IsLoading;
            set
            {
                if (value == Placeholder.IsLoading) return;
                if (value) ApplySettings();
                Visibility = value ? Visibility.Visible : Visibility.Collapsed;
                Placeholder.IsLoading = value;
            }
        }

        public SkeletonSounds()
        {
            InitializeComponent();

            for (int i = 0; i < SoundCount; i++)
            {
                SoundsItemsControl.Items.Add(nameWidths[i % nameWidths.Length]);
                SoundsGridView.Items.Add(new SkeletonItem(nameWidths[i % nameWidths.Length]));
            }
        }

        private void ApplySettings()
        {
            bool showTabs = FileManager.itemViewHolder.ShowSoundsPivot;
            bool showList = FileManager.itemViewHolder.ShowListView;
            double headerHeight = showTabs ? HeaderWithTabsHeight : HeaderHeight;

            HeaderRow.Height = new GridLength(headerHeight);
            Tabs.Visibility = showTabs ? Visibility.Visible : Visibility.Collapsed;
            SoundsItemsControl.Margin = SoundsGridView.Margin = new Thickness(0, headerHeight + SoundsTop, 0, 0);
            SoundsItemsControl.Visibility = showList ? Visibility.Visible : Visibility.Collapsed;
            SoundsGridView.Visibility = showList ? Visibility.Collapsed : Visibility.Visible;
        }

        private void SoundsGridView_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (SoundsGridView.ItemsPanelRoot is ItemsWrapGrid panel)
                panel.ItemWidth = SoundPage.GetSoundTileWidth(SoundsGridView.ActualWidth) + 4;
        }
    }
}
