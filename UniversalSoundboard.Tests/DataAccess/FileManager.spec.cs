using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UniversalSoundboard.DataAccess;
using UniversalSoundboard.Models;

namespace UniversalSoundboard.Tests.DataAccess
{
    [TestClass][DoNotParallelize]
    public class FileManagerTest
    {
        #region Init
        [ClassInitialize]
        public static void ClassInit(TestContext context)
        {
            Utils.GlobalSetup();
        }

        [TestInitialize]
        public async Task TestInit()
        {
            await Utils.Setup();
        }
        #endregion

        [TestMethod]
        public async Task SeamlessLoopDefaultAppliesOnlyToNewPlayback()
        {
            var id = Guid.NewGuid();
            await DatabaseOperations.CreateSoundAsync(id, "Loop", false, Guid.Empty, null, null);

            // Loading a sound also creates its XAML thumbnail.
            async Task<Sound> LoadAsync()
            {
                Task<Sound> load = null;
                var dispatcher = Windows.ApplicationModel.Core.CoreApplication.MainView.CoreWindow.Dispatcher;
                await dispatcher.RunAsync(Windows.UI.Core.CoreDispatcherPriority.Normal,
                    () => load = FileManager.GetSoundAsync(id));
                return await load;
            }

            var sound = await LoadAsync();
            Assert.IsTrue(sound.DefaultSeamlessLoops);
            await FileManager.SetDefaultSeamlessLoopsOfSoundAsync(id, false);
            sound = await LoadAsync();
            var playback = new PlayingSoundItem(new PlayingSound(null, sound));
            Assert.IsFalse(playback.SeamlessLoopsEnabled);
            await playback.SetSeamlessLoopsAsync(true);
            Assert.IsFalse((await LoadAsync()).DefaultSeamlessLoops);

            await FileManager.SetDefaultSeamlessLoopsOfSoundAsync(id, true);
            sound = await LoadAsync();
            Assert.IsTrue(new PlayingSoundItem(new PlayingSound(null, sound)).SeamlessLoopsEnabled);
            Assert.AreEqual(0, sound.DefaultRepetitions);
        }

        #region SortSoundsListByCustomOrderAsync
        [TestMethod]
        public async Task SortSoundsListByCustomOrderAsyncShouldCreateNewOrder()
        {
            // Arrange
            Guid categoryUuid = Guid.NewGuid();
            List<Sound> sounds = new List<Sound>
            {
                new Sound(Guid.NewGuid(), "TestSound"),
                new Sound(Guid.NewGuid(), "TestSound"),
                new Sound(Guid.NewGuid(), "TestSound")
            };

            // Act
            List<Sound> sortedSounds = await FileManager.SortSoundsListByCustomOrderAsync(sounds, categoryUuid, false);

            // Assert
            var orders = await DatabaseOperations.GetAllOrdersAsync();
            Assert.AreEqual(1, orders.Count);
            var soundOrder = orders[0];

            int i = 0;
            foreach(var sound in sounds)
            {
                Assert.AreEqual(sound.Uuid, sortedSounds[i].Uuid);
                Assert.AreEqual(sound.Uuid, Guid.Parse(soundOrder.GetPropertyValue(i.ToString())));
                i++;
            }
        }

        [TestMethod]
        public async Task SortSoundsListByCustomOrderAsyncShouldSortTheListInTheCorrectOrder()
        {
            // Arrange
            Guid categoryUuid = Guid.NewGuid();
            List<Sound> soundsInCorrectOrder = new List<Sound>
            {
                new Sound(Guid.NewGuid(), "TestSound"),
                new Sound(Guid.NewGuid(), "TestSound"),
                new Sound(Guid.NewGuid(), "TestSound")
            };

            // Create the sound order
            await FileManager.SortSoundsListByCustomOrderAsync(soundsInCorrectOrder, categoryUuid, false);

            // Create sounds list with the same sounds in another order
            List<Sound> soundsInIncorrectOrder = new List<Sound>
            {
                soundsInCorrectOrder[2],
                soundsInCorrectOrder[0],
                soundsInCorrectOrder[1]
            };

            // Act
            List<Sound> sortedSounds = await FileManager.SortSoundsListByCustomOrderAsync(soundsInIncorrectOrder, categoryUuid, false);

            // Assert
            var orders = await DatabaseOperations.GetAllOrdersAsync();
            Assert.AreEqual(1, orders.Count);
            var soundOrder = orders[0];

            // The sorted sounds should be in the same order as soundsInCorrectOrder
            int i = 0;
            foreach (var sound in soundsInCorrectOrder)
            {
                Assert.AreEqual(sound.Uuid, sortedSounds[i].Uuid);
                Assert.AreEqual(sound.Uuid, Guid.Parse(soundOrder.GetPropertyValue(i.ToString())));
                i++;
            }
        }

