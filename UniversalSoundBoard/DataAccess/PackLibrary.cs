using Sentry;
using System;
using System.IO;
using System.Linq;
using UniversalSoundboard.Common;
using System.Threading;
using System.Threading.Tasks;
using UniversalSoundboard.Models;
using Windows.Storage;

namespace UniversalSoundboard.DataAccess
{
    internal static class PackLibrary
    {
        private static readonly SemaphoreSlim ImportGate = new(1, 1);
        private static ApplicationDataContainer Settings => ApplicationData.Current.LocalSettings;

        public static Category FindCategory(StarterPack pack)
        {
            if (Settings.Values.TryGetValue("StarterPack." + pack.Id, out object value) && value is Guid id)
                return FileManager.FindCategory(id);
            return null;
        }

        // Called only during a serialized import, after the first successful download
        // or when an existing local sound is ready to be added to the category.
        public static async Task<Guid> EnsureCategoryAsync(StarterPack pack)
        {
            var existing = FindCategory(pack);
            if (existing != null) return existing.Uuid;

            var holder = FileManager.itemViewHolder;
            string name = StarterPack.CategoryName(pack.Title, holder.Categories.Select(c => c.Name));
            var id = await FileManager.CreateCategoryAsync(null, null, name, pack.Icon);
            var category = await FileManager.GetCategoryAsync(id, false)
                ?? throw new InvalidOperationException("Could not load pack category.");
            Settings.Values["StarterPack." + pack.Id] = id;
            FileManager.AddCategory(category, Guid.Empty);
            holder.TriggerCategoriesLoadedEvent(null);
            return id;
        }

        private static bool Matches(PackTrack track, string source) =>
            source == track.Id || (track.AmbientKey == null && source == track.Source.AbsoluteUri);

        private static Sound LocalSound(PackTrack track) =>
            FileManager.itemViewHolder.AllSounds.FirstOrDefault(sound => Matches(track, sound.Source));

        public static bool IsImported(StarterPack pack, PackTrack track) =>
            FindCategory(pack) is Category category &&
            LocalSound(track)?.Categories.Any(c => c.Uuid == category.Uuid) == true;

        public static int Count(StarterPack pack)
        {
            var category = FindCategory(pack);
            return category == null ? 0 : pack.Tracks.Count(track =>
                LocalSound(track)?.Categories.Any(c => c.Uuid == category.Uuid) == true);
        }

        private static async Task ImportTrackAsync(StarterPack pack, PackTrack track, CancellationToken token)
        {
            var sound = LocalSound(track);
            if (sound == null)
            {
                if (track.LocalFileName != null)
                {
                    await ImportLocalAsync(pack, track, token);
                    return;
                }
                var item = await ApiManager.RetrieveSound(track.Id);
                token.ThrowIfCancellationRequested();
                if (item?.AudioFileUrl == null || item.Source != track.Source.AbsoluteUri)
                    throw new InvalidOperationException("Pack track unavailable or source changed.");
                await CatalogLibrary.AddAsync(item, new(), pack: pack, title: track.Title);
                return;
            }

            var category = await EnsureCategoryAsync(pack);
            if (sound.Categories.Any(c => c.Uuid == category)) return;
            var ids = sound.Categories.Select(c => c.Uuid).Append(category).Distinct().ToList();
            await FileManager.SetCategoriesOfSoundAsync(sound.Uuid, ids);
            await FileManager.ReloadSound(sound.Uuid);
        }

