using UniversalSoundboard.Common;

internal static class AudioLoopChecks
{
    internal static void Run(Action<bool, string> check)
    {
        const int rate = AudioLoop.Rate;
        const int period = 3 * rate + 137;
        var samples = new short[2 * (2 * period + rate / 2)];
        check(AudioLoop.Detect(samples) == null, "silence cannot create a loop");

        var random = new Random(42);
        for (int i = 0; i < samples.Length; i++)
        {
            // Same rhythmic dynamics on each beat, independent stereo content.
            int volume = (i / (rate / 10) % 10 + 1) * 2000;
            samples[i] = (short)random.Next(-volume, volume);
        }
        check(AudioLoop.Detect(samples) == null, "a steady beat alone does not justify a jump");

        // Leave the intro and outro unique. Period is deliberately off the 10 ms grid.
        Array.Copy(samples, rate / 2, samples, rate / 2 + 2 * period, 2 * period);
        var loop = AudioLoop.Detect(samples);
        check(loop != null && loop.End - loop.Start == period, "sample-accurate stereo period");
        CheckCache(loop, check);
        var cursor = new LoopCursor(loop) { Remaining = 2 };
        var output = new float[2 * (loop.Length + period * 2 + 3)];
        for (int i = 0; i < output.Length; i += 958)
            cursor.Read(output.AsSpan(i, Math.Min(958, output.Length - i)));

        check(cursor.Remaining == 0 && cursor.Position == loop.Length, "finite repeats reach the outro");
        for (int i = 0; i < output.Length - 6; i++)
        {
            int source = i;
            if (source >= loop.End * 2) source -= period * 2;
            if (source >= loop.End * 2) source -= period * 2;
            if (output[i] != samples[source] / 32768f)
                throw new Exception($"Loop sample mismatch at {i}");
        }
        check(output[^6..].All(v => v == 0), "only pad after the final frame");
        cursor.Position = loop.End - 1;
        cursor.Remaining = int.MaxValue;
        cursor.Read(output.AsSpan(0, 4));
        check(cursor.Position == loop.Start + 1 && cursor.Remaining == int.MaxValue, "infinite repeat");
        cursor.Position = loop.End - 1;
        cursor.Remaining = 0;
        cursor.Read(output.AsSpan(0, 4));
        check(cursor.Position == loop.End + 1, "disabling repeat preserves the ending");

        // Change the count during playback, with the splice inside a batch.
        cursor.Position = loop.End - 2600;
        var batch = new float[2 * (rate / 20)];
        cursor.Read(batch);
        cursor.Remaining = int.MaxValue;
        cursor.Read(batch);
        check(cursor.Position == loop.Start + 2200, "enabling repeat keeps the live playhead");
        for (int i = 0; i < batch.Length; i++)
            if (batch[i] != samples[2 * (loop.Start - 200) + i] / 32768f)
                throw new Exception($"Discontinuity when enabling repeat at sample {i}");
        cursor.Remaining = 1;
        int expected = cursor.Position;
        for (int frame = 0; frame < period; frame += rate / 20)
            cursor.Read(batch.AsSpan(0, 2 * Math.Min(rate / 20, period - frame)));
        check(cursor.Remaining == 0 && cursor.Position == expected,
            "changing from unlimited to one repeat keeps the playhead");
    }

    private static void CheckCache(AudioLoop loop, Action<bool, string> check)
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var cache = new LoopCacheFile(path, 123, 456);
        try
        {
            check(cache.Read() == null, "unanalysed sound has no loop result");
            cache.Write(null);
            check(cache.Read() is { Available: false }, "negative detection is cached");
            cache.Write(loop);
            check(cache.Read() == new LoopPoints(loop.Length, loop.Start, loop.End),
                "positive detection preserves exact loop points");
            check((cache with { Size = 124 }).Read() == null && (cache with { Modified = 457 }).Read() == null,
                "changed audio invalidates the cached result");
            cache.Write(loop with { Start = 0 });
            check(cache.Read() == null, "unsafe blend offsets are rejected");
            File.WriteAllBytes(path, new byte[10]);
            check(cache.Read() == null, "truncated loop cache is ignored");
        }
        finally { File.Delete(path); }
    }
}
