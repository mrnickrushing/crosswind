using System.Linq;
using Crosswind.Core;
using NUnit.Framework;

namespace Crosswind.Tests
{
    /// <summary>The challenge shift: a fixed airport played for a score.</summary>
    public class GuestTests
    {
        static Sim Open(string id) { return new Sim(Sim.GuestState(id)) { BuildTimeScale = 0, RealNow = () => 1_800_000_000 }; }

        /// <summary>Plays with every job sent or queued at each look.</summary>
        static GuestResult Play(Sim s, float look, bool queue = true)
        {
            Assert.IsTrue(s.StartShift(), s.ShiftBlocked());
            float since = look;
            for (float t = 0; t < 400 && s.ShiftOn; t += 0.25f)
            {
                since += 0.25f;
                if (since >= look)
                {
                    since = 0;
                    foreach (var (f, j) in s.Waiting.ToList()) s.Dispatch(f.id, j.service);
                    if (queue) foreach (var f in s.State.flights.ToList()) { var n = s.NextJob(f); if (n != null) s.Order(f.id, n.Value); }
                }
                s.Tick(0.25f);
            }
            return s.GuestOutcome();
        }

        [Test]
        public void EveryChallengeCanBeClearedByAQuickHandAndPunishesASlowOne()
        {
            foreach (var id in Sim.GuestOrder)
            {
                var qs = Open(id); var quick = Play(qs, 0.25f); float lastSpare = qs.Shift.spare;
                var slow = Play(Open(id), 12f, false);
                TestContext.Progress.WriteLine(id + ": quick " + quick.OnTime + "/" + quick.Away + "/" + quick.Of + " score " + quick.Score + " waited " + quick.Waited.ToString("0.0") + " | slow " + slow.OnTime + "/" + slow.Away + "/" + slow.Of + " score " + slow.Score + " | " + slow.Why + " | spare " + lastSpare.ToString("0"));
                Assert.AreEqual(quick.Of, quick.Away, id + ": a quick hand gets them all away");
                Assert.AreEqual(quick.Of, quick.OnTime, id + ": all on time");
                Assert.GreaterOrEqual(lastSpare, 3f, id + ": with a few seconds in hand");
                Assert.Less(slow.Away, slow.Of, id + ": a slow hand runs out of clock");
                Assert.Less(slow.Score, quick.Score, id);
                StringAssert.Contains("waited", slow.Why, id + ": the slow hand is told what waited");
            }
        }

        [Test]
        public void TheSameChallengeIsTheSameEveryTime()
        {
            var a = Play(Open("bowser"), 2f); var b = Play(Open("bowser"), 2f);
            Assert.AreEqual(a.Score, b.Score);
            Assert.AreEqual(a.Why, b.Why);
        }

        [Test]
        public void NothingElseHappensAtAChallengeAirport()
        {
            var s = Open("whiteout");
            Assert.IsTrue(s.Guest);
            Assert.AreEqual(Weather.Snow, s.Weather);
            for (int i = 0; i < 2400; i++) s.Tick(0.5f);
            Assert.AreEqual(0, s.State.flights.Count, "no flights but the wave");
            Assert.AreEqual(Weather.Snow, s.Weather);
            Assert.IsNull(s.State.incident == null || string.IsNullOrEmpty(s.State.incident.id) ? null : s.State.incident.id);
            Assert.AreEqual(Sim.ShiftOffered, s.Shift.stage, "it waits to be started");
            Assert.IsNull(s.GuestOutcome());
        }

        [Test]
        public void TheBestScoreIsKeptInThePlayersOwnSave()
        {
            var home = new Sim(GameState.New());
            Assert.AreEqual(0, home.GuestBest("bowser"));
            Assert.IsTrue(home.NoteGuest("bowser", 4100));
            Assert.IsFalse(home.NoteGuest("bowser", 3000));
            Assert.IsTrue(home.NoteGuest("bowser", 5240));
            Assert.AreEqual(5240, home.GuestBest("bowser"));
            Assert.AreEqual(3, home.State.guestPlays);
            Assert.IsFalse(home.NoteGuest("nonsense", 9999));
            Assert.IsFalse(home.Guest);
        }

        [Test]
        public void ALinkNamesAChallenge()
        {
            Assert.AreEqual("whiteout", Sim.GuestFromLink(Sim.GuestLink("whiteout")));
            Assert.AreEqual("stands", Sim.GuestFromLink("https://example.com/shift/stands?from=share"));
            Assert.IsNull(Sim.GuestFromLink("crosswind://shift/nothing"));
            Assert.IsNull(Sim.GuestFromLink("crosswind://friends/ABC123"));
            Assert.IsNull(Sim.GuestFromLink(null));
            Assert.AreEqual("I got 5 of 6 flights away on time in One bowser. Beat my shift.", Sim.GuestBrag(new GuestResult { Id = "bowser", OnTime = 5, Of = 6 }));
            Assert.Contains(Sim.GuestOfWeek(2971), Sim.GuestOrder);
            Assert.AreNotEqual(Sim.GuestOfWeek(2971), Sim.GuestOfWeek(2972));
        }

        [Test]
        public void ALinkCanCarryTheScoreToBeat()
        {
            Assert.AreEqual("bowser", Sim.GuestFromLink("crosswind://shift/bowser?s=5240"));
            Assert.AreEqual(5240, Sim.GuestTargetFromLink("crosswind://shift/bowser?s=5240"));
            Assert.AreEqual(5240, Sim.GuestTargetFromLink("https://example.test/shift/bowser?x=1&s=5240"));
            Assert.AreEqual(0, Sim.GuestTargetFromLink("crosswind://shift/bowser"));
            Assert.AreEqual(0, Sim.GuestTargetFromLink("crosswind://shift/bowser?s=-4"));
            Assert.AreEqual(0, Sim.GuestTargetFromLink("crosswind://shift/bowser?s=999999999"));
            Assert.AreEqual(0, Sim.GuestTargetFromLink("crosswind://shift/bowser?s=12abc"));
        }
    }
}
