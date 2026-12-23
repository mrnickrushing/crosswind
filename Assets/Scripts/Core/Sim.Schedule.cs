using System;
using System.Linq;

namespace Crosswind.Core
{
    /// <summary>
    /// The day planner. A route flies all day by default; from three stars it can be given a six-hour slot instead.
    /// A slotted route sends its flights three times as fast inside its slot and none outside it (three quarters of
    /// the day's flights), and each pays more: airlines want the morning and evening peaks most, freight wants the
    /// night. Put too much in one slot and the runway and stands choke, so the day has to be spread.
    /// </summary>
    public sealed partial class Sim
    {
        public const int PlannerStars = 3;
        public static readonly string[] SlotName = { "ALL DAY", "MORNING", "AFTERNOON", "EVENING", "NIGHT" };
        public static readonly string[] SlotHours = { "00-24", "06-12", "12-18", "18-24", "00-06" };
        static readonly int[] SlotStart = { 0, 6, 12, 18, 0 };
        /// <summary>How much faster a slotted route's flights come inside its slot.</summary>
        public const float SlotRate = 3f;

        public bool PlannerOpen { get { return Stars >= PlannerStars; } }
        public bool NightOps { get { return Level("runway") >= 5 || Researched("ops_night"); } }

        public static bool InSlot(int slot, float hour) { return slot <= 0 || (hour >= SlotStart[slot] && hour < SlotStart[slot] + 6); }

        /// <summary>Freight and mail want the night.</summary>
        public static bool NightRoute(RouteDef r) { return r.Airline == "atlas" || r.Id.EndsWith("_mail") || r.Id.EndsWith("_night"); }

        /// <summary>What a flight in this slot pays against the same flight on an all-day schedule.</summary>
        public static float SlotPay(RouteDef r, int slot)
        {
            bool night = NightRoute(r);
            switch (slot)
            {
                case 1: return night ? 1.3f : 1.6f;
                case 2: return night ? 1.3f : 1.45f;
                case 3: return night ? 1.45f : 1.6f;
                case 4: return night ? 2.0f : 1.35f;
                default: return 1f;
            }
        }

        /// <summary>Why this route can't take this slot (null: it can).</summary>
        public string SlotBlocked(string route, int slot)
        {
            if (slot < 0 || slot > 4 || !Signed(route)) return "Unknown";
            if (slot > 0 && !PlannerOpen) return "Needs a " + PlannerStars + "-star airport";
            if (slot == 4 && !NightOps) return "Night flights need runway lights (runway level 5)";
            return null;
        }

        public bool SetSlot(string route, int slot)
        {
            if (SlotBlocked(route, slot) != null) return false;
            var c = State.contracts.Find(x => x.route == route);
            if (c.slot == slot) return false;
            c.slot = slot;
            State.plansMade++;
            RescheduleArrival(c);
            Changed?.Invoke();
            return true;
        }

        void RescheduleArrival(ContractState contract)
        {
            if (!contract.waitingForSlot) return;
            contract.waitingForSlot = false;
            contract.nextArrival = State.time + 3;
        }

        /// <summary>How fast a contract's flights come at this hour against its listed rate (0: none now).</summary>
        float ScheduleRate(ContractState c)
        {
            if (c.slot <= 0) return DemandFactor;
            return InSlot(c.slot, Hour) ? SlotRate : 0;
        }

        /// <summary>Game seconds until this slot next opens.</summary>
        double UntilSlot(int slot)
        {
            float hours = ((SlotStart[slot] - Hour) % 24 + 24) % 24;
            return hours * DayLength / 24;
        }

        /// <summary>Flights an hour a contract brings at its listed pace (before the hour of day).</summary>
        double ListedRate(ContractState c)
        {
            var r = Content.Routes[c.route];
            if (!Active(r.Airline)) return 0;
            return r.FlightsPerHour * (1 + Fx(Effect.Demand)) * TermsFlights(c.terms) * FleetFlights(r) * (r.Airline == "own" ? 1 : FeeFlights) * WeekFactor(r.Airline, Weekday) * SpecFlights(r);
        }

