using davClassLibrary;
using Sentry;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UniversalSoundboard.Common;
using UniversalSoundboard.DataAccess;
using UniversalSoundboard.Dialogs;
using Windows.Foundation.Metadata;
using Windows.Services.Store;
using Windows.System;
using Windows.UI;
using Windows.UI.Core;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Media.Imaging;
using Windows.UI.Xaml.Navigation;

namespace UniversalSoundboard.Pages
{
    public sealed partial class AccountPage : Page
    {
        private const double MinWideWidth = 640;
        private const double AlmostFullPercentage = 90;

        readonly string loopTitle = FileManager.loader.GetString("SeamlessLoops");
        readonly string loopDescription = FileManager.loader.GetString("SeamlessLoopsDescription");
        bool davPlusHotkeyFeatureVisible = false;
        bool premiumPacksFeatureVisible = false;

        public AccountPage()
        {
            InitializeComponent();
            FileManager.itemViewHolder.PropertyChanged += ItemViewHolder_PropertyChanged;
            FileManager.itemViewHolder.UserSyncFinished += ItemViewHolder_UserSyncFinished;
            FileManager.itemViewHolder.UserPlanChanged += ItemViewHolder_UserPlanChanged;
        }

        private void Page_Loaded(object sender, RoutedEventArgs e)
        {
            ContentRoot.DataContext = FileManager.itemViewHolder;
            SetThemeColors();
            UpdateUserLayout();
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            FileManager.itemViewHolder.PropertyChanged -= ItemViewHolder_PropertyChanged;
            FileManager.itemViewHolder.UserSyncFinished -= ItemViewHolder_UserSyncFinished;
            FileManager.itemViewHolder.UserPlanChanged -= ItemViewHolder_UserPlanChanged;

            base.OnNavigatedFrom(e);
        }

        private void ItemViewHolder_PropertyChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if(e.PropertyName.Equals(ItemViewHolder.CurrentThemeKey))
                SetThemeColors();
            else if (e.PropertyName.Equals(ItemViewHolder.UpgradePlusPriceKey) || e.PropertyName.Equals(ItemViewHolder.PlusPurchasedKey))
                UpdateUserLayout();
        }

        private void ItemViewHolder_UserSyncFinished(object sender, EventArgs e)
        {
            Bindings.Update();
            UpdateUserLayout();
        }

        private void ItemViewHolder_UserPlanChanged(object sender, EventArgs e)
        {
            UpdateUserLayout();
        }

        private void SetThemeColors()
        {
            RequestedTheme = FileManager.GetRequestedTheme();
            ContentRoot.Background = new SolidColorBrush(FileManager.GetApplicationThemeColor());

            // Set the dav logo
            var davLogoSource = new BitmapImage(new Uri(
                RequestedTheme == ElementTheme.Dark ? "ms-appx:///Assets/Images/dav-logo-text-white.png" : "ms-appx:///Assets/Images/dav-logo-text.png"
            ));

            DavLogoImage.Source = davLogoSource;
            DavLogoImage2.Source = davLogoSource;
        }

        private void UpdateUserLayout()
        {
            if (Dav.IsLoggedIn)
                SetUsedStorageTextBlock();

            // Set the visibilities for the content elements
            LoggedInContent.Visibility = Dav.IsLoggedIn ? Visibility.Visible : Visibility.Collapsed;
            LoggedOutContent.Visibility = Dav.IsLoggedIn ? Visibility.Collapsed : Visibility.Visible;
            PlusActiveCard.Visibility = Dav.IsLoggedIn && Dav.User.Plan > 0 ? Visibility.Visible : Visibility.Collapsed;

            // The one-time purchase does not contain the storage, so the subscription is still offered after it.
            // The card then only consists of that offer.
            bool purchased = FileManager.itemViewHolder.PlusPurchased;
            PlusCardTitleTextBlock.Visibility = PurchaseOffer.Visibility = PlusFeatures.Visibility =
                purchased ? Visibility.Collapsed : Visibility.Visible;
            PlusOffers.Margin = new Thickness(0, purchased ? 0 : 16, 0, 0);
            SubscriptionOffer.Padding = purchased ? new Thickness(0) : new Thickness(16, 12, 16, 12);
            SubscriptionOffer.BorderThickness = new Thickness(purchased ? 0 : 1);
            PurchasePriceTextBlock.Text = FileManager.itemViewHolder.UpgradePlusPrice;

            bool hotkeysSupported = ApiInformation.IsApiContractPresent("Windows.ApplicationModel.FullTrustAppContract", 1, 0);
            davPlusHotkeyFeatureVisible = hotkeysSupported;
            premiumPacksFeatureVisible = PackAccess.TestsEnabled;

            PlusActiveHotkeys.Visibility = hotkeysSupported ? Visibility.Visible : Visibility.Collapsed;
            PlusActivePremiumPacks.Visibility = PackAccess.TestsEnabled ? Visibility.Visible : Visibility.Collapsed;

            Bindings.Update();
            UpdatePlusTexts();
            ArrangePlusCard();
        }

