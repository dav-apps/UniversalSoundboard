using NVorbis;
using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace UniversalSoundboard.Common
{
    internal static class AmbientAudio
    {
        public const int Seconds = 5 * 60;
        private const int Rate = AudioLoop.Rate;
        private const int Period = 30 * Rate;
        private const int Overlap = 3 * Rate;
        private const string Prefix = "urn:universalsoundboard:effect:Ambient";

        internal sealed record Recording(int Number, string Creator)
        {
            public string Key => "Field" + Number;
            // Keep previous one-minute imports intact when the pack is imported again.
            public string SourceId => Prefix + Key + ":" + Seconds;
        }

        // Freesound CC0 field recordings. The filename matches the source ID.
        internal static readonly Recording[] Free =
        {
            new(200270, "jmbphilmes"), // Rain in the countryside
            new(499032, "16FThumaF"), // Fireplace
            new(324591, "hargissssound"), // Burbling brook
            new(345851, "hargissssound"), // Spring birds
            new(827529, "YevgVerh"), // Gentle surf
            new(852875, "simous00"), // Crickets in Crete
            new(869847, "SignatureSoundsOrg"), // Rain on a window
            new(683375, "Sadiquecat"), // Purring cat
            new(724427, "Sadiquecat"), // Cooling fan
            new(197232, "felix.blume"), // Wind in the grass
        };

        internal static readonly Recording[] Premium =
        {
            new(457447, "INNORECORDS"), // Rainforest
            new(376202, "askeseverin"), // River in Iceland
            new(242735, "hifijohn"), // Thunder
            new(692046, "Garuda1982"), // Tent rain and distant bells
            new(833924, "bassimat"), // Rain on a skylight
            new(719061, "giddster"), // Summer rain in a forest cabin
            new(827658, "bashrambali"), // Tropical rain
            new(157483, "loopbasedmusic"), // Rain on the edge of town
            new(650697, "datapopstar2"), // South Tyrolean waterfall
            new(733773, "gerainsan"), // Forest lake near the city
            new(876689, "barryshamir"), // Cave drips in Laos
            new(733812, "Salomé_Lubczanski"), // Underwater current
            new(76079, "ceejay"), // Black Sea cliffs
            new(642774, "nicoproson"), // Small rapids
            new(673965, "felix.blume"), // Water between rocks
            new(785768, "bruno.auzet"), // Distant Atlantic
            new(776079, "soundandmelodies"), // Night forest near a highway
            new(810414, "bruno.auzet"), // Summer meadow
            new(345600, "rebelgirl2006_tiger"), // Pond frogs
            new(648123, "felix.blume"), // Wind in a pine tree
            new(792461, "hz37"), // Night cicadas in Ohio
            new(335891, "Yoyodaman234"), // Creaking bamboo
            new(488050, "BenDrain"), // Farm birds
            new(686375, "mycompasstv"), // Spring marsh
            new(260787, "inalchemy"), // Meadow bees
            new(144153, "felix.blume"), // Desert wind in a fog net
            new(657358, "antonXY"), // Wood stove
            new(660298, "Ambient-X"), // Campfire
            new(751584, "azumarill"), // Canadian train ride
            new(453710, "kyles"), // Airplane cabin
        };

        public static bool IsSource(string source) =>
            source?.StartsWith(Prefix, StringComparison.Ordinal) == true &&
            Free.Concat(Premium).Any(recording => source == recording.SourceId);

        public static void Write(Stream stream, string name, int seconds)
        {
            var recording = Free.Concat(Premium).Single(r => r.Key == name);
            string file = Path.Combine(PackAudio.Root, "Assets", "Ambience", recording.Number + ".ogg");
            using var reader = new VorbisReader(file);
            if (reader.SampleRate != Rate || reader.Channels != 2)
                throw new InvalidDataException("Expected 48 kHz stereo ambience.");

            var samples = new float[(Period + Overlap) * 2];
            int offset = 0;
            while (offset < samples.Length)
            {
                int count = reader.ReadSamples(samples, offset, samples.Length - offset);
                if (count == 0) throw new InvalidDataException("Incomplete ambience recording.");
                offset += count;
            }

            // Join after decoding so codec padding cannot introduce a gap.
            for (int i = 0; i < Overlap; i++)
            {
                var (head, tail) = MathF.SinCos(MathF.PI * .5f * i / (Overlap - 1));
                for (int channel = 0; channel < 2; channel++)
                {
                    int j = 2 * i + channel;
                    samples[j] = samples[j] * head + samples[j + Period * 2] * tail;
                }
            }

            const int periodBytes = Period * 2 * sizeof(short);
            int dataBytes = seconds * Rate * 4;
            using var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true);
            writer.Write("RIFF"u8);
            writer.Write(36 + dataBytes);
            writer.Write("WAVEfmt "u8);
            writer.Write(16);
            writer.Write((short)1);
            writer.Write((short)2);
            writer.Write(Rate);
            writer.Write(Rate * 4);
            writer.Write((short)4);
            writer.Write((short)16);
            writer.Write("data"u8);
            writer.Write(dataBytes);

            // Stream one period at a time, including a partial period for previews.
            var pcm = new short[periodBytes / sizeof(short)];
            float peak = 0;
            for (int i = 0; i < pcm.Length; i++) peak = Math.Max(peak, Math.Abs(samples[i]));
            float gain = short.MaxValue * .9f / Math.Max(.9f, peak);
            for (int i = 0; i < pcm.Length; i++) pcm[i] = (short)MathF.Round(samples[i] * gain);
            var bytes = MemoryMarshal.AsBytes(pcm.AsSpan());
            for (int remaining = dataBytes; remaining > 0; remaining -= periodBytes)
                writer.Write(bytes[..Math.Min(remaining, periodBytes)]);
        }
    }
}
