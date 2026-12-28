using System;
using System.IO;

namespace UniversalSoundboard.Common
{
    internal readonly record struct LoopPoints(int Length, int Start, int End)
    {
        public bool Available => Length > 0;
    }

    // Only store source metadata and stereo frame offsets, never decoded audio.
    internal sealed record LoopCacheFile(string Path, ulong Size, long Modified)
    {
        public LoopPoints? Read()
        {
            try
            {
                if (!File.Exists(Path)) return null;
                using var reader = new BinaryReader(File.OpenRead(Path));
                if (reader.BaseStream.Length != 28 || reader.ReadUInt64() != Size || reader.ReadInt64() != Modified)
                    return null;
                var points = new LoopPoints(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32());
                if (points == default) return points;
                if (points.Start < AudioLoop.Blend || points.End <= points.Start || points.End > points.Length)
                    return null;
                return points;
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        public void Write(AudioLoop loop)
        {
            try
            {
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path));
                using var writer = new BinaryWriter(File.Create(Path));
                writer.Write(Size);
                writer.Write(Modified);
                writer.Write(loop?.Length ?? 0);
                writer.Write(loop?.Start ?? 0);
                writer.Write(loop?.End ?? 0);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
