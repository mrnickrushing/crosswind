using System;
using System.Collections.Generic;
using System.Linq;

namespace Crosswind.Core
{
    /// <summary>One challenge shift: the same airport, aircraft, crews and weather for everyone who plays it.</summary>
    public sealed class GuestDef
    {
        public string Id, Name, Icon, Twist, Map;
        public Weather Weather = Weather.Clear;
        public int Stands = 3, Seconds = 90;
        public string[] Wave;                           // routes, in the order they join the pattern
        public int Seed = 20261210;                     // the dice: the same for everyone who plays it
        public Dictionary<string, int> Levels = new Dictionary<string, int>();
    }

    /// <summary>How a challenge shift went, for its card and the share picture.</summary>
    public sealed class GuestResult
    {
        public string Id;
        public int Score, OnTime, Away, Of;
        public float Waited;                            // seconds jobs stood waiting to be sent, over the whole shift
        public string Why;                              // the one thing to do differently
    }

    /// <summary>
    /// The challenge shift ("guest" shift): a fixed airport that is nobody's save, played for a score. The game swaps it
    /// in beside the player's own airport (GameRoot.BeginGuest) and nothing in it is kept except the best score, which
    /// goes into the player's own save (<see cref="NoteGuest"/>). Three of them come round by the week
    /// (<see cref="GuestOfWeek"/>); a link names one (<see cref="GuestLink"/>). The shift itself is the ordinary shift
    /// machinery (Sim.Shifts) with id "guest": same board, same clock, same pips.
    /// Score: departures on time first (1000 each), then late ones (250), then how little the aircraft were kept waiting
    /// for a crew to be sent (up to <see cref="GuestWaitPoints"/>).
    /// </summary>
    public sealed partial class Sim
    {
        public const int GuestOnTimePoints = 1000, GuestLatePoints = 250, GuestWaitPoints = 240;
        /// <summary>A wait shorter than this is nobody's fault.</summary>
        public const float GuestWaitNoticed = 3f;

        public static readonly string[] GuestOrder = { "bowser", "whiteout", "stands" };
        public static readonly Dictionary<string, GuestDef> Guests = BuildGuests();

        static Dictionary<string, GuestDef> BuildGuests()
        {
            var all = new Dictionary<string, GuestDef>();
            void Add(GuestDef d) { all[d.Id] = d; }
            Add(new GuestDef
            {
                Id = "bowser", Name = "ONE BOWSER", Icon = "fuel", Map = "meadow",
                Twist = "One fuel truck for six aircraft. Decide who it goes to first, and queue the next while it works.",
                Stands = 4,
                Wave = new[] { "puffin_isles", "puffin_coast", "fjord_sound", "puffin_isles", "fjord_sound", "puffin_coast" },
                Levels = { { "fuel", 3 }, { "baggage", 4 } },
            });
            Add(new GuestDef
            {
                Id = "whiteout", Name = "WHITEOUT", Icon = "deice", Map = "polar", Weather = Weather.Snow,
                Twist = "Snow: every aircraft is sprayed before it leaves, and the spray has one queue.",
                Wave = new[] { "puffin_isles", "puffin_coast", "fjord_sound", "puffin_isles", "fjord_sound", "puffin_coast" },
                Levels = { { "fuel", 7 }, { "baggage", 4 }, { "deice", 3 } },
            });
            Add(new GuestDef
            {
                Id = "stands", Name = "TWO STANDS", Icon = "stands", Map = "coral", Stands = 2,
                Twist = "One stand is shut for resurfacing: six aircraft share the other two. Free each one fast.",
                Wave = new[] { "puffin_isles", "puffin_coast", "fjord_sound", "puffin_isles", "fjord_sound", "puffin_coast" },
                Levels = { { "fuel", 7 }, { "baggage", 4 } },
            });
            return all;
        }

        /// <summary>The challenge of a week (they come round in turn).</summary>
        public static string GuestOfWeek(int week) { return GuestOrder[((week % GuestOrder.Length) + GuestOrder.Length) % GuestOrder.Length]; }
        public string GuestThisWeek { get { return GuestOfWeek(Week); } }

        /// <summary>This simulation is a challenge shift's airport, not a save.</summary>
        public bool Guest { get { return !string.IsNullOrEmpty(State.guest); } }
        public GuestDef GuestScenario { get { return Guest ? GuestById(State.guest) : null; } }

        /// <summary>The link that opens a challenge (the game's own scheme; the share text carries the web one).</summary>
        public static string GuestLink(string id) { return "crosswind://shift/" + id; }

        /// <summary>The challenge a link names (null: not one of ours). Takes the scheme link or a web address ending /shift/&lt;id&gt;.</summary>
        public static string GuestFromLink(string url)
        {
            if (string.IsNullOrEmpty(url)) return null;
            int at = url.IndexOf("/shift/", StringComparison.OrdinalIgnoreCase);
            if (at < 0) { at = url.IndexOf("://shift/", StringComparison.OrdinalIgnoreCase); if (at < 0) return null; at += 2; }
            string id = url.Substring(at + 7);
            int end = id.IndexOfAny(new[] { '/', '?', '#', '&' });
            if (end >= 0) id = id.Substring(0, end);
            id = id.Trim().ToLowerInvariant();
            return Guests.ContainsKey(id) ? id : null;
        }

        /// <summary>The score a challenge link asks to be beaten ("?s=5240"), 0 when it names none.</summary>
        public static int GuestTargetFromLink(string url)
        {
            if (string.IsNullOrEmpty(url)) return 0;
            int q = url.IndexOf('?');
            if (q < 0) return 0;
            foreach (var part in url.Substring(q + 1).Split('&', '#'))
            {
                if (!part.StartsWith("s=", StringComparison.Ordinal)) continue;
                int n;
                return int.TryParse(part.Substring(2), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out n) && n > 0 && n <= 99999 ? n : 0;
            }
            return 0;
        }

