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
        private AudioGraph pendingGraph;
        private AudioFileInputNode previous;

        public AudioFrameInputNode Node { get; }
        public TimeSpan Duration => TimeSpan.FromSeconds((double)loop.Length / AudioLoop.Rate);
        public TimeSpan Position
        {
            get
            {
                lock (cursor)
                    return previous?.Position ?? TimeSpan.FromSeconds((double)cursor.Position / AudioLoop.Rate);
            }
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
            Node.Stop();
            Node.QuantumStarted += SupplyFrame;
        }

        // FileInputNode.Position identifies the next block only at a graph
        // quantum boundary. Switching from the UI thread can replay a block.
        public void TakeOver(AudioGraph graph, AudioFileInputNode file, bool playing)
        {
            previous = file;
            if (playing)
            {
                pendingGraph = graph;
                graph.QuantumStarted += SwitchInput;
            }
            else SwitchInput(graph, null);
        }

        private void SwitchInput(AudioGraph graph, object args)
        {
            if (pendingGraph != null) graph.QuantumStarted -= SwitchInput;
            AudioFileInputNode file;
            lock (cursor)
            {
                file = previous;
                if (file == null) return;
                pendingGraph = null;
                previous = null;
                cursor.Position = FrameIndex(file.Position);
                Node.Start();
                file.Stop();
            }
            // Closing a decoder can block. Keep it off the render thread.
            _ = Task.Run(file.Dispose);
        }

        private int FrameIndex(TimeSpan position) =>
            Math.Clamp((int)Math.Round(position.TotalSeconds * AudioLoop.Rate), 0, loop.Length);

        public void SetRemaining(int count)
        {
            lock (cursor) cursor.Remaining = count;
        }

        public void Seek(TimeSpan position)
        {
            lock (cursor)
            {
                previous?.Seek(position);
                cursor.Position = FrameIndex(position);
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
            int frames;
            lock (cursor)
            {
                if (ended) return;
                complete = ended = cursor.Position >= loop.Length;
                // Batch up to 50 ms, keeping the final batch short.
                frames = Math.Max(required, Math.Min(AudioLoop.Rate / 20, loop.Length - cursor.Position));
            }
            if (complete)
            {
                Completed?.Invoke();
                return;
            }

            var frame = new AudioFrame((uint)(frames * 2 * sizeof(float)));
            int before, after;
            using (var buffer = frame.LockBuffer(AudioBufferAccessMode.Write))
            using (var reference = buffer.CreateReference())
            {
                reference.As<IMemoryBufferByteAccess>().GetBuffer(out byte* data, out uint capacity);
                lock (cursor)
                {
                    before = cursor.Remaining;
                    cursor.Read(new Span<float>(data, (int)capacity / sizeof(float))[..(frames * 2)]);
                    after = cursor.Remaining;
                }
            }
            sender.AddFrame(frame);
            if (before != after) Repeated?.Invoke(after);
        }

        public void Dispose()
        {
            AudioFileInputNode file;
            AudioGraph graph;
            lock (cursor)
            {
                graph = pendingGraph;
                pendingGraph = null;
                file = previous;
                previous = null;
            }
            if (graph != null) graph.QuantumStarted -= SwitchInput;
            file?.Dispose();
            Node.QuantumStarted -= SupplyFrame;
            Node.Dispose();
        }
    }
}