        private static async Task ImportLocalAsync(StarterPack pack, PackTrack track, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var file = await ApplicationData.Current.LocalCacheFolder.CreateFileAsync(
                $"pack-{track.LocalFileName}", CreationCollisionOption.GenerateUniqueName);
            try
            {
                using (var stream = await file.OpenStreamForWriteAsync())
                    await Task.Run(() => PackAudio.Write(stream, track, preview: false), token);
                token.ThrowIfCancellationRequested();
                var category = await EnsureCategoryAsync(pack);
                var id = await FileManager.CreateSoundAsync(null, track.Title, category, file, null,
                    track.AmbientKey == null ? track.Source.AbsoluteUri : track.Id);
                if (id == Guid.Empty) throw new IOException("Pack effect could not be saved.");
                file = null; // CreateSoundAsync consumed the temporary file.
                await FileManager.AddSound(id);
            }
            finally
            {
                if (file != null) await file.DeleteAsync();
            }
        }

        public static async Task<bool> ImportSingleAsync(StarterPack pack, PackTrack track, CancellationToken token)
        {
            await ImportGate.WaitAsync(token);
            try
            {
                if (!PackAccess.CanImportTrack(pack, track, FileManager.IsUserOnPlus()))
                    throw new UnauthorizedAccessException("Track is not available in this pack.");
                if (IsImported(pack, track)) return true;
                await ImportTrackAsync(pack, track, token);
                bool added = IsImported(pack, track);
                if (added) Track(pack, "SingleImported");
                return added;
            }
            finally { ImportGate.Release(); }
        }

        public static async Task<int> ImportAsync(StarterPack pack, Action<int> progress, CancellationToken token)
        {
            await ImportGate.WaitAsync(token);
            try
            {
                if (!PackAccess.CanImport(pack, FileManager.IsUserOnPlus()))
                    throw new UnauthorizedAccessException("Pack is locked.");
                Track(pack, "ImportStarted");
                int processed = 0;
                foreach (var track in pack.Tracks)
                {
                    token.ThrowIfCancellationRequested();
                    try { await ImportTrackAsync(pack, track, token); }
                    catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
                    catch (Exception ex)
                    {
                        SentrySdk.CaptureException(ex, scope => scope.SetTag("pack", pack.Id));
                    }
                    progress(++processed);
                }
                int count = Count(pack);
                if (count == pack.Tracks.Count)
                {
                    var category = FindCategory(pack);
                    Settings.Values["PackFirstPlay." + category.Uuid] =
                        new ApplicationDataCompositeValue
                        {
                            ["pack"] = pack.Id,
                            ["expires"] = DateTimeOffset.UtcNow.AddDays(7).ToUnixTimeSeconds()
                        };
                    Track(pack, "Imported");
                }
                else Track(pack, "ImportIncomplete");
                return count;
            }
            finally { ImportGate.Release(); }
        }

        public static void Track(StarterPack pack, string action) =>
            SentrySdk.CaptureMessage("Catalog-Pack-" + action, scope => scope.SetTag("pack", pack.Id));

        public static void RecordFirstPlay(Sound sound)
        {
            if (sound?.Source == null) return;
            bool effect = sound.Source.StartsWith("urn:universalsoundboard:effect:", StringComparison.Ordinal);
            if (!effect && !sound.Source.StartsWith("https://freesound.org/", StringComparison.Ordinal)) return;
            try
            {
                foreach (var category in sound.Categories)
                {
                    string key = "PackFirstPlay." + category.Uuid;
                    if (!Settings.Values.TryGetValue(key, out object value) ||
                        value is not ApplicationDataCompositeValue marker) continue;
                    if ((long)marker["expires"] >= DateTimeOffset.UtcNow.ToUnixTimeSeconds())
                    {
                        var packs = StarterPack.Create(FileManager.loader.GetString).AsEnumerable();
                        packs = packs.Concat(StarterPack.Premium(FileManager.loader.GetString));
                        var pack = packs.FirstOrDefault(p => p.Id == (string)marker["pack"]);
                        if (pack == null || !pack.Tracks.Any(t => Matches(t, sound.Source))) continue;
                        Track(pack, "FirstPlayWithinWeek");
                    }
                    Settings.Values.Remove(key);
                }
            }
            catch (Exception ex) { SentrySdk.CaptureException(ex); }
        }
    }
}
