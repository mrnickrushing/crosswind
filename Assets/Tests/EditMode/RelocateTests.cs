using System.Linq;
using Crosswind.Core;
using NUnit.Framework;

namespace Crosswind.Tests
{
    /// <summary>The relocation perk: one piece of the airport sold comes along to the next.</summary>
    public class RelocateTests
    {
        static Sim ReadyAirport()
        {
            var st = GameState.New(); st.money = 1e9;
            var s = new Sim(st) { BuildTimeScale = 0 };
            double clock = 1_800_000_000; s.RealNow = () => clock;
            st.ratingXp = Content.StarXp[Content.SellStars];
            st.lifetimeEarned = 5e8 * s.Map.IncomeScale;
            st.firstCharter = Sim.CharterOver;
            foreach (var r in s.Offers.Where(r => r.Airline != "own").ToList()) s.Sign(r.Id);
            Assert.IsTrue(s.Hire("fuel"), s.HireBlocked("fuel"));
            for (int i = 0; i < 3; i++) Assert.IsTrue(s.PlaceAnywhere(Sim.Amenities[0].Id));
            return s;
        }

        [Test]
        public void TheOptionsAreAManagerARouteAndTheBlueprint()
        {
            var s = ReadyAirport();
            var options = s.PerkOptions();
            CollectionAssert.AreEquivalent(new[] { Sim.PerkManager, Sim.PerkRoute, Sim.PerkBlueprint }, options.Select(o => o.Kind).ToList());
            foreach (var o in options) { Assert.IsNotEmpty(o.Name); Assert.IsNotEmpty(o.Text); }
            Assert.AreEqual("fuel", options.Find(o => o.Kind == Sim.PerkManager).Arg);

            var bare = new Sim(GameState.New());
            bare.State.contracts.Clear();
            Assert.IsEmpty(bare.PerkOptions(), "nothing to take from an airport with no manager, route or terminal");
        }

        [Test]
        public void NothingComesAlongUnlessChosen()
        {
            var s = ReadyAirport();
            Assert.IsTrue(s.SellAndMove("coral"));
            Assert.AreEqual("", s.Perk);
            Assert.IsEmpty(s.State.managers);
            Assert.IsNull(s.Signature);
            Assert.IsEmpty(s.BlueprintLeft);
        }

        [Test]
        public void AManagerIsHiredFromTheFirstMinute()
        {
            var s = ReadyAirport();
            s.State.managerLevels.Add(new LevelEntry { id = "fuel", level = 3 });
            Assert.IsTrue(s.SellAndMove("coral", Sim.PerkManager, "fuel"));
            CollectionAssert.AreEqual(new[] { "fuel" }, s.State.managers);
            Assert.AreEqual(3, s.ManagerLevel("fuel"), "at the level they had");
            Assert.IsTrue(s.Automated(Service.Fuel));
            // The next sale without a choice leaves them behind.
            s.State.ratingXp = Content.StarXp[Content.SellStars]; s.State.lifetimeEarned = 5e8 * s.Map.IncomeScale;
            Assert.IsTrue(s.SellAndMove("meadow"));
            Assert.IsEmpty(s.State.managers);
            Assert.AreEqual("", s.Perk);
        }

        [Test]
        public void ASignatureRouteIgnoresTheStarsAndPaysMore()
        {
            var s = ReadyAirport();
            var route = Content.Routes[s.PerkOptions().Find(o => o.Kind == Sim.PerkRoute).Arg];
            Assert.Greater(route.Stars, 1, "one a new airport could not sign yet");
            Assert.IsTrue(s.SellAndMove("coral", Sim.PerkRoute, route.Id));
            Assert.AreEqual(route.Id, s.Signature);
            Assert.Less(s.Stars, route.Stars);
            CollectionAssert.Contains(s.Offers.Select(r => r.Id).ToList(), route.Id, "on offer from the start");
            string blocked = s.SignBlocked(route.Id);
            Assert.IsTrue(blocked == null || !blocked.Contains("star"), "the rating no longer stands in its way: " + blocked);
            Assert.AreEqual(Sim.SignaturePay, s.RoutePay(route, 0, 0) / s.RoutePay(Content.Routes["puffin_isles"], 0, 0) * (s.RelationPay("puffin") * s.PartnerPay("puffin") * s.RepPay("puffin")) / (s.RelationPay(route.Airline) * s.PartnerPay(route.Airline) * s.RepPay(route.Airline)), 1e-6);
            // Another route of the same rating still waits for its stars.
            var other = Content.Routes.Values.First(r => r.Stars == route.Stars && r.Id != route.Id && !Content.IsContractRoute(r.Id));
            StringAssert.Contains("star", s.SignBlocked(other.Id));
        }

        [Test]
        public void ABlueprintHalvesItsPiecesAndSetsThemWhereTheyStood()
        {
            var s = ReadyAirport();
            string id = Sim.Amenities[0].Id;
            var old = s.State.terminal.Select(p => (p.x, p.z, p.rot)).ToList();
            Assert.IsTrue(s.SellAndMove("coral", Sim.PerkBlueprint, ""));
            Assert.IsEmpty(s.State.terminal);
            Assert.AreEqual(3, s.BlueprintLeft.Count);
            Assert.AreEqual(3, s.BlueprintOwed(id));

            // Half price for as many as the old terminal had.
            s.State.money = 1e12;
            double half = s.AmenityCost(id);
            s.State.perk = "";
            double full = s.AmenityCost(id);
            s.State.perk = Sim.PerkBlueprint;
            Assert.AreEqual(System.Math.Floor(full * Sim.BlueprintPrice), half, 1);

            int pieces; double cost = s.BlueprintCost(out pieces);
            double money = s.State.money;
            int built = s.BuildBlueprint();
            Assert.AreEqual(pieces, built);
            Assert.Greater(built, 0);
            Assert.AreEqual(money - cost, s.State.money, 1, "the button's price is what it costs");
            foreach (var p in s.State.terminal) CollectionAssert.Contains(old, (p.x, p.z, p.rot), "where it stood");
            if (built == 3)
            {
                Assert.IsEmpty(s.BlueprintLeft);
                Assert.AreEqual(0, s.BlueprintOwed(id));
                s.State.perk = ""; double dear = s.AmenityCost(id); s.State.perk = Sim.PerkBlueprint;
                Assert.AreEqual(dear, s.AmenityCost(id), "the fourth is full price");
            }
        }
    }
}
