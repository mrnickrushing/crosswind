using System.Linq;
using Crosswind.Core;
using NUnit.Framework;

namespace Crosswind.Tests
{
    public class AirlineTests
    {
        static Sim Fresh() { var s = new Sim(GameState.New()); s.RealNow = () => 1_800_000_000; s.BuildTimeScale = 0; return s; }

        [Test]
        public void OnTimeFlightsPleaseAnAirlineAndItPaysMore()
        {
            var s = Fresh();
            s.State.money = 1e6; s.Hire("fuel");
            Assert.AreEqual(50f, s.Relation("puffin"));
            Assert.AreEqual(1.0, s.RelationPay("puffin"), 1e-6);
            for (int i = 0; i < 4800; i++) s.Tick(0.25f);
            Assert.Greater(s.Relation("puffin"), 50f);
            Assert.Greater(s.RelationPay("puffin"), 1.0);
            Assert.LessOrEqual(s.Relation("puffin"), 100f);
        }

        [Test]
        public void NeglectMakesAnAirlineCancelARoute()
        {
            var s = Fresh();
            s.State.money = 1e6;
            s.Sign("puffin_coast");
            RouteDef lost = null;
            s.RouteLost += r => lost = r;
            // Serve every flight, but only after leaving it standing for two minutes.
            for (int i = 0; i < 40000 && lost == null; i++)
            {
                foreach (var (f, j) in s.Waiting.ToList()) if (s.State.time - f.parkedAt > 120) s.Dispatch(f.id, j.service);
                s.Tick(0.25f);
            }
            Assert.IsNotNull(lost, "they walked");
            Assert.AreEqual("puffin", lost.Airline);
            Assert.AreEqual(1, s.State.contracts.Count, "but the last route is never lost");
            Assert.Less(s.RelationPay("puffin"), 1.0);
        }

        [Test]
        public void TermsTradeFlightsForPay()
        {
            Assert.Greater(Sim.TermsFlights(1), 1f); Assert.Less(Sim.TermsPatience(1), 1f);
            Assert.Less(Sim.TermsFlights(2), 1f); Assert.Greater(Sim.TermsPay(2), 1f);
            int Flights(int terms)
            {
                var s = Fresh();
                s.State.money = 1e9; s.Hire("fuel");
                for (int i = 0; i < 4; i++) { s.Upgrade("stands"); s.Upgrade("fuel"); s.Upgrade("fuel"); }
                Assert.IsTrue(s.SetTerms("puffin_isles", terms));
                for (int i = 0; i < 7200; i++) s.Tick(0.25f);
                return s.State.flightsHandled;
            }
            Assert.Greater(Flights(1), Flights(0));
            Assert.Greater(Flights(0), Flights(2));
        }

        [Test]
        public void NewTermsNeverMoveAFlightAlreadyOnItsWay()
        {
            var s = Fresh();
            s.State.money = 1e6;
            FlightState f = null;
            for (int i = 0; i < 4000 && f == null; i++) { s.Tick(0.25f); f = s.State.flights.FirstOrDefault(x => x.route == "puffin_isles" && x.phase == Phase.Service); }
            Assert.IsNotNull(f, "a flight on the ground");
            float left = s.TimeLeft(f);
            Assert.IsTrue(s.SetTerms("puffin_isles", 2));
            Assert.AreEqual(left, s.TimeLeft(f), 1e-4, "its deadline stays as it was sent in");
            Assert.AreEqual(0, s.FlightTerms(f), "and so does its fare");
            Assert.IsTrue(s.SetTerms("puffin_isles", 0));
            Assert.IsTrue(s.SetTerms("puffin_isles", 1));
            FlightState next = null;
            for (int i = 0; i < 8000 && next == null; i++) { s.Tick(0.25f); next = s.State.flights.FirstOrDefault(x => x.route == "puffin_isles" && x.id > f.id); }
            Assert.IsNotNull(next);
            Assert.AreEqual(1, s.FlightTerms(next), "the next flight flies the new terms");
        }

        [Test]
        public void YourOwnAircraftFlyYourRouteAndPayMore()
        {
            var s = Fresh();
            s.State.money = 1e9;
            StringAssert.Contains("4-star", s.BuyAircraftBlocked(AircraftClass.A));
            s.State.ratingXp = Content.StarXp[4];
            s.Hire("fuel");
            double cost = s.AircraftCost(AircraftClass.A);
            Assert.IsTrue(s.BuyAircraft(AircraftClass.A));
            Assert.AreEqual(1, s.Owned(AircraftClass.A));
            Assert.IsTrue(s.Signed("own_a"));
            Assert.Greater(s.AircraftCost(AircraftClass.A), cost);
            StringAssert.Contains("Runway", s.BuyAircraftBlocked(AircraftClass.C));
            Assert.IsFalse(s.Offers.Any(r => r.Airline == "own"), "never offered as a contract");
            double paid = 0; s.FlightPaid += (f, m, ok) => { if (f.route == "own_a" && ok) paid = m; };
            for (int i = 0; i < 4800 && paid == 0; i++) s.Tick(0.25f);
            Assert.AreEqual(s.FlightValue(Content.Routes["own_a"]) * Sim.OwnPay, paid, paid * 0.01);
            s.SetLivery(8); Assert.AreEqual(2, s.State.livery);
        }

        [Test]
        public void MeetingADealMakesYouAPartnerAndPaysABonus()
        {
            var s = Fresh();
            s.State.money = 1e6; s.Hire("fuel");
            Assert.AreEqual(0, s.Partner("puffin"));
            Assert.AreEqual(20, s.DealFlights("puffin"));
            Assert.AreEqual(17, s.DealNeeds("puffin"));
            string who = null; bool met = false; double bonus = 0;
            s.DealDone += (a, ok, b) => { who = a; met = ok; bonus = b; };
            double payBefore = s.PartnerPay("puffin");
            for (int i = 0; i < 40000 && who == null; i++) s.Tick(0.25f);
            Assert.AreEqual("puffin", who);
            Assert.IsTrue(met, "a managed fuel depot turns them all on time");
            Assert.Greater(bonus, 0);
            Assert.AreEqual(1, s.Partner("puffin"));
            Assert.Greater(s.PartnerPay("puffin"), payBefore);
            Assert.AreEqual(0, s.Deal("puffin").flights, "the next deal starts from nothing");
            Assert.AreEqual(30, s.DealFlights("puffin"), "and runs longer");
        }

        [Test]
        public void MissingADealCostsGoodwillAndNoLevel()
        {
            var s = Fresh();
            s.State.money = 1e6;
            string who = null; bool met = true;
            s.DealDone += (a, ok, b) => { who = a; met = ok; };
            // Every flight is left standing a minute before anyone sends the fuel.
            for (int i = 0; i < 80000 && who == null; i++)
            {
                foreach (var (f, j) in s.Waiting.ToList()) if (s.State.time - f.parkedAt > 60) s.Dispatch(f.id, j.service);
                s.Tick(0.25f);
            }
            Assert.AreEqual("puffin", who);
            Assert.IsFalse(met);
            Assert.AreEqual(0, s.Partner("puffin"));
        }

        [Test]
        public void ADealPastSavingSaysSo()
        {
            var s = Fresh();
            var d = s.Deal("puffin");
            d.flights = 10; d.onTime = 6;       // 10 left, 17 needed: 16 at best
            Assert.IsFalse(s.DealAlive("puffin"));
            d.onTime = 7;
            Assert.IsTrue(s.DealAlive("puffin"));
        }
    }
}
