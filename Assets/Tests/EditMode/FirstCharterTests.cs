using System.Linq;
using Crosswind.Core;
using NUnit.Framework;

namespace Crosswind.Tests
{
    /// <summary>The first charter: offered when contracts open, planned by hand, explained, and followed by a choice.</summary>
    public class FirstCharterTests
    {
        static Sim Airport(System.Func<double> clock = null)
        {
            var st = GameState.New(); st.money = 1e7;
            var s = new Sim(st) { BuildTimeScale = 0, RealNow = clock ?? (() => 1_800_000_000) };
            s.State.ratingXp = Content.StarXp[Sim.ContractStars];
            foreach (var r in s.Offers.ToList()) s.Sign(r.Id);
            return s;
        }

        static void Play(Sim s, float seconds)
        {
            for (float t = 0; t < seconds; t += 0.25f)
            {
                foreach (var (f, j) in s.Waiting.ToList()) s.Dispatch(f.id, j.service);
                s.Tick(0.25f);
            }
        }

        [Test]
        public void ItIsOfferedWhenContractsOpenAndStaysUntilSigned()
        {
            var s = Airport();
            Assert.AreEqual(Sim.CharterNone, s.FirstCharterStage);
            s.Tick(0.25f);
            Assert.AreEqual(Sim.CharterOffered, s.FirstCharterStage);
            var b = s.FirstCharter;
            Assert.IsNotNull(b);
            Assert.IsTrue(b.first);
            Assert.AreEqual(1, b.flights);
            Assert.AreSame(b, s.State.market[0], "at the top of the market");
            Assert.IsNull(s.SignContractBlocked(b.id), "something the airport can fly today");
            Assert.LessOrEqual(Sim.GradeIndex(s.Satisfaction), b.grade, "and a standard the terminal already meets");
            s.RollMarket();
            Assert.AreSame(b, s.State.market[0], "new offers don't take it away");
            Assert.AreEqual(1, s.State.market.Count(x => x.first));
        }

        [Test]
        public void AnAirportThatKnowsContractsSkipsIt()
        {
            var s = Airport();
            s.State.contractsDone = 3;
            s.Tick(0.25f);
            Assert.AreEqual(Sim.CharterOver, s.FirstCharterStage);
            Assert.IsFalse(s.State.market.Exists(x => x.first));
        }

        [Test]
        public void YouPlanItThenItIsExplainedAndFollowedByAChoice()
        {
            double clock = 1_800_000_000;
            var s = Airport(() => clock);
            s.Tick(0.25f);
            var b = s.FirstCharter;
            Assert.IsTrue(s.SignContract(b.id));
            Assert.AreEqual(Sim.CharterSigned, s.FirstCharterStage);
            Assert.Less(b.hour, 0, "not planned for you: the stand and the hour are yours to choose");
            int hour = Sim.PartStart(b.part) + 1;
            Assert.IsTrue(s.Plan(b.id, 0, hour), s.PlanBlocked(b.id, 0, hour));
            int signed = s.State.contractsSigned;

            // Fly until it has come and gone.
            for (int i = 0; i < 3 && s.FirstCharterStage == Sim.CharterSigned; i++) Play(s, Sim.DayLength);
            Assert.AreEqual(Sim.CharterDebriefing, s.FirstCharterStage);
            var d = s.Debrief;
            Assert.IsNotNull(d);
            Assert.AreEqual(hour, d.hour); Assert.AreEqual(0, d.stand);
            Assert.Greater(d.allowed, 0); Assert.Greater(d.used, 0);
            Assert.AreEqual(d.punctual, d.used <= d.allowed);
            var why = Sim.DebriefWhy(d);
            Assert.AreEqual(3, why.Length);
            StringAssert.Contains(hour.ToString("00") + ":00", why[0] + (d.punctual ? "" : hour.ToString("00") + ":00"));
            foreach (var w in why) Assert.IsNotEmpty(w);
            Assert.AreEqual(1, s.State.record.Count, "it is in the record like any other");

            // The card waits in the save: another session on the same state still has it.
            var copy = new Sim(s.State) { BuildTimeScale = 0, RealNow = () => clock };
            Assert.IsNotNull(copy.Debrief);

            // Closing it puts two follow-ups on the table.
            Assert.IsTrue(s.CloseDebrief());
            Assert.AreEqual(Sim.CharterChoosing, s.FirstCharterStage);
            var two = s.CharterChoice;
            Assert.AreEqual(2, two.Count);
            Assert.AreNotEqual(two[0].part, two[1].part, "one in the busiest part of the day, one in the quietest");
            Assert.Greater(two[0].reward, two[1].reward * 1.5, "the peak one pays well");
            Assert.IsNull(s.CharterChoiceBlocked(0));
            Assert.IsTrue(s.TakeCharterChoice(0));
            Assert.AreEqual(Sim.CharterOver, s.FirstCharterStage);
            Assert.AreEqual(signed + 1, s.State.contractsSigned);
            Assert.IsTrue(s.State.bookings.Exists(x => x.tag == 1));
            Assert.AreEqual(0, s.CharterChoice.Count);
            s.Tick(0.25f);
            Assert.IsFalse(s.State.market.Exists(x => x.first), "and it is never offered again");
        }

        [Test]
        public void DroppingOrDecliningEndsIt()
        {
            var s = Airport();
            s.Tick(0.25f);
            var b = s.FirstCharter;
            Assert.IsTrue(s.SignContract(b.id));
            Assert.IsTrue(s.DropContract(b.id));
            Assert.AreEqual(Sim.CharterOver, s.FirstCharterStage);

            var t = Airport();
            t.State.firstCharter = Sim.CharterChoosing;      // a choice with nothing on the table (an old save)
            t.Tick(0.25f);
            Assert.AreEqual(Sim.CharterOver, t.FirstCharterStage);
        }
    }
}
