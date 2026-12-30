using System;
using System.IO;
using UniversalSoundboard.Models;

namespace UniversalSoundboard.Common
{
    internal static class PackAudio
    {
        public const int PreviewSeconds = 20;

        // MSIX places shared assets at the package root, one level above the executable.
#if WINDOWS_UWP
        internal static string Root => Windows.ApplicationModel.Package.Current.InstalledLocation.Path;
#else
        internal static string Root => AppContext.BaseDirectory;
#endif

        public static void Write(Stream target, PackTrack track, bool preview)
        {
            if (track.AmbientKey != null)
            {
                AmbientAudio.Write(target, track.AmbientKey, preview ? PreviewSeconds : track.Seconds);
                return;
            }

            // Preserve the Freesound MP3 for both import and playback. The player
            // also applies its duration limit to streamed and bundled previews.
            using var file = File.OpenRead(Path.Combine(Root, "Assets", "PackSounds", track.LocalFileName));
            file.CopyTo(target);
        }
    }
}
