using System;
using System.Collections.Generic;
using System.Linq;

namespace Crosswind.Core
{
    /// <summary>What happened on the first charter, for the card that explains its three marks.</summary>
    [Serializable]
    public sealed class CharterDebrief
    {
        public string airline;
        public int number, plane, stand, hour;
        public bool punctual, serviced, standards;
        public float used, allowed;     // game seconds from parking to leaving, and what on time allows
        public float waited;            // of those, seconds a job stood with no crew sent
        public float load, cap;         // flights expected in the hour it was planned for, and what the airport turns round
        public int grade, asked;        // the passengers' grade when it left, and the lowest the airline accepts
        public double paid, reward;
        public int rep;
    }

    /// <summary>
    /// The first charter: the payoff for opening OPS. When contracts open, one airline that already flies here
    /// asks for a single flight. Unlike every later contract it is not planned for you: you choose its stand and
    /// its hour, get it away on time, and a card then says which decision earned each of its three marks. After
    /// that the airline offers a choice: a well-paid charter in the busiest part of the day, or an easier one in
    /// the quietest. Airports that had contracts before this existed skip it.
    /// </summary>
    public sealed partial class Sim
    {
        /// <summary>Stages of <c>State.firstCharter</c>.</summary>
        public const int CharterNone = 0, CharterOffered = 1, CharterSigned = 2, CharterDebriefing = 3, CharterChoosing = 4, CharterOver = 5;
        /// <summary>What the peak follow-up pays against the quiet one.</summary>
        public const double PeakPay = 1.9;

        public int FirstCharterStage { get { return State.firstCharter; } }
        /// <summary>The first charter, on the market or in the book (null: neither).</summary>
        public Booking FirstCharter { get { return State.firstCharterId == 0 ? null : OfferById(State.firstCharterId) ?? Booking(State.firstCharterId); } }
        bool HasDebrief { get { return State.charterDebrief != null && !string.IsNullOrEmpty(State.charterDebrief.airline); } }
        public CharterDebrief Debrief { get { return State.firstCharter == CharterDebriefing && HasDebrief ? State.charterDebrief : null; } }
        /// <summary>The two follow-ups to choose between: [0] the peak one, [1] the quiet one (empty: no choice now).</summary>
        public List<Booking> CharterChoice { get { return State.firstCharter == CharterChoosing ? State.charterChoice : NoChoice; } }
        static readonly List<Booking> NoChoice = new List<Booking>();

        void FirstCharterTick()
        {
            if (State.firstCharter == CharterOver || !ContractsOpen) return;
            switch (State.firstCharter)
            {
                case CharterNone:
                    // An airport that has flown contracts already knows all this.
                    if (State.contractsSigned > 0 || State.contractsDone > 0) { State.firstCharter = CharterOver; return; }
                    OfferFirstCharter();
                    return;
                case CharterOffered:
                    // The offer went with the airport (sold) or its airline was paused: ask again.
                    if (OfferById(State.firstCharterId) == null) { State.firstCharter = CharterNone; State.firstCharterId = 0; }
                    return;
                case CharterSigned:
                    if (Booking(State.firstCharterId) == null) State.firstCharter = CharterOver;      // sold the airport under it
                    return;
                case CharterDebriefing:
                    if (!HasDebrief) State.firstCharter = CharterOver;
                    return;
                case CharterChoosing:
                    if (State.charterChoice == null || State.charterChoice.Count < 2) State.firstCharter = CharterOver;
                    return;
            }
        }

        /// <summary>The part of the day that starts next, so there is time to plan it (night only with lights).</summary>
        int NextPart()
        {
            int now = Hour >= 6 && Hour < 12 ? 1 : Hour >= 12 && Hour < 18 ? 2 : Hour >= 18 ? 3 : 4;
            int next = now % 4 + 1;
            if (next == 4 && !NightOps) next = 1;
            return next;
        }

