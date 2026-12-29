using System;
using System.Collections.Generic;
using System.Linq;

namespace UniversalSoundboard.Models
{
    // Curated catalog references only. Resolve the current audio URL when the user
    // previews or imports a track, never ship a copy of the third-party audio.
    public sealed class PackTrack
    {
        public string Id { get; }
        public string Title { get; }
        public string Creator { get; }
        public Uri Source { get; }
        public string Duration { get; }

        internal PackTrack(int number, string creator, int seconds, Func<string, string> text)
        {
            Id = $"freesound:{number}";
            Title = text($"PackTrack{number}");
            Creator = creator;
            Source = new Uri($"https://freesound.org/people/{creator}/sounds/{number}/");
            Duration = $"{seconds / 60}:{seconds % 60:00}";
        }
    }

    public sealed class StarterPack
    {
        public string Id { get; }
        public string Title { get; }
        public string Icon { get; }
        public string Subtitle { get; }
        public IReadOnlyList<PackTrack> Tracks { get; }

        private StarterPack(string id, string icon, Func<string, string> text, params PackTrack[] tracks)
        {
            Id = id;
            Icon = icon;
            Title = text("Pack" + id);
            Subtitle = string.Format(text("PackSubtitle"), tracks.Length);
            Tracks = tracks;
        }

        public static StarterPack[] Create(Func<string, string> text) =>
            new StarterPack[]
            {
                new("Reactions", "\uE899", text,
                    new(277290, "TinTinOko", 2, text),
                    new(76940, "zmb94", 1, text),
                    new(16735, "visual", 2, text),
                    new(112835, "Dymewiz", 12, text),
                    new(113108, "Xenonn", 5, text),
                    new(472803, "stepperboy", 2, text),
                    new(650410, "1LOVE", 3, text),
                    new(451319, "kyles", 2, text),
                    new(60976, "Robinhood76", 4, text),
                    new(316953, "wchrapcynski", 2, text)),
                new("Gaming", "\uE7FC", text,
                    new(350875, "cabled_mess", 1, text),
                    new(386649, "jalastram", 1, text),
                    new(783886, "inkyframes", 2, text),
                    new(317815, "jalastram", 3, text),
                    new(437409, "89o", 2, text),
                    new(878452, "zenosounds", 4, text),
                    new(110115, "ryansnook", 2, text),
                    new(412167, "Poligonstudio", 1, text),
                    new(322417, "Glitchedtones", 2, text),
                    new(678424, "crunchymaniac", 8, text)),
                new("Audience", "\uE716", text,
                    new(119029, "joedeshon", 8, text),
                    new(332305, "Sirderf", 11, text),
                    new(333391, "jayfrosting", 7, text),
                    new(442582, "wangzhuokun", 4, text),
                    new(96208, "Robinhood76", 2, text),
                    new(635110, "RadioCounseling", 2, text),
                    new(494361, "Sandermotions", 4, text),
                    new(387890, "Robinhood76", 11, text),
                    new(62175, "Robinhood76", 7, text),
                    new(579192, "jonsept", 3, text)),
                new("Quiz", "\uE756", text,
                    new(423219, "JapanYoshiTheGamer", 2, text),
                    new(493960, "old_bell_boy_melbourne", 11, text),
                    new(264305, "Hrusilov", 10, text),
                    new(546081, "StavSounds", 2, text),
                    new(277220, "TheDweebMan", 1, text),
                    new(320901, "suzenako", 1, text),
                    new(738588, "RandomRecord19", 5, text),
                    new(361494, "tec_studio", 10, text),
                    new(495353, "kirkpatrick.live", 2, text),
                    new(464145, "dbosst", 11, text)),
                new("Horror", "\uE7C3", text,
                    new(701551, "tec_studio", 4, text),
                    new(169978, "klankbeeld", 9, text),
                    new(415353, "owly-bee", 2, text),
                    new(459965, "florianreichelt", 5, text),
                    new(254366, "Poyekhali", 6, text),
                    new(420319, "tonik-95", 2, text),
                    new(209375, "coffeeflan", 2, text),
                    new(193834, "Ligidium", 3, text),
                    new(719977, "Mastersoundboy2005", 3, text),
                    new(209379, "coffeeflan", 1, text))
            };

        internal static string CategoryName(string title, IEnumerable<string> existing)
        {
            var names = existing.ToHashSet(StringComparer.OrdinalIgnoreCase);
            string candidate = title;
            for (int n = 2; names.Contains(candidate); n++) candidate = $"{title} ({n})";
            return candidate;
        }
    }
}
