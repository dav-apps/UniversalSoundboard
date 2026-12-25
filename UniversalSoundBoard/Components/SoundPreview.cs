using System;
using System.Threading;
using UniversalSoundboard.Common;
using UniversalSoundboard.Models;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Media.Imaging;
using Windows.UI.Xaml.Shapes;

namespace UniversalSoundboard.Components
{
    internal sealed class SoundPreview
    {
        private readonly Image image;
        private readonly Path waveform;
        private Sound currentSound;
        private CancellationTokenSource previewRequest;

        public SoundPreview(Image image, Path waveform)
        {
            this.image = image;
            this.waveform = waveform;
        }

        public void SetSound(Sound sound)
        {
            if (currentSound == sound) return;
            if (currentSound != null)
            {
                currentSound.AudioDownloaded -= PreviewChanged;
                currentSound.ImageDownloaded -= PreviewChanged;
            }
            currentSound = sound;
            if (sound != null)
            {
                sound.AudioDownloaded += PreviewChanged;
                sound.ImageDownloaded += PreviewChanged;
            }
            LoadImage();
        }

        public void UpdateTheme()
        {
            if (currentSound != null && currentSound.ImageFile == null && waveform.Data == null)
                image.Source = new BitmapImage(Sound.GetDefaultImageUri());
        }

        private void PreviewChanged(object sender, EventArgs e) => LoadImage();

        private async void LoadImage()
        {
            previewRequest?.Cancel();
            previewRequest?.Dispose();
            previewRequest = null;
            waveform.Data = null;
            image.Visibility = Visibility.Visible;
            var sound = currentSound;
            image.Source = sound?.Image;
            // A synced image reference can arrive before the image file itself.
            if (sound == null || sound.ImageFile != null) return;

            image.Source = new BitmapImage(Sound.GetDefaultImageUri());
            if (sound.AudioFileTableObject == null) return;

            previewRequest = new CancellationTokenSource();
            var token = previewRequest.Token;
            try
            {
                var peaks = await WaveformCache.LoadAsync(sound.AudioFileTableObject.Uuid, sound.AudioFile, token);
                if (token.IsCancellationRequested || peaks == null || sound.ImageFile != null) return;

                waveform.Data = CreateWaveform(peaks);
                image.Visibility = Visibility.Collapsed;
            }
            catch (Exception ex)
            {
                if (!token.IsCancellationRequested)
                    System.Diagnostics.Debug.WriteLine($"Waveform unavailable: {ex.Message}");
            }
        }

        private static GeometryGroup CreateWaveform(byte[] peaks)
        {
            // Group the cached samples without changing the on-disk resolution.
            const int barCount = 9;
            Span<double> levels = stackalloc double[barCount];
            double min = 255, max = 0;
            for (int i = 0; i < barCount; i++)
            {
                int start = i * peaks.Length / barCount;
                int end = (i + 1) * peaks.Length / barCount;
                int sum = 0;
                for (int j = start; j < end; j++) sum += peaks[j];
                levels[i] = (double)sum / (end - start);
                min = Math.Min(min, levels[i]);
                max = Math.Max(max, levels[i]);
            }

            var bars = new GeometryGroup();
            for (int i = 0; i < barCount; i++)
            {
                // Bring out quieter variations while keeping nearly constant signals stable.
                double contrast = (levels[i] - min) / Math.Max(12, max - min);
                double radius = 1 + 3 * levels[i] / 255 + 6 * contrast;
                double x = 1.5 + 5 * i;
                bars.Children.Add(new LineGeometry
                {
                    StartPoint = new Windows.Foundation.Point(x, 11.5 - radius),
                    EndPoint = new Windows.Foundation.Point(x, 11.5 + radius)
                });
            }
            return bars;
        }
    }
}