        /// <summary>An aircraft this airline flies that the airport can turn round today with the crews it has (null: none).</summary>
        RouteDef CharterAircraft(string airline)
        {
            return Content.RoutesOf(airline).Where(r => !Content.IsContractRoute(r.Id) && r.Stars <= Stars && r.Class <= MaxClass
                    && Level("runway") >= Content.Aircraft[r.Class].RunwayLevel && (!Heavy(r.Class) || HeavyStands > 0) && r.Needs.All(n => Crews(n) > 0))
                .OrderBy(r => (int)r.Class).ThenBy(r => r.Needs.Length).FirstOrDefault();
        }

        void OfferFirstCharter()
        {
            RouteDef like = null; string airline = null;
            foreach (var a in KnownAirlines.Where(Active).OrderByDescending(x => Relation(x)).ThenBy(x => x))
            {
                like = CharterAircraft(a);
                if (like != null) { airline = a; break; }
            }
            if (like == null) return;       // nothing it could fly yet: asked again next tick
            var b = NewCharter(airline, like, NextPart(), 1.5);
            b.first = true;
            // Nothing asked of the terminal that it doesn't already manage.
            b.grade = Math.Max(Content.Airlines[airline].Grade, GradeIndex(Satisfaction));
            State.market.Insert(0, b);
            State.firstCharterId = b.id;
            State.firstCharter = CharterOffered;
            Changed?.Invoke();
        }

        Booking NewCharter(string airline, RouteDef like, int part, double pay)
        {
            var b = new Booking
            {
                id = State.nextBookingId++, airline = airline, plane = (int)like.Class, needs = Content.NeedsMask(like.Needs), grade = Content.Airlines[airline].Grade,
                place = (int)(MarketRand() * Content.Places.Length), number = 1000 + (int)(MarketRand() * 9000), kind = Charter, flights = 1, part = part,
            };
            b.reward = Math.Floor(ContractMinute * CharterMinutes * (1 + 0.1 * RepTier(airline)) * pay);
            b.rep = (int)Math.Round((12 + 6 * b.plane) * Math.Min(1.5, pay));
            return b;
        }

        /// <summary>Kept through a change of offers while it is still waiting to be signed.</summary>
        void KeepFirstCharter(Booking kept)
        {
            if (kept != null && State.firstCharter == CharterOffered) State.market.Insert(0, kept);
        }

        /// <summary>The first charter's last flight has left: what happened, for its card.</summary>
        void DebriefFirst(Booking b, BookingRecord rec)
        {
            var load = HourlyTraffic();
            State.charterDebrief = new CharterDebrief
            {
                airline = b.airline, number = b.number, plane = b.plane, stand = b.stand, hour = b.hour,
                punctual = rec.punctual, serviced = rec.serviced, standards = rec.standards,
                used = b.used, allowed = b.allowed, waited = b.waitedFor,
                load = b.hour >= 0 && b.hour < 24 ? load[b.hour] : 0, cap = HourlyCapacity(),
                grade = b.gradeGot, asked = b.grade, paid = rec.paid, reward = b.reward, rep = rec.rep,
            };
            State.firstCharter = CharterDebriefing;
        }

        /// <summary>Why each mark went the way it did: [0] punctual, [1] serviced, [2] standards.</summary>
        public static string[] DebriefWhy(CharterDebrief d)
        {
            string hour = d.hour.ToString("00") + ":00";
            bool crowded = d.cap > 0 && d.load > d.cap;
            string busy = d.cap > 0 ? Math.Round(d.load) + " flights were due that hour and the airport turns round " + Math.Round(d.cap) : null;
            string punctual;
            if (d.punctual)
                punctual = "Away " + Format.Time(Math.Max(0, d.allowed - d.used)) + " inside its time. You planned it for " + hour + " on stand " + (d.stand + 1)
                    + (busy != null ? (crowded ? ": " + busy + ", so that was tight" : ": " + busy + ", so there was room") : "") + ".";
            else
                punctual = "Away " + Format.Time(Math.Max(0, d.used - d.allowed)) + " late. "
                    + (d.waited > Math.Max(8, d.allowed * 0.15f) ? "It stood " + Format.Time(d.waited) + " with no crew sent: send them sooner, or queue the job with the dispatcher. "
                        : crowded ? "You planned it for " + hour + ", when " + busy + ": a quieter hour gets it out. " : "Its crews were slow for this aircraft: a bigger depot turns it faster. ");
            string serviced = d.serviced ? "Fuelled from your own tanks." : "Your tanks were dry, so an outside supplier fuelled it. Keep fuel in the tanks before a contract flight comes in.";
            string asked = d.asked >= 4 ? "any grade" : "grade " + Grades[Math.Max(0, Math.Min(4, d.asked))] + " or better";
            string got = Grades[Math.Max(0, Math.Min(4, d.grade))];
            string standards = d.standards ? "Your passengers graded the terminal " + got + "; the airline asked for " + asked + "."
                : "Your passengers graded the terminal " + got + ", and the airline asked for " + asked + ": more of what they miss in the terminal raises it.";
            return new[] { punctual, serviced, standards };
        }

