using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Windows.Media.MediaProperties;
using Windows.Media.Transcoding;
using Windows.Storage;

namespace UniversalSoundboard.Common
{
    internal static class WaveformCache
    {
        private static readonly SemaphoreSlim Decoder = new(1);

        public static Task<byte[]> LoadAsync(Guid audioId, StorageFile source, CancellationToken token)
        {
            return Task.Run(async () =>
            {
                var folder = Path.Combine(ApplicationData.Current.LocalCacheFolder.Path, "Waveforms");
                Directory.CreateDirectory(folder);
                var path = Path.Combine(folder, $"{audioId:N}.peaks");
                var cached = ReadCache(path);
                if (cached != null || source == null) return cached;

                // Limit temporary disk usage and share results across duplicate list entries.
                await Decoder.WaitAsync(token);
                try
                {
                    cached = ReadCache(path);
                    if (cached != null) return cached;

                    var peaks = await DecodeAsync(source, ApplicationData.Current.TemporaryFolder);
                    File.WriteAllBytes(path, peaks);
                    return peaks;
                }
                finally
                {
                    Decoder.Release();
                }
            }, token);
        }

        private static byte[] ReadCache(string path)
        {
            var file = new FileInfo(path);
            if (!file.Exists || file.Length != Waveform.BarCount) return null;
            var data = File.ReadAllBytes(path);
            return data.Length == Waveform.BarCount ? data : null;
        }

        internal static async Task<byte[]> DecodeAsync(StorageFile source, StorageFolder temporaryFolder)
            => await DecodePcmAsync(source, temporaryFolder, 22050, Waveform.ReadPeaks);

        internal static async Task<T> DecodePcmAsync<T>(StorageFile source, StorageFolder temporaryFolder,
            uint rate, Func<Stream, T> read)
        {
            var output = await temporaryFolder.CreateFileAsync($"{Guid.NewGuid():N}.wav");
            try
            {
                var profile = MediaEncodingProfile.CreateWav(AudioEncodingQuality.Low);
                profile.Audio = AudioEncodingProperties.CreatePcm(rate, 2, 16);
                var operation = await new MediaTranscoder().PrepareFileTranscodeAsync(source, output, profile);
                if (!operation.CanTranscode) throw new InvalidDataException(operation.FailureReason.ToString());
                await operation.TranscodeAsync();
                using var stream = File.OpenRead(output.Path);
                return read(stream);
            }
            finally
            {
                await output.DeleteAsync(StorageDeleteOption.PermanentDelete);
            }
        }
    }
}
