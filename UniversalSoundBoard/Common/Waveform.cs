using System;
using System.IO;

namespace UniversalSoundboard.Common
{
    internal static class Waveform
    {
        public const int BarCount = 25;

        // The transcoder writes 16-bit stereo PCM. Skip variable-length RIFF metadata.
        public static byte[] ReadPeaks(Stream stream) => ReadPeaks(stream, BarCount);

        public static byte[] ReadPeaks(Stream stream, int barCount)
        {
            using var reader = new BinaryReader(stream, System.Text.Encoding.ASCII, leaveOpen: true);
            return Measure(reader, FindData(reader) / 4, barCount);
        }

        /// <summary>Reads the peaks from a picture that shows the waveform on a transparent background.</summary>
        public static byte[] FromPixels(byte[] bgra, int width, int height, int barCount)
        {
            var peaks = new int[barCount];
            for (int x = 0; x < width; x++)
            {
                int y = 0;
                while (y < height / 2 && bgra[4 * (y * width + x) + 3] < 128) y++;
                int bar = (int)((long)x * barCount / width);
                peaks[bar] = Math.Max(peaks[bar], height / 2 - y);
            }
            return Normalize(peaks);
        }

        internal static long FindData(BinaryReader reader)
        {
            var stream = reader.BaseStream;
            stream.Position = 12;
            while (stream.Position + 8 <= stream.Length)
            {
                var chunk = new string(reader.ReadChars(4));
                long size = reader.ReadUInt32();
                if (size > stream.Length - stream.Position) break;
                if (chunk == "data") return size;
                stream.Position += size + (size & 1);
            }
            throw new InvalidDataException("Missing PCM data.");
        }

        private static byte[] Measure(BinaryReader reader, long frames, int barCount)
        {
            if (frames == 0) throw new InvalidDataException("Empty audio.");
            var peaks = new int[barCount];
            for (long frame = 0; frame < frames; frame++)
            {
                int left = reader.ReadInt16();
                int right = reader.ReadInt16();
                int peak = Math.Max(Math.Abs(left), Math.Abs(right));
                int bar = (int)(frame * barCount / frames);
                peaks[bar] = Math.Max(peaks[bar], peak);
            }
            return Normalize(peaks);
        }

        private static byte[] Normalize(int[] peaks)
        {
            int maximum = 1;
            foreach (int peak in peaks) maximum = Math.Max(maximum, peak);
            var result = new byte[peaks.Length];
            for (int i = 0; i < peaks.Length; i++)
                result[i] = (byte)(255 * peaks[i] / maximum);
            return result;
        }
    }
}
