using Windows.Media.Audio;
using Windows.Media.Effects;
using System;

namespace UniversalSoundboard.Models
{
    public class AudioGraphContainer
    {
        public AudioGraph AudioGraph { get; set; }
        public AudioFileInputNode FileInputNode { get; set; }
        internal LoopInput LoopInput { get; set; }
        internal IAudioInputNode Input => (IAudioInputNode)LoopInput?.Node ?? FileInputNode;
        internal TimeSpan? Position => LoopInput?.Position ?? FileInputNode?.Position;
        internal TimeSpan? Duration => LoopInput?.Duration ?? FileInputNode?.Duration;

        internal void Seek(TimeSpan value)
        {
            if (LoopInput != null) LoopInput.Seek(value);
            else FileInputNode?.Seek(value);
        }

        internal void SetRate(double rate)
        {
            if (LoopInput != null) LoopInput.Node.PlaybackSpeedFactor = rate;
            else if (FileInputNode != null) FileInputNode.PlaybackSpeedFactor = rate;
        }
        public AudioDeviceOutputNode DeviceOutputNode { get; set; }
        public EchoEffectDefinition EchoEffectDefinition { get; set; }
        public LimiterEffectDefinition LimiterEffectDefinition { get; set; }
        public ReverbEffectDefinition ReverbEffectDefinition { get; set; }
        public AudioEffectDefinition PitchShiftEffectDefinition { get; set; }

        public AudioGraphContainer(AudioGraph audioGraph)
        {
            AudioGraph = audioGraph;
        }
    }
}
