using System.Linq;
using Crosswind.Core;
using NUnit.Framework;

namespace Crosswind.Tests
{
    /// <summary>The dispatcher: orders held while a crew is busy, orders given ahead, and its short list.</summary>
    public class DispatcherTests
    {
        static Sim Airport()
        {
            var st = GameState.New(); st.money = 1e6;
            return new Sim(st) { BuildTimeScale = 0, RealNow = () => 1_800_000_000 };
        }

        /// <summary>Runs until a flight has a job waiting for a crew, tapping nothing.</summary>
        static FlightState UntilWaiting(Sim s, System.Func<FlightState, bool> which = null)
        {
            for (int i = 0; i < 4000; i++)
            {
                var w = s.Waiting.Select(x => x.flight).FirstOrDefault(f => which == null || which(f));
                if (w != null) return w;
                s.Tick(0.25f);
            }
            Assert.Fail("no flight came to want a crew");
            return null;
        }

        static void Play(Sim s, float seconds, bool tap)
        {
            for (float t = 0; t < seconds; t += 0.25f)
            {
                if (tap) foreach (var (f, j) in s.Waiting.ToList()) s.Dispatch(f.id, j.service);
                s.Tick(0.25f);
            }
        }

        [Test]
        public void TheFirstTurnaroundIsByHand()
        {
            var s = Airport();
            Assert.IsFalse(s.DispatcherOpen);
            var f = UntilWaiting(s);
            var job = s.Waiting.First(x => x.flight == f).job.service;
            Assert.IsNotNull(s.OrderBlocked(f.id, job));
            Assert.IsFalse(s.Order(f.id, job), "no orders before there is a dispatcher");
            Play(s, 400, tap: true);
            Assert.Greater(s.State.flightsHandled, 0);
            Assert.IsTrue(s.DispatcherOpen, "on duty after the first aircraft is away");
        }

        [Test]
        public void ABusyCrewsJobIsHeldAndSentWhenTheCrewIsFree()
        {
            var s = Airport();
            s.State.flightsHandled = 1;
            s.State.ratingXp = Content.StarXp[2];
            Assert.IsTrue(s.Upgrade("stands")); Assert.IsTrue(s.Upgrade("stands"));
            foreach (var r in s.Offers.ToList()) s.Sign(r.Id);
            // Nobody taps until two aircraft stand waiting for the same crew; then the first is sent.
            FlightState first = null, second = null; Service job = Service.Fuel;
            for (int i = 0; i < 20000 && second == null; i++)
            {
                s.Tick(0.25f);
                var same = s.Waiting.GroupBy(x => x.job.service).FirstOrDefault(g => g.Select(x => x.flight).Distinct().Count() >= 2 && s.Crews(g.Key) == 1);
                if (same == null) continue;
                job = same.Key; first = same.First().flight; second = same.Select(x => x.flight).First(f => f != first);
            }
            Assert.IsNotNull(second, "two aircraft came to want the same crew: stands " + s.StandCount + ", fuel crews " + s.Crews(Service.Fuel) + ", flights " + string.Join(",", s.State.flights.Select(f => f.phase + "@" + f.stand)) + ", waiting " + s.Waiting.Count());
            Assert.IsTrue(s.Dispatch(first.id, job));
            Assert.IsFalse(s.Ordered(first, job), "a free crew just goes");
            Assert.IsFalse(s.CrewFree(job));
            Assert.IsTrue(s.Dispatch(second.id, job), "the dispatcher takes the order");
            Assert.IsTrue(s.Ordered(second, job));
            Assert.AreEqual(1, s.OrdersHeld);
            Assert.IsFalse(s.Waiting.Any(x => x.flight == second && x.job.service == job), "it no longer waits for a tap");
            Assert.IsFalse(second.jobs.First(j => j.service == job).dispatched, "the crew is still busy");
            for (int i = 0; i < 2000 && !second.jobs.First(j => j.service == job).dispatched; i++) s.Tick(0.25f);
            Assert.IsTrue(second.jobs.First(j => j.service == job).dispatched, "sent the moment the crew came free, with no tap");
            Assert.AreEqual(0, s.OrdersHeld, "and the order is off the list");
        }

