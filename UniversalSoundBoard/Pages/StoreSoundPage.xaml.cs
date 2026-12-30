using davClassLibrary;
using Sentry;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UniversalSoundboard.Common;
using UniversalSoundboard.Components;
using UniversalSoundboard.DataAccess;
using UniversalSoundboard.Dialogs;
using UniversalSoundboard.Models;
using Windows.ApplicationModel.DataTransfer;
using Windows.Foundation;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.System;
using Windows.UI.Core;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Automation;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Controls.Primitives;
using Windows.UI.Xaml.Documents;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Media.Animation;
using Windows.UI.Xaml.Navigation;

namespace UniversalSoundboard.Pages
{
    public sealed partial class StoreSoundPage : Page
    {
        private const double MinWideWidth = 640;
        private const int WaveformBarCount = 130;
        private const int CollapsedTagCount = 10;

        private SoundResponse soundItem;
        private readonly MediaPlayer mediaPlayer;
        private readonly MediaPlayer similarPlayer;
        private readonly DispatcherTimer progressTimer = new() { Interval = TimeSpan.FromMilliseconds(50) };
        private StoreSoundTileTemplate currentSimilarSound;
        private CancellationTokenSource lifetime;
        private byte[] peaks = new byte[WaveformBarCount];
        private bool isPlaying;
        private bool isDownloading;
        private bool showsAllTags;
        private bool updatingPosition;
        private bool belongsToUser;
        private bool detailsLoading = true;
        private Task<SoundPromotionResponse> createSoundPromotionTask;

        public StoreSoundPage()
        {
            InitializeComponent();
            RequestedTheme = FileManager.GetRequestedTheme();
            Background = Stage.Background = new SolidColorBrush(FileManager.GetApplicationThemeColor());

            double volume = (double)FileManager.itemViewHolder.Volume / 100;
            mediaPlayer = new MediaPlayer { Volume = volume };
            similarPlayer = new MediaPlayer { Volume = volume };
            mediaPlayer.MediaEnded += MediaPlayer_MediaEnded;
            mediaPlayer.MediaFailed += MediaPlayer_MediaFailed;
            similarPlayer.MediaEnded += SimilarPlayer_MediaEnded;
            progressTimer.Tick += ProgressTimer_Tick;

            string more = FileManager.loader.GetString("MoreButton/Text");
            AutomationProperties.SetName(MoreButton, more);
            ToolTipService.SetToolTip(MoreButton, more);
            AutomationProperties.SetName(PositionSlider, FileManager.loader.GetString("SoundPagePosition"));
            CatalogLink.Content = FileManager.loader.GetString("PackBreadcrumb");
            AddedText.Text = FileManager.loader.GetString("CatalogAdded");
            UpdatePlayPauseButtonUI();
        }

        protected override async void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            lifetime = new CancellationTokenSource();
            var token = lifetime.Token;
            FileManager.itemViewHolder.SoundPromotionStarted += ItemViewHolder_SoundPromotionStarted;
            CatalogLibrary.Changed += CatalogLibrary_Changed;
            if (e.Parameter == null) return;

            DescriptionSkeleton.IsLoading = TagsSkeleton.IsLoading = SimilarSkeletons.IsLoading = true;

            // Show what the list already knows, until the entire sound is loaded from the API
            soundItem = e.Parameter as SoundResponse;
            if (soundItem != null)
            {
                ShowSound();
                LoadAudio(token);
            }
            else SoundSkeleton.IsLoading = true;

            var sound = await ApiManager.RetrieveSound(soundItem?.Uuid ?? (string)e.Parameter);
            if (token.IsCancellationRequested) return;
            if (sound == null)
            {
                MainPage.NavigateToPage(typeof(StorePage));
                return;
            }

            bool audioLoaded = soundItem != null;
            soundItem = sound;
            DescriptionSkeleton.IsLoading = TagsSkeleton.IsLoading = detailsLoading = false;
            ShowSound();
            if (!audioLoaded) LoadAudio(token);

            var similarSounds = await LoadSimilarSounds(token);
            if (token.IsCancellationRequested) return;
            SimilarSkeletons.IsLoading = false;
            SimilarSoundsGridView.ItemsSource = similarSounds;
            SimilarSection.Visibility = VisibleIf(similarSounds.Count > 0);
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            base.OnNavigatedFrom(e);
            lifetime.Cancel();
            FileManager.itemViewHolder.SoundPromotionStarted -= ItemViewHolder_SoundPromotionStarted;
            CatalogLibrary.Changed -= CatalogLibrary_Changed;
            progressTimer.Stop();
            mediaPlayer.Pause();
            similarPlayer.Pause();
        }