        /// <summary>Flights an hour each route lists for each hour of the day, 00 to 23, before the day's swell and the
        /// booked contracts (what a route's own card shows). Crowding is judged on <see cref="HourlyTraffic"/>.</summary>
        public float[] HourlyLoad()
        {
            var load = new float[24];
            foreach (var c in State.contracts)
            {
                double rate = ListedRate(c);
                for (int h = 0; h < 24; h++) load[h] += (float)(rate * (c.slot <= 0 ? 1 : InSlot(c.slot, h) ? SlotRate : 0));
            }
            return load;
        }

        /// <summary>
        /// Flights an hour expected at each hour of the clock: the routes with the day's swell (a morning and an
        /// evening peak, a quiet night) and every contract flight planned for that hour.
        /// </summary>
        public float[] HourlyTraffic()
        {
            var load = new float[24]; var swell = Swell();
            foreach (var c in State.contracts)
            {
                double rate = ListedRate(c);
                for (int h = 0; h < 24; h++) load[h] += (float)(rate * (c.slot <= 0 ? swell[h] : InSlot(c.slot, h) ? SlotRate : 0));
            }
            foreach (var b in State.bookings) if (b.hour >= 0 && b.hour < 24 && Active(b.airline)) load[b.hour] += 1;
            return load;
        }

        /// <summary>The day's swell, hour by hour: how an all-day route's flights spread over the clock.</summary>
        float[] Swell()
        {
            var d = new float[24];
            for (int h = 0; h < 24; h++) d[h] = DemandAt(h + 0.5f);
            return d;
        }

        /// <summary>Flights an hour the runway, the stands and the service crews can turn around with the routes signed now.</summary>
        public float HourlyCapacity() { string limit; return HourlyCapacity(out limit); }

        /// <summary>The same, and what sets it: "the runway", "the stands", "the wide-body stands" or a service's crews.</summary>
        public float HourlyCapacity(out string limit)
        {
            limit = null;
            double weight = 0, runway = 0, ground = 0, heavy = 0;
            var crew = new double[Content.Departments.Length];
            void Add(RouteDef r, double w)
            {
                if (w <= 0) return;
                var plane = Content.Aircraft[r.Class];
                weight += w;
                runway += w * 2 * plane.RunwaySeconds / RunwaySpeed;
                ground += w * GroundSeconds(r);
                if (Heavy(r.Class)) heavy += w * GroundSeconds(r);
                foreach (var n in r.Needs) crew[(int)n] += w * plane.ServiceSeconds * Content.ServiceShare(n) / Math.Max(0.1f, CrewSpeed(n));
            }
            foreach (var c in State.contracts) Add(Content.Routes[c.route], ListedRate(c));
            // Booked contract flights are traffic too (one a day each): with no routes signed they are all of it, and
            // the planner still has to say what the airport can turn round and what limits it.
            foreach (var b in State.bookings)
                if (b.flown < b.flights && Active(b.airline)) Add(RouteOf(b), 1.0 / 24);
            if (weight <= 0) return 0;
            double cap = RunwayLanes * 3600.0 / (runway / weight); limit = "the runway";
            double byStands = StandCount * 3600.0 / (ground / weight);
            if (byStands < cap) { cap = byStands; limit = "the stands"; }
            if (heavy > 0) { double byHeavy = HeavyStands * 3600.0 / (heavy / weight); if (byHeavy < cap) { cap = byHeavy; limit = "the wide-body stands"; } }
            // A crew can only be at one aircraft: each service's crews turn round so many an hour.
            for (int i = 0; i < crew.Length; i++)
            {
                if (crew[i] <= 0) continue;
                double byCrew = Crews((Service)i) * 3600.0 / (crew[i] / weight);
                if (byCrew < cap) { cap = byCrew; limit = "the " + Content.Facilities[Content.ServiceFacility((Service)i)].Name.ToLower() + " crews"; }
            }
            return (float)cap;
        }

