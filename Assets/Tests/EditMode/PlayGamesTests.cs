using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Crosswind.Core;
using NUnit.Framework;

namespace Crosswind.Tests
{
    /// <summary>Google Play Games on Android: the ids match docs/play/games.json and every achievement, and the cloud
    /// save's rules for a copy read after launch.</summary>
    public class PlayGamesTests
    {
        [Test]
        public void ASaveOfferRequiresTheSameAccountAndSlotRevision()
        {
            Assert.IsTrue(CloudRules.SameSlot("alice", "slot-a", "alice", "slot-a"));
            Assert.IsFalse(CloudRules.SameSlot("alice", "slot-a", "bob", "slot-a"));
            Assert.IsFalse(CloudRules.SameSlot("alice", "slot-a", "alice", "slot-b"));
            Assert.IsFalse(CloudRules.SameSlot("alice", "slot-a", "alice", null));
        }

        static string GamesFile()
        {
            foreach (var start in new[] { Directory.GetCurrentDirectory(), TestContext.CurrentContext.TestDirectory })
                for (var d = new DirectoryInfo(start); d != null; d = d.Parent)
                {
                    var p = Path.Combine(d.FullName, "docs", "play", "games.json");
                    if (File.Exists(p)) return File.ReadAllText(p);
                }
            Assert.Fail("docs/play/games.json not found");
            return null;
        }

        static Dictionary<string, string> Pairs(string json, string prefix)
        {
            return Regex.Matches(json, "\"(" + Regex.Escape(prefix) + "[a-z0-9_]+)\": \"([A-Za-z0-9_-]+)\"").Cast<Match>()
                .ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value);
        }

        [Test]
        public void IdsMatchThePlayConsoleFile()
        {
            var json = GamesFile();
            StringAssert.Contains("\"project\": \"" + PlayGamesIds.Project + "\"", json);
            CollectionAssert.AreEquivalent(Pairs(json, "crosswind.board."), PlayGamesIds.Boards);
            var achievements = Pairs(json, "crosswind.ach.").ToDictionary(kv => kv.Key.Substring("crosswind.ach.".Length), kv => kv.Value);
            CollectionAssert.AreEquivalent(achievements, PlayGamesIds.Achievements);
        }

        [Test]
        public void EveryAchievementAndBoardHasAPlayId()
        {
            foreach (var a in Sim.Achievements) Assert.IsTrue(PlayGamesIds.Achievements.ContainsKey(a.Id), a.Id);
            Assert.AreEqual(Sim.Achievements.Count, PlayGamesIds.Achievements.Count);
            foreach (var b in new[] { "crosswind.board.flights", "crosswind.board.wings", "crosswind.board.topdays" }) Assert.IsTrue(PlayGamesIds.Boards.ContainsKey(b), b);
            Assert.AreEqual(PlayGamesIds.Achievements.Count, PlayGamesIds.Achievements.Values.Distinct().Count(), "one Play id each");
        }

        [Test]
        public void AGameBegunBeforeTheCopyWasSeenNeverReplacesIt()
        {
            var mine = new CloudMeta { SavedAt = 900, Stars = 1, Device = "me" };
            var theirs = new CloudMeta { SavedAt = 500, Stars = 6, Device = "other" };
            Assert.AreEqual(CloudStep.Offer, CloudRules.Decide(true, theirs, "me", 1000, true), "even an older copy is offered");
            Assert.AreEqual(CloudStep.Offer, CloudRules.Decide(true, mine, "me", 1000, true), "even one this device wrote (another account)");
            Assert.AreEqual(CloudStep.Upload, CloudRules.Decide(true, null, "me", 0, true), "nothing there to protect");
            Assert.AreEqual(CloudStep.Upload, CloudRules.Decide(true, theirs, "me", 1000), "seen: the old rule");
        }

        [Test]
        public void OnlyALandedWriteCounts()
        {
            var f = new CloudFiling();
            f.File(10);
            int a = f.Depart();
            f.File(20);
            Assert.AreEqual(10, f.Landed(a), "carries what was filed when it left");
            int b = f.Depart();
            f.Missed(b);
            int c = f.Depart();
            Assert.AreEqual(0, f.Landed(b), "an answer to a superseded write lands nothing");
            Assert.AreEqual(20, f.Landed(c), "a missed write goes again with the next");
            f.File(30);
            int d = f.Depart();
            f.TurnedBack(d);
            int e = f.Depart();
            Assert.AreEqual(0, f.Landed(e), "a write turned back by another device's copy never counts");
            f.File(40);
            int g = f.Depart();
            int h = f.Depart();     // g given up on
            Assert.IsFalse(f.Awaited(g));
            Assert.AreEqual(40, f.Landed(h), "a superseding write carries what the one given up on did");
            string rest;
            Assert.AreEqual(7, CloudFiling.Split("7\nabc\ndef", out rest)); Assert.AreEqual("abc\ndef", rest);
            Assert.AreEqual(0, CloudFiling.Split("x", out rest));
        }

        [Test]
        public void TheSlotKeepsItsValues()
        {
            var v = new Dictionary<string, string> { { "crosswind.save", "H4sI+/=abc==" }, { "crosswind.meta", "123.5|4|dev=1" } };
            var back = new Dictionary<string, string> { { "stale", "x" } };
            CloudSlot.Read(CloudSlot.Write(v), back);
            CollectionAssert.AreEquivalent(v, back);
            CloudSlot.Read("", back);
            Assert.AreEqual(0, back.Count, "an empty slot is empty");
            Assert.Throws<System.FormatException>(() => CloudSlot.Read("something else", back));
            Assert.Throws<System.ArgumentException>(() => CloudSlot.Write(new Dictionary<string, string> { { "a", "two\nlines" } }));
        }
    }
}
