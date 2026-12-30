using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;

namespace UniversalSoundboard.Components
{
    public sealed partial class StoreTagItemTemplate : UserControl
    {
        public new string Tag { get; set; }

        public StoreTagItemTemplate()
        {
            InitializeComponent();
        }

        private void UserControl_DataContextChanged(FrameworkElement sender, DataContextChangedEventArgs args)
        {
            if (DataContext == null) return;

            Tag = DataContext as string;
            Bindings.Update();
        }

        private void Tag_PointerEntered(object sender, PointerRoutedEventArgs e) =>
            Common.HoverVeil.Show(HoverVeil, true);

        private void Tag_PointerLeft(object sender, PointerRoutedEventArgs e) =>
            Common.HoverVeil.Show(HoverVeil, false);
    }
}
