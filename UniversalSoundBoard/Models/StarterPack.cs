using System;
using System.Collections.Generic;
using System.Linq;
using UniversalSoundboard.Common;

namespace UniversalSoundboard.Models
{
    public sealed class PackTrack
    {
        public string Id { get; }
        public string Title { get; }
        public string Creator { get; }
        public Uri Source { get; }
        public string Duration { get; }

        public int Seconds { get; }
        internal string AmbientKey { get; }
        internal string LocalFileName { get; }

        internal PackTrack(AmbientAudio.Recording recording, Func<string, string> text)
            : this(recording.Number, recording.Creator, AmbientAudio.Seconds, text, ambient: recording)
        {
        }

        internal PackTrack(int number, string creator, int seconds, Func<string, string> text,
            bool bundled = false, AmbientAudio.Recording ambient = null)
        {
            Id = ambient?.SourceId ?? $"freesound:{number}";
            AmbientKey = ambient?.Key;
            LocalFileName = ambient != null ? $"{number}.wav" : bundled ? $"{number}.mp3" : null;
            Title = text(ambient != null ? "EffectAmbient" + AmbientKey : $"PackTrack{number}");
            Creator = creator;
            Seconds = seconds;
            Source = new Uri($"https://freesound.org/people/{creator}/sounds/{number}/");
            Duration = $"{seconds / 60}:{seconds % 60:00}";
        }
    }

    public sealed class StarterPack
    {
        internal const string QuizIcon = "\U0001F3C6"; // Trophy
        internal const string HorrorIcon = "\U0001F480"; // Skull
        internal const string TabletopIcon = "\U0001F3B2"; // Dice

        public string Id { get; }
        public string Title { get; }
        public string Icon { get; }
        public string Subtitle { get; }
        public IReadOnlyList<PackTrack> Tracks { get; }
        public bool IsAmbient => AmbientAudio.IsSource(Tracks[0].Id);
        public bool IsPremium => TestPrice > 0;
        public decimal TestPrice { get; private init; }

        private StarterPack(string id, string icon, Func<string, string> text, params PackTrack[] tracks)
        {
            Id = id;
            Icon = icon;
            Title = text("Pack" + id);
            Tracks = tracks;
            Subtitle = string.Format(text(tracks[0].LocalFileName == null ? "PackSubtitle" : "PremiumPackSubtitle"), tracks.Length);
        }

