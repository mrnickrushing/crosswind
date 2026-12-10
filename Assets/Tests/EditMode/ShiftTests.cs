using System.Linq;
using Crosswind.Core;
using NUnit.Framework;

namespace Crosswind.Tests
{
    /// <summary>Shifts: a wave of aircraft against a clock, flown by hand.</summary>
    public class ShiftTests
    {
        double _clock;

        /// <summary>A running airport of a given size, with every manager hired (so only a shift's aircraft wait for the player).</summary>
        Sim Airport(int stands = 3, bool managers = true, string map = "meadow")
        {
            _clock = 1_800_000_000;
            var st = GameState.New(); st.money = 1e12; st.map = map;
            var s = new Sim(st) { BuildTimeScale = 0, RealNow = () => _clock };
            s.State.ratingXp = Content.StarXp[7];
            s.State.firstCharter = Sim.CharterOver;
            for (int i = 1; i < stands; i++) s.Upgrade("stands");
            for (int i = 0; i < 6; i++) s.Upgrade("runway");
            // A terminal that keeps up with the aircraft, so a shift is judged on the ground crews.
            for (int i = 0; i < 8; i++) { s.Upgrade("checkin"); s.Upgrade("security"); s.Upgrade("gates"); }
            foreach (var id in new[] { "tower", "tower", "baggage", "catering", "cleaning", "pushback", "cargo" }) Assert.IsTrue(s.Upgrade(id), id + ": " + s.UpgradeBlocked(id));
            foreach (var r in s.Offers.Where(r => r.Airline != "own").ToList()) s.Sign(r.Id);
            if (managers) foreach (var d in Content.Departments) s.Hire(d);
            s.State.flightsHandled = Sim.ShiftFlights;
            return s;
        }

        /// <summary>Plays with every waiting job sent at once (a look every <paramref name="look"/> seconds).</summary>
        void Play(Sim s, float seconds, float look = 0.25f, bool hands = true)
        {
            float since = look;
            for (float t = 0; t < seconds; t += 0.25f)
            {
                since += 0.25f;
                if (hands && since >= look)
                {
                    since = 0;
                    foreach (var (f, j) in s.Waiting.ToList()) s.Dispatch(f.id, j.service);
                    foreach (var f in s.State.flights.ToList()) { var n = s.NextJob(f); if (n != null) s.Order(f.id, n.Value); }
                }
                s.Tick(0.25f);
            }
        }

        ShiftState Offer(Sim s, string id)
        {
            for (int i = 0; i < 6; i++)
            {
                s.Tick(0.25f);
                Assert.IsNotNull(s.Shift, "a shift is on offer once the airport is running");
                if (s.Shift.id == id) return s.Shift;
                s.SkipShift(); _clock += Sim.ShiftSkipGap + 1;
            }
            Assert.Fail("never offered " + id);
            return null;
        }

        [Test]
        public void NothingHappensUntilItIsStarted()
        {
            var s = Airport();
            s.State.flightsHandled = 0;
            s.Tick(0.25f);
            Assert.IsNull(s.Shift, "not before the airport is running");
            s.State.flightsHandled = Sim.ShiftFlights;
            s.Tick(0.25f);
            var shift = s.Shift;
            Assert.IsNotNull(shift);
            Assert.AreEqual(Sim.ShiftOffered, shift.stage);
            Assert.Greater(shift.target, 0); Assert.Greater(shift.reward, 0);
            int flights = s.State.flights.Count(f => f.shift);
            Play(s, 60);
            Assert.AreEqual(Sim.ShiftOffered, s.Shift.stage, "it waits");
            Assert.AreEqual(flights, s.State.flights.Count(f => f.shift));
            s.SkipShift();
            Assert.IsNull(s.Shift);
            s.Tick(0.25f);
            Assert.IsNull(s.Shift, "turned down: not offered again at once");
            _clock += Sim.ShiftSkipGap + 1; s.Tick(0.25f);
            Assert.IsNotNull(s.Shift);
        }

