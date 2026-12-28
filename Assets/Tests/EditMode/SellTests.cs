using System.Linq;
using System.Reflection;
using Crosswind.Core;
using NUnit.Framework;

namespace Crosswind.Tests
{
    /// <summary>Selling up: the airport left behind takes all of its own state with it, the player's stays.</summary>
    public class SellTests
    {
        static Sim ReadyAirport()
        {
            var st = GameState.New(); st.money = 1e6;
            var s = new Sim(st) { BuildTimeScale = 0 };
            double clock = 1_800_000_000; s.RealNow = () => clock;
            st.ratingXp = Content.StarXp[Content.SellStars];
            st.lifetimeEarned = 5e8 * s.Map.IncomeScale;
            st.flightsHandled = 4321;
            return s;
        }

        [Test]
        public void EverySaveFieldBelongsToTheAirportOrThePlayer()
        {
            var all = typeof(GameState).GetFields(BindingFlags.Public | BindingFlags.Instance).Select(f => f.Name).ToList();
            var airport = Sim.AirportFields; var career = Sim.CareerFields;
            Assert.IsEmpty(airport.Intersect(career), "a field in both lists");
            Assert.IsEmpty(all.Except(airport).Except(career), "put each new GameState field in Sim.AirportFields or Sim.CareerFields");
            Assert.IsEmpty(airport.Concat(career).Except(all), "a listed field that GameState no longer has");
        }

        [Test]
        public void ARunwayClosureAndOldBooksDoNotFollowYouToTheNextAirport()
        {
            var s = ReadyAirport(); var st = s.State;
            // Day 101 at the old airport: the runway worn to 30% and shut for resurfacing most of a day, fuel and a loan on
            // the books, a day being counted, and a charter marked airborne.
            st.time = 100 * 86400 + 3600;
            st.runwayWear = 0.7f; st.runwayClosedUntil = st.time + 72000;
            st.fuelStock = 12345; st.loanOwed = 9000; st.loanTotal = 10000;
            st.dayIndex = 100; st.dayFlights = 40; st.dayOnTime = 35; st.dayIncome = 1e5;
            st.bookings.Add(new Booking { id = 7, airline = "zip", flights = 3, airborne = true });
            st.wings = 3; st.gems = 55; st.daysAtA = 12;
            Assert.IsTrue(s.RunwayClosed);

            Assert.IsNotNull(s.SellBlocked("coral"), "a loan is repaid before the sale");
            Assert.IsFalse(s.SellAndMove("coral"));
            st.loanOwed = 0;
            Assert.IsTrue(s.SellAndMove("coral"), s.SellBlocked("coral"));
            Assert.IsFalse(s.RunwayClosed, "the new airport's runway is open");
            Assert.AreEqual(1f, s.RunwayCondition, 1e-6, "and fresh");
            Assert.IsEmpty(st.bookings, "no charter stays airborne with no aircraft in flight");
            Assert.AreEqual(0, st.loanOwed); Assert.AreEqual(-1, st.dayIndex); Assert.AreEqual(0, st.dayFlights);
            Assert.AreEqual(s.FuelCapacity, st.fuelStock, 1e-6, "the new airport opens with full tanks");
            Assert.Greater(st.wings, 3, "the sale's Wings are kept");
            Assert.GreaterOrEqual(st.gems, 55); Assert.AreEqual(12, st.daysAtA, "a lifetime count stays");

            // The first minutes at the new airport file no report for the old one, and it survives a reload.
            for (int i = 0; i < 240; i++) s.Tick(0.25f);
            Assert.IsEmpty(st.ledger, "no day-101 books filed at the new airport");
            Assert.IsTrue(st.report == null || st.report.day < 2, "no day-101 report");
            var again = new Sim(st) { BuildTimeScale = 0 }; again.RealNow = s.RealNow;
            for (int i = 0; i < 40; i++) again.Tick(0.25f);
            Assert.IsFalse(again.RunwayClosed);
            Assert.IsEmpty(again.State.bookings);
        }

        [Test]
        public void ARunOfOnTimeDeparturesStaysAtTheAirportItWasMadeAt()
        {
            var s = ReadyAirport(); var st = s.State;
            st.coopWeek = s.Week; st.coopStreak = 9; st.coopBestStreak = 9;
            Assert.IsTrue(s.SellAndMove("coral"), s.SellBlocked("coral"));
            Assert.AreEqual(0, s.CoopStreak, "the next airport starts its own run");
            Assert.AreEqual(9, s.CoopMyBest, "the week's best run is kept");
        }
    }
}
