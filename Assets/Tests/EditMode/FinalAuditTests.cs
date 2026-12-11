using System.Linq;
using Crosswind.Core;
using NUnit.Framework;

namespace Crosswind.Tests
{
    /// <summary>The rules settled by the last audit before launch (2026-12-11).</summary>
    public class FinalAuditTests
    {
        const double Now = 1_800_000_000;

        static Sim Airport(double money = 1e7)
        {
            var st = GameState.New(); st.money = money;
            var s = new Sim(st) { BuildTimeScale = 0 };
            s.RealNow = () => Now;
            return s;
        }

        static Sim ReadyToSell()
        {
            var s = Airport(1e6); var st = s.State;
            st.ratingXp = Content.StarXp[Content.SellStars];
            st.lifetimeEarned = 5e8 * s.Map.IncomeScale;
            return s;
        }

        [Test]
        public void ANewAirportOpensWithFullTanks()
        {
            var s = ReadyToSell();
            Assert.IsTrue(s.SellAndMove("coral"), s.SellBlocked("coral"));
            Assert.AreEqual(s.FuelCapacity, s.FuelStock, 1e-6);
            Assert.Greater(s.FuelStock, 0);
        }

        [Test]
        public void UndoDoesNotReachBackToTheAirportThatWasSold()
        {
            var s = ReadyToSell();
            Assert.IsTrue(s.PlaceAnywhere("seats"));
            Assert.IsTrue(s.SellAmenity(s.State.terminal[0]));
            Assert.IsNotNull(s.LastEdit);
            Assert.IsTrue(s.SellAndMove("coral"), s.SellBlocked("coral"));
            Assert.IsNull(s.LastEdit, "nothing to take back at the new airport");
            Assert.IsFalse(s.Undo());
            Assert.IsEmpty(s.State.terminal);
        }

        [Test]
        public void EveryAchievementCanBeReached()
        {
            var top = Sim.Achievements.Where(a => a.Id.StartsWith("research_")).Max(a => a.Target);
            Assert.LessOrEqual(top, Content.Research.Count, "more research asked for than there is");
        }

        [Test]
        public void TheGuideNeverStopsOnAStepTheAirportCannotDo()
        {
            var s = ReadyToSell();
            Assert.IsTrue(s.SellAndMove("coral"), s.SellBlocked("coral"));
            Assert.Less(s.Map.MaxRunway, Content.Aircraft[AircraftClass.E].RunwayLevel, "Coral Cay has no room for the Leviathan");
            s.State.goalIndex = Goals.All.FindIndex(g => g.Id == "jumbo") - 1;
            // Whatever the step before pays, claiming it must not leave the card on the jumbo.
            s.State.goalIndex++; s.SkipImpossibleGoals();
            Assert.AreEqual("sell", s.CurrentGoal.Id);
            // And a save already stuck there moves on when it loads.
            s.State.goalIndex = Goals.All.FindIndex(g => g.Id == "jumbo");
            var again = new Sim(s.State) { BuildTimeScale = 0 };
            Assert.AreEqual("sell", again.CurrentGoal.Id);
            Assert.IsFalse(again.AmbitionPossible(Sim.AmbitionById("first_jumbo")));
            Assert.AreNotEqual("first_jumbo", again.NextAmbition == null ? "" : again.NextAmbition.Id);
        }

        [Test]
        public void TheGuideAtHomeIsUntouched()
        {
            var s = Airport();
            foreach (var g in Goals.All) Assert.IsTrue(s.GoalPossible(g), g.Id);
            foreach (var a in Sim.Ambitions) Assert.IsTrue(s.AmbitionPossible(a), a.Id);
        }

        [Test]
        public void ASignatureRouteTheNextRunwayCannotTakeIsNotOffered()
        {
            var s = ReadyToSell();
            var jumbo = Content.Routes.Values.First(r => r.Class == AircraftClass.E && r.Airline != "own" && !Content.IsContractRoute(r.Id));
            s.State.contracts.Add(new ContractState { route = jumbo.Id });
            Assert.AreEqual(jumbo.Id, s.PerkOptions().Find(o => o.Kind == Sim.PerkRoute).Arg);
            Assert.IsNull(s.PerkOptions("coral").Find(o => o.Kind == Sim.PerkRoute && o.Arg == jumbo.Id));
        }

        [Test]
        public void ALoanIsRepaidBeforeASale()
        {
            var s = ReadyToSell();
            s.State.loanOwed = 5000; s.State.loanTotal = 5000;
            Assert.IsNotNull(s.SellBlocked("coral"));
            s.State.loanOwed = 0;
            Assert.IsNull(s.SellBlocked("coral"));
        }

