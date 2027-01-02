using davClassLibrary;
using Sentry;
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;
using System.Threading.Tasks;
using UniversalSoundboard.Common;
using UniversalSoundboard.DataAccess;
using UniversalSoundboard.Pages;
using Windows.Devices.Enumeration;
using Windows.Media.Audio;
using Windows.UI.Core;
using Windows.UI.Xaml;

namespace UniversalSoundboard.Models
{
    /**
     * Base class for PlayingSoundItems that are displayed in the PlayingSoundsBar and BottomPlayingSoundsBar
     * 
     * Each PlayingSoundItemTemplate is assigned to a PlayingSoundItem class, so that all logic runs in the PlayingSoundItem
     * and the PlayingSoundItemTemplate only updates the UI.
     * Each PlayingSoundItem can belong to multiple (2 for both lists) PlayingSoundItemTemplates.
     * 
     * The PlayingSoundItems are stored as a list in ItemViewHolder. Whenever a new PlayingSoundItemTemplate is initialized,
     * it will check if a PlayingSoundItem already exists for the given PlayingSound in the list.
     * If so, the PlayingSoundItemTemplate will subscribe to the PlayingSoundItem and will receive all UI updates.
     * If not, the PlayingSoundItemTemplate will create a new PlayingSoundItem and subscribe to it.
     */
    public class PlayingSoundItem
    {
        public PlayingSound PlayingSound { get; private set; }
        public Guid Uuid { get => PlayingSound == null ? Guid.Empty : PlayingSound.Uuid; }
        public bool CurrentSoundIsDownloading { get => currentSoundIsDownloading; }
        public TimeSpan CurrentSoundTotalDuration { get => currentSoundTotalDuration; }
        private Sound CurrentSound
        {
            get
            {
                int current = PlayingSound.Current;

                if (current < 0)
                    current = 0;
                else if (current >= PlayingSound.Sounds.Count)
                    current = PlayingSound.Sounds.Count - 1;

                return PlayingSound.Sounds.ElementAt(current);
            }
        }

        #region Local variables
        private bool initialized = false;
        private bool skipSoundsCollectionChanged = false;
        private TimeSpan currentSoundTotalDuration = TimeSpan.Zero;
        private bool currentSoundIsDownloading = false;
        private readonly List<(Guid, int)> DownloadProgressList = new List<(Guid, int)>();
        private bool removed = false;
        private bool updateOutputDeviceRunning = false;
        private bool runUpdateOutputDeviceAgain = false;
        private bool isPauseRunning = false;
        private bool isFadeOutRunning = false;

        private DispatcherTimer positionChangeTimer;
        private TimeSpan position;
        #endregion

        #region Events
        public event EventHandler<PlaybackStateChangedEventArgs> PlaybackStateChanged;
        public event EventHandler<PositionChangedEventArgs> PositionChanged;
        public event EventHandler<DurationChangedEventArgs> DurationChanged;
        public event EventHandler<CurrentSoundChangedEventArgs> CurrentSoundChanged;
        public event EventHandler<ButtonVisibilityChangedEventArgs> ButtonVisibilityChanged;
        public event EventHandler<LocalFileButtonVisibilityEventArgs> LocalFileButtonVisibilityChanged;
        public event EventHandler<OutputDeviceButtonVisibilityEventArgs> OutputDeviceButtonVisibilityChanged;
        public event EventHandler<RepetitionsChangedEventArgs> RepetitionsChanged;
        public event EventHandler<FavouriteChangedEventArgs> FavouriteChanged;
        public event EventHandler<VolumeChangedEventArgs> VolumeChanged;
        public event EventHandler<MutedChangedEventArgs> MutedChanged;
        public event EventHandler<PlaybackSpeedChangedEventArgs> PlaybackSpeedChanged;
        public event EventHandler<EventArgs> HidePlayingSound;
        public event EventHandler<DownloadStatusChangedEventArgs> DownloadStatusChanged;
        public event EventHandler<EventArgs> CollapseSoundsList;
        #endregion

        public PlayingSoundItem(PlayingSound playingSound)
        {
            PlayingSound = playingSound;
            if (playingSound.Sounds.Count == 1)
                SeamlessLoopsEnabled = playingSound.Sounds[0].DefaultSeamlessLoops;
        }

        public static PlayingSoundItem Subscribe(PlayingSound playingSound)
        {
            PlayingSoundItem playingSoundItem;

            // Try to find the appropriate PlayingSoundItem
            int i = FileManager.itemViewHolder.PlayingSoundItems.FindIndex(item => item.Uuid.Equals(playingSound.Uuid));

            if (i == -1)
            {
                // Create a new PlayingSoundItem
                playingSoundItem = new PlayingSoundItem(playingSound);
                FileManager.itemViewHolder.PlayingSoundItems.Add(playingSoundItem);
            }
            else
            {
                // Subscribe to the PlayingSoundItem
                playingSoundItem = FileManager.itemViewHolder.PlayingSoundItems.ElementAt(i);
            }

            return playingSoundItem;
        }