        private void Content_SizeChanged(object sender, SizeChangedEventArgs e) => ArrangeSections();

        private void ArrangeSections()
        {
            bool wide = PageContent.ActualWidth >= MinWideWidth;
            Grid.SetColumn(Actions, wide ? 1 : 0);
            Grid.SetRow(Actions, wide ? 0 : 1);
            Grid.SetColumnSpan(Actions, wide ? 1 : 2);
            Actions.Margin = new Thickness(0, wide ? 0 : 12, -8, -8);

            bool columns = wide && DescriptionSection.Visibility == Visibility.Visible;
            Grid.SetColumnSpan(DescriptionSection, wide ? 1 : 2);
            Grid.SetColumn(TagsSection, columns ? 1 : 0);
            Grid.SetRow(TagsSection, columns ? 0 : 1);
            Grid.SetColumnSpan(TagsSection, columns ? 1 : 2);
        }

        private void CatalogLink_Click(object sender, RoutedEventArgs e)
        {
            if (Frame.BackStack.LastOrDefault()?.SourcePageType == typeof(StorePage)) MainPage.NavigateBack();
            else MainPage.NavigateToPage(typeof(StorePage));
        }

        private async void ItemViewHolder_SoundPromotionStarted(object sender, EventArgs e)
        {
            var token = lifetime.Token;
            var sound = await ApiManager.RetrieveSound(soundItem.Uuid, caching: false);
            if (sound == null || token.IsCancellationRequested) return;
            soundItem = sound;
            ShowSound();
        }

        #region Sound details
        private static Visibility VisibleIf(bool condition) => condition ? Visibility.Visible : Visibility.Collapsed;

        private void ShowSound()
        {
            belongsToUser = soundItem.User != null && soundItem.User.Id == Dav.User.Id;
            TitleText.Text = soundItem.DisplayTitle;
            ShowCreator();

            var details = new List<string>();
            if (soundItem.Duration > 0) details.Add(FormatTime(Math.Ceiling(soundItem.Duration.Value)));
            if (!string.IsNullOrEmpty(soundItem.Type)) details.Add(soundItem.Type.ToUpperInvariant());
            FormatText.Text = string.Join(" · ", details);
            if (soundItem.Duration > 0) SetDuration(soundItem.Duration.Value);

            EditButton.Visibility = DeleteItem.Visibility = VisibleIf(belongsToUser);
            PromoteItem.Visibility = VisibleIf(belongsToUser && soundItem.Promotion == null);
            ReportItem.Visibility = VisibleIf(soundItem.User != null && soundItem.Source == null && !belongsToUser);
            MoreButton.Visibility = VisibleIf(belongsToUser || ReportItem.Visibility == Visibility.Visible);
            UpdateAddButton();

            bool isHtml = soundItem.Source != null;
            DescriptionSection.Visibility = VisibleIf(detailsLoading || !string.IsNullOrWhiteSpace(soundItem.Description));
            DescriptionHtml.Visibility = VisibleIf(isHtml);
            DescriptionText.Visibility = VisibleIf(!isHtml);
            DescriptionHtml.Html = isHtml ? soundItem.Description ?? "" : "";
            DescriptionText.Text = isHtml ? "" : soundItem.Description ?? "";
            ShowTags();
            ArrangeSections();

            SoundSkeleton.IsLoading = false;
            SoundHeader.Visibility = SoundCard.Visibility = Visibility.Visible;
        }

        private void ShowCreator()
        {
            CreatorText.Inlines.Clear();
            string creator = soundItem.Source != null ? Catalog.Creator(soundItem.Source) : soundItem.User?.FirstName;
            if (belongsToUser)
            {
                CreatorText.Text = FileManager.loader.GetString("SoundPageOwn");
                return;
            }
            if (string.IsNullOrEmpty(creator)) return;

            var link = new Hyperlink { UnderlineStyle = UnderlineStyle.None };
            link.Inlines.Add(new Run { Text = creator });
            if (soundItem.Source != null)
            {
                link.NavigateUri = new Uri(soundItem.Source);
                ToolTipService.SetToolTip(link, soundItem.Source);
            }
            else link.Click += Profile_Click;

            string text = FileManager.loader.GetString(soundItem.Source != null ? "SoundPageByFreesound" : "SoundPageBy");
            int position = text.IndexOf("{0}", StringComparison.Ordinal);
            CreatorText.Inlines.Add(new Run { Text = text[..position] });
            CreatorText.Inlines.Add(link);
            CreatorText.Inlines.Add(new Run { Text = text[(position + 3)..] });
        }

