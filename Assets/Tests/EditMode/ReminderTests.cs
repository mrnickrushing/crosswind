using System.Linq;
using Crosswind.Core;
using NUnit.Framework;

namespace Crosswind.Tests
{
    public class ReminderTests
    {
        static Sim Fresh() { Sim.LocalOffset = () => 0; var s = new Sim(GameState.New()); s.State.tutorialDone = true; s.RealNow = () => 1_800_000_000 - 1_800_000_000 % 86400 + 10 * 3600; return s; }      // ten in the morning

        [Test]
        public void AQuietAirportOnlyRemindsAboutTomorrow()
        {
            var s = Fresh();
            s.TakeFreeCrate(); s.State.freeCrateAt = 0;
            var plan = s.ReminderPlan();
            Assert.AreEqual(1, plan.Count);
            Assert.AreEqual(24 * 3600, plan[0].In, 1);
        }

        [Test]
        public void BuildsResearchCratesAndFullTillsAreWorthATap()
        {
            var s = Fresh();
            s.State.money = 1e9; s.State.ratingXp = Content.StarXp[4];
            s.Hire("fuel");
            s.TakeFreeCrate();
            foreach (var f in Content.FacilityOrder) { if (s.BuildSeconds(f) > 60 && s.Upgrade(f)) break; for (int i = 0; i < 12 && s.State.builds.Count == 0; i++) s.Upgrade(f); if (s.State.builds.Count > 0) break; }
            Assert.Greater(s.State.builds.Count, 0, "something is being built");
            var plan = s.ReminderPlan();
            Assert.AreEqual(2, plan.Count, "two at most");
            Assert.Less(plan[0].In, 20 * 3600); Assert.GreaterOrEqual(plan[1].In, 20 * 3600, "the second is for tomorrow");
            foreach (var r in plan) { double h = (10 + r.In / 3600) % 24; Assert.IsTrue(h >= 7.99 && h < 22, "none at night"); }
            for (int i = 1; i < plan.Count; i++) Assert.GreaterOrEqual(plan[i].In - plan[i - 1].In, 600, "never two within ten minutes");
            foreach (var r in plan) { Assert.Greater(r.In, 0); Assert.IsNotEmpty(r.Body); }
        }

        [Test]
        public void AnIPhoneReplacesOnlyACopyItKnows()
        {
            var mine = new CloudMeta { SavedAt = 500, Stars = 4, Device = "me" };
            var none = new string[0];
            Assert.AreEqual(CloudStep.Offer, CloudRules.Decide(true, mine, "me", 900, false, none), "written before a reinstall, or while our clock ran ahead");
            Assert.AreEqual(CloudStep.Upload, CloudRules.Decide(true, mine, "me", 0, false, new[] { mine.ToString() }));
        }

        [Test]
        public void TheSalesOwnGoalPaysOnceAtEverySale()
        {
            foreach (var second in new[] { false, true })
            {
                var s = Fresh();
                s.State.ratingXp = Content.StarXp[Content.SellStars]; s.State.lifetimeEarned = 5e8;
                if (second) s.State.mapsRun.Add("meadow");
                foreach (var a in Sim.Achievements) s.State.achievements.Add(a.Id);
                foreach (var a in Sim.Ambitions) if (s.AmbitionDone(a)) s.ClaimAmbition(a.Id);
                s.State.goalIndex = Goals.At("sell"); int had = s.State.gems;
                Assert.IsTrue(s.SellAndMove("coral"), s.SellBlocked("coral"));
                Assert.AreEqual(had + 100, s.State.gems, second ? "a later airport" : "the first");
            }
        }

        [Test]
        public void AnOlderSaveKeepsItsPlaceInTheGuide()
        {
            Assert.AreEqual("fuel_manager", Goals.All[Goals.FromOldPlace(6)].Id);
            Assert.AreEqual("two_stars", Goals.All[Goals.FromOldPlace(7)].Id);
            Assert.AreEqual("fifty_flights", Goals.All[Goals.FromOldPlace(12)].Id);
            Assert.AreEqual(Goals.All.Count, Goals.FromOldPlace(999));
        }

        [Test]
        public void FinishedTasksArePaidWhenTheDayTurns()
        {
            var s = Fresh(); double now = 1_800_000_000; s.RealNow = () => now;
            s.Tick(0.1f);
            Assert.Greater(s.State.tasks.Count, 0);
            int owed = 0; foreach (var t in s.State.tasks) { t.progress = t.target; owed += t.gems; }
            int had = s.State.gems; now += 86400; s.Tick(0.1f);
            Assert.AreEqual(had + owed, s.State.gems);
        }

        [Test]
        public void ADispatchBegunBeforeMidnightStillPays()
        {
            var s = Fresh(); double now = 1_800_000_000; s.RealNow = () => now;
            string id = s.DispatchToday; now += 86400;
            Assert.IsTrue(s.DispatchPays(id));
            int had = s.State.gems; s.NoteGuest(id, 100);
            Assert.AreEqual(had + Sim.DispatchGems, s.State.gems);
            Assert.IsFalse(s.DispatchPays(id)); Assert.IsFalse(s.DispatchDone, "today's is still to be had");
        }

        [Test]
        public void DaysCountedAheadComeBackOnceTheClockHasStayedBack()
        {
            var s = Fresh(); double real = 1_800_000_000, now = real + 30 * 86400; s.RealNow = () => now;
            s.State.taskDay = s.Today; s.State.signInDay = s.Today;
            now = real; s.SettleClock();
            Assert.Greater(s.Today, (int)(real / 86400), "not at once");
            now += 21 * 3600; s.SettleClock();
            Assert.LessOrEqual(s.Today, (int)(now / 86400));
        }

        [Test]
        public void ANewPhoneAdoptsAndANewerSaveElsewhereIsOffered()
        {
            Assert.AreEqual(CloudStep.Upload, CloudRules.Decide(true, null, "me", 0));
            var theirs = new CloudMeta { SavedAt = 500, Stars = 4, Device = "other" };
            Assert.AreEqual(CloudStep.Adopt, CloudRules.Decide(false, theirs, "me", 0));
            Assert.AreEqual(CloudStep.Offer, CloudRules.Decide(true, theirs, "me", 100));
            Assert.AreEqual(CloudStep.Upload, CloudRules.Decide(true, theirs, "me", 500), "already seen");
            Assert.AreEqual(CloudStep.Upload, CloudRules.Decide(true, new CloudMeta { SavedAt = 900, Device = "me" }, "me", 100));
            var back = CloudMeta.Parse(theirs.ToString());
            Assert.AreEqual(4, back.Stars); Assert.AreEqual("other", back.Device); Assert.AreEqual(500, back.SavedAt);
        }
    }
}
