using System;
using System.Collections.Generic;
using System.Linq;

namespace Crosswind.Core
{
    /// <summary>A shift on offer, under way, or just ended (empty id: none).</summary>
    [Serializable]
    public sealed class ShiftState
    {
        public string id = "";          // "backlog", "vip", "freight", or "opening" (the new airport's own)
        public int stage;               // Sim.ShiftOffered .. ShiftLost
        public double endsAt, seconds;  // game time the clock runs out, and how long it was given
        public int target, done;        // aircraft to get away, and how many have gone
        public int vip;                 // the flight that must leave on time (0: none)
        public bool vipLate;
        public int held = -1;           // the weather held for its length (-1: the day's own)
        public double reward, paid;     // what a win pays, and what this one paid
        public int gems;
        public float spare;             // seconds left on the clock when the last one went
        public int onTime;              // how many of them left on time
        public float waited;            // seconds their jobs stood waiting for a crew to be sent
        public float worstWait;         // the longest one job waited, where and for what
        public int worstStand = -1, worstService;
    }

    /// <summary>What a shift is called and asks, for its card.</summary>
    public sealed class ShiftBrief { public string Name, Goal, Twist, Icon; }

    /// <summary>
    /// Shifts: a few minutes with one problem to solve. A wave of aircraft arrives on top of the day's flights and
    /// the player turns it round against a clock, by hand: the managers leave a shift's aircraft alone, so every
    /// crew sent (or queued with the dispatcher) is the player's call. Three kinds come round in turn once the
    /// airport is running (a backlog after a storm, a VIP with only one tug working, a freight run before its slot
    /// closes), and each airport after the first opens with one of its own, built on what makes that map hard.
    /// Everything else is the game's ordinary rules: the same weather, crews, stands, runway and on-time allowance.
    /// One is offered at a time and waits to be started; nothing happens until the player takes it.
    /// </summary>
    public sealed partial class Sim
    {
        public const int ShiftOffered = 1, ShiftRunning = 2, ShiftWon = 3, ShiftLost = 4;
        /// <summary>Flights handled at this airport before the first shift is offered.</summary>
        public const int ShiftFlights = 8;
        /// <summary>Real seconds between one shift and the next offer, and after one is turned down.</summary>
        public const double ShiftGap = 600, ShiftSkipGap = 300;
        /// <summary>What a win pays, in minutes of the airport's income.</summary>
        public const double ShiftMinutes = 5;
        public const int ShiftDailyGems = 2, OpeningGems = 5;
        /// <summary>A shift is short: a wave is trimmed until its clock is no longer than this (game seconds).</summary>
        public const double ShiftLongest = 270;

        public ShiftState Shift { get { return State.shift != null && !string.IsNullOrEmpty(State.shift.id) ? State.shift : null; } }
        public bool ShiftOn { get { var s = Shift; return s != null && s.stage == ShiftRunning; } }
        public float ShiftLeft { get { var s = Shift; return s == null ? 0 : (float)Math.Max(0, s.endsAt - State.time); } }
        public bool ShiftsOpen { get { return State.flightsHandled >= ShiftFlights && DispatcherOpen && StandCount >= 2; } }

        /// <summary>The services on this flight are sent by a manager (a shift's aircraft never are).</summary>
        public bool Managed(FlightState f, Service s) { return Automated(s) && !(f != null && f.shift && ShiftOn); }

        // ------------------------------------------------------------------ what each one is

        /// <summary>This map's opening shift: the weather it is flown in (-1: the day's own) and how big the wave is against the stands.</summary>
        static void Opening(MapDef m, out int weather, out float wave)
        {
            weather = -1; wave = 1;
            switch (m.Id)
            {
                case "coral": wave = 2; break;                              // no room to spare
                case "dune": weather = (int)Weather.Storm; break;
                case "alpine": weather = (int)Weather.Fog; break;
                case "polar": weather = (int)Weather.Snow; break;
                case "metro": wave = 2; break;                              // twice the flights
            }
        }

