using System.Linq;
using NUnit.Framework;
using Crosswind.Core;

namespace Crosswind.Tests
{
    /// <summary>The team's calls and quips, the tower's forecast and today's dispatch.</summary>
    public class CallsTests
    {
        static double _now;
        static Sim Fresh()
        {
            _now = 1_800_000_000;
            return new Sim(GameState.New()) { BuildTimeScale = 0, RealNow = () => _now };
        }

        static void Hire(Sim s, string id, int copies = 1)
        {
            s.State.crew.Add(new LevelEntry { id = id, level = copies });
            Assert.IsTrue(s.ToggleDuty(id));
        }

        [Test]
        public void EveryoneHasACallAndSomethingToSay()
        {
            foreach (var d in Sim.Crew)
            {
                Assert.IsFalse(string.IsNullOrEmpty(d.Call), d.Id);
                Assert.IsFalse(string.IsNullOrEmpty(d.Says), d.Id);
                if (d.Kind == CallKind.Surge) Assert.Greater(d.Surge, 0, d.Id);
            }
            Assert.AreEqual(Sim.Crew.Count, Sim.Crew.Select(d => d.Call).Distinct().Count());
            foreach (var q in Sim.Quips) foreach (var l in q.Value) Assert.NotNull(Sim.CrewById(l.Key), q.Key + ": " + l.Key);
        }

        [Test]
        public void ASurgeCountsTheirEffectSeveralTimesThenTheyRest()
        {
            var s = Fresh();
            Assert.AreEqual("Put them on duty first", s.CallBlocked("dot"));
            Hire(s, "dot");
            float before = s.Fx(Effect.TaxiSpeed);
            Assert.IsTrue(s.Call("dot"));
            Assert.AreEqual(before * 3, s.Fx(Effect.TaxiSpeed), 1e-4);
            Assert.IsFalse(s.Call("dot"), "resting");
            s.State.time += Sim.CallSeconds + 1;
            Assert.AreEqual(before, s.Fx(Effect.TaxiSpeed), 1e-4, "the surge ends");
            Assert.AreEqual("Resting", s.CallBlocked("dot"));
            _now += Sim.CallRest[0] * 60 + 1;
            Assert.IsNull(s.CallBlocked("dot"));
            // Selling up starts the airport's clock again: an old surge must not run for ever, nor come back later.
            s.State.time = 600; s.Call("dot"); double until = s.State.calls[0].until;
            s.State.time = 0; Assert.IsFalse(s.Calling("dot"));
            s.State.time = until - 1; Assert.IsTrue(s.Calling("dot"));
            s.State.time = until - Sim.CallSeconds - 1; Assert.IsFalse(s.Calling("dot"));
            // A clock that was ahead for a while doesn't leave them resting for days.
            s.State.calls[0].readyAt = _now + 30 * 86400;
            Assert.Greater(s.SettleClock(), 0);
            Assert.LessOrEqual(s.CallReadyIn("dot"), Sim.CallRest[0] * 60);
        }

        [Test]
        public void TheMetOfficerFindsABreakAndTheFixerBringsInMoney()
        {
            var s = Fresh();
            Hire(s, "sam"); Hire(s, "zara");
            Assert.AreEqual("The sky is already clear", s.CallBlocked("sam"));
            s.State.weather = (int)Weather.Storm; s.State.weatherUntil = s.State.time + 50;
            Assert.IsTrue(s.Call("sam"));
            Assert.AreEqual(Weather.Clear, s.Weather);
            Assert.AreEqual(s.State.time + Sim.ClearSkySeconds, s.State.weatherUntil, 1e-6);
            // Nothing runs on its own at a new airport, so there is nothing for the Fixer to bring in.
            Assert.NotNull(s.CallBlocked("zara"));
        }

        [Test]
        public void TheTowerSeesTheNextWeatherComing()
        {
            var s = Fresh();
            Assert.IsFalse(s.ForecastKnown);
            s.State.time = 1000; s.State.weatherUntil = 0;
            s.Tick(0.1f);
            Assert.GreaterOrEqual(s.State.weatherNext, 0, "rolled ahead");
            Assert.IsFalse(s.ForecastKnown, "not from a small tower");
            Hire(s, "sam");
            Assert.IsTrue(s.ForecastKnown, "the Met Officer knows");
            for (int i = 0; i < 12; i++)
            {
                var said = s.ForecastWeather;
                s.State.time = s.State.weatherUntil + 0.01; s.Tick(0.01f);
                Assert.AreEqual(said, s.Weather, "the forecast comes true");
            }
        }

        [Test]
        public void TodaysDispatchIsTheSameForEveryoneAndPaysOnceADay()
        {
            var s = Fresh();
            string id = s.DispatchToday;
            Assert.IsTrue(Sim.IsDispatch(id)); Assert.IsFalse(Sim.IsDispatch("bowser")); Assert.IsFalse(Sim.IsDispatch("day")); Assert.IsFalse(Sim.IsDispatch("dayx1"));
            var a = Sim.GuestById(id); var b = Sim.GuestById(id);
            Assert.AreEqual(a.Map, b.Map); CollectionAssert.AreEqual(a.Wave, b.Wave); Assert.AreEqual(a.Seed, b.Seed);
            Assert.AreEqual(Sim.Guests["bowser"], Sim.GuestById("bowser"));
            Assert.IsNull(Sim.GuestById("nonsense"));
            // Every kind of day builds an airport the shift can run at.
            for (int day = 20000; day < 20040; day++)
            {
                var st = Sim.GuestState("day" + day);
                var g = new Sim(st) { BuildTimeScale = 0, RealNow = () => _now };
                Assert.IsTrue(g.Guest); Assert.NotNull(g.GuestScenario);
                if (g.GuestScenario.Weather == Weather.Snow) Assert.Greater(g.Level("deice"), 0, "snow needs a de-icer");
                g.StartShift();
                for (int i = 0; i < 400 && g.GuestOutcome() == null; i++) g.Tick(0.5f);
                Assert.NotNull(g.GuestOutcome(), "day " + day + " ends");
            }
            int gems = s.State.gems;
            Assert.IsFalse(s.NoteGuest(id, 0)); Assert.AreEqual(gems, s.State.gems, "nothing for a shift where nothing got away");
            Assert.IsTrue(s.NoteGuest(id, 3000));
            Assert.AreEqual(gems + Sim.DispatchGems, s.State.gems);
            Assert.IsFalse(s.NoteGuest(id, 2000)); Assert.IsTrue(s.NoteGuest(id, 4000));
            Assert.AreEqual(gems + Sim.DispatchGems, s.State.gems, "once a day");
            Assert.AreEqual(4000, s.DispatchBest);
            Assert.IsFalse(s.NoteGuest("day1", 9000), "not another day's");
            _now += 86400;
            Assert.IsFalse(s.DispatchDone); Assert.AreEqual(0, s.DispatchBest);
        }
    }
}
