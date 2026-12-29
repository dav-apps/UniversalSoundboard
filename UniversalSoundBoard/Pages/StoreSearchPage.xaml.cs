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
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Media.Animation;
using Windows.UI.Xaml.Navigation;

namespace UniversalSoundboard.Pages
{
    internal enum CatalogView { Favorites, Recent, Week }

    public sealed partial class StoreSearchPage : Page
    {
        const int itemsPerPage = 15;
        ObservableCollection<SoundResponse> sounds = new ObservableCollection<SoundResponse>();
        MediaPlayer mediaPlayer;
        StoreSoundTileTemplate currentSoundItemTemplate;
        bool isLoading = false;
        bool loadMoreButtonVisible = false;
        bool noResultsTextVisible = false;
        int currentPage = 0;
        int requestVersion;
        bool loadFailed;
        string retryQuery;
        string activeQuery;
        CatalogView? personalView;
        string[] personalIds;
        bool retryNextPage;

        public StoreSearchPage()
        {
            InitializeComponent();
            ContentRoot.DataContext = FileManager.itemViewHolder;

            mediaPlayer = new MediaPlayer
            {
                Volume = (double)FileManager.itemViewHolder.Volume / 100
            };

            mediaPlayer.MediaEnded += MediaPlayer_MediaEnded;
        }

        private void Page_Loaded(object sender, RoutedEventArgs e)
        {
            SetThemeColors();

            if (personalView == null && SearchAutoSuggestBox.Text.Length == 0)
            {
                // Focus on the search input
                SearchAutoSuggestBox.Focus(FocusState.Programmatic);
            }
        }

        protected override async void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);

            if (e.Parameter is CatalogView view)
            {
                personalView = view;
                ResultHeading.Text = FileManager.loader.GetString("Catalog" + view + "/Content");
                personalIds = view == CatalogView.Favorites
                    ? CatalogLibrary.FavoriteIds().ToArray()
                    : CatalogLibrary.PreviewIds(view == CatalogView.Week);
                SentrySdk.CaptureMessage("Catalog-View-" + view);
                await LoadSounds("");
                return;
            }

            string searchText = e.Parameter as string;

