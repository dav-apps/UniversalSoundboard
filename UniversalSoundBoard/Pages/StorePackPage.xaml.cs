using Sentry;
using System;
using System.Linq;
using System.Threading;
using UniversalSoundboard.DataAccess;
using UniversalSoundboard.Models;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.UI.Core;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Navigation;

namespace UniversalSoundboard.Pages
{
    public sealed partial class StorePackPage : Page
    {
        private StarterPack pack;
        private MediaPlayer player;
        private Button activeButton;
        private CancellationTokenSource lifetime;
        private int previewVersion;

        public StorePackPage()
        {
            InitializeComponent();
            RequestedTheme = FileManager.GetRequestedTheme();
            Background = new SolidColorBrush(FileManager.GetApplicationThemeColor());
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            lifetime = new CancellationTokenSource();
            pack = StarterPack.Create(FileManager.loader.GetString).Single(p => p.Id == (string)e.Parameter);
            ImportProgress.Maximum = pack.Tracks.Count;
            UpdateImportButton();
            PackLibrary.Track(pack, "Viewed");
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            lifetime.Cancel();
            StopPreview();
            lifetime.Dispose();
            base.OnNavigatedFrom(e);
        }

        private void UpdateImportButton()
        {
            int count = PackLibrary.Count(pack);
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
            var token = lifetime.Token;
            StopPreview();
            ImportButton.IsEnabled = false;
            Status.Visibility = Visibility.Collapsed;
            try
            {
                if (PackLibrary.Count(pack) < pack.Tracks.Count)
                {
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
                if (!token.IsCancellationRequested) Message(FileManager.loader.GetString("PackError"));
            }
            finally
            {
                if (!token.IsCancellationRequested) UpdateImportButton();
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
                var item = await ApiManager.RetrieveSound(track.Id);
                if (version != previewVersion) return;
                if (item?.AudioFileUrl == null || item.Source != track.Source.AbsoluteUri)
                    throw new InvalidOperationException("Pack preview unavailable.");
                player = new MediaPlayer { Volume = FileManager.itemViewHolder.Volume / 100.0 };
                player.MediaEnded += PreviewEnded;
                player.MediaFailed += PreviewFailed;
                player.Source = MediaSource.CreateFromUri(new Uri(item.AudioFileUrl));
                player.Play();
                button.Content = "\uE15B";
                CatalogLibrary.RecordPreview(item.Uuid);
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

        private void StopPreview()
        {
            previewVersion++;
            if (activeButton != null) activeButton.Content = "\uE102";
            activeButton = null;
            if (player == null) return;
            player.MediaEnded -= PreviewEnded;
            player.MediaFailed -= PreviewFailed;
            player.Dispose();
            player = null;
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
