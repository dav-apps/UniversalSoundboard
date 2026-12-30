using CommunityToolkit.WinUI;
using Sentry;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using UniversalSoundboard.Common;
using UniversalSoundboard.Components;
using UniversalSoundboard.DataAccess;
using UniversalSoundboard.Models;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.UI.Core;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Media.Animation;
using Windows.UI.Xaml.Navigation;

namespace UniversalSoundboard.Pages
{
    public sealed partial class StorePage : Page
    {
        // Fills whole rows with one, two, three, four or six columns.
        private const int SoundsOfTheDayCount = 12;
        private const double MinSoundCardWidth = 280;

        List<SoundResponse> soundsOfTheDay = new List<SoundResponse>();
        List<SoundResponse> recentlyAddedSounds = new List<SoundResponse>();
        ObservableCollection<string> tags = new ObservableCollection<string>();
        MediaPlayer mediaPlayer;
        StoreSoundTileTemplate currentSoundItemTemplate;
        private readonly DispatcherTimer progressTimer = new() { Interval = TimeSpan.FromMilliseconds(100) };
        bool soundsOfTheDayLoading = true;
        bool recentlyAddedSoundsLoading = true;
        bool tagsLoading = true;
        bool loadFailed;
        bool loading;

        private readonly StarterPack[] starterPacks = StarterPack.Create(FileManager.loader.GetString);

        private readonly bool showPremium = PackAccess.TestsEnabled;
        private readonly StarterPack[] premiumPacks = PackAccess.TestsEnabled
            ? StarterPack.Premium(FileManager.loader.GetString) : Array.Empty<StarterPack>();

        public StorePage()
        {
            InitializeComponent();

            mediaPlayer = new MediaPlayer
            {
                Volume = (double)FileManager.itemViewHolder.Volume / 100
            };

            mediaPlayer.MediaEnded += MediaPlayer_MediaEnded;
            progressTimer.Tick += (_, _) => currentSoundItemTemplate?.ShowProgress(mediaPlayer.PlaybackSession);
        }

        private void Page_Loaded(object sender, RoutedEventArgs e)
        {
            SetThemeColors();
            LoadSounds();
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            base.OnNavigatedFrom(e);
            progressTimer.Stop();
            mediaPlayer.Pause();
        }

        private async void MediaPlayer_MediaEnded(MediaPlayer sender, object args)
        {
            await MainPage.dispatcher.RunAsync(CoreDispatcherPriority.Normal, () =>
            {
                progressTimer.Stop();
                currentSoundItemTemplate.PlaybackStopped();
            });
        }

        private void SetThemeColors()
        {
            RequestedTheme = FileManager.GetRequestedTheme();
            SolidColorBrush appThemeColorBrush = new SolidColorBrush(FileManager.GetApplicationThemeColor());
            ContentRoot.Background = appThemeColorBrush;
        }

        private async void LoadSounds()
        {
            if (loading) return;
            loading = true;
            loadFailed = false;
            soundsOfTheDayLoading = recentlyAddedSoundsLoading = tagsLoading = true;
            Bindings.Update();
            await Task.WhenAll(
                LoadSection(LoadSoundsOfTheDay, "Store.LatestRandom"),
                LoadSection(LoadRecentlyAddedSounds, "Store.RecentlyAdded"),
                LoadSection(LoadTags, "Store.Tags"));
            soundsOfTheDayLoading = recentlyAddedSoundsLoading = tagsLoading = false;
            loading = false;
            Bindings.Update();
        }

        private async Task LoadSection(Func<Task> load, string operation)
        {
            try { await load(); }
            catch (Exception exception)
            {
                loadFailed = true;
                SentrySdk.CaptureException(exception, scope => scope.SetTag("store.operation", operation));
            }
        }

        private void RetryButton_Click(object sender, RoutedEventArgs e) => LoadSounds();

        private async Task LoadSoundsOfTheDay()
        {
            var soundsOfTheDayResult = await ApiManager.ListSounds(random: true, limit: SoundsOfTheDayCount);
            if (soundsOfTheDayResult?.Items == null) { loadFailed = true; return; }

            soundsOfTheDay = soundsOfTheDayResult.Items;
            soundsOfTheDayLoading = false;

            Bindings.Update();
        }

        private async Task LoadRecentlyAddedSounds()
        {
            var recentlyAddedSoundsResult = await ApiManager.ListSounds(latest: true);
            if (recentlyAddedSoundsResult?.Items == null) { loadFailed = true; return; }

            recentlyAddedSounds = recentlyAddedSoundsResult.Items;
            recentlyAddedSoundsLoading = false;

            Bindings.Update();
        }

