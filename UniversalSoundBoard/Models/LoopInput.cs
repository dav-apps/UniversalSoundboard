using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Threading;
using System.Threading.Tasks;
using UniversalSoundboard.Common;
using Windows.Media;
using Windows.Media.Audio;
using Windows.Media.Editing;
using Windows.Storage;
using WinRT;

namespace UniversalSoundboard.Models
{
    internal sealed partial class LoopInput : IDisposable
    {
        private static readonly SemaphoreSlim Decoder = new(1);
        // Bound decoded stereo PCM to about 66 MiB per active loop.
        private const int MaxSeconds = 360;
        private readonly LoopCursor cursor;
        private readonly AudioLoop loop;
        private bool ended;

        public AudioFrameInputNode Node { get; }
        public TimeSpan Duration => TimeSpan.FromSeconds((double)loop.Length / AudioLoop.Rate);
        public TimeSpan Position
        {
            get { lock (cursor) return TimeSpan.FromSeconds((double)cursor.Position / AudioLoop.Rate); }
        }
        public event Action<int> Repeated;
        public event Action Completed;

        public static Task<AudioLoop> AnalyzeAsync(StorageFile file) => Task.Run(async () =>
        {
            await Decoder.WaitAsync();
            try
            {
                // Library files use extensionless UUIDs. Shell music properties
                // report zero duration for these even though the media decodes.
                var clip = await MediaClip.CreateFromFileAsync(file);
                if (clip.OriginalDuration.TotalSeconds is < 2 or > MaxSeconds) return null;
                return await WaveformCache.DecodePcmAsync(file, ApplicationData.Current.TemporaryFolder,
                    AudioLoop.Rate, ReadLoop);
            }
            catch (Exception)
            {
                // Optional analysis must never prevent normal file playback.
                return null;
            }
            finally { Decoder.Release(); }
        });

        internal static AudioLoop ReadLoop(Stream stream)
        {
            using var reader = new BinaryReader(stream, System.Text.Encoding.ASCII, leaveOpen: true);
            long bytes = Waveform.FindData(reader);
            if (bytes > MaxSeconds * AudioLoop.Rate * 4 || bytes % 4 != 0) return null;
            var samples = new short[bytes / 2];
            stream.ReadExactly(MemoryMarshal.AsBytes(samples.AsSpan()));
            return AudioLoop.Detect(samples);
        }

        public LoopInput(AudioGraph graph, AudioLoop loop, int repetitions)
        {
            this.loop = loop;
            cursor = new LoopCursor(loop) { Remaining = repetitions };
            Node = graph.CreateFrameInputNode(graph.EncodingProperties);
            Node.QuantumStarted += SupplyFrame;
        }

        public void SetRemaining(int count)
        {
            lock (cursor) cursor.Remaining = count;
        }

        public void Seek(TimeSpan position)
        {
            lock (cursor)
            {
                cursor.Position = Math.Clamp((int)Math.Round(position.TotalSeconds * AudioLoop.Rate), 0, loop.Length);
                ended = false;
            }
            Node.DiscardQueuedFrames();
        }

        [GeneratedComInterface]
        [Guid("5B0D3235-4DBA-4D44-865E-8F1D0E4FD04D")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal unsafe partial interface IMemoryBufferByteAccess
        {
            void GetBuffer(out byte* buffer, out uint capacity);
        }

        private unsafe void SupplyFrame(AudioFrameInputNode sender, FrameInputNodeQuantumStartedEventArgs args)
        {
            int required = args.RequiredSamples;
            if (required == 0) return;
            bool complete;
            lock (cursor)
            {
                if (ended) return;
                complete = ended = cursor.Position >= loop.Length;
            }
            if (complete)
            {
                Completed?.Invoke();
                return;
            }

            var frame = new AudioFrame((uint)(required * 2 * sizeof(float)));
            int before, after;
            using (var buffer = frame.LockBuffer(AudioBufferAccessMode.Write))
            using (var reference = buffer.CreateReference())
            {
                reference.As<IMemoryBufferByteAccess>().GetBuffer(out byte* data, out uint capacity);
                lock (cursor)
                {
                    before = cursor.Remaining;
                    cursor.Read(new Span<float>(data, (int)capacity / sizeof(float))[..(required * 2)]);
                    after = cursor.Remaining;
                }
            }
            sender.AddFrame(frame);
            if (before != after) Repeated?.Invoke(after);
        }

        public void Dispose()
        {
            Node.QuantumStarted -= SupplyFrame;
            Node.Dispose();
        }
    }
}