        private void UpdatePlusTexts()
        {
            bool purchased = FileManager.itemViewHolder.PlusPurchased;
            string plan = (string)DavPlanToStringConverter.Convert(Dav.User.Plan, typeof(string), null, null);

            // A subscription already contains the features of the one-time purchase
            PlanTextBlock.Text = purchased && Dav.User.Plan == 0
                ? $"{plan} · {FileManager.loader.GetString("Account-PlusPurchased")}"
                : plan;

            string subscriptionPrice = FileManager.loader.GetString("Account-PlusCard-PriceTextBlock/Text");
            SubscriptionPriceTextBlock.Text = purchased
                ? $"{FileManager.loader.GetString("Account-PlusSubscription")} · {subscriptionPrice}"
                : subscriptionPrice;
            PlusActiveTitleTextBlock.Text = string.Format(FileManager.loader.GetString("Account-PlusActive"), $"UniversalSoundboard {plan}");
        }

        private void LoggedInContent_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            bool wide = e.NewSize.Width >= MinWideWidth;
            Grid.SetRow(AccountButtons, wide ? 0 : 1);
            Grid.SetColumn(AccountButtons, wide ? 2 : 0);
            Grid.SetColumnSpan(AccountButtons, wide ? 1 : 3);

            // The buttons have a margin below them for when they wrap
            AccountButtons.Margin = wide ? new Thickness(0, 8, 0, 0) : new Thickness(0, 16, 0, -8);
            ArrangePlusCard();
        }

        private void ArrangePlusCard()
        {
            int columns = LoggedInContent.ActualWidth >= MinWideWidth ? 2 : 1;
            ArrangeInColumns(PlusOffers, columns);
            ArrangeInColumns(PlusFeatures, columns);
            ArrangeInColumns(PlusActiveFeatures, columns);
        }

        private static void ArrangeInColumns(Grid grid, int columns)
        {
            var items = grid.Children.Cast<FrameworkElement>().Where(f => f.Visibility == Visibility.Visible).ToList();

            // A single item takes the whole width
            if (items.Count == 1) columns = 1;

            grid.RowDefinitions.Clear();

            for (int i = 0; i < items.Count; i++)
            {
                if (i % columns == 0)
                    grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

                Grid.SetRow(items[i], i / columns);
                Grid.SetColumn(items[i], i % columns);
                Grid.SetColumnSpan(items[i], 3 - columns);
            }
        }

        public static Task<bool> ShowLoginPage(bool showSignup = false, Action<string> reportOutcome = null,
            System.Threading.CancellationToken cancellationToken = default, Action browserOpened = null)
        {
            return BrowserLogin.StartAsync(showSignup, reportOutcome, cancellationToken, browserOpened);
        }

        private void SetUsedStorageTextBlock()
        {
            if(Dav.User.TotalStorage > 0)
            {
                string message = FileManager.loader.GetString("Account-UsedStorage");

                string usedStorage = FileManager.GetFormattedSize(Convert.ToUInt64(Dav.User.UsedStorage));
                string totalStorage = FileManager.GetFormattedSize(Convert.ToUInt64(Dav.User.TotalStorage), true);
                double percentage = Dav.User.UsedStorage / (double)Dav.User.TotalStorage * 100;

                bool almostFull = percentage >= AlmostFullPercentage;

                StorageProgressBar.Value = percentage;
                StorageProgressBar.Style = almostFull ? (Style)Resources["StorageFullBarStyle"] : null;
                StorageFullTextBlock.Visibility = almostFull && Dav.User.Plan == 0 ? Visibility.Visible : Visibility.Collapsed;
                StorageTextBlock.Text = string.Format(message, usedStorage, totalStorage);
            }
        }
        
        private async void LoginButton_Click(object sender, RoutedEventArgs e)
        {
            bool result = await ShowLoginPage();
            UpdateUserLayout();

            SentrySdk.CaptureMessage("LoginButtonClick", scope =>
            {
                scope.SetTags(new Dictionary<string, string>
                {
                    { "Context", "AccountPage" },
                    { "Result", result.ToString() }
                });
            });
        }

        private async void LogoutButton_Click(object sender, RoutedEventArgs e)
        {
            var logoutDialog = new LogoutDialog();
            logoutDialog.PrimaryButtonClick += LogoutContentDialog_PrimaryButtonClick;
            await logoutDialog.ShowAsync();
        }

        private async void LogoutContentDialog_PrimaryButtonClick(Dialog sender, ContentDialogButtonClickEventArgs args)
        {
            Dav.Logout();
            FileManager.itemViewHolder.TriggerUserPlanChangedEvent(this, EventArgs.Empty);

            // Remove the sounds that are not saved locally
            await FileManager.RemoveNotLocallySavedSoundsAsync();

            SentrySdk.CaptureMessage("AccountPage-Logout");
        }

        private async void DavLogoImage_Tapped(object sender, TappedRoutedEventArgs e)
        {
            await Launcher.LaunchUriAsync(new Uri(Constants.WebsiteBaseUrl));
        }

        private async void ManageAccountButton_Click(object sender, RoutedEventArgs e)
        {
            await Launcher.LaunchUriAsync(new Uri($"{Constants.WebsiteBaseUrl}/user"));
        }

        private void SetPlusCardBusy(FrameworkElement progressRing, bool busy)
        {
            PurchaseButton.IsEnabled = SubscribeButton.IsEnabled = !busy;
            progressRing.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        }

        private async void PurchaseButton_Click(object sender, RoutedEventArgs e)
        {
            if (!PurchaseButton.IsEnabled) return;
            SetPlusCardBusy(PurchaseProgressRing, true);

            string attemptId = Guid.NewGuid().ToString();
            PurchaseTelemetry.Track("Plus-PurchaseClicked", "account_page", "one_time", attemptId);
            var status = await PurchaseTelemetry.StartOneTimePurchaseAsync("account_page", attemptId);

            SetPlusCardBusy(PurchaseProgressRing, false);

            if (status == StorePurchaseStatus.Succeeded || status == StorePurchaseStatus.AlreadyPurchased)
                FileManager.itemViewHolder.PlusPurchased = true;
            else if (status != StorePurchaseStatus.NotPurchased)
                await new UpgradeErrorDialog().ShowAsync();
        }

        private async void SubscribeButton_Click(object sender, RoutedEventArgs e)
        {
            if (!SubscribeButton.IsEnabled) return;
            SetPlusCardBusy(SubscribeProgressRing, true);

            SentrySdk.CaptureMessage("AccountPage-PlusCardSelectButtonClick");

            string attemptId = Guid.NewGuid().ToString();
            PurchaseTelemetry.Track("Plus-PurchaseClicked", "account_page", "subscription", attemptId);
            bool checkoutStarted = await PurchaseTelemetry.StartSubscriptionCheckoutAsync("account_page", attemptId);

            SetPlusCardBusy(SubscribeProgressRing, false);

            if (!checkoutStarted)
            {
                // Show dialog for error
                await new UpgradeErrorDialog().ShowAsync();
            }
        }

        private void Image_PointerEntered(object sender, PointerRoutedEventArgs e)
        {
            Window.Current.CoreWindow.PointerCursor = new CoreCursor(CoreCursorType.Hand, 0);
        }

        private void Image_PointerExited(object sender, PointerRoutedEventArgs e)
        {
            Window.Current.CoreWindow.PointerCursor = new CoreCursor(CoreCursorType.Arrow, 0);
        }
    }
}
