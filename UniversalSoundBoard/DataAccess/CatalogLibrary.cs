using Sentry;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UniversalSoundboard.Common;
using UniversalSoundboard.Models;
using Windows.Storage;

namespace UniversalSoundboard.DataAccess
{
    internal static class CatalogLibrary
    {
        private static ApplicationDataContainer Settings(string name) =>
            ApplicationData.Current.LocalSettings.CreateContainer(name, ApplicationDataCreateDisposition.Always);

        private static readonly ApplicationDataContainer Favorites = Settings("CatalogFavorites");
        private static readonly ApplicationDataContainer History = Settings("CatalogHistory");
        private static readonly HashSet<string> Pending = new();
        public static event EventHandler Changed;

        public static bool IsFavorite(string id) => Favorites.Values.ContainsKey(id);
        public static bool IsPending(SoundResponse item) => Pending.Contains(item.Source ?? item.Uuid);
        public static bool Contains(SoundResponse item) =>
            FileManager.itemViewHolder.AllSounds.Any(s => s.Source == (item.Source ?? item.Uuid));

        public static void ToggleFavorite(string id)
        {
            if (IsFavorite(id)) Favorites.Values.Remove(id);
            else Favorites.Values[id] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            Changed?.Invoke(null, EventArgs.Empty);
            SentrySdk.CaptureMessage(IsFavorite(id) ? "Catalog-FavoriteAdded" : "Catalog-FavoriteRemoved");
        }

        public static void RecordPreview(string id)
        {
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            History.Values.TryGetValue(id, out object previous);
            History.Values[id] = string.Join(",", Catalog.Starts(previous as string, now).Prepend(now));
        }

        public static IEnumerable<string> FavoriteIds() =>
            Favorites.Values.OrderByDescending(pair => (long)pair.Value).Select(pair => pair.Key);

        public static string[] PreviewIds(bool byFrequency)
        {
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var history = History.Values.Select(pair =>
                (Id: pair.Key, Times: Catalog.Starts(pair.Value as string, now))).ToList();
            foreach (var entry in history.Where(entry => entry.Times.Length == 0))
                History.Values.Remove(entry.Id);
            return history.Where(entry => entry.Times.Length > 0)
                .OrderByDescending(entry => byFrequency ? entry.Times.Length : 0)
                .ThenByDescending(entry => entry.Times[0])
                .Take(10).Select(entry => entry.Id).ToArray();
        }

        public static async Task UndoAsync(Sound sound)
        {
            if (!FileManager.itemViewHolder.AllSounds.Contains(sound)) return;
            await FileManager.DeleteSoundAsync(sound.Uuid);
            FileManager.RemoveSound(sound.Uuid);
            FileManager.UpdatePlayAllButtonVisibility();
            Changed?.Invoke(null, EventArgs.Empty);
            SentrySdk.CaptureMessage("Catalog-AddUndone");
        }

        public static async Task<Sound> AddAsync(SoundResponse item, List<Guid> categories,
            IProgress<int> progress = null, StarterPack pack = null, string title = null)
        {
            string key = item.Source ?? item.Uuid;
            if (Contains(item) || !Pending.Add(key)) return null;
            StorageFile file = null;
            string stage = "Download";
            void Track(string name) => SentrySdk.CaptureMessage(name, scope =>
            {
                scope.SetTag("SoundUuid", item.Uuid);
                scope.SetTag("Section", pack != null ? "Pack" : progress == null ? "Tile" : "Details");
                if (pack != null) scope.SetTag("pack", pack.Id);
                if (name == "StoreSoundPage-AddToSoundboard") scope.SetTag("SoundName", item.Name);
            });

            try
            {
                Changed?.Invoke(null, EventArgs.Empty);
                Track("Catalog-AddStarted");
                var audioUri = new Uri(item.AudioFileUrl);
                // Freesound serves MP3 previews even for WAV and FLAC originals.
                string extension = audioUri.AbsolutePath.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase)
                    ? "mp3" : item.Type;
                file = await ApplicationData.Current.LocalCacheFolder.CreateFileAsync(
                    $"storedownload.{extension}", CreationCollisionOption.GenerateUniqueName);
                var result = await FileManager.DownloadBinaryDataToFile(file,
                    audioUri, progress, CancellationToken.None);
                if (!result.Key || (await file.GetBasicPropertiesAsync()).Size == 0)
                {
                    Track("Catalog-DownloadFailed");
                    return null;
                }

                stage = "Save";
                if (pack != null) categories = new() { await PackLibrary.EnsureCategoryAsync(pack) };
                var uuid = await FileManager.CreateSoundAsync(null, title ?? Catalog.Title(item.Name), categories, file, null, key);
                if (uuid == Guid.Empty) throw new IOException("Catalog sound was not saved.");
                file = null; // CreateSoundAsync consumed the cache file.
                await FileManager.AddSound(uuid);
                var sound = FileManager.itemViewHolder.AllSounds.FirstOrDefault(s => s.Uuid == uuid);
                if (sound == null)
                    throw new IOException("Catalog sound was not loaded.");
                Track(pack == null ? "StoreSoundPage-AddToSoundboard" : "Catalog-PackTrackAdded");
                return sound;
            }
            catch (Exception ex)
            {
                Track($"Catalog-{stage}Failed");
                SentrySdk.CaptureException(ex, scope => scope.SetTag("store.operation", stage));
                return null;
            }
            finally
            {
                Pending.Remove(key);
                Changed?.Invoke(null, EventArgs.Empty);
                if (file != null)
                {
                    try { await file.DeleteAsync(); }
                    catch (Exception ex) { SentrySdk.CaptureException(ex); }
                }
            }
        }
    }
}