            if (searchText != null)
            {
                SentrySdk.CaptureMessage("StoreSearchPage-Navigation");

                SearchAutoSuggestBox.Text = searchText;
                isLoading = true;
                await LoadSounds(searchText);
            }
            else
            {
                SentrySdk.CaptureMessage("StoreSearchPage-Navigation");
            }
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            base.OnNavigatedFrom(e);
            mediaPlayer.Pause();
        }

        private async void MediaPlayer_MediaEnded(MediaPlayer sender, object args)
        {
            await MainPage.dispatcher.RunAsync(CoreDispatcherPriority.Normal, () =>
            {
                currentSoundItemTemplate.PlaybackStopped();
            });
        }

        private void SearchAutoSuggestBox_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
        {
            if (args.Reason != AutoSuggestionBoxTextChangeReason.UserInput) return;
            sender.ItemsSource = Catalog.Suggestions(sender.Text, FileManager.itemViewHolder.Tags);
            if (string.IsNullOrWhiteSpace(sender.Text) && personalView == null)
            {
                requestVersion++;
                sounds.Clear();
                ResultHeading.Text = "";
                isLoading = loadFailed = noResultsTextVisible = loadMoreButtonVisible = false;
                Bindings.Update();
            }
        }

        private async void SearchAutoSuggestBox_QuerySubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
        {
            string query = (args.ChosenSuggestion as string ?? args.QueryText).Trim();
            if (query.Length == 0) return;
            personalView = null;
            ResultHeading.Text = "";
            await LoadSounds(query);
        }

        private void SoundsGridView_ItemClick(object sender, ItemClickEventArgs e)
        {
            var item = e.ClickedItem as SoundResponse;

            SentrySdk.CaptureMessage("StoreSearchPage-SoundsGridView-ItemClick", scope =>
            {
                scope.SetTags(new Dictionary<string, string>
                {
                    { "SoundUuid", item.Uuid },
                    { "SoundName", item.Name }
                });
            });

            if (item.AudioFileUrl != null)
            {
                MainPage.NavigateToPage(
                    typeof(StoreSoundPage),
                    item,
                    new DrillInNavigationTransitionInfo()
                );
            }
        }

        private void StoreSoundTileTemplate_Play(object sender, EventArgs e)
        {
            if (currentSoundItemTemplate != null)
                currentSoundItemTemplate.PlaybackStopped();

            currentSoundItemTemplate = sender as StoreSoundTileTemplate;
            mediaPlayer.Pause();
            mediaPlayer.Source = MediaSource.CreateFromUri(new Uri(currentSoundItemTemplate.SoundItem.AudioFileUrl));
            mediaPlayer.Play();
        }

        private void StoreSoundTileTemplate_Pause(object sender, EventArgs e)
        {
            mediaPlayer.Pause();
        }

        private async void LoadMoreButton_Click(object sender, RoutedEventArgs e)
        {
            await LoadSounds(activeQuery, true);
        }

        private void SetThemeColors()
        {
            RequestedTheme = FileManager.GetRequestedTheme();
            SolidColorBrush appThemeColorBrush = new SolidColorBrush(FileManager.GetApplicationThemeColor());
            ContentRoot.Background = appThemeColorBrush;
        }

        private async Task LoadSounds(string queryText, bool nextPage = false)
        {
            if (nextPage && isLoading) return;
            int version = ++requestVersion;
            int page = nextPage ? currentPage + 1 : 0;
            retryQuery = queryText;
            retryNextPage = nextPage;
            loadFailed = false;

            if (!nextPage)
            {
                sounds.Clear();
                activeQuery = queryText;
            }
            if (personalView == null)
                SentrySdk.CaptureMessage(nextPage ? "StoreSearchPage-LoadMoreButton-Click" : "StoreSearchPage-Search");

            isLoading = true;
            loadMoreButtonVisible = false;
            noResultsTextVisible = false;
            Bindings.Update();

            try
            {
                if (personalView != null)
                {
                    int offset = page * itemsPerPage;
                    var items = await Task.WhenAll(personalIds.Skip(offset).Take(itemsPerPage)
                        .Select(id => ApiManager.RetrieveSound(id)));
                    if (version != requestVersion) return;
                    foreach (var item in items)
                        if (item?.AudioFileUrl != null) sounds.Add(item);
                    currentPage = page;
                    loadMoreButtonVisible = offset + items.Length < personalIds.Length;
                    noResultsTextVisible = sounds.Count == 0 && !loadMoreButtonVisible;
                    return;
                }

                var response = await ApiManager.ListSounds(query: queryText,
                    limit: itemsPerPage, offset: page * itemsPerPage);

                // A slower earlier search must not replace the current results.
                if (version != requestVersion) return;
                if (response?.Items == null) { loadFailed = true; return; }
                if (!nextPage && response.Items.Count == 0)
                {
                    SentrySdk.CaptureMessage("Catalog-SearchEmpty");
                    string alternative = Catalog.Alternative(queryText);
                    if (alternative != null)
                    {
                        response = await ApiManager.ListSounds(query: alternative, limit: itemsPerPage);
                        if (version != requestVersion) return;
                        if (response?.Items == null) { loadFailed = true; return; }
                        if (response.Items.Count > 0)
                        {
                            activeQuery = alternative;
                            ResultHeading.Text = FileManager.loader.GetString("CatalogAlternative") + " " + alternative;
                            SentrySdk.CaptureMessage("Catalog-SearchAlternative");
                        }
                    }
                }
                currentPage = page;
                foreach (var sound in response.Items) sounds.Add(sound);
                noResultsTextVisible = sounds.Count == 0;
                loadMoreButtonVisible = response.Items.Count == itemsPerPage;
            }
            catch (Exception exception)
            {
                if (version == requestVersion) loadFailed = true;
                SentrySdk.CaptureException(exception, scope => scope.SetTag("store.operation", "Store.Search"));
            }
            finally
            {
                if (version == requestVersion)
                {
                    isLoading = false;
                    Bindings.Update();
                }
            }
        }

        private async void RetryButton_Click(object sender, RoutedEventArgs e)
            => await LoadSounds(retryQuery, retryNextPage);
    }
}