        [TestMethod]
        public async Task SortSoundsListByCustomOrderAsyncShouldSaveNewSoundsAtTheEndOfTheOrder()
        {
            // Arrange
            Guid categoryUuid = Guid.NewGuid();
            List<Sound> sounds = new List<Sound>
            {
                new Sound(Guid.NewGuid(), "TestSound"),
                new Sound(Guid.NewGuid(), "TestSound"),
                new Sound(Guid.NewGuid(), "TestSound")
            };

            // Create the sound order
            await FileManager.SortSoundsListByCustomOrderAsync(sounds, categoryUuid, false);

            // Add some sounds to the list
            sounds.Add(new Sound(Guid.NewGuid(), "TestSound"));
            sounds.Add(new Sound(Guid.NewGuid(), "TestSound"));

            // Act
            List<Sound> sortedSounds = await FileManager.SortSoundsListByCustomOrderAsync(sounds, categoryUuid, false);

            // Assert
            var orders = await DatabaseOperations.GetAllOrdersAsync();
            Assert.AreEqual(1, orders.Count);
            var soundOrder = orders[0];

            int i = 0;
            foreach (var sound in sounds)
            {
                Assert.AreEqual(sound.Uuid, sortedSounds[i].Uuid);
                Assert.AreEqual(sound.Uuid, Guid.Parse(soundOrder.GetPropertyValue(i.ToString())));
                i++;
            }
        }

        [TestMethod]
        public async Task SortSoundsListByCustomOrderAsyncShouldMergeMultipleOrdersInTheCorrectOrder()
        {
            // Arrange
            Guid categoryUuid = Guid.NewGuid();
            List<Sound> firstSoundsList = new List<Sound>
            {
                new Sound(Guid.NewGuid(), "TestSound"),
                new Sound(Guid.NewGuid(), "TestSound"),
                new Sound(Guid.NewGuid(), "TestSound")
            };
            List<Sound> secondSoundsList = new List<Sound>
            {
                new Sound(Guid.NewGuid(), "TestSound"),
                new Sound(Guid.NewGuid(), "TestSound"),
                new Sound(Guid.NewGuid(), "TestSound")
            };

            // Create two sound orders
            await FileManager.SortSoundsListByCustomOrderAsync(firstSoundsList, Guid.NewGuid(), false);
            await FileManager.SortSoundsListByCustomOrderAsync(secondSoundsList, Guid.NewGuid(), false);

            // Get the orders and set the category uuid
            var orders = await DatabaseOperations.GetAllOrdersAsync();
            Assert.AreEqual(2, orders.Count);

            await orders[0].SetPropertyValueAsync(Constants.OrderTableCategoryPropertyName, categoryUuid.ToString());
            await orders[1].SetPropertyValueAsync(Constants.OrderTableCategoryPropertyName, categoryUuid.ToString());

            // Act
            List<Sound> sortedSounds = await FileManager.SortSoundsListByCustomOrderAsync(secondSoundsList, categoryUuid, false);

            // Assert
            orders = await DatabaseOperations.GetAllOrdersAsync();
            Assert.AreEqual(1, orders.Count);
            var soundOrder = orders[0];

            // Check if sortedSounds has the correct order
            int i = 0;
            foreach (var sound in secondSoundsList)
            {
                Assert.AreEqual(sound.Uuid, sortedSounds[i].Uuid);
                i++;
            }

            // Check if the order contains all sounds in the correct order
            i = 0;
            foreach(var sound in secondSoundsList)
            {
                Assert.AreEqual(sound.Uuid, Guid.Parse(soundOrder.GetPropertyValue(i.ToString())));
                i++;
            }

            foreach(var sound in firstSoundsList)
            {
                Assert.AreEqual(sound.Uuid, Guid.Parse(soundOrder.GetPropertyValue(i.ToString())));
                i++;
            }
        }
        #endregion
    }
}
