using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Windows.Media.Editing;
using Windows.Storage;

namespace UniversalSoundboard.Common
{
    internal static class AudioLoopCache
    {
        // Keep only one bulk import waiting on the decoder, so playback and
        // flyout requests do not queue behind a whole soundboard.
        private static readonly SemaphoreSlim Imports = new(1);
        private static readonly SemaphoreSlim Decoder = new(1);
        private const int MaxSeconds = 360;

        public static async Task PrepareAsync(FileInfo source)
        {
            if (source == null) return;
            await Imports.WaitAsync().ConfigureAwait(false);
            try
            {
                var file = await StorageFile.GetFileFromPathAsync(source.FullName);
                await HasLoopAsync(file);
            }
            catch (Exception)
            {
                // A file can be removed or moved before its turn.
            }
            finally { Imports.Release(); }
        }

        public static async Task<bool> HasLoopAsync(StorageFile file) =>
            file != null && (await LoadAsync(file, false)).Available;

        public static async Task<AudioLoop> LoadForPlaybackAsync(StorageFile file) =>
            (await LoadAsync(file, true)).Loop;

        private static Task<(bool Available, AudioLoop Loop)> LoadAsync(StorageFile file, bool playback) =>
            Task.Run(async () =>
            {
                try
                {
                    var cache = await GetCacheAsync(file);
                    var points = cache?.Read();
                    if (points.HasValue && (!playback || !points.Value.Available))
                        return (points.Value.Available, (AudioLoop)null);

                    await Decoder.WaitAsync();
                    try
                    {
                        // An import or another player may have finished while we waited.
                        points ??= cache?.Read();
                        if (points.HasValue && (!playback || !points.Value.Available))
                            return (points.Value.Available, (AudioLoop)null);

                        // Library files have no extension. Shell duration can be zero.
                        var clip = await MediaClip.CreateFromFileAsync(file);
                        AudioLoop loop = null;
                        if (clip.OriginalDuration.TotalSeconds is >= 2 and <= MaxSeconds)
                        {
                            loop = await WaveformCache.DecodePcmAsync(file, ApplicationData.Current.TemporaryFolder,
                                AudioLoop.Rate, stream => ReadLoop(stream, points));
                        }
                        if (!points.HasValue || points.Value.Length != (loop?.Length ?? 0))
                            cache?.Write(loop);
                        return (loop != null, playback ? loop : null);
                    }
                    finally { Decoder.Release(); }
                }
                catch (Exception)
                {
                    // A transient read/decoder failure is not a negative detection.
                    return (false, (AudioLoop)null);
                }
            });

        private static async Task<LoopCacheFile> GetCacheAsync(StorageFile file)
        {
            try
            {
                if (string.IsNullOrEmpty(file.Path)) return null;
                var info = await file.GetBasicPropertiesAsync();
                var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(file.Path)));
                var folder = Path.Combine(ApplicationData.Current.LocalCacheFolder.Path, "AudioLoops-v1");
                return new LoopCacheFile(Path.Combine(folder, key), info.Size, info.DateModified.UtcTicks);
            }
            catch (Exception) { return null; }
        }

        private static AudioLoop ReadLoop(Stream stream, LoopPoints? points)
        {
            using var reader = new BinaryReader(stream, Encoding.ASCII, leaveOpen: true);
            long bytes = Waveform.FindData(reader);
            if (bytes > MaxSeconds * AudioLoop.Rate * 4 || bytes % 4 != 0) return null;
            var samples = new short[bytes / 2];
            stream.ReadExactly(MemoryMarshal.AsBytes(samples.AsSpan()));
            if (points is { Available: true } cached && cached.Length == samples.Length / 2)
                return new AudioLoop(samples, cached.Start, cached.End);
            return AudioLoop.Detect(samples);
        }
    }
}
