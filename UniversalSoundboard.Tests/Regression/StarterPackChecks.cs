using System.Xml.Linq;
using UniversalSoundboard.Common;
using UniversalSoundboard.Models;

internal static class StarterPackChecks
{
    internal static void Run(Action<bool, string> check)
    {
        foreach (var culture in new[] { "de-DE", "en-US" })
        {
            var resources = XDocument.Load(Path.Combine(AppContext.BaseDirectory, culture + ".resw"))
                .Root.Elements("data").ToDictionary(e => e.Attribute("name").Value, e => e.Element("value").Value);
            var packs = StarterPack.Create(key => resources[key]);
            check(packs.Length == 6 && packs.Select(p => p.Id).Distinct().Count() == 6, "distinct starter packs");
            check(packs.All(p => p.Tracks.Count == (p.IsAmbient ? 10 : 30) && p.Subtitle.Contains(p.Tracks.Count.ToString()) && p.Title.Length > 0),
                "pack labels reflect actual track counts");
            var premium = StarterPack.Premium(key => resources[key]);
            check(premium.Length == 4 && premium.All(p => p.IsPremium && p.TestPrice > 0 && p.Tracks.Count == 30),
                "four premium packs with example prices");
            check(premium.SelectMany(p => p.Tracks).Select(t => t.Id).Distinct().Count() == 120,
                "premium sound sources are unique");
            check(packs.All(p => !p.IsPremium && PackAccess.CanImport(p, false)), "starter packs stay free");
            check(premium.All(p => !PackAccess.CanImport(p, false)), "premium packs locked by default");
            check(packs.All(p => p.Tracks.All(t => PackAccess.CanImportTrack(p, t, false))),
                "each free sound can be added separately");
            check(premium.All(p => p.Tracks.All(t => !PackAccess.CanImportTrack(p, t, false))),
                "no individual imports from a locked premium pack");
            check(!PackAccess.CanImportTrack(packs[0], premium[0].Tracks[0], false)
                && !PackAccess.CanImportTrack(packs[0], packs[1].Tracks[0], true),
                "a track must belong to the requested pack");
#if DEBUG
            check(premium.All(p => p.Tracks.All(t => PackAccess.CanImportTrack(p, t, true))),
                "Plus unlocks each premium sound");
            check(premium.All(p => PackAccess.CanImport(p, true)), "Plus unlocks preview packs in debug");
            check(!PackAccess.Confirm(packs[0]), "cannot buy a free pack");
            check(PackAccess.Confirm(premium[0]) && !PackAccess.Confirm(premium[0]), "test confirmation is idempotent");
            var reopened = StarterPack.Premium(key => resources[key]);
            check(reopened[0].Tracks.All(t => PackAccess.CanImportTrack(reopened[0], t, false))
                && !PackAccess.CanImportTrack(reopened[1], reopened[1].Tracks[0], false)
                && !PackAccess.CanImportTrack(reopened[0], reopened[1].Tracks[0], false),
                "a test purchase unlocks individual sounds only in the purchased pack");
            check(PackAccess.CanImport(reopened[0], false) && !PackAccess.CanImport(reopened[1], false),
                "reopening the same pack keeps its unlock without granting the next");
            PackAccess.Reset(reopened[0]);
            check(!PackAccess.CanImportTrack(reopened[0], reopened[0].Tracks[0], false),
                "reset removes single-track access");
            check(!PackAccess.CanImport(premium[0], false), "reset locks the test purchase again");
#else
            check(!PackAccess.TestsEnabled && premium.All(p => !PackAccess.CanImport(p, true)),
                "release builds exclude the simulated offers");
#endif
            var ambient = packs.Concat(premium).Where(p => p.IsAmbient).ToArray();
            check(ambient.Length == 2 && !ambient[0].IsPremium && ambient[1].IsPremium &&
                ambient[0].Tracks.Count == 10 && ambient[1].Tracks.Count == 30, "ambient access tiers");
            check(ambient.SelectMany(p => p.Tracks).All(t => t.Duration == "5:00" && t.Seconds == 300 &&
                t.Title.Length > 0 && t.Source.Host == "freesound.org" && t.Creator.Length > 0 && AmbientAudio.IsSource(t.Id)), "local five-minute ambience");
            check(PackAudio.PreviewSeconds == 20 && !AmbientAudio.IsSource("urn:universalsoundboard:effect:AmbientField200270"),
                "pack preview limit and distinct IDs for new five-minute imports");
            check(!AmbientAudio.IsSource(null) && !AmbientAudio.IsSource("urn:universalsoundboard:effect:AmbientFake")
                && !AmbientAudio.IsSource(premium[0].Tracks[0].Id), "recognize only known ambient tracks");
            if (culture == "de-DE")
            {
                var renders = new HashSet<string>();
                foreach (var track in ambient.SelectMany(p => p.Tracks))
                    CheckAmbience(track, renders, check);
                foreach (var track in premium.Where(p => !p.IsAmbient).SelectMany(p => p.Tracks))
                {
                    using var full = new MemoryStream();
                    PackAudio.Write(full, track, preview: false);
                    byte[] bytes = full.ToArray();
                    check(track.LocalFileName == track.Id.Split(':')[1] + ".mp3" && bytes.Length > 1000 &&
                        (bytes.AsSpan().StartsWith("ID3"u8) || (bytes[0] == 0xff && (bytes[1] & 0xe0) == 0xe0)),
                        $"bundled Freesound MP3 for {track.Id}");
                    check(renders.Add(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes))),
                        $"distinct recording for {track.Id}");
                    using var preview = new MemoryStream();
                    PackAudio.Write(preview, track, preview: true);
                    check(bytes.SequenceEqual(preview.ToArray()) && track.Seconds is > 0 and <= PackAudio.PreviewSeconds,
                        $"same short MP3 for preview and import of {track.Id}");
                }
            }
            check(packs.Concat(premium).All(p => p.Tracks.Select(t => t.Title)
                .Distinct(StringComparer.OrdinalIgnoreCase).Count() == p.Tracks.Count),
                "unique localized titles within each sound pack");
            var tracks = packs.Concat(premium).Where(p => !p.IsAmbient).SelectMany(p => p.Tracks).ToList();
            check(tracks.Select(t => t.Id).Distinct().Count() == 240 && tracks.All(t => t.Title.Length > 0),
                "unique catalog IDs and localized titles");
            check(tracks.All(t => t.Source.AbsoluteUri ==
                $"https://freesound.org/people/{t.Creator}/sounds/{t.Id.Split(':')[1]}/"),
                "pack sources credit the correct Freesound entry");
        }
        check(StarterPack.CategoryName("Gaming", new[] { "gaming", "Gaming (2)" }) == "Gaming (3)",
            "avoid colliding with existing user categories");
        check(StarterPack.CategoryName("Gaming", Array.Empty<string>()) == "Gaming", "use available category title");
    }

    private static void CheckAmbience(PackTrack track, HashSet<string> renders, Action<bool, string> check)
    {
        const int dataBytes = 300 * AudioLoop.Rate * 4;
        using var full = new MemoryStream(44 + dataBytes);
        PackAudio.Write(full, track, preview: false);
        var wav = full.GetBuffer();
        int period = AudioLoop.Rate * 30;
        check(full.Length == 44 + dataBytes && BitConverter.ToInt32(wav, 40) == dataBytes &&
            BitConverter.ToInt16(wav, 22) == 2 && BitConverter.ToInt32(wav, 24) == AudioLoop.Rate &&
            wav.AsSpan(44, dataBytes - 4 * period).SequenceEqual(wav.AsSpan(44 + 4 * period)), track.Id + " exact periods");
        using var preview = new MemoryStream();
        PackAudio.Write(preview, track, preview: true);
        const int previewBytes = 20 * AudioLoop.Rate * 4;
        check(preview.Length == 44 + previewBytes && BitConverter.ToInt32(preview.GetBuffer(), 40) == previewBytes &&
            wav.AsSpan(44, previewBytes).SequenceEqual(preview.GetBuffer().AsSpan(44, previewBytes)), track.Id + " 20-second preview");
        check(renders.Add(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(wav.AsSpan(44, 4 * period)))),
            track.Id + " unique audio");
        var samples = new short[dataBytes / 2];
        Buffer.BlockCopy(wav, 44, samples, 0, wav.Length - 44);
        double sum = 0;
        int peak = 0;
        foreach (short sample in samples)
        {
            sum += sample * sample;
            peak = Math.Max(peak, Math.Abs((int)sample));
        }
        check(peak < 30000 && Math.Sqrt(sum / samples.Length) > 500, track.Id + " sustained audio with headroom");
        var loop = AudioLoop.Detect(samples);
        check(loop != null && loop.End - loop.Start == period, track.Id + " recognized by loop detector");
        var cursor = new LoopCursor(loop) { Position = loop.End - AudioLoop.Blend, Remaining = int.MaxValue };
        var buffer = new float[4 * AudioLoop.Blend];
        cursor.Read(buffer);
        check(cursor.Position == loop.Start + AudioLoop.Blend && cursor.Remaining == int.MaxValue &&
            buffer.Select((sample, i) => sample == samples[2 * (loop.Start - AudioLoop.Blend) + i] / 32768f).All(same => same),
            track.Id + " sample-exact infinite loop across splice");
    }
}
