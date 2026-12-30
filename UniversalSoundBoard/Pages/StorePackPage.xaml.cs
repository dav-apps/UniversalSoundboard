using Sentry;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Threading;
using System;
using UniversalSoundboard.Common;
using UniversalSoundboard.DataAccess;
using UniversalSoundboard.Models;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.Storage.Streams;
using Windows.UI.Core;
using Windows.UI.Xaml.Automation;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Navigation;
using Windows.UI.Xaml;

namespace UniversalSoundboard.Pages
{
    public sealed partial class StorePackPage : Page
    {
        private const double MinTrackWidth = 280;
        private const double MinWideWidth = 640;

        private StarterPack pack;
        private MediaPlayer player;
        private Button activeButton;
        private Microsoft.UI.Xaml.Controls.ProgressBar activeProgress;
        private readonly DispatcherTimer progressTimer = new() { Interval = TimeSpan.FromMilliseconds(100) };
        private IRandomAccessStream previewStream;
        private bool importing;
        private readonly HashSet<Button> trackButtons = new();
        private PackTrack pendingTrack;
        private PackTrack failedTrack;
        private ContentDialog testDialog;
        private CancellationTokenSource lifetime;
        private int previewVersion;

        public StorePackPage()
        {
            InitializeComponent();
            RequestedTheme = FileManager.GetRequestedTheme();
            Background = new SolidColorBrush(FileManager.GetApplicationThemeColor());
            progressTimer.Tick += (_, _) => UpdatePreviewProgress();
        }

        private void Content_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            bool wide = e.NewSize.Width >= MinWideWidth;
            Cover.Width = wide ? 280 : double.NaN;
            Cover.Height = wide ? 176 : 120;
            Grid.SetColumnSpan(Cover, wide ? 1 : 2);
            Grid.SetRow(Details, wide ? 0 : 1);
            Grid.SetColumn(Details, wide ? 1 : 0);
            Grid.SetColumnSpan(Details, wide ? 1 : 2);
            Details.Margin = wide ? new Thickness(24, 0, 0, 0) : new Thickness(0, 16, 0, 0);

            if (TrackList.ItemsPanelRoot is not VariableSizedWrapGrid panel) return;
            double width = TrackList.ActualWidth;
            panel.ItemWidth = Math.Floor(width / Math.Max(1, (int)(width / MinTrackWidth)));
        }

        // This page is only reached from the start page of the catalog.
        private void Breadcrumb_ItemClicked(Microsoft.UI.Xaml.Controls.BreadcrumbBar sender,
            Microsoft.UI.Xaml.Controls.BreadcrumbBarItemClickedEventArgs args)
        {
            if (args.Index == 0) MainPage.NavigateBack();
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            lifetime = new CancellationTokenSource();
            var packs = StarterPack.Create(FileManager.loader.GetString).AsEnumerable();
            if (PackAccess.TestsEnabled) packs = packs.Concat(StarterPack.Premium(FileManager.loader.GetString));
            pack = packs.Single(p => p.Id == (string)e.Parameter);
            AmbientDescription.Visibility = pack.IsAmbient ? Visibility.Visible : Visibility.Collapsed;
            FreeDescription.Visibility = pack.IsPremium || pack.IsAmbient ? Visibility.Collapsed : Visibility.Visible;
            TestOffer.Visibility = pack.IsPremium ? Visibility.Visible : Visibility.Collapsed;
            FileManager.itemViewHolder.UserPlanChanged += PlanChanged;
            FileManager.itemViewHolder.UserSyncFinished += PlanChanged;
            ImportProgress.Maximum = pack.Tracks.Count;
            Breadcrumb.ItemsSource = new[] { FileManager.loader.GetString("PackBreadcrumb"), pack.Title };
            UpdateImportButton();
            PackLibrary.Track(pack, "Viewed");
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            FileManager.itemViewHolder.UserPlanChanged -= PlanChanged;
            FileManager.itemViewHolder.UserSyncFinished -= PlanChanged;
            lifetime.Cancel();
            testDialog?.Hide();
            StopPreview();
            lifetime.Dispose();
            base.OnNavigatedFrom(e);
        }

        private void PlanChanged(object sender, EventArgs e)
        {
            if (!importing) UpdateImportButton();
        }

        private string Price => string.Format(FileManager.loader.GetString("PackTestPrice"), pack.TestPrice);
        private bool PlusActive => FileManager.IsUserOnPlus() && IgnorePlus.IsChecked != true;

        private void IgnorePlus_Click(object sender, RoutedEventArgs e) => UpdateImportButton();

