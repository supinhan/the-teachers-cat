using NUnit.Framework;
using TeachersCat.Progress;
using TeachersCat.Save;
using UnityEngine;

namespace TeachersCat.Tests
{
    public sealed class ProgressServiceTests
    {
        private sealed class MemoryStore : ISaveStore
        {
            public string Json;
            public int Writes;

            public SaveData Load() => Json == null ? null : JsonUtility.FromJson<SaveData>(Json);

            public void Write(SaveData data)
            {
                Json = JsonUtility.ToJson(data);
                Writes++;
            }

            public void Delete() => Json = null;
        }

        private MemoryStore _store;
        private ProgressService _progress;

        [SetUp]
        public void SetUp()
        {
            _store = new MemoryStore();
            _progress = new ProgressService(_store);
        }

        [Test]
        public void NewPlayerHasNoSaveAndOnlyChapterOne()
        {
            Assert.That(_progress.HasSave, Is.False);
            Assert.That(_progress.IsUnlocked(1), Is.True);
            Assert.That(_progress.IsUnlocked(2), Is.False);
            Assert.That(_progress.CollectedCount(1), Is.Zero);
            Assert.That(_store.Writes, Is.Zero);
        }

        [Test]
        public void CompletingAddsNotesAsUnionOverRuns()
        {
            _progress.CompleteChapter(2, new[] { "ch02_a", "ch02_b", "ch02_c" });
            _progress.CompleteChapter(2, new[] { "ch02_c", "ch02_d" });
            Assert.That(_progress.CollectedCount(2), Is.EqualTo(4));
        }

        [Test]
        public void CountsAreKeptPerChapter()
        {
            _progress.CompleteChapter(1, new[] { "ch01_a" });
            _progress.CompleteChapter(2, new[] { "ch02_a", "ch02_b" });
            Assert.That(_progress.CollectedCount(1), Is.EqualTo(1));
            Assert.That(_progress.CollectedCount(2), Is.EqualTo(2));
            Assert.That(_progress.CollectedCount(3), Is.Zero);
        }

        [Test]
        public void CompletingUnlocksNextChapterAndWritesTheSave()
        {
            _progress.CompleteChapter(1, new string[0]);
            Assert.That(_progress.HasSave, Is.True);
            Assert.That(_progress.IsCompleted(1), Is.True);
            Assert.That(_progress.IsUnlocked(2), Is.True);
            Assert.That(_progress.IsUnlocked(3), Is.False);
            Assert.That(_progress.CurrentChapter, Is.EqualTo(2));
            Assert.That(_store.Writes, Is.EqualTo(1));
        }

        [Test]
        public void ReplayDoesNotMoveCurrentChapterBack()
        {
            _progress.CompleteChapter(1, new string[0]);
            _progress.CompleteChapter(2, new string[0]);
            _progress.CompleteChapter(1, new[] { "ch01_a" });
            Assert.That(_progress.CurrentChapter, Is.EqualTo(3));
            Assert.That(_progress.CollectedCount(1), Is.EqualTo(1));
        }

        [Test]
        public void LastChapterStaysOnTheLastChapter()
        {
            _progress.CompleteChapter(5, new string[0]);
            Assert.That(_progress.CurrentChapter, Is.EqualTo(5));
            Assert.That(_progress.IsUnlocked(6), Is.False);
        }

        [Test]
        public void ProgressComesBackOnNextStart()
        {
            _progress.CompleteChapter(1, new[] { "ch01_a", "ch01_b" });
            var next = new ProgressService(_store);
            Assert.That(next.HasSave, Is.True);
            Assert.That(next.CollectedCount(1), Is.EqualTo(2));
            Assert.That(next.IsUnlocked(2), Is.True);
        }

        [Test]
        public void NewGameClearsEverything()
        {
            _progress.CompleteChapter(1, new[] { "ch01_a" });
            _progress.NewGame();
            Assert.That(_progress.HasSave, Is.False);
            Assert.That(_store.Json, Is.Null);
            Assert.That(_progress.CollectedCount(1), Is.Zero);
            Assert.That(_progress.IsUnlocked(2), Is.False);
        }

        [Test]
        public void DeveloperChangesNeverReachTheSaveAndVanishOnExit()
        {
            _progress.CompleteChapter(1, new[] { "ch01_a" });
            _progress.SetDeveloperOverlay(true);
            _progress.SetCollectedCount(1, 7);
            _progress.CompleteChapter(2, new[] { "ch02_a" });
            _progress.NewGame();
            _progress.SetCollectedCount(3, 2);
            Assert.That(_progress.CollectedCount(3), Is.EqualTo(2));
            Assert.That(_store.Writes, Is.EqualTo(1));

            _progress.SetDeveloperOverlay(false);
            Assert.That(_progress.CollectedCount(1), Is.EqualTo(1));
            Assert.That(_progress.CollectedCount(2), Is.Zero);
            Assert.That(_progress.CollectedCount(3), Is.Zero);
            Assert.That(_progress.HasSave, Is.True);
        }

        [Test]
        public void SettingCountOutsideDeveloperModeDoesNothing()
        {
            _progress.SetCollectedCount(1, 5);
            Assert.That(_progress.CollectedCount(1), Is.Zero);
        }

        [Test]
        public void ClearSaveDeletesTheFileEvenInDeveloperMode()
        {
            _progress.CompleteChapter(1, new[] { "ch01_a" });
            _progress.SetDeveloperOverlay(true);
            _progress.ClearSave();
            Assert.That(_store.Json, Is.Null);
            Assert.That(_progress.CollectedCount(1), Is.Zero);
            _progress.SetDeveloperOverlay(false);
            Assert.That(_progress.HasSave, Is.False);
            Assert.That(_progress.CollectedCount(1), Is.Zero);
        }
    }
}