        public async void Init()
        {
            if (
                initialized
                || PlayingSound.AudioPlayer == null
            )
            {
                UpdateUI();
                return;
            }

            initialized = true;
            // Pause can arrive from synchronization or the UI during either await below.
            InitPositionChangeTimer();

            // Subscribe to ItemViewHolder events
            FileManager.itemViewHolder.PropertyChanged += ItemViewHolder_PropertyChanged;
            FileManager.itemViewHolder.UserSyncFinished += RefreshLoopAccess;
            FileManager.itemViewHolder.UserPlanChanged += RefreshLoopAccess;
            FileManager.itemViewHolder.SoundDeleted += ItemViewHolder_SoundDeleted;

            // Subscribe to MediaPlayer events
            PlayingSound.AudioPlayer.MediaEnded += AudioPlayer_MediaEnded;
            PlayingSound.AudioPlayer.LoopRepeated += AudioPlayer_LoopRepeated;
            PlayingSound.AudioPlayer.UnrecoverableErrorOccurred += AudioPlayer_UnrecoverableErrorOccurred;

            // Subscribe to other events
            PlayingSound.Sounds.CollectionChanged += Sounds_CollectionChanged;
            FileManager.deviceWatcherHelper.DevicesChanged += DeviceWatcherHelper_DevicesChanged;

            // Set the initial UI element states
            UpdateUI();

            // Set the appropriate output device
            await UpdateOutputDevice();
            await InitAudioPlayer();

            if (Dav.IsLoggedIn && !PlayingSound.LocalFile)
            {
                // Add each sound file that is not downloaded to the download queue
                List<int> fileDownloads = new List<int>();

                for (int i = 0; i < PlayingSound.Sounds.Count; i++)
                {
                    // Check the download status of the file
                    if (PlayingSound.Sounds[i].AudioFileTableObject.FileDownloadStatus == TableObjectFileDownloadStatus.Downloaded)
                        continue;

                    if (i == 0)
                    {
                        fileDownloads.Add(PlayingSound.Current);
                        continue;
                    }

                    // First, add the next sound
                    int nextSoundIndex = PlayingSound.Current + i;
                    if (nextSoundIndex < PlayingSound.Sounds.Count)
                        fileDownloads.Add(nextSoundIndex);

                    // Second, add the previous sound
                    int previousSoundIndex = PlayingSound.Current - i;
                    if (previousSoundIndex >= 0)
                        fileDownloads.Add(previousSoundIndex);
                }

                fileDownloads.Reverse();

                foreach (int i in fileDownloads)
                    AddSoundToDownloadQueue(i);

                if (CheckFileDownload())
                {
                    await SetPlayPause(false);
                }
                else if (PlayingSound.StartPlaying)
                {
                    await SetPlayPause(true, fadeIn: PlayingSound.FadeIn);
                }
            }
            else if (PlayingSound.StartPlaying)
            {
                await SetPlayPause(true, fadeIn: PlayingSound.FadeIn);
            }
        }

        #region ItemViewHolder event handlers
        private async void ItemViewHolder_PropertyChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (PlayingSound == null || PlayingSound.AudioPlayer == null) return;

            switch(e.PropertyName)
            {
                case ItemViewHolder.PlusPurchasedKey:
                    RefreshLoopAccess(sender, EventArgs.Empty);
                    break;
                case ItemViewHolder.VolumeKey:
                    PlayingSound.AudioPlayer.Volume = (double)PlayingSound.Volume / 100 * FileManager.itemViewHolder.Volume / 100;
                    break;
                case ItemViewHolder.MutedKey:
                    PlayingSound.AudioPlayer.IsMuted = PlayingSound.Muted || FileManager.itemViewHolder.Muted;
                    break;
                case ItemViewHolder.UseStandardOutputDeviceKey:
                case ItemViewHolder.OutputDeviceKey:
                case ItemViewHolder.MultipleOutputDevicesKey:
                    await UpdateOutputDevice();
                    break;
                case ItemViewHolder.IsEchoEffectEnabledKey:
                    PlayingSound.AudioPlayer.IsEchoEnabled = FileManager.itemViewHolder.IsEchoEffectEnabled;
                    break;
                case ItemViewHolder.EchoEffectDelayKey:
                    PlayingSound.AudioPlayer.EchoDelay = FileManager.itemViewHolder.EchoEffectDelay;
                    break;
                case ItemViewHolder.IsLimiterEffectEnabledKey:
                    PlayingSound.AudioPlayer.IsLimiterEnabled = FileManager.itemViewHolder.IsLimiterEffectEnabled;
                    break;
                case ItemViewHolder.LimiterEffectLoudnessKey:
                    PlayingSound.AudioPlayer.LimiterLoudness = FileManager.itemViewHolder.LimiterEffectLoudness;
                    break;
                case ItemViewHolder.IsReverbEffectEnabledKey:
                    PlayingSound.AudioPlayer.IsReverbEnabled = FileManager.itemViewHolder.IsReverbEffectEnabled;
                    break;
                case ItemViewHolder.ReverbEffectDecayKey:
                    PlayingSound.AudioPlayer.ReverbDecay = FileManager.itemViewHolder.ReverbEffectDecay;
                    break;
                case ItemViewHolder.IsPitchShiftEffectEnabledKey:
                    PlayingSound.AudioPlayer.IsPitchShiftEnabled = FileManager.itemViewHolder.IsPitchShiftEffectEnabled;
                    break;
                case ItemViewHolder.PitchShiftEffectFactorKey:
                    PlayingSound.AudioPlayer.PitchShiftFactor = FileManager.itemViewHolder.PitchShiftEffectFactor;
                    break;
            }
        }

        private void ItemViewHolder_SoundDeleted(object sender, SoundEventArgs e)
        {
            // Find the deleted sound in the Sounds list of the PlayingSound
            int i = PlayingSound.Sounds.ToList().FindIndex(s => s.Uuid.Equals(e.Uuid));
            if (i == -1) return;

            // Remove the sound from the list
            PlayingSound.Sounds.RemoveAt(i);
        }
        #endregion
        
        #region AudioPlayer event handlers
        private async void AudioPlayer_LoopRepeated(int remaining)
        {
            await MainPage.dispatcher.RunAsync(CoreDispatcherPriority.Normal, async () =>
            {
                if (removed || PlayingSound.Sounds.Count != 1 || PlayingSound.Repetitions != remaining + 1) return;
                PlayingSound.Repetitions = remaining;
                RepetitionsChanged?.Invoke(this, new RepetitionsChangedEventArgs(remaining));
                await FileManager.SetRepetitionsOfPlayingSoundAsync(PlayingSound.Uuid, remaining);
            });
        }