        private async void TestBuy_Click(object sender, RoutedEventArgs e)
        {
#if DEBUG
            if (testDialog != null || importing || !pack.IsPremium || PackAccess.CanImport(pack, PlusActive)) return;
            StopPreview();
            var token = lifetime.Token;
            testDialog = new ContentDialog
            {
                Title = pack.Title,
                Content = string.Format(FileManager.loader.GetString("PackConfirmText"), Price),
                PrimaryButtonText = FileManager.loader.GetString("PackConfirm"),
                CloseButtonText = FileManager.loader.GetString("Actions-Cancel"),
                DefaultButton = ContentDialogButton.Close,
                RequestedTheme = RequestedTheme,
                XamlRoot = XamlRoot
            };
            try
            {
                PackLibrary.Track(pack, "TestCheckoutOpened");
                var result = await testDialog.ShowAsync();
                if (token.IsCancellationRequested) return;
                if (result == ContentDialogResult.Primary && PackAccess.Confirm(pack))
                    PackLibrary.Track(pack, "TestUnlocked");
                else PackLibrary.Track(pack, "TestCancelled");
                UpdateImportButton();
            }
            catch (Exception ex)
            {
                SentrySdk.CaptureException(ex);
                if (!token.IsCancellationRequested) Message(FileManager.loader.GetString("PackError"));
            }
            finally { testDialog = null; }
#else
            await Task.CompletedTask;
#endif
        }

        private void ResetPurchase_Click(object sender, RoutedEventArgs e)
        {
#if DEBUG
            if (importing) return;
            PackAccess.Reset(pack);
            Status.Visibility = Visibility.Collapsed;
            PackLibrary.Track(pack, "TestReset");
            UpdateImportButton();
#endif
        }

        private void TrackButton_Loaded(object sender, RoutedEventArgs e)
        {
            var button = (Button)sender;
            trackButtons.Add(button);
            UpdateTrackButton(button);
        }

        private void TrackButton_Unloaded(object sender, RoutedEventArgs e) =>
            trackButtons.Remove((Button)sender);

        private void UpdateTrackButton(Button button)
        {
            var track = (PackTrack)button.Tag;
            bool allowed = PackAccess.CanImportTrack(pack, track, PlusActive);
            button.Visibility = allowed ? Visibility.Visible : Visibility.Collapsed;
            if (!allowed) return;

            bool added = PackLibrary.IsImported(pack, track);
            bool pending = pendingTrack == track;
            bool failed = failedTrack == track;
            button.IsEnabled = !importing && !added;
            button.Content = added ? "\uE73E" : pending ? "\uE895" : failed ? "\uE72C" : "\uE710";
            string key = added ? "CatalogAdded" : pending ? "AddSoundsMessage"
                : failed ? "CatalogRetryAdd" : "Actions-Add";
            string label = $"{FileManager.loader.GetString(key)} – {track.Title}";
            AutomationProperties.SetName(button, label);
            ToolTipService.SetToolTip(button, label);
        }

        private void UpdateImportButton()
        {
            foreach (var button in trackButtons) UpdateTrackButton(button);
            int count = PackLibrary.Count(pack);
            bool allowed = PackAccess.CanImport(pack, PlusActive);
            ImportButton.Visibility = allowed || count == pack.Tracks.Count ? Visibility.Visible : Visibility.Collapsed;
            if (pack.IsPremium)
            {
                bool simulated = PackAccess.IsTestPurchase(pack);
                IgnorePlus.Visibility = FileManager.IsUserOnPlus() ? Visibility.Visible : Visibility.Collapsed;
                AccessStatus.Text = FileManager.loader.GetString(simulated ? "PackTestOwned"
                    : PlusActive ? "PackPlusActive" : "PackLocked");
                TestBuy.Content = string.Format(FileManager.loader.GetString("PackBuy"), Price);
                TestBuy.Visibility = allowed ? Visibility.Collapsed : Visibility.Visible;
                ResetPurchase.Visibility = simulated ? Visibility.Visible : Visibility.Collapsed;
            }
            ImportButton.Content = FileManager.loader.GetString(count == pack.Tracks.Count
                ? "PackOpen" : count == 0 ? "PackAdd" : "PackContinue");
            ImportButton.IsEnabled = true;
            ImportProgress.Visibility = Visibility.Collapsed;
        }

        private void Message(string text)
        {
            Status.Text = text;
            Status.Visibility = Visibility.Visible;
        }