        [Test]
        public void ABacklogIsWonByHandAndLostByWatching([Values(2, 3, 6)] int stands)
        {
            var s = Airport(stands);
            var shift = Offer(s, "backlog");
            double money = s.State.money; int gems = s.State.gems, won = s.State.shiftsWon;
            Assert.IsTrue(s.StartShift(), s.ShiftBlocked());
            Assert.AreEqual(Weather.Rain, s.Weather, "the storm's tail");
            Assert.AreEqual(shift.target, s.State.flights.Count(f => f.shift));
            Play(s, (float)shift.seconds + 5);
            Assert.AreEqual(Sim.ShiftWon, s.Shift.stage, "sending every crew at once wins it: " + s.Shift.done + " of " + s.Shift.target + " in " + shift.seconds + "s");
            Assert.Greater(s.Shift.spare, shift.seconds * 0.1, "with a margin");
            Assert.AreEqual(won + 1, s.State.shiftsWon);
            money = s.State.money; 
            Assert.IsTrue(s.CollectShift());
            Assert.AreEqual(money + shift.reward, s.State.money, 1);
            Assert.AreEqual(gems + Sim.ShiftDailyGems, s.State.gems);
            Assert.IsNull(s.Shift);
            s.Tick(0.25f);
            Assert.IsNull(s.Shift, "the next comes after a while");

            // The same shift with nobody sending its crews: the managers leave it alone, and it is lost.
            var idle = Airport(stands);
            var again = Offer(idle, "backlog");
            Assert.IsTrue(idle.StartShift());
            Play(idle, (float)again.seconds + 5, hands: false);
            Assert.AreEqual(Sim.ShiftLost, idle.Shift.stage);
            Assert.AreEqual(0, idle.Shift.done);
            Assert.AreEqual(0, idle.Shift.paid);
            int handled = idle.State.flightsHandled;
            Play(idle, 300, hands: false);
            Assert.IsFalse(idle.State.flights.Exists(f => f.shift), "what is left goes back to the managers, who send it on its way");
            Assert.Greater(idle.State.flightsHandled, handled);
            Assert.IsTrue(idle.CollectShift());
        }

        [Test]
        public void ALateShiftFlightEndsTheCoopRun()
        {
            // Nobody sends the shift's crews: it is lost, and its aircraft leave long after they should have.
            var s = Airport(3);
            var shift = Offer(s, "backlog");
            Assert.IsTrue(s.StartShift());
            Play(s, (float)shift.seconds + 5, hands: false);
            Assert.AreEqual(Sim.ShiftLost, s.Shift.stage);
            int late = 0, onTime = 0;
            for (int i = 0; i < 1200 && s.State.flights.Exists(f => f.shift); i++)
            {
                // Judged as Pay judges it, a tick before it leaves (the airport's routes here have plain terms).
                var lateNow = s.State.flights.Where(f => f.shift)
                    .ToDictionary(f => f.id, f => s.State.time + 0.25 - f.parkedAt - f.held > s.OnTimeTarget(Content.Routes[f.route]));
                s.State.coopStreak = 5;
                s.Tick(0.25f);
                var gone = lateNow.Keys.Where(id => !s.State.flights.Exists(f => f.id == id)).ToList();
                if (gone.Count != 1) continue;     // one at a time, so the run says what that one did
                if (lateNow[gone[0]]) { late++; Assert.AreEqual(0, s.State.coopStreak, "a late departure ends the run, shift or not"); }
                else { onTime++; Assert.Greater(s.State.coopStreak, 5, "an on-time one lengthens it"); }
            }
            Assert.Greater(late, 0, "some of the shift's aircraft left late: " + onTime + " on time");
        }

        [Test]
        public void AVipShiftHasOneTugAndTheVipMustBeOnTime()
        {
            var s = Airport(4);
            for (int i = 0; i < 6; i++) s.Upgrade("pushback");
            Assert.Greater(s.Crews(Service.Pushback), 1);
            var shift = Offer(s, "vip");
            Assert.IsTrue(s.StartShift(), s.ShiftBlocked());
            Assert.AreEqual(1, s.Crews(Service.Pushback), "one tug for the length of the shift");
            Assert.AreNotEqual(0, shift.vip);
            Assert.AreEqual(3, s.State.flights.Count(f => f.shift), string.Join(" ", s.State.flights.Where(f => f.shift).Select(f => f.id + ":" + f.route + ":" + f.phase)) + " target " + shift.target);
            // The VIP first: its jobs are sent or queued before anyone else's, and the other two wait for the tug until the VIP has it.
            for (float t = 0; t < shift.seconds + 5 && s.ShiftOn; t += 0.25f)
            {
                var vip = s.State.flights.Find(f => f.id == shift.vip);
                if (vip != null) { foreach (var (f, j) in s.Waiting.Where(w => w.flight == vip).ToList()) s.Dispatch(f.id, j.service); var n = s.NextJob(vip); if (n != null) s.Order(vip.id, n.Value); }
                bool tugged = vip == null || vip.jobs.Exists(j => j.service == Service.Pushback && (j.dispatched || j.done));
                foreach (var (f, j) in s.Waiting.Where(w => w.flight.shift && w.flight != vip).ToList())
                    if (j.service != Service.Pushback || tugged) s.Dispatch(f.id, j.service);
                s.Tick(0.25f);
            }
            Assert.AreEqual(Sim.ShiftWon, s.Shift.stage, s.Shift.done + " of 3, vip late: " + s.Shift.vipLate);
            Assert.Greater(s.Crews(Service.Pushback), 1, "the other tug is back");

        }