        private void ShowTags()
        {
            var tags = soundItem.Tags ?? new List<string>();
            TagsSection.Visibility = VisibleIf(detailsLoading || tags.Count > 0);
            TagsGridView.ItemsSource = showsAllTags ? tags : tags.Take(CollapsedTagCount).ToList();
            AllTagsButton.Visibility = VisibleIf(tags.Count > CollapsedTagCount);
            AllTagsButton.Content = showsAllTags ? FileManager.loader.GetString("SoundPageLessTags")
                : string.Format(FileManager.loader.GetString("SoundPageAllTags"), tags.Count);
        }

        private void AllTagsButton_Click(object sender, RoutedEventArgs e)
        {
            showsAllTags = !showsAllTags;
            ShowTags();
        }

        private void ShowStatus(string resource)
        {
            Status.Text = FileManager.loader.GetString(resource);
            Status.Visibility = Visibility.Visible;
        }
        #endregion

        #region Playback
        private static string FormatTime(double seconds) => $"{(int)seconds / 60}:{(int)seconds % 60:D2}";

        private async void LoadAudio(CancellationToken token)
        {
            if (soundItem.AudioFileUrl == null) return;
            mediaPlayer.Source = MediaSource.CreateFromUri(new Uri(soundItem.AudioFileUrl));
            try
            {
                var loaded = await WaveformCache.LoadCatalogAsync(soundItem.AudioFileUrl, soundItem.Type, WaveformBarCount, token);
                if (token.IsCancellationRequested) return;
                peaks = loaded;
                DrawWaveform();
            }
            catch (Exception ex)
            {
                // The flat line still shows the position.
                if (!token.IsCancellationRequested)
                    System.Diagnostics.Debug.WriteLine($"Waveform unavailable: {ex.Message}");
            }
        }

        private void SetDuration(double seconds)
        {
            updatingPosition = true;
            PositionSlider.Maximum = seconds;
            updatingPosition = false;
            PositionSlider.IsEnabled = true;
            DurationText.Text = FormatTime(Math.Ceiling(seconds));
            UpdatePosition();
        }

