using UniversalSoundboard.Pages;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace UniversalSoundboard.Components
{
    /// <summary>Placeholders in the shape and the columns of the sound cards.</summary>
    public sealed partial class SkeletonCards : UserControl
    {
        private static readonly double[] titleWidths = { 160, 112, 184, 136, 96, 168 };

        public int Count
        {
            get => CardsGridView.Items.Count;
            set
            {
                if (value == Count) return;
                CardsGridView.Items.Clear();
                for (int i = 0; i < value; i++) CardsGridView.Items.Add(new SkeletonItem(titleWidths[i % titleWidths.Length]));
            }
        }

        public bool IsLoading
        {
            get => Placeholder.IsLoading;
            set => Placeholder.IsLoading = value;
        }

        public SkeletonCards()
        {
            InitializeComponent();
        }

        private void CardsGridView_SizeChanged(object sender, SizeChangedEventArgs e) => StorePage.FitSoundCards(CardsGridView);
    }
}