        private async void AudioPlayer_MediaEnded(object sender, EventArgs e)
        {
            await MainPage.dispatcher.RunAsync(CoreDispatcherPriority.Normal, async () =>
            {
                // Check if the end of the sounds list was reached
                if (PlayingSound.Current + 1 < PlayingSound.Sounds.Count)
                {
                    // Move to the next sound
                    await MoveToSound(PlayingSound.Current + 1, true);
                }
                else
                {
                    // Move to the beginning of the sounds list
                    if (PlayingSound.Repetitions != int.MaxValue)
                        PlayingSound.Repetitions--;

                    if (PlayingSound.Repetitions < 0)
                    {
                        // Remove the PlayingSound
                        await Hide();
                        return;
                    }

                    // Update the UI
                    RepetitionsChanged?.Invoke(
                        this,
                        new RepetitionsChangedEventArgs(PlayingSound.Repetitions)
                    );

                    // Set the new repetitions
                    await FileManager.SetRepetitionsOfPlayingSoundAsync(PlayingSound.Uuid, PlayingSound.Repetitions);

                    if (PlayingSound.Sounds.Count > 1)
                    {
                        // If randomly is true, shuffle sounds
                        if (PlayingSound.Randomly)
                        {
                            Random random = new Random();
                            skipSoundsCollectionChanged = true;
                            int soundsCount = PlayingSound.Sounds.Count;

                            // Copy the sounds
                            List<Sound> sounds = new List<Sound>();
                            foreach (var sound in PlayingSound.Sounds)
                                sounds.Add(sound);

                            PlayingSound.Sounds.Clear();

                            // Add the sounds in random order
                            for (int i = 0; i < soundsCount; i++)
                            {
                                // Take a random sound from the sounds list and add it to the original sounds list
                                int randomIndex = random.Next(sounds.Count);

                                PlayingSound.Sounds.Add(sounds.ElementAt(randomIndex));
                                sounds.RemoveAt(randomIndex);
                            }

                            // Set the new sound order
                            await FileManager.SetSoundsListOfPlayingSoundAsync(PlayingSound.Uuid, PlayingSound.Sounds.ToList());

                            skipSoundsCollectionChanged = false;
                        }

                        await MoveToSound(0, true);
                    }
                    else
                    {
                        UpdateLoopCount();
                        await SetAudioPlayerPosition(TimeSpan.Zero);
                        PlayingSound.AudioPlayer.PlaybackRate = (double)PlayingSound.PlaybackSpeed / 100;

                        await SetPlayPause(true);
                    }
                }
            });

            SentrySdk.CaptureMessage("PlayingSoundItem-MediaEnded", scope =>
            {
                scope.SetTags(new Dictionary<string, string>
                {
                    { "Multiple sounds", (PlayingSound.Sounds.Count > 1).ToString() },
                    { "Number of sounds", PlayingSound.Sounds.Count.ToString() },
                    { "Local file", PlayingSound.LocalFile.ToString() }
                });
            });
        }

        private async void AudioPlayer_PositionChanged(object sender, PositionChangedEventArgs e)
        {
            await MainPage.dispatcher.RunAsync(CoreDispatcherPriority.Normal, () =>
            {
                PositionChanged?.Invoke(this, new PositionChangedEventArgs((sender as AudioPlayer).Position));
            });
        }

        private async void AudioPlayer_UnrecoverableErrorOccurred(object sender, AudioGraphUnrecoverableErrorOccurredEventArgs e)
        {
            await MainPage.dispatcher.RunAsync(CoreDispatcherPriority.Normal, async () =>
            {
                await UpdateOutputDevice();
            });
        }
        #endregion

        #region Other event handlers
        private async void DeviceWatcherHelper_DevicesChanged(object sender, EventArgs e)
        {
            await MainPage.dispatcher.RunAsync(CoreDispatcherPriority.Normal, async () =>
            {
                await UpdateOutputDevice();
            });
        }

        private async void Sounds_CollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            if (PlayingSound == null || PlayingSound.AudioPlayer == null || skipSoundsCollectionChanged) return;

            UpdateLoopCount();