        [Test]
        public void BuyingAndSellingAPlanterFarmsNothing()
        {
            var s = Airport(1e6); double clock = Now; s.RealNow = () => clock;
            s.State.ratingXp = Content.StarXp[3] + 50;
            s.Tick(0.1f);
            double xp = s.State.ratingXp, ev = s.State.eventProgress;
            var task = s.State.tasks.Find(t => t.kind == "upgrade"); double before = task != null ? task.progress : 0;
            for (int i = 0; i < 5; i++)
            {
                Assert.IsTrue(s.PlaceAnywhere("seats"));
                Assert.IsTrue(s.SellAmenity(s.State.terminal[s.State.terminal.Count - 1]));
            }
            Assert.AreEqual(xp, s.State.ratingXp, 1e-6, "no rating from buying and selling");
            Assert.AreEqual(ev, s.State.eventProgress, 1e-6, "nothing toward the week's event");
            if (task != null) Assert.AreEqual(before, task.progress, 1e-6);

            // Furniture that has stood more than a day is sold without that cost, and undoing a quick sale puts it all back.
            Assert.IsTrue(s.PlaceAnywhere("seats"));
            double placed = s.State.ratingXp;
            var p = s.State.terminal[s.State.terminal.Count - 1];
            Assert.IsTrue(s.SellAmenity(p)); Assert.IsTrue(s.Undo());
            Assert.AreEqual(placed, s.State.ratingXp, 1e-6);
            clock += Sim.SellCountsBack + 1;
            Assert.IsTrue(s.SellAmenity(p));
            Assert.AreEqual(placed, s.State.ratingXp, 1e-6);
        }

        [Test]
        public void TimersLeftAheadByAWrongDateComeBack()
        {
            var s = Airport(); var st = s.State;
            double ahead = Now + 30 * 86400;
            st.freeCrateAt = ahead; st.marketAt = ahead; st.shiftNextAt = ahead; st.awaySettledTo = ahead; st.boostUntil = ahead; st.specialismAt = ahead;
            st.builds.Add(new BuildJob { facility = "fuel", doneAt = ahead, total = 300 });
            st.research = new ResearchJob { id = Content.Research[0].Id, doneAt = ahead };
            Assert.Greater(s.SettleClock(), 0);
            Assert.LessOrEqual(st.freeCrateAt, Now + Sim.FreeCrateHours * 3600);
            Assert.LessOrEqual(st.marketAt, Now + Sim.MarketSeconds);
            Assert.LessOrEqual(st.shiftNextAt, Now + Sim.ShiftGap);
            Assert.LessOrEqual(st.awaySettledTo, Now);
            Assert.LessOrEqual(st.boostUntil, Now + 4 * 3600);
            Assert.LessOrEqual(st.builds[0].doneAt, Now + 300);
            Assert.LessOrEqual(st.research.doneAt, Now + Content.Research[0].Seconds);
            Assert.AreEqual(0, s.SettleClock(), "and timers that are right are left alone");
        }

        [Test]
        public void StreakGemsLeftUncollectedRollIntoTheNextReport()
        {
            var was = new DayReport { day = 5, streak = Sim.StreakEvery };
            var s = Airport();
            Assert.AreEqual(Sim.StreakGems, s.ReportGems(was));
            var next = new DayReport { day = 6, streak = Sim.StreakEvery + 1, gemsCarried = s.ReportGems(was) };
            Assert.AreEqual(Sim.StreakGems, s.ReportGems(next), "the gems owed are still paid a day later");
        }

        [Test]
        public void AReceiptStampedBeforeAFastClockedAttemptIsRecordedNotLost()
        {
            var s = Airport(); double clock = Now; s.RealNow = () => clock;
            string product = "crosswind.gems.small";
            // The phone's clock is ten minutes fast. The store's list was read (empty) as the attempt began.
            string attempt = s.BeginPurchase(product, new StoreReceipt[0]);
            Assert.IsNotNull(attempt);
            s.EndAttempt(attempt);      // the app gave up waiting
            int gems = s.State.gems;
            var late = new[] { new StoreReceipt(product, "T-1", Now - 600) };
            Assert.IsEmpty(s.ReconcilePurchases(late), "never paid on a guess");
            Assert.AreEqual(gems, s.State.gems);
            Assert.IsTrue(s.PurchaseUnplaced, "but written in the purchase record, with its reference");
        }
    }
}
