using System.Collections.Generic;
using System.Linq;
using UniversalSoundboard.Models;

namespace UniversalSoundboard.Common
{
    // Test purchases are session-only. They never touch Plus, Store licenses or local settings.
    internal static class PackAccess
    {
#if DEBUG
        private static readonly HashSet<string> TestPurchases = new();
        public static bool TestsEnabled => true;
        public static bool IsTestPurchase(StarterPack pack) => TestPurchases.Contains(pack.Id);
        public static bool Confirm(StarterPack pack) => pack.IsPremium && TestPurchases.Add(pack.Id);
        public static void Reset(StarterPack pack) => TestPurchases.Remove(pack.Id);
#else
        public static bool TestsEnabled => false;
        public static bool IsTestPurchase(StarterPack pack) => false;
#endif

        public static bool CanImport(StarterPack pack, bool plus) =>
            !pack.IsPremium || (TestsEnabled && (plus || IsTestPurchase(pack)));

        public static bool CanImportTrack(StarterPack pack, PackTrack track, bool plus) =>
            CanImport(pack, plus) && pack.Tracks.Contains(track);
    }
}
