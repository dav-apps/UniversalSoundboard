using System;
using Windows.UI.ViewManagement;
using Windows.UI.Xaml;

namespace UniversalSoundboard.Common
{
    internal static class HoverVeil
    {
        /// <summary>Fades the veil in or out, or switches it at once if animations are turned off in Windows.</summary>
        public static void Show(UIElement veil, bool visible)
        {
            veil.OpacityTransition = new UISettings().AnimationsEnabled
                ? new ScalarTransition { Duration = TimeSpan.FromMilliseconds(200) } : null;
            veil.Opacity = visible ? 1 : 0;
        }
    }
}
