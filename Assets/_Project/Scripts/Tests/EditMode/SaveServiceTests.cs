using System;
using System.IO;
using NUnit.Framework;
using TeachersCat.Save;

namespace TeachersCat.Tests
{
    public sealed class SaveServiceTests
    {
        private string _directory;
        private string _path;
        private SaveService _service;

        [SetUp]
        public void SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), "TeachersCatSaveTests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_directory);
            _path = Path.Combine(_directory, SaveService.FileName);
            _service = new SaveService(_path);
        }

        [TearDown]
        public void TearDown() => Directory.Delete(_directory, true);

        [Test]
        public void MissingFileLoadsAsNoSave() => Assert.That(_service.Load(), Is.Null);

        [Test]
        public void WrittenDataComesBackFromASeparateFile()
        {
            var data = new SaveData { CurrentChapter = 3 };
            data.UnlockedChapters.Add(3);
            data.CompletedChapters.Add(2);
            data.CollectedNotes.Add("ch02_Fragment_88_12");
            _service.Write(data);

            Assert.That(File.Exists(_path), Is.True);
            var loaded = new SaveService(_path).Load();
            Assert.That(loaded.CurrentChapter, Is.EqualTo(3));
            Assert.That(loaded.UnlockedChapters, Is.EqualTo(new[] { 1, 3 }));
            Assert.That(loaded.CompletedChapters, Is.EqualTo(new[] { 2 }));
            Assert.That(loaded.CollectedNotes, Is.EqualTo(new[] { "ch02_Fragment_88_12" }));
        }

        [Test]
        public void OverwritingLeavesNoTemporaryFile()
        {
            _service.Write(new SaveData { CurrentChapter = 1 });
            _service.Write(new SaveData { CurrentChapter = 2 });
            Assert.That(Directory.GetFiles(_directory), Is.EqualTo(new[] { _path }));
            Assert.That(_service.Load().CurrentChapter, Is.EqualTo(2));
        }

        [Test]
        public void DamagedFileLoadsAsNoSave()
        {
            File.WriteAllText(_path, "{ not json");
            Assert.That(_service.Load(), Is.Null);
        }

        [Test]
        public void DeleteRemovesTheFile()
        {
            _service.Write(new SaveData());
            _service.Delete();
            Assert.That(File.Exists(_path), Is.False);
            Assert.That(_service.Load(), Is.Null);
        }
    }
}
