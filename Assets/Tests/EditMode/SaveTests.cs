using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Crosswind.Core;
using NUnit.Framework;

namespace Crosswind.Tests
{
    /// <summary>
    /// The save is written by Unity's JsonUtility, which silently skips any field whose class isn't [Serializable]:
    /// the terminal's furniture was once lost at every launch that way. Every class the save holds must be marked.
    /// </summary>
    public class SaveTests
    {
        const double Now = 1_800_000_000;
        const string Whole = "{\"version\":1,\"time\":60.0,\"savedAt\":1800000000.0,\"money\":500.0,\"levels\":[],\"flights\":[]}";

        static GameState Saved(int version = 1, double at = Now, double money = 500)
        {
            var s = GameState.New(); s.version = version; s.savedAt = at; s.money = money; return s;
        }

        [Test]
        public void AWholeSaveIsTrusted()
        {
            Assert.IsNull(GameState.SaveProblem(Whole, Saved(), Now));
        }

        [Test]
        public void APartialOrForeignCopyIsPassedOver()
        {
            // The audit's copy: parseable, newer, a future version, a time and some cash, nothing else.
            Assert.IsNotNull(GameState.SaveProblem("{\"version\":999,\"savedAt\":1800000100.0,\"money\":17.0}", Saved(999, Now + 100, 17), Now));
            Assert.IsNotNull(GameState.SaveProblem(Whole, Saved(version: 999), Now), "a version this build doesn't know");
            Assert.IsNotNull(GameState.SaveProblem(Whole, Saved(version: 0), Now));
            Assert.IsNotNull(GameState.SaveProblem(Whole, Saved(at: 0), Now), "never saved");
            Assert.IsNotNull(GameState.SaveProblem(Whole, Saved(at: Now + 30 * 86400), Now), "saved in the future would beat every backup");
            Assert.IsNotNull(GameState.SaveProblem(Whole, Saved(money: double.NaN), Now));
            Assert.IsNotNull(GameState.SaveProblem(Whole.Replace("\"flights\":[]", "\"x\":[]"), Saved(), Now), "a field every save writes is missing");
            var empty = Saved(); empty.levels.Clear();
            Assert.IsNotNull(GameState.SaveProblem(Whole, empty, Now), "an airport with nothing built");
        }

        [Test]
        public void TheBackupWinsOverADamagedNewerCopy()
        {
            string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "cw-pick-" + Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(dir);
            try
            {
                string path = System.IO.Path.Combine(dir, "save.json");
                string good = Whole, bad = "{\"version\":999,\"savedAt\":1800000100.0,\"money\":17.0}";
                SaveFiles.Write(path, good);
                SaveFiles.Write(path, bad);   // the damaged one is now the primary, the good one the backup
                var picked = SaveFiles.ReadBest(path, t => t == good ? (GameState.SaveProblem(t, Saved(), Now) == null ? Now : (double?)null)
                                                      : (GameState.SaveProblem(t, Saved(999, Now + 100, 17), Now) == null ? Now + 100 : (double?)null));
                Assert.AreEqual(good, picked);
            }
            finally { try { System.IO.Directory.Delete(dir, true); } catch (Exception) { } }
        }

        [Test]
        public void EverythingTheSaveHoldsIsSerializable()
        {
            var bad = new List<string>();
            var seen = new HashSet<Type>();
            Check(typeof(GameState), "GameState", bad, seen);
            Assert.IsEmpty(bad, "not [Serializable], so never saved: " + string.Join(", ", bad));
        }

        static void Check(Type t, string path, List<string> bad, HashSet<Type> seen)
        {
            if (t.IsPrimitive || t.IsEnum || t == typeof(string) || !seen.Add(t)) return;
            if (t.IsArray) { Check(t.GetElementType(), path + "[]", bad, seen); return; }
            if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(List<>)) { Check(t.GetGenericArguments()[0], path + "[]", bad, seen); return; }
            if (t.Namespace != null && t.Namespace.StartsWith("System")) return;
            if (!t.IsSerializable) bad.Add(path + " (" + t.Name + ")");
            foreach (var f in t.GetFields(BindingFlags.Public | BindingFlags.Instance))
                if (!f.IsNotSerialized) Check(f.FieldType, path + "." + f.Name, bad, seen);
        }
    }
}
