using System;
using System.Collections.Generic;
using System.Linq;

namespace UniversalSoundboard.Common
{
    internal static class Catalog
    {
        private static readonly string[] Extensions =
            { ".mp3", ".wav", ".ogg", ".flac", ".m4a", ".aac", ".wma", ".opus", ".aiff", ".webm" };

        private static readonly (string German, string English)[] Pairs =
        {
            ("Applaus", "applause"), ("Lachen", "laugh"), ("Stimme", "voice"),
            ("Trommel", "drum"), ("Spiel", "game"), ("Effekt", "effect"),
            ("Atmosphäre", "ambience"), ("Mensch", "human"), ("Regen", "rain"),
            ("Donner", "thunder"), ("Hund", "dog"), ("Katze", "cat"),
            ("Schritte", "footsteps"), ("Explosion", "explosion"), ("Publikum", "crowd")
        };

        public static string Title(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return name;
            string title = name.Trim();
            if (Extensions.Any(ext => title.EndsWith(ext, StringComparison.OrdinalIgnoreCase)))
                title = title[..title.LastIndexOf('.')];
            title = string.Join(" ", title.Split(new[] { '_', ' ' }, StringSplitOptions.RemoveEmptyEntries));
            return title.Length == 0 ? name : title;
        }

        /// <summary>Returns the name of the creator from the address of a sound on Freesound.</summary>
        public static string Creator(string source)
        {
            if (!Uri.TryCreate(source, UriKind.Absolute, out var uri)) return null;
            var parts = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
            return parts.Length > 1 && parts[0] == "people" ? Uri.UnescapeDataString(parts[1]) : null;
        }

        /// <summary>Returns the picture of the waveform that belongs to a preview on Freesound.</summary>
        public static Uri WaveformPicture(string audioUrl)
        {
            const string start = "https://cdn.freesound.org/previews/", end = "-hq.mp3";
            if (audioUrl == null || !audioUrl.StartsWith(start, StringComparison.Ordinal)
                || !audioUrl.EndsWith(end, StringComparison.Ordinal)) return null;
            return new Uri("https://cdn.freesound.org/displays/" + audioUrl[start.Length..^end.Length] + "_wave_L.png");
        }

        /// <summary>Returns the tag that describes the sound best: one that is also part of its name, else the first.</summary>
        public static string MainTag(string name, IReadOnlyCollection<string> tags)
        {
            if (tags == null) return null;
            var words = (Title(name) ?? "").Split(' ');
            return words.Select(word => tags.FirstOrDefault(tag => tag.Equals(word, StringComparison.OrdinalIgnoreCase)))
                .FirstOrDefault(tag => tag != null) ?? tags.FirstOrDefault();
        }

        public static string Alternative(string query)
        {
            foreach (var pair in Pairs)
            {
                if (pair.German.Equals(query, StringComparison.OrdinalIgnoreCase)) return pair.English;
                if (pair.English.Equals(query, StringComparison.OrdinalIgnoreCase)) return pair.German;
            }
            return null;
        }

        public static string[] Suggestions(string query, IEnumerable<string> tags)
        {
            query = query.Trim();
            if (query.Length == 0) return Array.Empty<string>();
            return tags.Concat(Pairs.SelectMany(pair => new[] { pair.German, pair.English }))
                .Where(tag => !string.IsNullOrWhiteSpace(tag) && tag.Contains(query, StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderByDescending(tag => tag.StartsWith(query, StringComparison.OrdinalIgnoreCase))
                .ThenBy(tag => tag.Length).Take(8).ToArray();
        }
    }
}