        [Test]
        public void AnOrderCanBeGivenBeforeTheAircraftParks()
        {
            var s = Airport();
            s.State.flightsHandled = 1;
            FlightState f = null;
            for (int i = 0; i < 4000 && f == null; i++) { s.Tick(0.25f); f = s.State.flights.FirstOrDefault(x => x.phase < Phase.Service); }
            Assert.IsNotNull(f);
            var next = s.NextJob(f);
            Assert.IsNotNull(next, "it will want something once it is parked");
            Assert.Greater(s.TimeLeft(f), 0);
            Assert.IsTrue(s.Order(f.id, next.Value));
            Assert.IsFalse(s.Order(f.id, next.Value), "once");
            for (int i = 0; i < 4000 && f.phase < Phase.Service; i++) s.Tick(0.25f);
            for (int i = 0; i < 40; i++) s.Tick(0.25f);
            var job = f.jobs.FirstOrDefault(j => j.service == next.Value);
            Assert.IsNotNull(job);
            Assert.IsTrue(job.dispatched || job.done, "the crew went without a tap");
            Assert.IsFalse(s.Ordered(f, next.Value));
        }

        [Test]
        public void TheListIsShort()
        {
            var s = Airport();
            s.State.flightsHandled = 1;
            int given = 0;
            for (int i = 0; i < 20000 && given <= s.DispatcherSlots; i++)
            {
                s.Tick(0.25f);
                foreach (var f in s.State.flights.ToList())
                {
                    var next = s.NextJob(f);
                    if (next == null) continue;
                    if (s.OrdersHeld >= s.DispatcherSlots)
                    {
                        Assert.IsNotNull(s.OrderBlocked(f.id, next.Value));
                        Assert.IsFalse(s.Order(f.id, next.Value), "a full list takes no more");
                        given = s.DispatcherSlots + 1;
                        break;
                    }
                    if (s.Order(f.id, next.Value)) given++;
                }
                Assert.LessOrEqual(s.OrdersHeld, s.DispatcherSlots);
            }
            Assert.Greater(given, s.DispatcherSlots, "the list filled");
            // An order can be taken back.
            var held = s.State.flights.First(f => f.orders != 0);
            var svc = System.Enum.GetValues(typeof(Service)).Cast<Service>().First(x => s.Ordered(held, x));
            int before = s.OrdersHeld;
            Assert.IsTrue(s.CancelOrder(held.id, svc));
            Assert.AreEqual(before - 1, s.OrdersHeld);
        }

        [Test]
        public void ADistractedPlayerKeepsMoving()
        {
            // Looking in only every 45 seconds: with the dispatcher's orders the airport handles more than without.
            int Run(bool dispatcher)
            {
                var s = Airport();
                s.State.ratingXp = Content.StarXp[2];
                foreach (var id in new[] { "stands", "baggage", "fuel" }) if (Content.Facilities.ContainsKey(id)) s.Upgrade(id);
                foreach (var r in s.Offers.ToList()) s.Sign(r.Id);
                for (float t = 0; t < 15 * 60; t += 0.25f)
                {
                    if ((int)(t * 4) % 180 == 0)
                    {
                        foreach (var (f, j) in s.Waiting.ToList()) if (dispatcher || s.CrewFree(j.service)) s.Dispatch(f.id, j.service);
                        // With a dispatcher: everything the aircraft here will want next, as far as the list goes.
                        if (dispatcher) foreach (var f in s.State.flights.OrderByDescending(x => (int)x.phase).ToList()) foreach (var n in s.Upcoming(f)) s.Order(f.id, n);
                    }
                    s.Tick(0.25f);
                }
                TestContext.WriteLine((dispatcher ? "with" : "without") + ": " + s.State.flightsHandled + " flights, " + s.State.contracts.Count + " routes, orders " + s.State.ordersGiven);
                return s.State.flightsHandled;
            }
            int with = Run(true), without = Run(false);
            TestContext.WriteLine("flights in 15 minutes, a look every 45 s: " + with + " with the dispatcher, " + without + " without");
            Assert.Greater(with, without);
        }
    }
}