        private async void Import_Click(object sender, RoutedEventArgs e)
        {
            if (importing) return;
            var track = ((Button)sender).Tag as PackTrack;
            if (sender != ImportButton && (track == null || !PackAccess.CanImportTrack(pack, track, PlusActive))) return;
            var token = lifetime.Token;
            StopPreview();
            importing = true;
            pendingTrack = track;
            failedTrack = null;
            foreach (var button in trackButtons) UpdateTrackButton(button);
            TestOffer.IsHitTestVisible = false;
            IgnorePlus.IsEnabled = ResetPurchase.IsEnabled = false;
            ImportButton.IsEnabled = false;
            Status.Visibility = Visibility.Collapsed;
            try
            {
                if (track != null)
                {
                    if (!await PackLibrary.ImportSingleAsync(pack, track, token) && !token.IsCancellationRequested)
                    {
                        failedTrack = track;
                        Message(FileManager.loader.GetString("CatalogRetryAdd"));
                    }
                    return;
                }
                if (PackLibrary.Count(pack) < pack.Tracks.Count)
                {
                    if (!PackAccess.CanImport(pack, PlusActive)) return;
                    ImportProgress.Value = 0;
                    ImportProgress.Visibility = Visibility.Visible;
                    ImportButton.Content = FileManager.loader.GetString("PackAdding");
                    int count = await PackLibrary.ImportAsync(pack, processed =>
                    {
                        if (!token.IsCancellationRequested) ImportProgress.Value = processed;
                    }, token);
                    if (token.IsCancellationRequested) return;
                    if (count < pack.Tracks.Count)
                    {
                        Message(string.Format(FileManager.loader.GetString("PackIncomplete"), count, pack.Tracks.Count));
                        return;
                    }
                }
                var category = PackLibrary.FindCategory(pack);
                if (category != null) await FileManager.ShowCategoryAsync(category.Uuid);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception ex)
            {
                SentrySdk.CaptureException(ex);
                failedTrack = track;
                if (!token.IsCancellationRequested)
                    Message(FileManager.loader.GetString(track == null ? "PackError" : "CatalogRetryAdd"));
            }
            finally
            {
                importing = false;
                pendingTrack = null;
                if (!token.IsCancellationRequested)
                {
                    TestOffer.IsHitTestVisible = true;
                    IgnorePlus.IsEnabled = ResetPurchase.IsEnabled = true;
                    UpdateImportButton();
                }
            }
        }

        private async void Preview_Click(object sender, RoutedEventArgs e)
        {
            if (!ImportButton.IsEnabled) return;
            var button = (Button)sender;
            bool stop = button == activeButton;
            StopPreview();
            if (stop) return;
            var track = (PackTrack)button.Tag;
            int version = previewVersion;
            activeButton = button;
            button.Content = "\uE712";
            try
            {
                MediaSource source;
                if (track.LocalFileName != null)
                {
                    var stream = new MemoryStream();
                    await Task.Run(() => PackAudio.Write(stream, track, preview: true));
                    if (version != previewVersion)
                    {
                        stream.Dispose();
                        return;
                    }
                    stream.Position = 0;
                    previewStream = stream.AsRandomAccessStream();
                    source = MediaSource.CreateFromStream(previewStream, track.AmbientKey == null ? "audio/mpeg" : "audio/wav");
                }
                else
                {
                    var item = await ApiManager.RetrieveSound(track.Id);
                    if (version != previewVersion) return;
                    if (item?.AudioFileUrl == null || item.Source != track.Source.AbsoluteUri)
                        throw new InvalidOperationException("Pack preview unavailable.");
                    source = MediaSource.CreateFromUri(new Uri(item.AudioFileUrl));
                }
                player = new MediaPlayer { Volume = FileManager.itemViewHolder.Volume / 100.0 };
                player.MediaEnded += PreviewEnded;
                player.MediaFailed += PreviewFailed;
                player.Source = new MediaPlaybackItem(source, TimeSpan.Zero, TimeSpan.FromSeconds(PackAudio.PreviewSeconds));
                player.Play();
                button.Content = "\uE15B";
                activeProgress = (Microsoft.UI.Xaml.Controls.ProgressBar)button.FindName("PreviewProgress");
                activeProgress.Maximum = Math.Min(track.Seconds, PackAudio.PreviewSeconds);
                activeProgress.Value = 0;
                activeProgress.Visibility = Visibility.Visible;
                progressTimer.Start();
                if (track.LocalFileName == null) CatalogLibrary.RecordPreview(track.Id);
                PackLibrary.Track(pack, "Preview");
            }
            catch (Exception ex)
            {
                if (version != previewVersion) return;
                SentrySdk.CaptureException(ex);
                StopPreview();
                Message(FileManager.loader.GetString("PackPreviewError"));
            }
        }

        private void UpdatePreviewProgress()
        {
            if (player != null && activeProgress != null)
                activeProgress.Value = player.PlaybackSession.Position.TotalSeconds;
        }

        private void StopPreview()
        {
            previewVersion++;
            progressTimer.Stop();
            if (activeProgress != null) activeProgress.Visibility = Visibility.Collapsed;
            activeProgress = null;
            if (activeButton != null) activeButton.Content = "\uE102";
            activeButton = null;
            if (player != null)
            {
                player.MediaEnded -= PreviewEnded;
                player.MediaFailed -= PreviewFailed;
                player.Dispose();
                player = null;
            }
            previewStream?.Dispose();
            previewStream = null;
        }

        private async void PreviewEnded(MediaPlayer sender, object args)
        {
            await MainPage.dispatcher.RunAsync(CoreDispatcherPriority.Normal, () =>
            {
                if (player == sender) StopPreview();
            });
        }

        private async void PreviewFailed(MediaPlayer sender, MediaPlayerFailedEventArgs args)
        {
            await MainPage.dispatcher.RunAsync(CoreDispatcherPriority.Normal, () =>
            {
                if (player != sender) return;
                StopPreview();
                Message(FileManager.loader.GetString("PackPreviewError"));
            });
        }
    }
}