        [Test]
        public void FreightNeedsTheCargoTerminalAndComesInTurn()
        {
            var s = Airport(4);
            var shift = Offer(s, "freight");
            Assert.IsTrue(s.StartShift());
            Assert.IsTrue(s.State.flights.Where(f => f.shift).All(f => Content.IsContractRoute(f.route)));
            Play(s, (float)shift.seconds + 5);
            Assert.AreEqual(Sim.ShiftWon, s.Shift.stage, s.Shift.done + " of " + s.Shift.target);
        }

        [Test]
        public void AnAirportAfterTheFirstOpensWithItsOwn([Values("coral", "dune", "alpine", "polar", "metro")] string map)
        {
            var s = Airport(3, true, map);
            s.State.mapsRun.Add("meadow");
            s.Tick(0.25f);
            var shift = s.Shift;
            Assert.AreEqual("opening", shift.id);
            Assert.AreEqual(Sim.OpeningGems, shift.gems);
            var brief = s.Brief(shift);
            Assert.IsNotEmpty(brief.Name); Assert.IsNotEmpty(brief.Twist);
            Assert.IsTrue(s.StartShift(), s.ShiftBlocked());
            if (map == "dune") Assert.AreEqual(Weather.Storm, s.Weather);
            if (map == "alpine") Assert.AreEqual(Weather.Fog, s.Weather);
            if (map == "polar") Assert.AreEqual(Weather.Snow, s.Weather);
            if (map == "coral" || map == "metro") Assert.Greater(shift.target, s.StandCount + 2, "more aircraft than stands");
            Play(s, (float)shift.seconds + 5);
            Assert.AreEqual(Sim.ShiftWon, s.Shift.stage, s.Shift.done + " of " + s.Shift.target + " in " + shift.seconds + "s");
            Assert.IsTrue(s.CollectShift());
            Assert.IsTrue(s.State.openingShift);
            _clock += Sim.ShiftGap + 1; s.Tick(0.25f);
            Assert.AreNotEqual("opening", s.Shift.id, "once");
        }

        [Test]
        public void AnOrderOutranksAManager()
        {
            var s = Airport(4);
            Offer(s, "backlog");
            Assert.IsTrue(s.StartShift());
            // Three aircraft on stands that all want the one fuel crew: one being fuelled, a managed one, and a shift's.
            s.State.contracts.Clear(); s.State.flights.Clear();
            Assert.AreEqual(1, s.Crews(Service.Fuel));
            FlightState Parked(int stand, bool shift, bool fuelling)
            {
                var f = new FlightState { id = s.State.nextFlightId++, route = "puffin_isles", phase = Phase.Service, stand = stand, parkedAt = s.State.time, shift = shift };
                f.jobs.Add(new ServiceJob { service = Service.Fuel, left = fuelling ? 3 : 30, dispatched = fuelling });
                s.State.flights.Add(f);
                return f;
            }
            var busy = Parked(0, false, true);
            var managed = Parked(1, false, false);      // the lower number: it would be served first
            var mine = Parked(2, true, false);
            Assert.IsTrue(s.Order(mine.id, Service.Fuel), s.OrderBlocked(mine.id, Service.Fuel));
            for (int i = 0; i < 200 && !mine.jobs[0].dispatched; i++) s.Tick(0.25f);
            Assert.IsTrue(busy.jobs[0].done);
            Assert.IsTrue(mine.jobs[0].dispatched, "the order gets the crew the moment it is free");
            Assert.IsFalse(managed.jobs[0].dispatched, "and the manager's aircraft waits its turn");
            Assert.IsFalse(s.Ordered(mine, Service.Fuel));
            for (int i = 0; i < 400 && !managed.jobs[0].dispatched; i++) s.Tick(0.25f);
            Assert.IsTrue(managed.jobs[0].dispatched);
        }
    }
}
