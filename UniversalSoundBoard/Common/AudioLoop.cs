using System;

namespace UniversalSoundboard.Common
{
    // All offsets count stereo frames, including the two ends of the overlap.
    internal sealed record AudioLoop(short[] Samples, int Start, int End)
    {
        public const int Rate = 48000;
        public const int Blend = Rate / 50;
        public int Length => Samples.Length / 2;

        public static AudioLoop Detect(short[] samples)
        {
            const int hop = Rate / 100;
            int frames = samples.Length / 2;
            if (frames < 2 * Rate) return null;

            // Match changes in loudness, insensitive to level and a gradual fade.
            var envelope = new double[frames / hop];
            for (int i = 0; i < envelope.Length; i++)
            {
                double energy = 0;
                foreach (short sample in samples.AsSpan(i * hop * 2, hop * 2))
                    energy += sample * sample;
                envelope[i] = Math.Log(1 + energy / (2 * hop));
            }
            int count = envelope.Length - 5;
            for (int i = 0; i < count; i++) envelope[i] -= envelope[i + 5];

            // Require the pattern to cover a substantial part of the recording.
            // Subsample long tracks to bound the number of comparisons per lag.
            var scores = new double[count * 3 / 5];
            int stride = Math.Max(1, count / 3000);
            for (int lag = 50; lag < scores.Length; lag++)
            {
                double product = 0, power = 0;
                for (int i = 0; i < count - lag; i += stride)
                {
                    double a = envelope[i], b = envelope[i + lag];
                    product += a * b;
                    power += a * a + b * b;
                }
                if (power > 0) scores[lag] = 2 * product / power;
            }

            // A regular beat alone is insufficient. Verify the waveform in both
            // channels and refine to a single sample before choosing a splice.
            for (int attempt = 0; attempt < 5; attempt++)
            {
                int best = 0;
                for (int i = 1; i < scores.Length; i++)
                    if (scores[i] > scores[best]) best = i;
                if (scores[best] < 0.45) break;
                int coarse = best * hop;
                int overlap = frames - coarse - hop;
                double peak = 0;
                int period = 0;
                for (int lag = coarse - hop; lag <= coarse + hop; lag++)
                {
                    double score = Similarity(samples, lag, 0, overlap, 1 + overlap / 5000);
                    if (score > peak) (peak, period) = (score, lag);
                }
                if (peak > 0.75)
                {
                    int block = Math.Min(Rate, overlap / 10);
                    int matches = 0, splice = 0;
                    double bestJoin = 0.98;
                    for (int end = block; end <= overlap; end += block)
                    {
                        if (Similarity(samples, period, end - block, end, 7) < 0.94) continue;
                        matches++;
                        // Prefer the latest close match before a fade changes
                        // the level. Compare the overlap and its surroundings.
                        double quality = Math.Min(
                            Similarity(samples, period, end - Blend, end, 1),
                            Similarity(samples, period, Math.Max(0, end - Rate / 20), end, 1));
                        if (quality >= bestJoin)
                        {
                            bestJoin = Math.Min(quality, 0.999);
                            splice = end;
                        }
                    }
                    if (splice > 0 && matches >= 0.75 * (overlap / block))
                        return new AudioLoop(samples, splice, splice + period);
                }
                Array.Clear(scores, best - 2, Math.Min(5, scores.Length - best + 2));
            }
            return null;
        }

        private static double Similarity(short[] samples, int lag, int start, int end, int step)
        {
            double product = 0, power = 0;
            for (int i = start; i < end; i += step)
            {
                for (int c = 0; c < 2; c++)
                {
                    double a = samples[2 * i + c], b = samples[2 * (i + lag) + c];
                    product += a * b;
                    power += a * a + b * b;
                }
            }
            return power > 1000.0 * (end - start) / step ? 2 * product / power : 0;
        }
    }

    internal sealed class LoopCursor(AudioLoop loop)
    {
        public int Position;
        public int Remaining;

        // Fill across the boundary in the same quantum. On the final pass
        // continue through the original outro, including any recorded fade.
        public void Read(Span<float> output)
        {
            int written = 0;
            while (written < output.Length && Position < loop.Length)
            {
                int blend = Position - (loop.End - AudioLoop.Blend);
                bool mixing = Remaining > 0 && blend >= 0 && Position < loop.End;
                for (int c = 0; c < 2; c++)
                {
                    float sample = loop.Samples[2 * Position + c];
                    if (mixing)
                    {
                        float next = loop.Samples[2 * (loop.Start - AudioLoop.Blend + blend) + c];
                        sample += (next - sample) * blend / AudioLoop.Blend;
                    }
                    output[written++] = sample / 32768f;
                }
                if (++Position == loop.End && mixing)
                {
                    Position = loop.Start;
                    if (Remaining != int.MaxValue) Remaining--;
                }
            }
            output[written..].Clear();
        }
    }
}
