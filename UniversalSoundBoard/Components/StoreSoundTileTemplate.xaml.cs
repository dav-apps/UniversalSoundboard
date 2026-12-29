using MimeTypes;
using Sentry;
using System;
using System.Linq;
using System.Threading.Tasks;
using UniversalSoundboard.DataAccess;
using UniversalSoundboard.Dialogs;
using UniversalSoundboard.Models;
using Windows.UI.Xaml.Automation;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace UniversalSoundboard.Components
{
    public sealed partial class StoreSoundTileTemplate : UserControl
    {
        private bool isPlaying = false;
        private double width = 310;
        private string durationText = null;

        public SoundResponse SoundItem { get; set; }
        public new double Width
        {
            get => width;
            set
            {
                width = value;
            }
        }

        public event EventHandler<EventArgs> Play;
        public event EventHandler<EventArgs> Pause;
        public event EventHandler<EventArgs> SoundFileUploaded;

        public StoreSoundTileTemplate()
        {
            InitializeComponent();
        }

        private void UserControl_Loaded(object sender, RoutedEventArgs e)
        {
            CatalogLibrary.Changed += OnLibraryChanged;
            UpdatePlayPauseButtonUI();
            UpdateActions();
        }

        private void UserControl_Unloaded(object sender, RoutedEventArgs e)
            => CatalogLibrary.Changed -= OnLibraryChanged;

        private void OnLibraryChanged(object sender, EventArgs e) => UpdateActions();

        private static void SetAction(Button button, string icon, string resource)
        {
            button.Content = icon;
            string label = FileManager.loader.GetString(resource);
            AutomationProperties.SetName(button, label);
            ToolTipService.SetToolTip(button, label);
        }

        private void UpdateActions()
        {
            if (SoundItem == null) return;
            FavoriteButton.Visibility = QuickAddButton.Visibility =
                SoundItem.AudioFileUrl == null ? Visibility.Collapsed : Visibility.Visible;
            if (SoundItem.AudioFileUrl == null) return;
            bool favorite = CatalogLibrary.IsFavorite(SoundItem.Uuid);
            SetAction(FavoriteButton, favorite ? "\uEB52" : "\uEB51",
                favorite ? "SoundItemOptionsFlyout-UnsetFavourite" : "SoundItemOptionsFlyout-SetFavourite");
            bool added = CatalogLibrary.Contains(SoundItem);
            bool busy = CatalogLibrary.IsPending(SoundItem);
            QuickAddButton.IsEnabled = !added && !busy;
            SetAction(QuickAddButton, added ? "\uE73E" : busy ? "\uE712" : "\uE710",
                added ? "CatalogAdded" : "StoreAddToSoundboardDialog-Title");
        }

        private void FavoriteButton_Click(object sender, RoutedEventArgs e)
            => CatalogLibrary.ToggleFavorite(SoundItem.Uuid);

        private async void QuickAddButton_Click(object sender, RoutedEventArgs e)
        {
            var item = SoundItem;
            var sound = await CatalogLibrary.AddAsync(item, new());
            if (!IsLoaded || item != SoundItem) return;
            if (sound == null)
            {
                if (!CatalogLibrary.Contains(item))
                    SetAction(QuickAddButton, "\uE72C", "CatalogRetryAdd");
                return;
            }

            var menu = new MenuFlyout();
            if (FileManager.itemViewHolder.Categories.Count > 1)
            {
                var edit = new MenuFlyoutItem { Text = FileManager.loader.GetString("CatalogCategories") };
                edit.Click += async (_, _) =>
                {
                    var dialog = new SetCategoriesDialog(new() { sound });
                    dialog.PrimaryButtonClick += async (_, _) =>
                    {
                        try
                        {
                            var ids = dialog.SelectedItems.Cast<CustomTreeViewNode>().Select(node => (Guid)node.Tag).ToList();
                            await FileManager.SetCategoriesOfSoundAsync(sound.Uuid, ids);
                            await FileManager.ReloadSound(sound.Uuid);
                        }
                        catch (Exception ex) { SentrySdk.CaptureException(ex); }
                    };
                    await dialog.ShowAsync();
                };
                menu.Items.Add(edit);
            }
            var undo = new MenuFlyoutItem { Text = FileManager.loader.GetString("CatalogUndo") };
            undo.Click += async (_, _) =>
            {
                try { await CatalogLibrary.UndoAsync(sound); }
                catch (Exception ex) { SentrySdk.CaptureException(ex); }
            };
            menu.Items.Add(undo);
            menu.ShowAt(this);
        }

        private void UserControl_DataContextChanged(FrameworkElement sender, DataContextChangedEventArgs args)
        {
            if (DataContext is not SoundResponse sound) return;
            SoundItem = sound;
            durationText = null;
            UpdateActions();

            if (SoundItem.Duration.HasValue && SoundItem.Duration.Value > 0)
            {
                // Set the duration string
                int seconds = (int)Math.Ceiling(SoundItem.Duration.Value);
                durationText = string.Format("{0:D2}:{1:D2}", seconds / 60, seconds % 60);
            }

            Bindings.Update();
        }

        private void PlayPauseButton_Click(object sender, RoutedEventArgs e)
        {
            if (isPlaying)
            {
                Pause?.Invoke(this, EventArgs.Empty);
            }
            else
            {
                Play?.Invoke(this, EventArgs.Empty);

                CatalogLibrary.RecordPreview(SoundItem.Uuid);
                SentrySdk.CaptureMessage("StoreSoundTileTemplate-Play");
            }

            isPlaying = !isPlaying;
            UpdatePlayPauseButtonUI();
        }

        private void UpdatePlayPauseButtonUI()
        {
            if (isPlaying)
            {
                PlayPauseButton.Content = "\uE103";
                PlayPauseButtonToolTip.Text = FileManager.loader.GetString("PauseButtonToolTip");
            }
            else
            {
                PlayPauseButton.Content = "\uE102";
                PlayPauseButtonToolTip.Text = FileManager.loader.GetString("PlayButtonToolTip");
            }
        }

        public void UpdateBindings()
        {
            UpdateActions();
            Bindings.Update();
        }

        public void PlaybackStopped()
        {
            isPlaying = false;
            UpdatePlayPauseButtonUI();
        }

        private async void SelectSoundButton_Click(object sender, RoutedEventArgs e)
        {
            var itemTemplate = Resources["DialogSoundListItemTemplate"] as DataTemplate;

            var soundSelectionDialog = new SoundSelectionDialog(FileManager.itemViewHolder.AllSounds.ToList(), itemTemplate);
            soundSelectionDialog.PrimaryButtonClick += SoundSelectionDialog_PrimaryButtonClick;
            await soundSelectionDialog.ShowAsync();
        }

        private async void SoundSelectionDialog_PrimaryButtonClick(Dialog sender, ContentDialogButtonClickEventArgs args)
        {
            var soundSelectionDialog = sender as SoundSelectionDialog;
            DialogSoundListItem selectedSoundItem = soundSelectionDialog.SelectedSoundItem;

            // Close the current dialog and wait for the closing to finish
            sender.Hide();
            await Task.Delay(500);

            if (!await FileManager.DownloadFileOfSound(selectedSoundItem.Sound)) return;

            FileManager.itemViewHolder.LoadingScreenMessage = FileManager.loader.GetString("PublishSoundPage-LoadingScreenMessage");
            FileManager.itemViewHolder.LoadingScreenVisible = true;
            
            string mimeType = "audio/mpeg";

            try
            {
                mimeType = MimeTypeMap.GetMimeType(selectedSoundItem.Sound.AudioFileTableObject.GetPropertyValue("ext"));
            }
            catch (Exception) { }

            await ApiManager.UploadSoundFile(SoundItem.Uuid, selectedSoundItem.Sound.AudioFile, mimeType);

            FileManager.itemViewHolder.LoadingScreenVisible = false;
            FileManager.itemViewHolder.LoadingScreenMessage = "";

            SoundFileUploaded?.Invoke(this, EventArgs.Empty);
        }
    }
}