        private async Task LoadTags()
        {
            // Get all tags from the API
            int totalTags = 0;

            do
            {
                var listTagsResult = await ApiManager.ListTags(limit: 500, offset: FileManager.itemViewHolder.Tags.Count);
                if (listTagsResult?.Items == null) { loadFailed = true; break; }
                if (listTagsResult.Items.Count == 0) break;

                totalTags = listTagsResult.Total;

                foreach (var item in listTagsResult.Items)
                    FileManager.itemViewHolder.Tags.Add(item.Name);

            } while (FileManager.itemViewHolder.Tags.Count < totalTags);

            // Copy the tags list
            List<string> originalTags = new List<string>();

            foreach (string tag in FileManager.itemViewHolder.Tags)
                originalTags.Add(tag);
            
            // Select tags randomly
            Random random = new Random();
            tags.Clear();

            for (int i = 0; i < originalTags.Count; i++)
            {
                int randomIndex = random.Next(originalTags.Count);

                tags.Add(originalTags.ElementAt(randomIndex));
                originalTags.RemoveAt(randomIndex);
            }

            tagsLoading = false;
            Bindings.Update();
        }

        private void StoreSoundTileTemplate_Play(object sender, EventArgs e)
        {
            if (currentSoundItemTemplate != null)
                currentSoundItemTemplate.PlaybackStopped();

            currentSoundItemTemplate = sender as StoreSoundTileTemplate;
            mediaPlayer.Pause();
            mediaPlayer.Source = MediaSource.CreateFromUri(new Uri(currentSoundItemTemplate.SoundItem.AudioFileUrl));
            mediaPlayer.Play();
            progressTimer.Start();
        }

        private void StoreSoundTileTemplate_Pause(object sender, EventArgs e)
        {
            progressTimer.Stop();
            mediaPlayer.Pause();
        }

        private void SoundsOfTheDayGridView_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (SoundsOfTheDayGridView.ItemsPanelRoot is not ItemsWrapGrid panel) return;
            int columns = Math.Clamp((int)(e.NewSize.Width / MinSoundCardWidth), 1, 6);
            if (columns == 5) columns = 4;
            panel.ItemWidth = Math.Floor(e.NewSize.Width / columns);
        }

        private async void RecentlyAddedSoundsGridView_StoreSoundTileTemplate_PointerWheelChanged(object sender, PointerRoutedEventArgs e)
        {
            await Task.Delay(1);
            var delta = e.GetCurrentPoint((UIElement)sender).Properties.MouseWheelDelta;
            ScrollHorizontalGridView(RecentlyAddedSoundsGridView, delta);
        }

        private void ScrollHorizontalGridView(GridView gridView, int delta)
        {
            ScrollViewer scrollViewer = gridView.FindDescendant<ScrollViewer>();
            scrollViewer?.ChangeView(scrollViewer.HorizontalOffset - delta, null, null);
        }

        private void SoundsGridView_ItemClick(object sender, ItemClickEventArgs e)
        {
            var soundItem = e.ClickedItem as SoundResponse;
            var gridView = sender as GridView;

            SentrySdk.CaptureMessage("StorePage-SoundsGridView-ItemClick", scope =>
            {
                scope.SetTags(new Dictionary<string, string>
                {
                    { "SoundUuid", soundItem.Uuid },
                    { "SoundName", soundItem.Name },
                    { "Section", gridView.Name }
                });
            });

            MainPage.NavigateToPage(
                typeof(StoreSoundPage),
                soundItem,
                new DrillInNavigationTransitionInfo()
            );
        }

        private void CatalogSearch_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
        {
            if (args.Reason == AutoSuggestionBoxTextChangeReason.UserInput)
                sender.ItemsSource = Catalog.Suggestions(sender.Text, FileManager.itemViewHolder.Tags);
        }

        private void CatalogSearch_QuerySubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
        {
            string query = (args.ChosenSuggestion as string ?? args.QueryText).Trim();
            if (query.Length > 0) MainPage.NavigateToPage(typeof(StoreSearchPage), query);
        }

        private void Recent_Click(object sender, RoutedEventArgs e)
            => MainPage.NavigateToPage(typeof(StoreSearchPage), CatalogView.Recent);

        private void Week_Click(object sender, RoutedEventArgs e)
            => MainPage.NavigateToPage(typeof(StoreSearchPage), CatalogView.Week);

        private void TagsGridView_ItemClick(object sender, ItemClickEventArgs e)
        {
            SentrySdk.CaptureMessage("StorePage-TagsGridView-ItemClick", scope =>
            {
                scope.SetTag("Tag", (string)e.ClickedItem);
            });

            MainPage.NavigateToPage(
                typeof(StoreSearchPage),
                e.ClickedItem,
                new DrillInNavigationTransitionInfo()
            );
        }
    }
}