            if (e.Action == NotifyCollectionChangedAction.Remove)
            {
                if (PlayingSound.Sounds.Count == 0)
                {
                    // Delete the PlayingSound
                    await Remove();
                    return;
                }

                if (e.OldStartingIndex < PlayingSound.Current)
                {
                    PlayingSound.Current--;
                    CurrentSoundChanged?.Invoke(this, new CurrentSoundChangedEventArgs(PlayingSound.Current));
                    await FileManager.SetCurrentOfPlayingSoundAsync(PlayingSound.Uuid, PlayingSound.Current);
                }
                else if (e.OldStartingIndex == PlayingSound.Current)
                {
                    if (PlayingSound.Current == PlayingSound.Sounds.Count)
                    {
                        // Move to the previous sound
                        await MoveToSound(PlayingSound.Current - 1);
                    }
                    else
                    {
                        // Move to the new current sound
                        await MoveToSound(PlayingSound.Current);
                    }
                }
                else if (PlayingSound.Sounds.Count == 1)
                {
                    if (e.OldStartingIndex == 0 && PlayingSound.Current == 0)
                        await MoveToSound(0);
                }

                // Update the PlayingSound
                await FileManager.SetSoundsListOfPlayingSoundAsync(PlayingSound.Uuid, PlayingSound.Sounds.ToList());
            }
        }

        private void PositionChangeTimer_Tick(object sender, object e)
        {
            if (PlayingSound.AudioPlayer.Position != position)
            {
                position = PlayingSound.AudioPlayer.Position;
                PositionChanged?.Invoke(this, new PositionChangedEventArgs(position));
            }
        }

        #endregion

        #region Functionality
        public bool SeamlessLoopsEnabled { get; private set; } = true;

        public async Task SetSeamlessLoopsAsync(bool enabled)
        {
            SeamlessLoopsEnabled = enabled;
            await ApplyLoopSettingsAsync();
        }

        private async void RefreshLoopAccess(object sender, EventArgs args)
        {
            await ApplyLoopSettingsAsync();
        }

        private bool UpdateLoopCount()
        {
            bool enabled = PlayingSound.Sounds.Count == 1 && SeamlessLoopsEnabled && PlayingSound.Sounds[0].CanUseSeamlessLoops;
            return PlayingSound.AudioPlayer.SetRepetitions(enabled ? PlayingSound.Repetitions : 0);
        }

        private async Task ApplyLoopSettingsAsync()
        {
            if (!removed && PlayingSound.AudioPlayer != null && UpdateLoopCount())
                await InitAudioPlayer();
        }

        private async Task<bool> InitAudioPlayer()
        {
            if (PlayingSound.StartPosition.HasValue)
            {
                await SetAudioPlayerPosition(PlayingSound.StartPosition.Value);
                PlayingSound.StartPosition = null;
            }

            // Set the global effect values
            // IsFadeInEnabled / IsFadeOutEnabled must not be set from the settings here: on the
            // AudioPlayer they mean "a fade is running right now", not "the fade effect is enabled
            // in the settings". Assigning the setting starts a fade out whenever InitAudioPlayer
            // runs, which cancels a running fade in and makes the volume jump to full.
            // The fades are started by StartAudioPlayer and PauseAudioPlayer instead.
            PlayingSound.AudioPlayer.FadeInDuration = FileManager.itemViewHolder.FadeInEffectDuration;
            PlayingSound.AudioPlayer.FadeOutDuration = FileManager.itemViewHolder.FadeOutEffectDuration;
            PlayingSound.AudioPlayer.IsEchoEnabled = FileManager.itemViewHolder.IsEchoEffectEnabled;
            PlayingSound.AudioPlayer.EchoDelay = FileManager.itemViewHolder.EchoEffectDelay;
            PlayingSound.AudioPlayer.IsLimiterEnabled = FileManager.itemViewHolder.IsLimiterEffectEnabled;
            PlayingSound.AudioPlayer.LimiterLoudness = FileManager.itemViewHolder.LimiterEffectLoudness;
            PlayingSound.AudioPlayer.IsReverbEnabled = FileManager.itemViewHolder.IsReverbEffectEnabled;
            PlayingSound.AudioPlayer.ReverbDecay = FileManager.itemViewHolder.ReverbEffectDecay;
            PlayingSound.AudioPlayer.IsPitchShiftEnabled = FileManager.itemViewHolder.IsPitchShiftEffectEnabled;
            PlayingSound.AudioPlayer.PitchShiftFactor = FileManager.itemViewHolder.PitchShiftEffectFactor;

            try
            {
                UpdateLoopCount();
                await PlayingSound.AudioPlayer.Init();
            }
            catch (Exception e)
            {
                SentrySdk.CaptureException(e, scope =>
                {
                    scope.SetTag("Sound.Source", CurrentSound?.Source ?? "unknown");
                });
                return false;
            }

            await MainPage.dispatcher.RunAsync(CoreDispatcherPriority.Normal, () =>
            {
                currentSoundTotalDuration = PlayingSound.AudioPlayer.Duration;
                DurationChanged?.Invoke(this, new DurationChangedEventArgs(PlayingSound.AudioPlayer.Duration));
            });
            return true;
        }

        private void InitPositionChangeTimer()
        {
            positionChangeTimer = new DispatcherTimer();
            positionChangeTimer.Interval = TimeSpan.FromMilliseconds(200);
            positionChangeTimer.Tick += PositionChangeTimer_Tick;
        }

        private async Task<bool> StartAudioPlayer(bool fadeIn = true)
        {
            try
            {
                if (!PlayingSound.AudioPlayer.IsInitialized && !await InitAudioPlayer())
                    return false;

                // Start fade in if enabled
                PlayingSound.AudioPlayer.FadeInDuration = FileManager.itemViewHolder.FadeInEffectDuration;
                PlayingSound.AudioPlayer.IsFadeInEnabled = FileManager.itemViewHolder.IsFadeInEffectEnabled && fadeIn;

                PlayingSound.AudioPlayer.Play();
                positionChangeTimer.Start();
                PackLibrary.RecordFirstPlay(CurrentSound);

                // The AudioPlayer ends the fade in on its own once the gain ramp has finished,
                // no timer needed here
            }
            catch (Exception exception)
            {
                SentrySdk.CaptureException(exception);
                return false;
            }

            return true;
        }

        private async Task<bool> PauseAudioPlayer(bool fadeOut = true)
        {
            if (isPauseRunning) return true;
            isPauseRunning = true;

            try
            {
                // Start fade out if enabled
                if (FileManager.itemViewHolder.IsFadeOutEffectEnabled && fadeOut)
                {
                    PlayingSound.AudioPlayer.FadeOutDuration = FileManager.itemViewHolder.FadeOutEffectDuration;
                    await PlayingSound.AudioPlayer.FadeOut(FileManager.itemViewHolder.FadeOutEffectDuration);
                }

                PlayingSound.AudioPlayer.Pause();

                await MainPage.dispatcher.RunAsync(CoreDispatcherPriority.Normal, () =>
                {
                    positionChangeTimer?.Stop();
                });
            }
            catch (Exception e)
            {
                SentrySdk.CaptureException(e);

                isPauseRunning = false;
                return false;
            }

            isPauseRunning = false;
            return true;
        }

        public async Task MoveToSound(int index, bool startPlaying = false)
        {
            if (
                PlayingSound.Sounds.Count == 0
                || index >= PlayingSound.Sounds.Count
                || index < 0
            ) return;

            // Update PlayingSound.Current
            PlayingSound.Current = index;

            // Update the text of the current sound
            CurrentSoundChanged?.Invoke(
                this,
                new CurrentSoundChangedEventArgs(index)
            );

            // Update the visibility of the buttons
            UpdateButtonVisibility();
            UpdateFavouriteFlyoutItem();

            // Update the SystemMediaTransportControls
            FileManager.itemViewHolder.ActivePlayingSound = PlayingSound.Uuid;
            FileManager.UpdateSystemMediaTransportControls();

            if (CheckFileDownload()) return;

            // Set the new source of the MediaPlayer
            var audioFile = CurrentSound.AudioFile;

            if (audioFile == null)
            {
                await MoveToNext();
                return;
            }

            bool wasPlaying = PlayingSound.AudioPlayer.IsPlaying;

            if (!await PauseAudioPlayer(false))
                return;

            await SetAudioPlayerPosition(TimeSpan.Zero);
            PlayingSound.AudioPlayer.AudioFile = audioFile;
            PlayingSound.AudioPlayer.PlaybackRate = (double)PlayingSound.PlaybackSpeed / 100;
            if (!await InitAudioPlayer()) return;

            if (wasPlaying || startPlaying)
            {
                await SetPlayPause(true, fadeIn: false);

                if (!await StartAudioPlayer(false))
                    return;
            }

            // Save the new Current
            await FileManager.SetCurrentOfPlayingSoundAsync(PlayingSound.Uuid, index);
        }

        /**
         * Stops all other PlayingSounds if MultiSoundPlayback is disabled
         */
        private async Task StopAllOtherPlayingSounds()
        {
            if (FileManager.itemViewHolder.MultiSoundPlayback || !FileManager.itemViewHolder.OpenMultipleSounds)
                return;

            // Cause all other PlayingSounds to stop playback
            foreach (var playingSoundItem in FileManager.itemViewHolder.PlayingSoundItems.ToList())
            {
                if (
                    playingSoundItem.PlayingSound.AudioPlayer == null
                    || playingSoundItem.Uuid.Equals(PlayingSound.Uuid)
                ) continue;

                await playingSoundItem.SetPlayPause(false, false, fadeOut: false);
            }
        }

        private void UpdateUI()
        {
            UpdateButtonVisibility();
            UpdateFavouriteFlyoutItem();
            UpdateVolumeControl();

            PlaybackStateChanged?.Invoke(
                this,
                new PlaybackStateChangedEventArgs(
                    PlayingSound.AudioPlayer.IsPlaying || PlayingSound.StartPlaying
                        ? PlaybackState.Playing : PlaybackState.Paused
                )
            );
            LocalFileButtonVisibilityChanged?.Invoke(this, new LocalFileButtonVisibilityEventArgs(PlayingSound.LocalFile ? Visibility.Visible : Visibility.Collapsed));
            RepetitionsChanged?.Invoke(this, new RepetitionsChangedEventArgs(PlayingSound.Repetitions));
            PlaybackSpeedChanged?.Invoke(this, new PlaybackSpeedChangedEventArgs(PlayingSound.PlaybackSpeed));
            PositionChanged?.Invoke(this, new PositionChangedEventArgs(PlayingSound.AudioPlayer.Position));

            if (CurrentSoundIsDownloading)
                DownloadStatusChanged?.Invoke(this, new DownloadStatusChangedEventArgs(true, -1));
        }

        private void UpdateButtonVisibility()
        {
            Visibility previousButtonVisibility = PlayingSound.Current > 0 ? Visibility.Visible : Visibility.Collapsed;
            Visibility nextButtonVisibility = PlayingSound.Current != PlayingSound.Sounds.Count - 1 ? Visibility.Visible : Visibility.Collapsed;
            Visibility expandButtonVisibility = PlayingSound.Sounds.Count > 1 ? Visibility.Visible : Visibility.Collapsed;

            ButtonVisibilityChanged?.Invoke(
                this,
                new ButtonVisibilityChangedEventArgs(
                    previousButtonVisibility,
                    nextButtonVisibility,
                    expandButtonVisibility
                )
            );
        }

        private void UpdateFavouriteFlyoutItem()
        {
            if (PlayingSound == null) return;

            FavouriteChanged?.Invoke(
                this,
                new FavouriteChangedEventArgs(CurrentSound.Favourite)
            );
        }

        private void UpdateVolumeControl()
        {
            if (PlayingSound == null) return;

            VolumeChanged?.Invoke(
                this,
                new VolumeChangedEventArgs(PlayingSound.Volume)
            );
            MutedChanged?.Invoke(
                this,
                new MutedChangedEventArgs(PlayingSound.Muted)
            );
        }

        private void AddSoundToDownloadQueue(int i)
        {
            if (PlayingSound.Sounds[i].AudioFileTableObject.FileDownloadStatus != TableObjectFileDownloadStatus.Downloaded)
            {
                DownloadProgressList.Add((PlayingSound.Sounds[i].AudioFileTableObject.Uuid, -2));
                PlayingSound.Sounds[i].AudioFileTableObject.ScheduleFileDownload(new Progress<(Guid, int)>(DownloadProgress));
            }
        }

        /**
         * Checks the current sound file download status and returns true, if the file is currently downloading
         */
        private bool CheckFileDownload()
        {
            Guid currentSoundUuid = CurrentSound.AudioFileTableObject.Uuid;

            // Get the current sound file download progress
            int i = DownloadProgressList.FindIndex(progress => progress.Item1.Equals(currentSoundUuid));

            if (i == -1)
            {
                DownloadStatusChanged?.Invoke(
                    this,
                    new DownloadStatusChangedEventArgs(false, 0)
                );
                currentSoundIsDownloading = false;
                return false;
            }

            int value = DownloadProgressList[i].Item2;

            if (value == -1 || value == 101)
            {
                DownloadStatusChanged?.Invoke(
                    this,
                    new DownloadStatusChangedEventArgs(false, 0)
                );
                currentSoundIsDownloading = false;
                return false;
            }

            // Update the download progress bar for the current sound
            DownloadStatusChanged?.Invoke(
                this,
                new DownloadStatusChangedEventArgs(true, value)
            );
            currentSoundIsDownloading = true;

            return true;
        }

        private async void DownloadProgress((Guid, int) value)
        {
            if (PlayingSound == null || PlayingSound.AudioPlayer == null) return;

            // Find the file in the download progress list
            int i = DownloadProgressList.FindIndex(progress => progress.Item1.Equals(value.Item1));
            if (i == -1) return;

            // Update the progress in the download progress list
            DownloadProgressList[i] = value;

            // Check if the download progress belongs to the current sound
            if (CurrentSound.AudioFileTableObject.Uuid.Equals(value.Item1))
            {
                // Show the download progress bar as the file is still downloading
                DownloadStatusChanged?.Invoke(
                    this,
                    new DownloadStatusChangedEventArgs(true, value.Item2)
                );

                if (value.Item2 == 101)
                {
                    currentSoundIsDownloading = false;
                    await Task.Delay(5);

                    // Set the source of the current sound
                    var audioFile = CurrentSound.AudioFile;

                    if (audioFile != null)
                    {
                        PlayingSound.AudioPlayer.AudioFile = audioFile;
                        await InitAudioPlayer();

                        // Start the current sound
                        if (PlayingSound.StartPlaying)
                        {
                            await SetPlayPause(true);
                            await StopAllOtherPlayingSounds();
                        }
                    }
                }
                else if (value.Item2 == -1)
                {
                    currentSoundIsDownloading = false;

                    // Move to the next sound
                    await MoveToNext();
                }
                else
                {
                    currentSoundIsDownloading = true;
                    return;
                }
            }
            else if (value.Item2 != 101 && value.Item2 != -1)
                return;

            // The file (not the current file) was successfully downloaded
            // Remove the file download progress from the list
            DownloadProgressList.RemoveAt(i);
        }

        private async Task SetAudioPlayerPosition(TimeSpan position)
        {
            if (
                PlayingSound == null
                || PlayingSound.AudioPlayer == null
            ) return;

            PlayingSound.AudioPlayer.Position = position;
            await MainPage.dispatcher.RunAsync(CoreDispatcherPriority.Normal, () => PositionChanged?.Invoke(this, new PositionChangedEventArgs(position)));
        }
        #endregion

        #region Public methods
        public async Task ReloadPlayingSound()
        {
            var playingSound = await FileManager.GetPlayingSoundAsync(PlayingSound.Uuid);
            if (playingSound == null) return;
            if (PlayingSound.AudioPlayer.IsPlaying) return;

            // Update Current
            if(PlayingSound.Current != playingSound.Current)
                await MoveToSound(playingSound.Current);

            // Update Volume
            if (PlayingSound.Volume != playingSound.Volume)
            {
                PlayingSound.Volume = playingSound.Volume;
                VolumeChanged?.Invoke(
                    this,
                    new VolumeChangedEventArgs(PlayingSound.Volume)
                );
            }

            // Update Muted
            if(PlayingSound.Muted != playingSound.Muted)
            {
                PlayingSound.Muted = playingSound.Muted;
                PlayingSound.AudioPlayer.IsMuted = playingSound.Muted || FileManager.itemViewHolder.Muted;
                MutedChanged?.Invoke(
                    this,
                    new MutedChangedEventArgs(playingSound.Muted)
                );
            }

            // Update Repetitions
            bool repetitionsChanged = PlayingSound.Repetitions != playingSound.Repetitions;
            if (repetitionsChanged)
                PlayingSound.Repetitions = playingSound.Repetitions;

            // Update Sounds
            // Check if the sounds have changed
            bool soundsChanged = PlayingSound.Sounds.Count != playingSound.Sounds.Count;

            if (!soundsChanged)
            {
                int i = 0;
                foreach(var sound in PlayingSound.Sounds)
                {
                    if (!sound.Uuid.Equals(playingSound.Sounds[i].Uuid))
                    {
                        soundsChanged = true;
                        break;
                    }

                    i++;
                }
            }

            if (soundsChanged)
            {
                // Reload the sounds
                PlayingSound.Sounds.Clear();
                foreach (var sound in playingSound.Sounds)
                    PlayingSound.Sounds.Add(sound);
            }
            if (repetitionsChanged || soundsChanged) await InitAudioPlayer();
        }

        /**
         * Toggles the MediaPlayer from Playing -> Paused or from Paused -> Playing
         */
        public async Task TogglePlayPause()
        {
            if (PlayingSound == null || PlayingSound.AudioPlayer == null) return;
            await SetPlayPause(!PlayingSound.AudioPlayer.IsPlaying);
        }

        /**
         * Plays or pauses the MediaPlayer
         */
        public async Task SetPlayPause(
            bool play,
            bool updateSmtc = true,
            bool fadeIn = true,
            bool fadeOut = true
        )
        {
            if (
                PlayingSound == null
                || PlayingSound.AudioPlayer == null
                || isPauseRunning
                || isFadeOutRunning
            ) return;

            if (updateSmtc)
                FileManager.itemViewHolder.ActivePlayingSound = PlayingSound.Uuid;

            // Check if the file is currently downloading
            if (currentSoundIsDownloading && await PauseAudioPlayer())
            {
                PlayingSound.StartPlaying = play;
                PlaybackStateChanged?.Invoke(
                    this,
                    new PlaybackStateChangedEventArgs(
                        PlayingSound.StartPlaying ? PlaybackState.Playing : PlaybackState.Paused
                    )
                );
                if (updateSmtc) FileManager.UpdateSystemMediaTransportControls(PlayingSound.StartPlaying);
            }
            else if (!currentSoundIsDownloading && play && await StartAudioPlayer(fadeIn))
            {
                PlayingSound.StartPlaying = false;

                PlaybackStateChanged?.Invoke(
                    this,
                    new PlaybackStateChangedEventArgs(PlaybackState.Playing)
                );
                await StopAllOtherPlayingSounds();
                if (updateSmtc) FileManager.UpdateSystemMediaTransportControls(true);
            }
            else if (!currentSoundIsDownloading && !play)
            {
                if (FileManager.itemViewHolder.IsFadeOutEffectEnabled && fadeOut)
                {
                    PlaybackStateChanged?.Invoke(
                        this,
                        new PlaybackStateChangedEventArgs(PlaybackState.FadeOut)
                    );
                }

                await PauseAudioPlayer(fadeOut);

                PlaybackStateChanged?.Invoke(
                    this,
                    new PlaybackStateChangedEventArgs(PlaybackState.Paused)
                );

                if (updateSmtc) FileManager.UpdateSystemMediaTransportControls(false);
            }
        }

        public async Task MoveToPrevious()
        {
            if (PlayingSound == null || PlayingSound.AudioPlayer == null) return;

            if (PlayingSound.AudioPlayer.Position.Seconds >= 5)
            {
                // Move to the start of the sound
                await SetAudioPlayerPosition(TimeSpan.Zero);
            }
            else
            {
                // Move to the previous sound
                await MoveToSound(PlayingSound.Current - 1);
            }
        }

        public async Task MoveToNext()
        {
            if (PlayingSound == null || PlayingSound.AudioPlayer == null) return;
            await MoveToSound(PlayingSound.Current + 1);
        }

        public async Task AddSoundToSoundboard()
        {
            if (
                !PlayingSound.LocalFile
                || PlayingSound.Sounds.Count == 0
            ) return;

            // Update the UI
            LocalFileButtonVisibilityChanged?.Invoke(this, new LocalFileButtonVisibilityEventArgs(Visibility.Collapsed));

            // Create the sound
            var sound = PlayingSound.Sounds[0];
            await FileManager.CreateSoundAsync(sound.Uuid, sound.AudioFile.DisplayName, new List<Guid>(), sound.AudioFile, null);

            // Replace the sound in the PlayingSound
            var newSound = await FileManager.GetSoundAsync(sound.Uuid);
            PlayingSound.Sounds[0] = newSound;

            FileManager.AddSound(newSound);

            // Create the PlayingSound
            PlayingSound.LocalFile = false;
            await FileManager.CreatePlayingSoundAsync(
                PlayingSound.Uuid,
                PlayingSound.Sounds.ToList(),
                0,
                PlayingSound.Repetitions,
                PlayingSound.Randomly,
                PlayingSound.Volume,
                PlayingSound.Muted
            );
        }

        public async Task SetPosition(int position)
        {
            if (PlayingSound == null || PlayingSound.AudioPlayer == null) return;
            if (position >= currentSoundTotalDuration.TotalSeconds) return;

            await SetAudioPlayerPosition(new TimeSpan(0, 0, position));
        }

        public async Task SetVolume(int volume)
        {
            PlayingSound.Volume = volume;
            VolumeChanged?.Invoke(
                this,
                new VolumeChangedEventArgs(volume)
            );

            // Save the new volume
            await FileManager.SetVolumeOfPlayingSoundAsync(PlayingSound.Uuid, volume);
        }

        public async Task SetMuted(bool muted)
        {
            PlayingSound.Muted = muted;
            PlayingSound.AudioPlayer.IsMuted = muted || FileManager.itemViewHolder.Muted;
            MutedChanged?.Invoke(
                this,
                new MutedChangedEventArgs(muted)
            );

            // Save the new muted
            await FileManager.SetMutedOfPlayingSoundAsync(PlayingSound.Uuid, muted);
        }

        public async Task SetRepetitions(int repetitions)
        {
            PlayingSound.Repetitions = repetitions;
            var update = ApplyLoopSettingsAsync();

            // Update the UI
            RepetitionsChanged?.Invoke(this, new RepetitionsChangedEventArgs(repetitions));

            // Save the new repetitions
            await FileManager.SetRepetitionsOfPlayingSoundAsync(PlayingSound.Uuid, repetitions);
            await update;
        }

        public async void SetPlaybackSpeed(int playbackSpeed)
        {
            if (playbackSpeed < 25 || playbackSpeed > 200) return;

            PlayingSound.PlaybackSpeed = playbackSpeed;
            PlayingSound.AudioPlayer.PlaybackRate = (double)playbackSpeed / 100;

            // Show or hide the playback speed button
            PlaybackSpeedChanged?.Invoke(this, new PlaybackSpeedChangedEventArgs(playbackSpeed));

            // Save the new playback speed
            await FileManager.SetPlaybackSpeedOfPlayingSoundAsync(PlayingSound.Uuid, playbackSpeed);
        }

        public async Task ToggleFavourite()
        {
            Sound currentSound = PlayingSound.Sounds.ElementAt(PlayingSound.Current);
            currentSound.Favourite = !currentSound.Favourite;

            // Update the UI
            FavouriteChanged?.Invoke(this, new FavouriteChangedEventArgs(currentSound.Favourite));

            // Save the new favourite and reload the sound
            await FileManager.SetFavouriteOfSoundAsync(currentSound.Uuid, currentSound.Favourite);
            await FileManager.ReloadSound(currentSound.Uuid);
        }

        public async Task UpdateOutputDevice()
        {
            if (PlayingSound.AudioPlayer == null) return;

            if (updateOutputDeviceRunning)
            {
                runUpdateOutputDeviceAgain = true;
                return;
            }

            updateOutputDeviceRunning = true;
            List<string> deviceIds = new List<string>();

            // Get the output device of the PlayingSound or from the settings
            if (!string.IsNullOrEmpty(PlayingSound.OutputDevice))
            {
                deviceIds.Add(PlayingSound.OutputDevice);
            }
            else if (
                !FileManager.itemViewHolder.UseStandardOutputDevice
                || FileManager.itemViewHolder.MultipleOutputDevices
            )
            {
                foreach (string deviceId in FileManager.itemViewHolder.OutputDevice.Split(","))
                    deviceIds.Add(deviceId);
            }

            List<DeviceInformation> newOutputDevices = new List<DeviceInformation>();

            foreach (string deviceId in deviceIds)
            {
                DeviceInformation deviceInfo = await FileManager.GetDeviceInformationById(deviceId);

                if (deviceInfo != null && deviceInfo.IsEnabled)
                    newOutputDevices.Add(deviceInfo);
            }

            // Only touch the AudioPlayer if the output devices really changed. Clearing the list
            // marks the AudioPlayer as changed and forces a complete rebuild of the AudioGraph on
            // the next Init, which interrupts playback and any running fade. This method runs on
            // every DevicesChanged event, and those also fire when nothing relevant changed.
            bool outputDevicesChanged = newOutputDevices.Count != PlayingSound.AudioPlayer.OutputDevices.Count;

            if (!outputDevicesChanged)
            {
                for (int i = 0; i < newOutputDevices.Count; i++)
                {
                    if (!newOutputDevices[i].Id.Equals(PlayingSound.AudioPlayer.OutputDevices[i].Id))
                    {
                        outputDevicesChanged = true;
                        break;
                    }
                }
            }

            if (outputDevicesChanged)
            {
                PlayingSound.AudioPlayer.OutputDevices.Clear();

                foreach (var deviceInfo in newOutputDevices)
                    PlayingSound.AudioPlayer.OutputDevices.Add(deviceInfo);
            }

            if (outputDevicesChanged || !PlayingSound.AudioPlayer.IsInitialized)
            {
                try
                {
                    await InitAudioPlayer();
                }
                catch (Exception) { }
            }

            OutputDeviceButtonVisibilityChanged?.Invoke(
                this,
                new OutputDeviceButtonVisibilityEventArgs(string.IsNullOrEmpty(PlayingSound.OutputDevice) ? Visibility.Collapsed : Visibility.Visible)
            );

            await UpdateOutputDeviceEnd();
        }

        private async Task UpdateOutputDeviceEnd()
        {
            updateOutputDeviceRunning = false;

            if (runUpdateOutputDeviceAgain)
            {
                runUpdateOutputDeviceAgain = false;
                await UpdateOutputDevice();
            }
        }

        public async Task Hide()
        {
            // Start fade out if enabled
            if (PlayingSound.AudioPlayer.IsPlaying && FileManager.itemViewHolder.IsFadeOutEffectEnabled)
            {
                isFadeOutRunning = true;
                PlayingSound.AudioPlayer.FadeOutDuration = FileManager.itemViewHolder.FadeOutEffectDuration;
                await PlayingSound.AudioPlayer.FadeOut(FileManager.itemViewHolder.FadeOutEffectDuration);
                PlayingSound.AudioPlayer.Pause();
            }

            if (HidePlayingSound == null)
            {
                // No page shows this item, so there is no animation that removes it at its end
                await Remove();
                return;
            }

            // Start the remove animation
            HidePlayingSound.Invoke(this, new EventArgs());
        }

        public async Task Remove()
        {
            if (removed) return;
            removed = true;
            FileManager.itemViewHolder.UserSyncFinished -= RefreshLoopAccess;
            FileManager.itemViewHolder.UserPlanChanged -= RefreshLoopAccess;
            FileManager.itemViewHolder.PropertyChanged -= ItemViewHolder_PropertyChanged;

            // Remove the PlayingSound from the list
            FileManager.itemViewHolder.PlayingSounds.Remove(PlayingSound);

            // Remove this PlayingSoundItem from the PlayingSoundItems list
            FileManager.itemViewHolder.PlayingSoundItems.Remove(this);

            if (PlayingSound.AudioPlayer != null)
            {
                await PauseAudioPlayer(false);
                PlayingSound.AudioPlayer.LoopRepeated -= AudioPlayer_LoopRepeated;
                PlayingSound.AudioPlayer.ReleaseLoop();
            }

            // Remove this PlayingSound from the SMTC, if it was active
            if (PlayingSound.Uuid.Equals(FileManager.itemViewHolder.ActivePlayingSound))
            {
                FileManager.itemViewHolder.ActivePlayingSound = Guid.Empty;
                FileManager.UpdateSystemMediaTransportControls();
            }

            // Delete the PlayingSound
            await FileManager.DeletePlayingSoundAsync(PlayingSound.Uuid);
        }

        public async void RemoveSound(Guid uuid)
        {
            int index = PlayingSound.Sounds.ToList().FindIndex(s => s.Uuid.Equals(uuid));
            if (index == -1) return;

            PlayingSound.Sounds.RemoveAt(index);

            if (PlayingSound.Sounds.Count == 0)
            {
                await Hide();
                return;
            }
            else if (PlayingSound.Sounds.Count == 1)
            {
                CollapseSoundsList?.Invoke(this, EventArgs.Empty);
            }

            UpdateUI();
        }

        public void TriggerCollapseSoundsListEvent(object sender, EventArgs args)
        {
            CollapseSoundsList?.Invoke(sender, args);
        }
        #endregion
    }
}