        /// <summary>The name and the words of a shift, for its card and its banner.</summary>
        public ShiftBrief Brief(ShiftState s)
        {
            int n = s.target;
            switch (s.id)
            {
                case "vip":
                    return new ShiftBrief { Name = "VIP, ONE TUG", Icon = "crown", Goal = "Get the VIP away on time, and all " + n + " before the clock runs out.",
                        Twist = "One tug is in the workshop: every pushback shares the other. Decide who gets it first." };
                case "freight":
                    return new ShiftBrief { Name = NightOps ? "NIGHT FREIGHT" : "FREIGHT RUN", Icon = "box", Goal = "Turn round all " + n + " freighters before their slot closes.",
                        Twist = "They come in together and all want the same crews. Queue the next job while a crew is busy." };
                case "opening":
                    switch (Map.Id)
                    {
                        case "coral": return new ShiftBrief { Name = "NO ROOM TO SPARE", Icon = "stands", Goal = "Get " + n + " holiday flights away before the clock runs out.", Twist = "Twice as many aircraft as stands: every stand has to be freed for the next one." };
                        case "dune": return new ShiftBrief { Name = "SANDSTORM", Icon = "storm", Goal = "Get " + n + " aircraft away before the clock runs out.", Twist = "The storm halves the runway. Have each aircraft ready the moment its turn comes." };
                        case "alpine": return new ShiftBrief { Name = "MORNING FOG", Icon = "cloud", Goal = "Get " + n + " aircraft away before the clock runs out.", Twist = "Fog in the valley slows every landing and take-off. Time on the stand is all you can save." };
                        case "polar": return new ShiftBrief { Name = "WHITEOUT", Icon = "deice", Goal = "Get " + n + " aircraft away before the clock runs out.", Twist = Level("deice") > 0 ? "Snow: every aircraft is sprayed before it leaves, and the spray has one queue." : "Snow slows the runway and the taxiways. A de-icing pad would speed the runway up." };
                        case "metro": return new ShiftBrief { Name = "CAPITAL RUSH", Icon = "stands", Goal = "Get " + n + " aircraft away before the clock runs out.", Twist = "Twice the flights of anywhere else, all at once." };
                        default: return new ShiftBrief { Name = "OPENING DAY", Icon = "stands", Goal = "Get " + n + " aircraft away before the clock runs out.", Twist = "The first busy hour at " + Map.Name + "." };
                    }
                case "guest":
                {
                    var d = GuestScenario;
                    return new ShiftBrief { Name = d != null ? d.Name : "CHALLENGE", Icon = d != null ? d.Icon : "clock", Goal = "Get " + n + " aircraft away on time before the clock runs out.", Twist = d != null ? d.Twist : "" };
                }
                default:
                    return new ShiftBrief { Name = "STORM BACKLOG", Icon = "storm", Goal = "Get all " + n + " aircraft away before the clock runs out.",
                        Twist = "A storm cell has passed and they are stacked over the field. The rain slows the runway a little." };
            }
        }

        // ------------------------------------------------------------------ offering

        void ShiftTick()
        {
            var s = Shift;
            if (s == null)
            {
                if (Guest || !ShiftsOpen || RealNow() < State.shiftNextAt) return;
                Offer();
                return;
            }
            if (Guest && s.id == "guest" && s.stage != ShiftRunning) return;      // a challenge waits to be started, and stays as it ended
            if (s.stage == ShiftOffered && !CanFly(s.id)) { State.shift = new ShiftState(); return; }     // what it needed has gone (a depot sold with the airport, an airline paused)
            if (s.stage == ShiftRunning && State.time >= s.endsAt) EndShift(false);
        }

        /// <summary>Routes the airport flies now that a wave can be drawn from, smallest aircraft first.</summary>
        List<RouteDef> WaveRoutes(bool tug = false)
        {
            return State.contracts.Select(c => Content.Routes[c.route])
                .Where(r => r.Airline != "own" && Active(r.Airline) && (!Heavy(r.Class) || HeavyStands > 0) && r.Needs.All(n => Crews(n) > 0) && (!tug || r.Needs.Contains(Service.Pushback)))
                .OrderBy(r => (int)r.Class).ThenBy(r => r.Id).ToList();
        }

        /// <summary>A freight airline that flies here (or any that does), and an aircraft of its the airport can turn round.</summary>
        RouteDef FreightRoute()
        {
            if (Level("cargo") <= 0) return null;
            foreach (var a in KnownAirlines.Where(Active).OrderByDescending(x => Content.Airlines[x].Kind == 3 || x == "puffin" ? 1 : 0).ThenBy(x => x))
            {
                var like = CharterAircraft(a);
                if (like != null) return Content.ContractRoute(a, like.Class, Content.NeedsMask(like.Needs), Hash(a) % Content.Places.Length);
            }
            return null;
        }

