using Windows.UI.Xaml.Controls;

namespace UniversalSoundboard.Components
{
    /// <summary>Placeholders in the shape of the tags.</summary>
    public sealed partial class SkeletonTags : UserControl
    {
        private static readonly double[] textWidths = { 48, 72, 36, 88, 56, 64, 40, 80 };

        public int Count
        {
            get => TagsItemsControl.Items.Count;
            set
            {
                TagsItemsControl.Items.Clear();
                for (int i = 0; i < value; i++) TagsItemsControl.Items.Add(textWidths[i % textWidths.Length]);
            }
        }

        public bool IsLoading
        {
            get => Placeholder.IsLoading;
            set => Placeholder.IsLoading = value;
        }

        public SkeletonTags()
        {
            InitializeComponent();
        }
    }
}