        /// <summary>The hour that is most over capacity (-1: the day fits). Judged on <see cref="HourlyTraffic"/>, the
        /// flights the OPS board expects (the day's swell and the booked contract flights), so the planner and OPS
        /// always agree about which hours are crowded.</summary>
        public int WorstHour()
        {
            var load = HourlyTraffic(); float cap = HourlyCapacity(); int worst = -1; float over = 1.0001f;
            for (int h = 0; h < 24; h++) if (cap > 0 && load[h] / cap > over) { over = load[h] / cap; worst = h; }
            return worst;
        }

        /// <summary>After <see cref="AutoPlan"/>: why routes were left flying all day (null: every route got the slot it wanted).</summary>
        public string PlanNote { get; private set; }

        /// <summary>
        /// Plans the day for you: the best-paying routes take the slots that pay them most, as long as the slot still
        /// fits under what the airport can handle; whatever doesn't fit stays all day. Returns how many routes moved.
        /// </summary>
        public int AutoPlan()
        {
            PlanNote = null;
            if (!PlannerOpen) return 0;
            State.plansMade++;
            int crowded = 0; string limit;
            var before = State.contracts.Select(c => c.slot).ToList();
            foreach (var c in State.contracts) c.slot = 0;
            float cap = HourlyCapacity(out limit);
            // The forecast with every route flying all day, then kept up to date as each route takes its slot (the same
            // sums as HourlyTraffic, without adding the whole day up again for every slot tried).
            var swell = Swell(); var load = HourlyTraffic();
            foreach (var c in State.contracts.OrderByDescending(x => FlightValue(Content.Routes[x.route]) * ListedRate(x)))
            {
                var r = Content.Routes[c.route];
                double rate = ListedRate(c);
                int best = 0; float bestPay = 1f / 0.75f;       // a slot must beat flying all day (it flies 3/4 of the flights)
                for (int slot = 1; slot <= 4; slot++)
                {
                    if (slot == 4 && !NightOps) continue;
                    if (SlotPay(r, slot) <= bestPay) continue;
                    bool fits = true;
                    for (int h = SlotStart[slot]; h < SlotStart[slot] + 6; h++) if (load[h] - rate * swell[h] + rate * SlotRate > cap) fits = false;
                    if (fits) { best = slot; bestPay = SlotPay(r, slot); }
                }
                c.slot = best;
                if (best == 0 && Enumerable.Range(1, 4).Any(sl => (sl != 4 || NightOps) && SlotPay(r, sl) > 1f / 0.75f)) crowded++;      // a slot would have paid, none had room
                if (best > 0) for (int h = 0; h < 24; h++) load[h] = (float)(load[h] - rate * swell[h] + (InSlot(best, h) ? rate * SlotRate : 0));
            }
            int moved = 0;
            for (int i = 0; i < before.Count; i++)
                if (before[i] != State.contracts[i].slot)
                {
                    moved++;
                    // As SetSlot: the new schedule starts now, not when the old slot would next have sent a flight.
                    RescheduleArrival(State.contracts[i]);
                }
            // What held it back, for the planner to say.
            if (crowded > 0 && limit != null)
                PlanNote = crowded + (crowded == 1 ? " route would pay more in a slot, but its hours are full: " : " routes would pay more in a slot, but those hours are full: ") + limit + (limit.EndsWith("s") ? " are" : " is") + " the limit";
            else if (State.contracts.Count > 0 && !State.contracts.Exists(c => c.slot > 0))
                PlanNote = "No route here pays more in a slot than it does flying all day";
            Changed?.Invoke();
            return moved;
        }
    }
}