        /// <summary>Closes the card about the first charter and puts the airline's two follow-ups on the table.</summary>
        public bool CloseDebrief()
        {
            if (State.firstCharter != CharterDebriefing) return false;
            var d = HasDebrief ? State.charterDebrief : null;
            State.charterDebrief = new CharterDebrief();
            State.charterChoice.Clear();
            var like = d != null && Content.Airlines.ContainsKey(d.airline) && Active(d.airline) ? CharterAircraft(d.airline) : null;
            if (like == null) { State.firstCharter = CharterOver; Changed?.Invoke(); return true; }
            // The busiest and the quietest part of the day, by the flights expected in each.
            var load = HourlyTraffic();
            var parts = new List<int> { 1, 2, 3 }; if (NightOps) parts.Add(4);
            Func<int, float> sum = p => { float t = 0; for (int h = SlotStart[p]; h < SlotStart[p] + 6; h++) t += load[h]; return t; };
            int peak = parts.OrderByDescending(sum).ThenBy(p => p).First(), quiet = parts.OrderBy(sum).ThenByDescending(p => p).First();
            if (quiet == peak) quiet = parts.First(p => p != peak);
            var a = NewCharter(d.airline, like, peak, PeakPay); a.tag = 1;
            var b = NewCharter(d.airline, like, quiet, 1); b.tag = 2;
            State.charterChoice.Add(a); State.charterChoice.Add(b);
            State.firstCharter = CharterChoosing;
            Changed?.Invoke();
            return true;
        }

        /// <summary>Why a follow-up can't be taken now (null: it can).</summary>
        public string CharterChoiceBlocked(int index)
        {
            if (State.firstCharter != CharterChoosing || index < 0 || index >= State.charterChoice.Count) return "Gone";
            if (State.bookings.Count >= BookingCap) return "Contract book full (" + State.bookings.Count + " of " + BookingCap + "): finish or drop one first";
            var b = State.charterChoice[index];
            if (!Active(b.airline)) return Content.Airlines[b.airline].Name + " is paused";
            if (b.part == 4 && !NightOps) return "Night flights need runway lights";
            return null;
        }

        /// <summary>Takes one of the two follow-ups into the book (planned for you, like any contract); the other is withdrawn.</summary>
        public bool TakeCharterChoice(int index)
        {
            if (CharterChoiceBlocked(index) != null) return false;
            var b = State.charterChoice[index];
            State.charterChoice.Clear();
            State.firstCharter = CharterOver;
            State.bookings.Add(b);
            State.contractsSigned++;
            if (!AutoPlace(b)) Toast?.Invoke(FlightNo(b) + " has no free stand in its hours: plan it in OPS");
            AddRating(4 * (b.plane + 1));
            Changed?.Invoke();
            return true;
        }

        /// <summary>Neither, thank you.</summary>
        public void DeclineCharterChoice()
        {
            if (State.firstCharter != CharterChoosing) return;
            State.charterChoice.Clear();
            State.firstCharter = CharterOver;
            Changed?.Invoke();
        }
    }
}