        private void WaveformArea_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            DrawWaveform();
            UpdatePosition();
        }

        private void DrawWaveform()
        {
            double width = WaveformArea.ActualWidth, height = WaveformArea.ActualHeight;
            if (width == 0) return;
            int group = width >= 520 ? 1 : 2;
            int count = peaks.Length / group;
            double step = (width + 2) / count;

            GeometryGroup Bars()
            {
                var bars = new GeometryGroup();
                for (int i = 0; i < count; i++)
                {
                    double level = peaks.Skip(i * group).Take(group).Max() / 255.0;
                    // Bring out the quiet parts next to a loud peak.
                    double size = Math.Max(4, height * Math.Pow(level, 0.7));
                    bars.Children.Add(new RectangleGeometry { Rect = new Rect(i * step, (height - size) / 2, step - 2, size) });
                }
                return bars;
            }

            WaveformPath.Data = Bars();
            PlayedPath.Data = Bars();
        }

        private void UpdatePosition()
        {
            PositionText.Text = FormatTime(PositionSlider.Value);
            double part = PositionSlider.Value / PositionSlider.Maximum;
            PlayedClip.Rect = new Rect(0, 0, WaveformArea.ActualWidth * part, WaveformArea.ActualHeight);
        }

        private void ProgressTimer_Tick(object sender, object e)
        {
            currentSimilarSound?.ShowProgress(similarPlayer.PlaybackSession);
            if (!isPlaying) return;
            var session = mediaPlayer.PlaybackSession;
            double duration = session.NaturalDuration.TotalSeconds;
            if (duration > 0 && Math.Abs(duration - PositionSlider.Maximum) > 0.01) SetDuration(duration);
            SetPosition(session.Position.TotalSeconds);
        }

        private void SetPosition(double seconds)
        {
            updatingPosition = true;
            PositionSlider.Value = seconds;
            updatingPosition = false;
            UpdatePosition();
        }

        private void PositionSlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
        {
            if (updatingPosition || mediaPlayer == null) return;
            mediaPlayer.PlaybackSession.Position = TimeSpan.FromSeconds(e.NewValue);
            UpdatePosition();
        }

        private void PlayPauseButton_Click(object sender, RoutedEventArgs e)
        {
            if (isPlaying)
            {
                StopPlayback();
                return;
            }

            StopSimilarSound();
            Status.Visibility = Visibility.Collapsed;
            isPlaying = true;
            mediaPlayer.Play();
            progressTimer.Start();
            UpdatePlayPauseButtonUI();
            SentrySdk.CaptureMessage("Catalog-DetailPreview");
        }

        private void StopPlayback()
        {
            isPlaying = false;
            mediaPlayer.Pause();
            progressTimer.Stop();
            UpdatePlayPauseButtonUI();
        }

        private async void MediaPlayer_MediaEnded(MediaPlayer sender, object args)
        {
            await MainPage.dispatcher.RunAsync(CoreDispatcherPriority.Normal, () =>
            {
                StopPlayback();
                mediaPlayer.PlaybackSession.Position = TimeSpan.Zero;
                SetPosition(0);
            });
        }

        private async void MediaPlayer_MediaFailed(MediaPlayer sender, MediaPlayerFailedEventArgs args)
        {
            await MainPage.dispatcher.RunAsync(CoreDispatcherPriority.Normal, () =>
            {
                StopPlayback();
                ShowStatus("PackPreviewError");
            });
        }

        private void UpdatePlayPauseButtonUI()
        {
            string label = FileManager.loader.GetString(isPlaying ? "PauseButtonToolTip" : "PlayButtonToolTip");
            PlayPauseButton.Content = isPlaying ? "\uE103" : "\uE102";
            AutomationProperties.SetName(PlayPauseButton, label);
            ToolTipService.SetToolTip(PlayPauseButton, label);
        }
        #endregion

        #region Similar sounds
        private async Task<List<SoundResponse>> LoadSimilarSounds(CancellationToken token)
        {
            var sounds = new List<SoundResponse>();
            string tag = Catalog.MainTag(soundItem.Name, soundItem.Tags);
            if (tag == null) return sounds;
            try
            {
                // One more than needed, because the sound itself is usually among the results.
                var response = await ApiManager.ListSounds(query: tag, limit: StorePage.SoundCardCount + 1);
                if (token.IsCancellationRequested || response?.Items == null) return sounds;
                sounds.AddRange(response.Items.Where(sound => sound.Uuid != soundItem.Uuid && sound.AudioFileUrl != null)
                    .Take(StorePage.SoundCardCount));
            }
            catch (Exception ex)
            {
                SentrySdk.CaptureException(ex, scope => scope.SetTag("store.operation", "Store.Similar"));
            }
            return sounds;
        }

        private void SimilarSoundsGridView_SizeChanged(object sender, SizeChangedEventArgs e)
            => StorePage.FitSoundCards(SimilarSoundsGridView);

        private void SimilarSoundsGridView_ItemClick(object sender, ItemClickEventArgs e)
        {
            SentrySdk.CaptureMessage("StoreSoundPage-SimilarSounds-ItemClick");
            // MainPage.NavigateToPage ignores navigations to the page type that is already open.
            Frame.Navigate(typeof(StoreSoundPage), e.ClickedItem, new DrillInNavigationTransitionInfo());
        }

        private void SimilarSound_Play(object sender, EventArgs e)
        {
            StopPlayback();
            StopSimilarSound();
            currentSimilarSound = (StoreSoundTileTemplate)sender;
            similarPlayer.Source = MediaSource.CreateFromUri(new Uri(currentSimilarSound.SoundItem.AudioFileUrl));
            similarPlayer.Play();
            progressTimer.Start();
        }

        private void SimilarSound_Pause(object sender, EventArgs e)
        {
            similarPlayer.Pause();
            progressTimer.Stop();
        }

        private void StopSimilarSound()
        {
            similarPlayer.Pause();
            currentSimilarSound?.PlaybackStopped();
            currentSimilarSound = null;
        }

        private async void SimilarPlayer_MediaEnded(MediaPlayer sender, object args)
        {
            await MainPage.dispatcher.RunAsync(CoreDispatcherPriority.Normal, () =>
            {
                progressTimer.Stop();
                StopSimilarSound();
            });
        }
        #endregion

        private async void AddToSoundboardButton_Click(object sender, RoutedEventArgs e)
        {
            if (FileManager.itemViewHolder.Categories.Count > 1)
            {
                // Show the dialog to select categories
                var addToSoundboardDialog = new StoreAddToSoundboardDialog();
                addToSoundboardDialog.PrimaryButtonClick += AddToSoundboardDialog_PrimaryButtonClick;
                await addToSoundboardDialog.ShowAsync();
            }
            else
            {
                await AddSoundToSoundboard(new List<Guid>());
            }
        }

        private async void AddToSoundboardDialog_PrimaryButtonClick(Dialog sender, ContentDialogButtonClickEventArgs args)
        {
            var dialog = sender as StoreAddToSoundboardDialog;

            // Get the selected categories
            List<Guid> categoryUuids = new List<Guid>();

            foreach (var item in dialog.SelectedItems)
                categoryUuids.Add((Guid)((CustomTreeViewNode)item).Tag);

            await AddSoundToSoundboard(categoryUuids);
        }

        private async Task AddSoundToSoundboard(List<Guid> categoryUuids)
        {
            if (isDownloading) return;
            isDownloading = true;
            AddProgress.Value = 0;
            Status.Visibility = Visibility.Collapsed;
            UpdateAddButton();
            await CatalogLibrary.AddAsync(soundItem, categoryUuids, new Progress<int>(value => AddProgress.Value = value));
            isDownloading = false;
            UpdateAddButton();
            if (!CatalogLibrary.Contains(soundItem)) ShowStatus("CatalogAddError/Text");
        }

        private void CatalogLibrary_Changed(object sender, EventArgs e)
        {
            if (soundItem != null) UpdateAddButton();
        }

        private void UpdateAddButton()
        {
            bool added = CatalogLibrary.Contains(soundItem);
            AddedHint.Visibility = VisibleIf(added);
            AddToSoundboardButton.Visibility = VisibleIf(!added);
            AddToSoundboardButton.IsEnabled = !isDownloading && !CatalogLibrary.IsPending(soundItem);
            AddIcon.Visibility = VisibleIf(!isDownloading);
            AddProgress.Visibility = VisibleIf(isDownloading);
        }

        private void Profile_Click(Hyperlink sender, HyperlinkClickEventArgs args)
        {
            SentrySdk.CaptureMessage("StoreSoundPage-ProfileButton-Click", scope =>
            {
                scope.SetTag("UserId", soundItem.User.Id.ToString());
            });

            MainPage.NavigateToPage(
                typeof(StoreProfilePage),
                soundItem.User.Id,
                new DrillInNavigationTransitionInfo()
            );
        }

        private void TagsGridView_ItemClick(object sender, ItemClickEventArgs e)
        {
            SentrySdk.CaptureMessage("StoreSoundPage-TagsGridView-ItemClick", scope =>
            {
                scope.SetTag("Tag", (string)e.ClickedItem);
            });

            MainPage.Search((string)e.ClickedItem);
        }

        private async void EditButton_Click(object sender, RoutedEventArgs e)
        {
            var itemTemplate = Resources["TagsTokenizingTextBoxItemTemplate"] as DataTemplate;

            var editSoundDialog = new EditSoundDialog(soundItem, itemTemplate);
            editSoundDialog.PrimaryButtonClick += EditSoundDialog_PrimaryButtonClick;
            await editSoundDialog.ShowAsync();
        }

        private async void EditSoundDialog_PrimaryButtonClick(Dialog sender, ContentDialogButtonClickEventArgs args)
        {
            var editSoundDialog = sender as EditSoundDialog;

            string name = editSoundDialog.Name;
            string description = editSoundDialog.Description;
            List<string> tags = editSoundDialog.SelectedTags;

            FileManager.itemViewHolder.LoadingScreenMessage = FileManager.loader.GetString("StoreSoundPage-UpdateSound");
            FileManager.itemViewHolder.LoadingScreenVisible = true;

            var updateSoundResult = await ApiManager.UpdateSound(soundItem.Uuid, name, description, tags);

            FileManager.itemViewHolder.LoadingScreenVisible = false;
            FileManager.itemViewHolder.LoadingScreenMessage = "";

            if (updateSoundResult != null)
            {
                // Update the UI with the new values
                soundItem.Name = name;
                soundItem.Description = description;
                soundItem.Tags = tags;

                ShowSound();
            }
        }

        private async void DeleteButton_Click(object sender, RoutedEventArgs e)
        {
            var deleteSoundDialog = new DeleteSoundDialog(soundItem.Name);
            deleteSoundDialog.PrimaryButtonClick += DeleteSoundDialog_PrimaryButtonClick;
            await deleteSoundDialog.ShowAsync();
        }

        private async void DeleteSoundDialog_PrimaryButtonClick(Dialog sender, ContentDialogButtonClickEventArgs args)
        {
            FileManager.itemViewHolder.LoadingScreenMessage = FileManager.loader.GetString("StoreSoundPage-DeleteSound");
            FileManager.itemViewHolder.LoadingScreenVisible = true;

            var deleteSoundResult = await ApiManager.DeleteSound(soundItem.Uuid);

            FileManager.itemViewHolder.LoadingScreenVisible = false;
            FileManager.itemViewHolder.LoadingScreenMessage = "";

            if (deleteSoundResult != null && deleteSoundResult.Uuid != null)
            {
                MainPage.NavigateToPage(
                    typeof(StoreProfilePage),
                    soundItem.User.Id,
                    new DrillInNavigationTransitionInfo()
                );
            }
        }

        private async void PromoteButton_Click(object sender, RoutedEventArgs e)
        {
            createSoundPromotionTask = ApiManager.CreateSoundPromotion(
                soundItem.Uuid,
                FileManager.loader.GetString("StoreSoundPage-CreateSoundPromotionTitle"),
                FileManager.loader.GetString("Currency")
            );

            SentrySdk.CaptureMessage("StoreSoundPage-PromoteButtonClick", scope =>
            {
                scope.SetTags(new Dictionary<string, string>
                {
                    { "SoundUuid", soundItem.Uuid },
                    { "SoundName", soundItem.Name }
                });
            });

            var startSoundPromotionDialog = new StartSoundPromotionDialog();
            startSoundPromotionDialog.PrimaryButtonClick += StartSoundPromotionDialog_PrimaryButtonClick;
            await startSoundPromotionDialog.ShowAsync();
        }

        private async void StartSoundPromotionDialog_PrimaryButtonClick(Dialog sender, ContentDialogButtonClickEventArgs args)
        {
            var soundPromotionResponse = await createSoundPromotionTask;

            if (soundPromotionResponse != null && soundPromotionResponse.SessionUrl != null)
                await Launcher.LaunchUriAsync(new Uri(soundPromotionResponse.SessionUrl));

            SentrySdk.CaptureMessage("StoreSoundPage-StartSoundPromotionDialog-PrimaryButtonClick", scope =>
            {
                scope.SetTags(new Dictionary<string, string>
                {
                    { "SoundUuid", soundItem.Uuid },
                    { "SoundName", soundItem.Name }
                });
            });
        }

        private void ShareButton_Click(object sender, RoutedEventArgs e)
        {
            DataTransferManager dataTransferManager = DataTransferManager.GetForCurrentView();
            dataTransferManager.DataRequested += DataTransferManager_DataRequested;
            DataTransferManager.ShowShareUI();
        }

        private void DataTransferManager_DataRequested(DataTransferManager sender, DataRequestedEventArgs args)
        {
            DataRequest request = args.Request;
            request.Data.Properties.Title = "Share sound";
            request.Data.SetWebLink(new Uri(string.Format("{0}/sound/{1}", Constants.UniversalSoundboardWebsiteBaseUrl, soundItem.Uuid)));
        }

        private async void ReportMenuFlyoutItem_Click(object sender, RoutedEventArgs e)
        {
            var reportSoundDialog = new ReportSoundDialog();
            reportSoundDialog.PrimaryButtonClick += ReportSoundDialog_PrimaryButtonClick;
            await reportSoundDialog.ShowAsync();
        }

        private async void ReportSoundDialog_PrimaryButtonClick(Dialog sender, ContentDialogButtonClickEventArgs args)
        {
            ReportSoundDialog dialog = sender as ReportSoundDialog;
            await ApiManager.CreateSoundReport(soundItem.Uuid, dialog.Description);
        }
    }
}
