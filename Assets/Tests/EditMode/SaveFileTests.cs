using System;
using System.IO;
using Crosswind.Core;
using NUnit.Framework;

namespace Crosswind.Tests
{
    /// <summary>The save on disk survives the app being stopped between any two steps of writing it.</summary>
    public class SaveFileTests
    {
        string _dir, _path;

        [SetUp] public void Make() { _dir = Path.Combine(Path.GetTempPath(), "cw-save-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(_dir); _path = Path.Combine(_dir, "save.json"); }
        [TearDown] public void Clean() { try { Directory.Delete(_dir, true); } catch (Exception) { } }

        // A stand-in for the game's JSON: "{at:<savedAt>}", anything cut short is not a save.
        static string Save(double at) { return "{at:" + at + "}"; }
        static double? At(string t) { t = t.Trim(); if (!t.StartsWith("{at:") || !t.EndsWith("}")) return null; return double.Parse(t.Substring(4, t.Length - 5)); }

        [Test]
        public void WritingKeepsTheLastGoodSaveAsABackup()
        {
            SaveFiles.Write(_path, Save(1));
            SaveFiles.Write(_path, Save(2));
            Assert.AreEqual(Save(2), File.ReadAllText(_path));
            Assert.AreEqual(Save(1), File.ReadAllText(SaveFiles.Bak(_path)));
            Assert.IsFalse(File.Exists(SaveFiles.Tmp(_path)));
            Assert.AreEqual(Save(2), SaveFiles.ReadBest(_path, At));
        }

        [Test]
        public void StoppedWhileWritingTheTempFile()
        {
            SaveFiles.Write(_path, Save(1)); SaveFiles.Write(_path, Save(2));
            File.WriteAllText(SaveFiles.Tmp(_path), "{at:3");        // cut off half-way
            Assert.AreEqual(Save(2), SaveFiles.ReadBest(_path, At), "the half-written copy is passed over");
        }

        [Test]
        public void StoppedAfterTheOldSaveWasMovedAside()
        {
            SaveFiles.Write(_path, Save(1)); SaveFiles.Write(_path, Save(2));
            File.WriteAllText(SaveFiles.Tmp(_path), Save(3));        // the new save written in full...
            File.Copy(_path, SaveFiles.Bak(_path), true); File.Delete(_path);   // ...the old one moved aside, then the app stopped
            Assert.AreEqual(Save(3), SaveFiles.ReadBest(_path, At), "the complete temp file is the save");
        }

        [Test]
        public void ADamagedSaveFallsBackToTheBackup()
        {
            SaveFiles.Write(_path, Save(1)); SaveFiles.Write(_path, Save(2));
            File.WriteAllText(_path, "{at:2");
            Assert.AreEqual(Save(1), SaveFiles.ReadBest(_path, At));
            File.Delete(SaveFiles.Bak(_path));
            Assert.IsNull(SaveFiles.ReadBest(_path, At), "nothing whole left: no save, never a broken one");
        }

        [Test]
        public void DeletingRemovesEveryCopy()
        {
            SaveFiles.Write(_path, Save(1)); SaveFiles.Write(_path, Save(2)); File.WriteAllText(SaveFiles.Tmp(_path), Save(3));
            SaveFiles.Delete(_path);
            Assert.IsNull(SaveFiles.ReadBest(_path, At));
        }
    }
}