        bool CanFly(string id)
        {
            switch (id)
            {
                case "vip": return Level(Content.ServiceFacility(Service.Pushback)) > 0 && WaveRoutes(true).Count > 0;
                case "freight": return FreightRoute() != null;
                default: return WaveRoutes().Count > 0;
            }
        }

        void Offer()
        {
            string id = null;
            int held; float wave;
            Opening(Map, out held, out wave);
            // An airport after the first opens with its own.
            if (!State.openingShift && State.mapsRun.Count > 0 && Map.Id != "meadow" && CanFly("opening")) id = "opening";
            else
            {
                var kinds = new[] { "backlog", "vip", "freight" }.Where(CanFly).ToList();
                if (kinds.Count == 0) return;
                id = kinds[State.shiftTurn % kinds.Count];
            }
            var s = new ShiftState { id = id, stage = ShiftOffered };
            int stands = StandCount;
            s.target = id == "vip" ? 3 : id == "freight" ? Math.Max(3, Math.Min(6, 2 + stands / 2)) : id == "opening" ? Math.Max(3, Math.Min(12, (int)Math.Round((stands + 1) * wave))) : Math.Max(3, Math.Min(8, stands + 2));
            s.held = id == "opening" ? held : id == "backlog" ? (int)Weather.Rain : -1;
            s.reward = Math.Floor(ContractMinute * ShiftMinutes * (id == "opening" ? 2 : 1));
            s.gems = id == "opening" ? OpeningGems : State.shiftGemDay != Today ? ShiftDailyGems : 0;
            State.shift = s;
            // Short: fewer aircraft at an airport of big, slow ones (never fewer than three).
            while (s.target > 3 && ShiftPreviewSeconds() > ShiftLongest) s.target--;
            ShiftChanged?.Invoke(s);
            Changed?.Invoke();
        }

        /// <summary>A shift was offered, started or ended.</summary>
        public event Action<ShiftState> ShiftChanged;

        /// <summary>Why the shift on offer can't start this moment (null: it can).</summary>
        public string ShiftBlocked()
        {
            var s = Shift;
            if (s == null || s.stage != ShiftOffered) return "No shift on offer";
            if (RunwayClosed) return "The runway is closed";
            if (!CanFly(s.id)) return "Not possible right now";
            return null;
        }

        /// <summary>Not now: the next one is offered in a few minutes.</summary>
        public void SkipShift()
        {
            var s = Shift;
            if (s == null || s.stage != ShiftOffered) return;
            if (s.id != "opening") State.shiftTurn++;
            State.shift = new ShiftState();
            State.shiftNextAt = RealNow() + ShiftSkipGap;
            Changed?.Invoke();
        }

        // ------------------------------------------------------------------ flying one

        /// <summary>Starts the shift on offer: its weather sets in, its aircraft join the pattern, and the clock runs.</summary>
        public bool StartShift()
        {
            if (ShiftBlocked() != null) return false;
            var s = State.shift;
            s.stage = ShiftRunning;     // from here the tug rule of a VIP shift holds (Crews)
            if (s.held >= 0)
            {
                bool changed = State.weather != s.held;
                State.weather = s.held;
                if (changed) WeatherChanged?.Invoke((Weather)s.held);
            }
            var wave = Wave(s);
            s.seconds = s.id == "guest" && GuestScenario != null ? GuestScenario.Seconds : ShiftSeconds(wave);
            s.endsAt = State.time + s.seconds;
            s.onTime = 0; s.waited = 0; s.worstWait = 0; s.worstStand = -1; _guestWait.Clear();
            if (s.held >= 0) State.weatherUntil = s.endsAt;
            s.done = 0; s.vip = 0; s.vipLate = false;
            foreach (var old in State.flights) old.shift = false;      // a straggler from a shift that was lost is not one of this wave
            foreach (var r in wave)
            {
                var f = new FlightState { id = State.nextFlightId++, route = r.Id, phase = Phase.Approach, arrivedAt = State.time, shift = true };
                f.number = 100 + (Hash(r.Id) % 80 * 10 + f.id % 10) % 900;
                State.flights.Add(f);
                if (s.id == "vip" && r == wave[wave.Count - 1]) s.vip = f.id;
                FlightChanged?.Invoke(f);
            }
            ShiftChanged?.Invoke(s);
            Changed?.Invoke();
            return true;
        }