        /// <summary>The airport of a challenge, with its shift on offer: the same for every player, every time.</summary>
        public static GameState GuestState(string id)
        {
            var d = GuestById(id);
            var st = GameState.New();
            st.guest = id; st.map = d.Map; st.money = 0; st.seed = (uint)d.Seed; st.time = 3 * DayLength / 24.0;      // nine in the morning
            st.tutorialDone = true; st.tutorialStep = 99; st.goalIndex = Goals.All.Count;
            st.firstCharter = CharterOver; st.flightsHandled = 100; st.ratingXp = Content.StarXp[2];
            st.weather = (int)d.Weather; st.weatherUntil = double.MaxValue;
            st.nextOpportunityAt = double.MaxValue; st.nextIncidentAt = double.MaxValue;
            st.contracts.Clear(); st.flights.Clear();
            foreach (var r in d.Wave.Distinct()) st.contracts.Add(new ContractState { route = r, nextArrival = double.MaxValue });
            void Set(string f, int l) { var e = st.levels.Find(x => x.id == f); if (e == null) st.levels.Add(new LevelEntry { id = f, level = l }); else e.level = l; }
            Set("stands", d.Stands); Set("runway", 10); Set("tower", 8); Set("taxiways", 12);     // two runways: the ground crews are what is tested
            Set("checkin", 8); Set("security", 8); Set("gates", 8);
            foreach (var kv in d.Levels) Set(kv.Key, kv.Value);
            st.shift = new ShiftState { id = "guest", stage = ShiftOffered, target = d.Wave.Length, held = -1 };
            return st;
        }

        readonly Dictionary<long, float> _guestWait = new Dictionary<long, float>();

        /// <summary>A job of a shift's aircraft stood waiting to be sent: kept by aircraft and service, the worst one named.</summary>
        void ShiftWaited(FlightState f, Service s, float dt)
        {
            var sh = Shift;
            if (sh == null || sh.stage != ShiftRunning || !f.shift) return;
            long key = (long)f.id * 16 + (int)s;
            float w; _guestWait.TryGetValue(key, out w); w += dt; _guestWait[key] = w;
            sh.waited += dt;
            if (w > sh.worstWait) { sh.worstWait = w; sh.worstStand = f.stand; sh.worstService = (int)s; }
        }

        /// <summary>How a finished challenge went (null while it runs or when this is no challenge).</summary>
        public GuestResult GuestOutcome()
        {
            var s = Shift;
            if (!Guest || s == null || (s.stage != ShiftWon && s.stage != ShiftLost)) return null;
            int late = Math.Max(0, s.done - s.onTime);
            int care = Math.Max(0, GuestWaitPoints - (int)Math.Round(s.waited * 2));
            var r = new GuestResult { Id = State.guest, OnTime = s.onTime, Away = s.done, Of = s.target, Waited = s.waited };
            // With everything away, the seconds left on the clock are worth ten each: a full house can still be beaten.
            r.Score = s.onTime * GuestOnTimePoints + late * GuestLatePoints + care + (s.stage == ShiftWon ? (int)Math.Floor(s.spare) * 10 : 0);
            r.Why = GuestWhy(s);
            return r;
        }

        /// <summary>The one thing that cost the most, in words the player can act on.</summary>
        string GuestWhy(ShiftState s)
        {
            if (s.worstWait >= GuestWaitNoticed)
            {
                var svc = (Service)s.worstService;
                string what = svc == Service.Fuel ? "fuel" : svc == Service.Baggage ? "its bags" : svc == Service.Catering ? "catering" : svc == Service.Cleaning ? "cleaning" : svc == Service.Pushback ? "the tug" : "de-icing";
                string where = s.worstStand >= 0 ? "Stand " + (s.worstStand + 1) : "One aircraft";
                return where + " waited " + (int)Math.Round(s.worstWait) + " seconds for " + what + ". Queue that job while the crew is still busy.";
            }
            if (s.done < s.target) return "Nothing waited on you: the runway was the limit. Have each aircraft ready the moment its turn comes.";
            if (s.onTime < s.done) return "Every crew went at once, but " + (s.done - s.onTime) + " left late: send the crews to the small aircraft first.";
            return "A clean shift: no aircraft waited more than " + (int)GuestWaitNoticed + " seconds for a crew.";
        }

        // ------------------------------------------------------------------ in the player's own save

        /// <summary>The player's best score at a challenge (0: never played).</summary>
        public int GuestBest(string id) { if (IsDispatch(id)) return id == DispatchToday ? DispatchBest : 0; var e = State.guestBest.Find(x => x.id == id); return e != null ? e.level : 0; }

        /// <summary>Records a finished challenge in the player's own save; true when it is their best.</summary>
        public bool NoteGuest(string id, int score)
        {
            if (IsDispatch(id)) { State.guestPlays++; return NoteDispatch(id, score); }
            if (!Guests.ContainsKey(id)) return false;
            State.guestPlays++;
            var e = State.guestBest.Find(x => x.id == id);
            if (e == null) { State.guestBest.Add(new LevelEntry { id = id, level = Math.Max(0, score) }); Changed?.Invoke(); return score > 0; }
            if (score <= e.level) return false;
            e.level = score;
            Changed?.Invoke();
            return true;
        }

        /// <summary>The words a shared result carries.</summary>
        public static string GuestBrag(GuestResult r)
        {
            var d = GuestById(r.Id);
            string name = d.Name.Substring(0, 1) + d.Name.Substring(1).ToLowerInvariant();
            return "I got " + r.OnTime + " of " + r.Of + " flights away on time in " + name + ". Beat my shift.";
        }
    }
}
