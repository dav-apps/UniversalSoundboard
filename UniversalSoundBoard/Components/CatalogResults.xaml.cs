using Sentry;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using UniversalSoundboard.Common;
using UniversalSoundboard.DataAccess;
using UniversalSoundboard.Models;
using UniversalSoundboard.Pages;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.UI.Core;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media.Animation;

namespace UniversalSoundboard.Components
{
    /// <summary>Shows the sounds of the catalog that match a search.</summary>
    public sealed partial class CatalogResults : UserControl
    {
        private const int ItemsPerPage = StorePage.SoundCardCount;
        private const int TypingDelay = 400;

        private readonly ObservableCollection<SoundResponse> sounds = new();
        private readonly MediaPlayer mediaPlayer = new();
        private readonly DispatcherTimer progressTimer = new() { Interval = TimeSpan.FromMilliseconds(100) };
        private StoreSoundTileTemplate currentTile;
        private int requestVersion;
        private int currentPage;
        private string activeQuery;
        private bool retryNextPage;

        /// <summary>The number of matching sounds in the catalog, or null while it is unknown.</summary>
        public int? Total { get; private set; }
        public event EventHandler TotalChanged;

        public CatalogResults()
        {
            InitializeComponent();
            mediaPlayer.MediaEnded += MediaPlayer_MediaEnded;
            progressTimer.Tick += (_, _) => currentTile?.ShowProgress(mediaPlayer.PlaybackSession);
        }

        /// <summary>Searches the catalog as soon as the user stops typing.</summary>
        public async void Search(string query)
        {
            Stop();
            int version = requestVersion;
            sounds.Clear();
            activeQuery = query;
            SetTotal(null);
            AlternativeText.Visibility = Visibility.Collapsed;
            ShowState(loading: true);

            await Task.Delay(TypingDelay);
            if (version == requestVersion) await Load(false);
        }

        /// <summary>Ends the preview and drops the answers to running requests.</summary>
        public void Stop()
        {
            requestVersion++;
            StopPreview();
        }

        /// <summary>Stops everything when the page is left, as the player would keep the page in memory.</summary>
        public void Detach()
        {
            Stop();
            mediaPlayer.MediaEnded -= MediaPlayer_MediaEnded;
        }

        private async Task Load(bool nextPage)
        {
            int version = ++requestVersion;
            int page = nextPage ? currentPage + 1 : 0;
            retryNextPage = nextPage;
            ShowState(loading: true);
            SentrySdk.CaptureMessage(nextPage ? "Search-Catalog-LoadMore" : "Search-Catalog");

            try
            {
                var response = await ApiManager.ListSounds(query: activeQuery, limit: ItemsPerPage, offset: page * ItemsPerPage);
                if (version != requestVersion) return;

                string alternative = nextPage || response?.Items?.Count != 0 ? null : Catalog.Alternative(activeQuery);
                if (alternative != null)
                {
                    response = await ApiManager.ListSounds(query: alternative, limit: ItemsPerPage);
                    if (version != requestVersion) return;
                    if (response?.Items?.Count > 0)
                    {
                        activeQuery = alternative;
                        AlternativeText.Text = FileManager.loader.GetString("CatalogAlternative") + " " + alternative;
                        AlternativeText.Visibility = Visibility.Visible;
                    }
                }

                if (response?.Items == null)
                {
                    ShowState(failed: true);
                    return;
                }

                currentPage = page;
                foreach (var sound in response.Items) sounds.Add(sound);
                SetTotal(response.Total);
                ShowState(more: response.Items.Count == ItemsPerPage && sounds.Count < response.Total);
            }
            catch (Exception exception)
            {
                SentrySdk.CaptureException(exception, scope => scope.SetTag("store.operation", "Store.Search"));
                if (version == requestVersion) ShowState(failed: true);
            }
        }

        private void SetTotal(int? total)
        {
            Total = total;
            TotalChanged?.Invoke(this, EventArgs.Empty);
        }

        private void ShowState(bool loading = false, bool failed = false, bool more = false)
        {
            static Visibility When(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

            // As many placeholders as sounds will be added, which can be fewer on the last page
            if (loading)
                Skeletons.Count = Total > sounds.Count ? Math.Min(ItemsPerPage, Total.Value - sounds.Count) : ItemsPerPage;

            Skeletons.IsLoading = loading;
            ErrorPanel.Visibility = When(failed);
            LoadMoreButton.Visibility = When(more);
            NoResultsText.Visibility = When(!loading && !failed && sounds.Count == 0);
        }

        private void StopPreview()
        {
            progressTimer.Stop();
            mediaPlayer.Pause();
            currentTile?.PlaybackStopped();
            currentTile = null;
        }

        private async void MediaPlayer_MediaEnded(MediaPlayer sender, object args)
            => await Dispatcher.RunAsync(CoreDispatcherPriority.Normal, StopPreview);

        private void StoreSoundTileTemplate_Play(object sender, EventArgs e)
        {
            StopPreview();
            currentTile = (StoreSoundTileTemplate)sender;
            mediaPlayer.Volume = (double)FileManager.itemViewHolder.Volume / 100;
            mediaPlayer.Source = MediaSource.CreateFromUri(new Uri(currentTile.SoundItem.AudioFileUrl));
            mediaPlayer.Play();
            progressTimer.Start();
        }

        private void StoreSoundTileTemplate_Pause(object sender, EventArgs e)
        {
            progressTimer.Stop();
            mediaPlayer.Pause();
        }

        private void SoundsGridView_SizeChanged(object sender, SizeChangedEventArgs e) => StorePage.FitSoundCards(SoundsGridView);

        private void SoundsGridView_ItemClick(object sender, ItemClickEventArgs e)
        {
            var sound = (SoundResponse)e.ClickedItem;
            if (sound.AudioFileUrl == null) return;

            SentrySdk.CaptureMessage("Search-Catalog-ItemClick", scope =>
            {
                scope.SetTags(new Dictionary<string, string>
                {
                    { "SoundUuid", sound.Uuid },
                    { "SoundName", sound.Name }
                });
            });

            MainPage.NavigateToPage(typeof(StoreSoundPage), sound, new DrillInNavigationTransitionInfo());
            FileManager.itemViewHolder.Title = FileManager.loader.GetString("Store-Title");
            FileManager.UpdatePlayAllButtonVisibility();
        }

        private async void LoadMoreButton_Click(object sender, RoutedEventArgs e) => await Load(true);

        private async void RetryButton_Click(object sender, RoutedEventArgs e) => await Load(retryNextPage);
    }
}
