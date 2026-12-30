using System;
using UniversalSoundboard.DataAccess;
using Windows.UI;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Documents;
using Windows.UI.Xaml.Media;

namespace UniversalSoundboard.Common
{
    internal static class SearchHighlight
    {
        /// <summary>Colors the part of the text that matches the current search.</summary>
        public static void Apply(TextBlock textBlock, string text)
        {
            textBlock.TextHighlighters.Clear();
            string query = FileManager.itemViewHolder.SearchQuery;
            int start = query.Length == 0 || text == null ? -1 : text.IndexOf(query, StringComparison.OrdinalIgnoreCase);
            if (start < 0) return;

            string shade = FileManager.GetRequestedTheme() == ElementTheme.Dark ? "SystemAccentColorLight2" : "SystemAccentColorDark1";
            textBlock.TextHighlighters.Add(new TextHighlighter
            {
                Background = new SolidColorBrush(Colors.Transparent),
                Foreground = new SolidColorBrush((Color)Application.Current.Resources[shade]),
                Ranges = { new TextRange { StartIndex = start, Length = query.Length } }
            });
        }
    }
}
