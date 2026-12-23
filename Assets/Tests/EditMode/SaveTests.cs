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

        static string Encode(GameState state)
        {
#if UNITY_5_3_OR_NEWER
            // This test assembly has no engine references (noEngineReferences), so there is no JSON reader here:
            // the round-trip checks run in Tools/core-test.sh and are skipped inside the Editor.
            Assert.Ignore("runs in Tools/core-test.sh"); return null;
#else
            return System.Text.Json.JsonSerializer.Serialize(state, new System.Text.Json.JsonSerializerOptions { IncludeFields = true });
#endif
        }

        static GameState Decode(string json)
        {
#if UNITY_5_3_OR_NEWER
            // This test assembly has no engine references (noEngineReferences), so there is no JSON reader here:
            // the round-trip checks run in Tools/core-test.sh and are skipped inside the Editor.
            Assert.Ignore("runs in Tools/core-test.sh"); return null;
#else
            return System.Text.Json.JsonSerializer.Deserialize<GameState>(json, new System.Text.Json.JsonSerializerOptions { IncludeFields = true });
#endif
        }

        [Test]
        public void SaveSelectionChecksRealPayloadsBeforeConsideringTheClock()
        {
            string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "cw-pick-" + Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(dir);
            try
            {
                string path = System.IO.Path.Combine(dir, "save.json");
                var damaged = Saved(at: Now + 100);
                damaged.levels.Clear();
                damaged.levels.Add(new LevelEntry { id = "unknown-facility", level = 1 });
                string good = Encode(Saved()), bad = Encode(damaged);
                SaveFiles.Write(path, good);
                SaveFiles.Write(path, bad);
                Assert.AreEqual(good, SaveFiles.ReadGame(path, Decode, out bool newer));
                Assert.IsFalse(newer);

                string ahead = Encode(Saved(at: Now + 30 * 86400));
                SaveFiles.Write(path, good);
                SaveFiles.Write(path, ahead);
                Assert.AreEqual(ahead, SaveFiles.ReadGame(path, Decode, out newer));
                Assert.IsFalse(newer);

                SaveFiles.Write(path, Encode(Saved(version: GameState.SaveVersion + 1)));
                Assert.AreEqual(ahead, SaveFiles.ReadGame(path, Decode, out newer));
                Assert.IsTrue(newer, "the fallback can be read while writes are blocked");
            }
            finally { System.IO.Directory.Delete(dir, true); }
        }

        [Test]
        public void AdoptingASavedAirportKeepsItsTimeAway()
        {
            var state = Saved(at: Now - 600);
            state.levels.Add(new LevelEntry { id = "parking", level = 5 });
            var sim = new Sim(state) { RealNow = () => Now };
            sim.SettleLoadedSave(Now);
            Assert.Greater(sim.AwayOwed, 0);
            double owed = sim.AwayOwed;
            sim.SettleLoadedSave(Now);
            Assert.AreEqual(owed, sim.AwayOwed);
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
