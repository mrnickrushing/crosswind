using System.Linq;
using Crosswind.Core;
using NUnit.Framework;

namespace Crosswind.Tests
{
    /// <summary>The first jet at an airport is announced once; an airport's photo keeps a note of what it shows.</summary>
    public class MomentTests
    {
        static RouteDef JetRoute() { return Content.Routes.Values.First(r => Sim.Jet(r.Class) && r.Airline != "own"); }

        [Test]
        public void TheFirstJetIsAnnouncedOnceAndOnlyForAJet()
        {
            var s = new Sim(GameState.New()) { BuildTimeScale = 0 };
            s.RealNow = () => 1_800_000_000;
            int said = 0; FlightState who = null;
            s.Moment += (kind, f) => { if (kind == Sim.MomentFirstJet) { said++; who = f; } };
            for (float t = 0; t < 400; t += 0.25f) { foreach (var (f, j) in s.Waiting.ToList()) s.Dispatch(f.id, j.service); s.Tick(0.25f); }
            Assert.Greater(s.State.flightsHandled, 0);
            Assert.AreEqual(0, said, "propeller aircraft are not jets");
            Assert.IsFalse(s.State.firstJet);

            // A jet taxiing in parks: the moment, once.
            var r = JetRoute();
            var jet = new FlightState { id = 9001, route = r.Id, phase = Phase.TaxiIn, timer = 0.1f, stand = 0 };
            s.State.flights.RemoveAll(f => f.stand == 0);
            s.State.flights.Add(jet);
            s.Tick(0.5f);
            Assert.AreEqual(1, said); Assert.AreSame(jet, who); Assert.IsTrue(s.State.firstJet);
            var again = new FlightState { id = 9002, route = r.Id, phase = Phase.TaxiIn, timer = 0.1f, stand = 1 };
            s.State.flights.Add(again);
            s.Tick(0.5f);
            Assert.AreEqual(1, said, "only the first");
        }

        [Test]
        public void AnOlderSaveThatFliesJetsHasHadItsFirst()
        {
            var st = GameState.New(); st.momentsKept = false;
            st.contracts.Add(new ContractState { route = JetRoute().Id, nextArrival = 1e9 });
            var s = new Sim(st);
            Assert.IsTrue(s.State.firstJet); Assert.IsTrue(s.State.momentsKept);

            var plain = GameState.New(); plain.momentsKept = false;
            Assert.IsFalse(new Sim(plain).State.firstJet, "one that never flew a jet still has it to come");
        }

        [Test]
        public void ThePhotosNoteGoesIntoTheHallOfFameAndANewAirportStartsClean()
        {
            var s = new Sim(GameState.New()) { BuildTimeScale = 0 };
            s.RealNow = () => 1_800_000_000;
            s.State.money = 1e12; s.State.ratingXp = Content.StarXp[Content.MaxStars];
            s.State.photo = "shot.png"; s.NotePhoto("The final departure"); s.State.firstJet = true;
            var to = Content.Maps.First(m => m.Id != s.State.map);
            s.State.wings = to.WingsToOpen + 100;
            if (s.SellBlocked(to.Id) != null) Assert.Ignore("this airport cannot be sold in a bare test: " + s.SellBlocked(to.Id));
            Assert.IsTrue(s.SellAndMove(to.Id));
            var line = s.State.legacy.Last();
            Assert.AreEqual("shot.png", line.photo); Assert.AreEqual("The final departure", line.photoNote);
            Assert.AreEqual("", s.State.photoNote); Assert.AreEqual("", s.State.photo);
            Assert.IsFalse(s.State.firstJet, "the new airport has its own first jet to come");
            Assert.IsTrue(s.State.momentsKept);
        }
    }
}