        private StarterPack(bool premium, Func<string, string> text)
        {
            Id = premium ? "WhiteNoisePlus" : "WhiteNoise";
            Title = text("Pack" + Id);
            Icon = "\uE7F6"; // Headphones
            TestPrice = premium ? 4.99m : 0;
            Tracks = (premium ? AmbientAudio.Premium : AmbientAudio.Free)
                .Select(recording => new PackTrack(recording, text)).ToArray();
            Subtitle = string.Format(text(premium ? "AmbientPlusSubtitle" : "AmbientFreeSubtitle"), Tracks.Count);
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
                    new(316953, "wchrapcynski", 2, text),
                    new(843770, "ndyt", 14, text),
                    new(399761, "tehteho", 2, text),
                    new(151239, "OwlStorm", 4, text),
                    new(82030, "Robinhood76", 4, text),
                    new(669021, "Department64", 2, text),
                    new(90947, "sandyrb", 11, text),
                    new(873554, "packsmithy", 1, text),
                    new(760034, "stevielematt", 12, text),
                    new(764837, "Joshua_van_Zyl", 6, text),
                    new(19989, "acclivity", 1, text),
                    new(138347, "Setuniman", 6, text),
                    new(439128, "FourthWoods", 1, text),
                    new(568938, "bogenseeberg", 2, text),
                    new(61055, "timtube", 2, text),
                    new(110011, "tuberatanka", 2, text),
                    new(49461, "enochrooted", 5, text),
                    new(713670, "Lucas_Schacht", 3, text),
                    new(736998, "RandomRecord19", 13, text),
                    new(254336, "Jagadamba", 1, text),
                    new(61006, "Robinhood76", 6, text)),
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
                    new(678424, "crunchymaniac", 8, text),
                    new(718817, "Department64", 1, text),
                    new(570853, "rafaelzimrp", 3, text),
                    new(138489, "JustInvoke", 1, text),
                    new(387171, "rdaly95", 2, text),
                    new(387133, "rdaly95", 1, text),
                    new(804663, "randbsoundbites", 1, text),
                    new(787926, "modusmogulus", 1, text),
                    new(178348, "Andromadax24", 3, text),
                    new(386584, "jalastram", 1, text),
                    new(470439, "Erokia", 1, text),
                    new(844415, "Blankened", 2, text),
                    new(561651, "MattRuthSound", 1, text),
                    new(701998, "xkeril", 2, text),
                    new(783896, "inkyframes", 2, text),
                    new(234801, "RICHERlandTV", 5, text),
                    new(269004, "lwdickens", 3, text),
                    new(493161, "Breviceps", 2, text),
                    new(334235, "LiamG_SFX", 5, text),
                    new(729176, "Department64", 2, text),
                    new(112834, "Dymewiz", 12, text)),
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
                    new(579192, "jonsept", 3, text),
                    new(546429, "tim.kahn", 14, text),
                    new(333393, "jayfrosting", 3, text),
                    new(333392, "jayfrosting", 6, text),
                    new(340970, "SoundsAreGr8", 5, text),
                    new(65398, "Robinhood76", 5, text),
                    new(262982, "Alcappuccino", 7, text),
                    new(39547, "THE_bizniss", 3, text),
                    new(221958, "sonsdebarcelona", 11, text),
                    new(386816, "RichieMcMullen", 2, text),
                    new(254389, "Jagadamba", 2, text),
                    new(838053, "Valerie-Vivegnis", 1, text),
                    new(64318, "Robinhood76", 7, text),
                    new(439039, "FourthWoods", 1, text),
                    new(47455, "Gijsknol", 1, text),
                    new(332303, "Sirderf", 8, text),
                    new(764097, "ShangusBurger", 3, text),
                    new(58673, "timtube", 6, text),
                    new(494362, "Sandermotions", 10, text),
                    new(537733, "steeltowngaming", 1, text),
                    new(610938, "TheJaguar55", 2, text)),
                new("Quiz", QuizIcon, text,
                    new(423219, "JapanYoshiTheGamer", 2, text),
                    new(493960, "old_bell_boy_melbourne", 11, text),
                    new(264305, "Hrusilov", 10, text),
                    new(546081, "StavSounds", 2, text),
                    new(277220, "TheDweebMan", 1, text),
                    new(320901, "suzenako", 1, text),
                    new(738588, "RandomRecord19", 5, text),
                    new(361494, "tec_studio", 10, text),
                    new(495353, "kirkpatrick.live", 2, text),
                    new(464145, "dbosst", 11, text),
                    new(700190, "trader_one", 6, text),
                    new(423218, "JapanYoshiTheGamer", 2, text),
                    new(423217, "JapanYoshiTheGamer", 2, text),
                    new(264383, "Hrusilov", 10, text),
                    new(546083, "StavSounds", 1, text),
                    new(439072, "FourthWoods", 1, text),
                    new(685640, "Arcana23", 6, text),
                    new(791482, "Sadiquecat", 8, text),
                    new(202310, "7778", 1, text),
                    new(720570, "chungus43A", 5, text),
                    new(196227, "AlienXXX", 1, text),
                    new(810933, "Mohagged", 1, text),
                    new(642748, "Sauli", 12, text),
                    new(475185, "mycompasstv", 11, text),
                    new(336713, "Robinhood76", 2, text),
                    new(335346, "Robinhood76", 3, text),
                    new(50711, "RutgerMuller", 1, text),
                    new(372200, "original_sound", 3, text),
                    new(196369, "maisonsonique", 2, text),
                    new(629200, "AUDACITIER", 5, text)),
                new("Horror", HorrorIcon, text,
                    new(701551, "tec_studio", 4, text),
                    new(169978, "klankbeeld", 9, text),
                    new(415353, "owly-bee", 2, text),
                    new(459965, "florianreichelt", 5, text),
                    new(254366, "Poyekhali", 6, text),
                    new(420319, "tonik-95", 2, text),
                    new(209375, "coffeeflan", 2, text),
                    new(193834, "Ligidium", 3, text),
                    new(719977, "Mastersoundboy2005", 3, text),
                    new(209379, "coffeeflan", 1, text),
                    new(416043, "giddster", 4, text),
                    new(196723, "PaulMorek", 5, text),
                    new(213509, "soykevin", 9, text),
                    new(169970, "klankbeeld", 10, text),
                    new(315934, "bevibeldesign", 5, text),
                    new(193818, "geoneo0", 14, text),
                    new(873072, "heyheytheree", 3, text),
                    new(193832, "Ligidium", 4, text),
                    new(59088, "Satoration", 3, text),
                    new(813622, "SecureSubset", 7, text),
                    new(80928, "bennstir", 2, text),
                    new(673549, "deadrobotmusic", 4, text),
                    new(42917, "inchadney", 12, text),
                    new(9721, "sofie", 12, text),
                    new(50336, "ingsey101", 6, text),
                    new(585159, "LHermanns", 11, text),
                    new(531279, "DefySolipsis", 3, text),
                    new(764455, "Mastersoundboy2005", 10, text),
                    new(366173, "Nanakisan", 9, text),
                    new(726319, "ZIP.Creates", 13, text)),
                new(false, text)
            };

        public static StarterPack[] Premium(Func<string, string> text) =>
            new StarterPack[]
            {
                new("Streamer", "\uE720", text,
                    new(709078, "eskolini", 9, text, bundled: true),
                    new(60007, "qubodup", 1, text, bundled: true),
                    new(348219, "tbrook", 1, text, bundled: true),
                    new(185888, "Eirikr", 2, text, bundled: true),
                    new(444918, "LilMati", 3, text, bundled: true),
                    new(478191, "JonnyRuss01", 1, text, bundled: true),
                    new(341286, "LookIMadeAThing", 2, text, bundled: true),
                    new(579877, "yfjesse", 2, text, bundled: true),
                    new(171093, "ondrosik", 4, text, bundled: true),
                    new(345990, "LilMati", 1, text, bundled: true),
                    new(740422, "AnthonyRox", 1, text, bundled: true),
                    new(242502, "GabrielAraujo", 1, text, bundled: true),
                    new(789840, "FartCTO", 1, text, bundled: true),
                    new(687105, "aphom000", 1, text, bundled: true),
                    new(741035, "qubodup", 2, text, bundled: true),
                    new(414208, "jacksonacademyashmore", 2, text, bundled: true),
                    new(166319, "deleted_user_2104797", 1, text, bundled: true),
                    new(559893, "Sorinious_Genious", 8, text, bundled: true),
                    new(478189, "JonnyRuss01", 1, text, bundled: true),
                    new(136542, "JoelAudio", 1, text, bundled: true),
                    new(627831, "FrancoisTJP", 4, text, bundled: true),
                    new(463202, "Kenneth_Cooney", 2, text, bundled: true),
                    new(470710, "I.fekry", 2, text, bundled: true),
                    new(406614, "_stubb", 2, text, bundled: true),
                    new(611113, "5ro4", 3, text, bundled: true),
                    new(841896, "LukaCafuka", 8, text, bundled: true),
                    new(654182, "CorneRoose", 9, text, bundled: true),
                    new(518587, "Kagateni", 6, text, bundled: true),
                    new(467200, "ThunderQuads", 2, text, bundled: true),
                    new(234551, "Electroviolence", 2, text, bundled: true)) { TestPrice = 2.99m },
                new("Tabletop", TabletopIcon, text,
                    new(353974, "nettimato", 2, text, bundled: true),
                    new(581594, "SamsterBirdies", 4, text, bundled: true),
                    new(249809, "spookymodem", 5, text, bundled: true),
                    new(629987, "Flem0527", 1, text, bundled: true),
                    new(485753, "SpaceJoe", 5, text, bundled: true),
                    new(511489, "Lydmakeren", 3, text, bundled: true),
                    new(117628, "soundmary", 6, text, bundled: true),
                    new(880776, "Qvantor", 4, text, bundled: true),
                    new(513394, "shelbyshark", 11, text, bundled: true),
                    new(580931, "AKkingStudio", 16, text, bundled: true),
                    new(636102, "fonografico", 2, text, bundled: true),
                    new(452554, "kyles", 1, text, bundled: true),
                    new(342617, "SpaceJoe", 2, text, bundled: true),
                    new(573654, "The_Frisbee_of_Peace", 3, text, bundled: true),
                    new(484929, "SpaceJoe", 4, text, bundled: true),
                    new(337090, "Anthousai", 6, text, bundled: true),
                    new(875132, "hotpin7", 5, text, bundled: true),
                    new(533740, "jewelconnor", 3, text, bundled: true),
                    new(684446, "gbnelso", 4, text, bundled: true),
                    new(384900, "Ali_6868", 1, text, bundled: true),
                    new(880759, "Qvantor", 3, text, bundled: true),
                    new(177211, "ecfike", 4, text, bundled: true),
                    new(510766, "Keleti", 9, text, bundled: true),
                    new(484881, "SpaceJoe", 3, text, bundled: true),
                    new(629997, "trexlasso", 1, text, bundled: true),
                    new(379249, "13F_Panska_Petruzelova_Anna", 6, text, bundled: true),
                    new(480840, "craigsmith", 4, text, bundled: true),
                    new(108524, "bsmacbride", 4, text, bundled: true),
                    new(407305, "kyles", 10, text, bundled: true),
                    new(432195, "surfaceknight68", 3, text, bundled: true)) { TestPrice = 3.99m },
                new("Cinematic", "\uE8B2", text,
                    new(754424, "zazz.sound.design", 7, text, bundled: true),
                    new(760190, "feastingfrog", 4, text, bundled: true),
                    new(402818, "HowardV", 4, text, bundled: true),
                    new(206118, "vumseplutten1709", 6, text, bundled: true),
                    new(51097, "RutgerMuller", 8, text, bundled: true),
                    new(805168, "mrspivey", 7, text, bundled: true),
                    new(842170, "AardsReal", 3, text, bundled: true),
                    new(542635, "Warrick_Lendon", 13, text, bundled: true),
                    new(808185, "nicorico_120", 4, text, bundled: true),
                    new(856174, "brktkrgll", 4, text, bundled: true),
                    new(512479, "michael_grinnell", 2, text, bundled: true),
                    new(883518, "Qvantor", 6, text, bundled: true),
                    new(848290, "ElevatorFan2020", 2, text, bundled: true),
                    new(475005, "AlexLane", 3, text, bundled: true),
                    new(883845, "Qvantor", 6, text, bundled: true),
                    new(854352, "qubodup", 5, text, bundled: true),
                    new(445099, "lezaarth", 3, text, bundled: true),
                    new(581124, "Fission9", 9, text, bundled: true),
                    new(842165, "AardsReal", 3, text, bundled: true),
                    new(590315, "MrFossy", 1, text, bundled: true),
                    new(784654, "music_is_wiggly_air", 1, text, bundled: true),
                    new(376513, "cribbler", 5, text, bundled: true),
                    new(398077, "SukritSen", 5, text, bundled: true),
                    new(482191, "jakobhandersen", 9, text, bundled: true),
                    new(733735, "chungus43A", 6, text, bundled: true),
                    new(368779, "gurie", 4, text, bundled: true),
                    new(884958, "jsabcyan", 8, text, bundled: true),
                    new(611674, "genel", 5, text, bundled: true),
                    new(348251, "newagesoup", 4, text, bundled: true),
                    new(372086, "Mr_KeybOred", 5, text, bundled: true)) { TestPrice = 4.99m },
                new(true, text)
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