        /// <summary>
        /// The clock a wave gets: what it takes with every crew sent the moment it can be (the stands in rounds, the
        /// busiest crew's queue, every landing and take-off on the runway in this weather), and half as much again.
        /// </summary>
        double ShiftSeconds(List<RouteDef> wave)
        {
            int n = wave.Count;
            double ground = wave.Max(r => GroundSeconds(r));
            double rounds = Math.Ceiling(n / (double)Math.Max(1, StandCount));
            double runway = wave.Sum(r => 2 * Content.Aircraft[r.Class].RunwaySeconds / Math.Max(0.1f, RunwaySpeed)) / RunwayLanes;
            double crews = 0;
            foreach (Service s in Enum.GetValues(typeof(Service)))
            {
                if (Crews(s) <= 0) continue;
                double work = wave.Where(r => r.Needs.Contains(s)).Sum(r => Content.Aircraft[r.Class].ServiceSeconds * (Content.OnDeparture(s) ? Content.ServiceShare(s) : 1) / Math.Max(0.1f, CrewSpeed(s)));
                crews = Math.Max(crews, work / Crews(s));
            }
            double ideal = Math.Max(rounds * ground, crews + ground * 0.6) + runway;
            return Math.Max(120, Math.Min(480, Math.Ceiling((ideal * 1.5 + 40) / 5) * 5));
        }

        /// <summary>The clock the shift on offer would get if it started now (0: none on offer).</summary>
        public double ShiftPreviewSeconds()
        {
            var s = Shift;
            if (s == null || s.stage != ShiftOffered || !CanFly(s.id)) return 0;
            int was = State.weather;
            if (s.held >= 0) State.weather = s.held;      // its own weather sets the runway's pace
            var wave = Wave(s);
            double t = ShiftSeconds(wave);
            State.weather = was;
            return t;
        }

        /// <summary>The routes a shift's aircraft fly, in the order they arrive.</summary>
        List<RouteDef> Wave(ShiftState s)
        {
            var wave = new List<RouteDef>();
            if (s.id == "guest" && GuestScenario != null) return GuestScenario.Wave.Select(r => Content.Routes[r]).ToList();
            if (s.id == "freight") { var r = FreightRoute(); for (int i = 0; i < s.target; i++) wave.Add(r); return wave; }
            var from = WaveRoutes(s.id == "vip");
            for (int i = 0; i < s.target; i++) wave.Add(from[i % from.Count]);
            if (s.id == "vip")
            {
                // The VIP flies the biggest of them, as a flight of its own; it comes in last, behind the two that want the same tug.
                var big = from[from.Count - 1];
                wave[wave.Count - 1] = Content.ContractRoute(big.Airline, big.Class, Content.NeedsMask(big.Needs), (Hash(big.Id) + State.shiftTurn) % Content.Places.Length);
            }
            return wave;
        }

        /// <summary>One of the shift's aircraft has left.</summary>
        void ShiftFlew(FlightState f, bool onTime)
        {
            var s = Shift;
            if (s == null || s.stage != ShiftRunning) return;
            s.done++;
            if (onTime) s.onTime++;
            if (f.id == s.vip && !onTime) s.vipLate = true;
            if (s.vipLate) { EndShift(false); return; }
            if (s.done >= s.target) EndShift(true);
        }

        void EndShift(bool won)
        {
            var s = State.shift;
            s.spare = (float)Math.Max(0, s.endsAt - State.time);
            s.stage = won ? ShiftWon : ShiftLost;
            // A win pays in full; a loss pays a quarter for the share that did get away.
            s.paid = won ? s.reward : Math.Floor(s.reward * 0.25 * Math.Min(1, s.done / (double)Math.Max(1, s.target)));
            if (!won) s.gems = 0;
            // What is still on the ground goes back to the managers (Managed), and the day's own weather returns.
            if (s.held >= 0) State.weatherUntil = State.time;
            if (won) { State.shiftsWon++; AddRating(20); }
            ShiftChanged?.Invoke(s);
            Changed?.Invoke();
        }

        /// <summary>Takes what the finished shift paid and clears it; the next is offered after a while.</summary>
        public bool CollectShift()
        {
            var s = Shift;
            if (s == null || (s.stage != ShiftWon && s.stage != ShiftLost)) return false;
            if (s.paid > 0) Earn(s.paid, false);
            if (s.gems > 0) { State.gems += s.gems; if (s.id != "opening") State.shiftGemDay = Today; }
            if (s.id == "opening") { if (s.stage == ShiftWon) State.openingShift = true; }
            else State.shiftTurn++;
            State.shift = new ShiftState();
            State.shiftNextAt = RealNow() + ShiftGap;
            Changed?.Invoke();
            return true;
        }
    }
}
