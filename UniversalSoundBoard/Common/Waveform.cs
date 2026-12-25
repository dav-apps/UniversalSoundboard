using System;
using System.IO;

namespace UniversalSoundboard.Common
{
    internal static class Waveform
    {
        public const int BarCount = 25;

        // The transcoder writes 16-bit stereo PCM. Skip variable-length RIFF metadata.
        public static byte[] ReadPeaks(Stream stream)
        {
            using var reader = new BinaryReader(stream, System.Text.Encoding.ASCII, leaveOpen: true);
            return Measure(reader, FindData(reader) / 4);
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

        private static byte[] Measure(BinaryReader reader, long frames)
        {
            if (frames == 0) throw new InvalidDataException("Empty audio.");
            var peaks = new int[BarCount];
            int maximum = 1;
            for (long frame = 0; frame < frames; frame++)
            {
                int left = reader.ReadInt16();
                int right = reader.ReadInt16();
                int peak = Math.Max(Math.Abs(left), Math.Abs(right));
                int bar = (int)(frame * BarCount / frames);
                peaks[bar] = Math.Max(peaks[bar], peak);
                maximum = Math.Max(maximum, peak);
            }

            var result = new byte[BarCount];
            for (int i = 0; i < BarCount; i++)
                result[i] = (byte)(255 * peaks[i] / maximum);
            return result;
        }
    }
}
