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

        // Keep only starts in the rolling seven-day window, newest first.
        public static long[] Starts(string value, long now) =>
            (value ?? "").Split(',').Select(s => long.TryParse(s, out long time) ? time : 0)
                .Where(time => time > now - 7 * 86400 && time <= now && time > 0)
                .Take(256).ToArray();
    }
}
