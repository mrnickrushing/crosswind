using System;
using System.Collections.Generic;
using System.Linq;

namespace Crosswind.Core
{
    public enum CallKind { Surge, ClearSky, PayIdle }

    /// <summary>A call in use or resting (kept in the save).</summary>
    [Serializable]
    public sealed class CallState
    {
        public string id;
        public double readyAt;      // real time it can be made again
        public double until;        // game time a surge lasts to
    }

    /// <summary>
    /// The team's calls: everyone on duty has one thing you can ask of them, then they rest. Most are a surge: their
    /// own speciality counts several times over for two minutes of the airport's clock. Three act at once: the Met
    /// Officer finds a break in the weather, and the Night Porter and the Fixer bring in money the airport would have
    /// earned on its own. The rest is real time (so a call is ready again when you come back), longer for rarer people.
    /// Words they say (when called, and when something of theirs happens) are in <see cref="Quips"/>.
    /// </summary>
    public sealed partial class Sim
    {
        public const float CallSeconds = 120f, ClearSkySeconds = 240f;
        /// <summary>Minutes of rest after a call, by rarity.</summary>
        public static readonly int[] CallRest = { 20, 30, 45, 60 };

        public event Action<CrewDef, string> CrewCalled;

        static void Calls()
        {
            void Set(string id, string call, string says, float surge = 2f, CallKind kind = CallKind.Surge, float minutes = 0)
            {
                var d = CrewById(id); d.Call = call; d.Says = says; d.Surge = surge; d.Kind = kind; d.Minutes = minutes;
            }
            Set("dot", "Clear the Ramp", "Wands up. Everybody move.");
            Set("gus", "Bulk Rate", "I called in a favour at the depot.");
            Set("marnie", "Final Call", "Rows one to thirty, all together, off we go.");
            Set("tobias", "Trade Price", "Sign in the next two minutes and it's cheaper.", 1f);
            Set("ines", "Flash Sale", "Everything by the door is two for one.");
            Set("hal", "Count the Till", "It was all here, you just hadn't looked.", 0, CallKind.PayIdle, 4);
            Set("priya", "Tight Spacing", "Keep them coming, I have room.");
            Set("luc", "All Hands", "Every truck, every stand, now.");
            Set("olwen", "Red Carpet", "Today everyone flies first class. Almost.");
            Set("sam", "Break in the Weather", "There's a gap coming through. Use it.", 0, CallKind.ClearSky);
            Set("kit", "Work the Phones", "Three airlines said yes before lunch.");
            Set("quill", "On-Time Guarantee", "They leave when I say they leave.");
            Set("dmitri", "Hard Bargain", "They'll pay it. They always pay it.", 1.5f);
            Set("aya", "Inspection Day", "Let them look. We're ready.");
            Set("flint", "Chairman's Visit", "Carry on. Pretend I'm not here.", 1f);
            Set("zara", "It's Handled", "Don't ask how. Check the account.", 0, CallKind.PayIdle, 6);
        }

        CallState CallOf(string id) { return State.calls.Find(c => c.id == id); }

        /// <summary>Their surge is running.</summary>
        // Only within the two minutes it was made for: the airport's clock starts again when you sell up, and time away
        // is paid without it (SettleAway).
        public bool Calling(string id) { var c = CallOf(id); return !_noSurge && c != null && State.time < c.until && State.time >= c.until - CallSeconds; }
        bool _noSurge;
        /// <summary>Game seconds a running surge has left.</summary>
        public double CallLeft(string id) { var c = CallOf(id); return Calling(id) ? c.until - State.time : 0; }
        /// <summary>Real seconds until they can be called again (0: ready).</summary>
        public double CallReadyIn(string id) { var c = CallOf(id); return c != null ? Math.Max(0, c.readyAt - RealNow()) : 0; }

        /// <summary>Why this call can't be made now (null: it can).</summary>
        public string CallBlocked(string id)
        {
            var d = CrewById(id);
            if (d == null || Guest) return "Not here";
            if (!OnDuty(id)) return "Put them on duty first";
            if (CallReadyIn(id) > 0) return "Resting";
            if (d.Kind == CallKind.ClearSky && Weather == Weather.Clear) return "The sky is already clear";
            if (d.Kind == CallKind.ClearSky && ShiftOn) return "Not during a shift: its clock was set for this weather";
            if (d.Kind == CallKind.PayIdle && CallPays(d) < 1) return "Nothing runs on its own yet";
            return null;
        }

        /// <summary>What a money call brings in: minutes of what the airport earns unattended, more with their level.</summary>
        public double CallPays(CrewDef d) { return d.Kind == CallKind.PayIdle ? Math.Floor(IdleRate() * 60 * d.Minutes * CrewLevel(d.Id)) : 0; }

        /// <summary>What the call does, for its button.</summary>
        public string CallText(CrewDef d)
        {
            if (d.Kind == CallKind.ClearSky) return "Clear skies for " + (int)(ClearSkySeconds / 60) + " minutes";
            if (d.Kind == CallKind.PayIdle) return (int)(d.Minutes * Math.Max(1, CrewLevel(d.Id))) + " minutes of unattended income, now";
            return CrewPerk(d, Math.Max(1, CrewLevel(d.Id))) + " counts x" + (1 + d.Surge).ToString("0.#") + " for " + (int)(CallSeconds / 60) + " minutes";
        }

        /// <summary>Asks it of them. They rest afterwards.</summary>
        public bool Call(string id)
        {
            if (CallBlocked(id) != null) return false;
            var d = CrewById(id);
            var c = CallOf(id);
            if (c == null) { c = new CallState { id = id }; State.calls.Add(c); }
            c.readyAt = RealNow() + CallRest[(int)d.Rarity] * 60;
            string what;
            if (d.Kind == CallKind.ClearSky)
            {
                State.weather = (int)Weather.Clear;
                State.weatherUntil = State.time + ClearSkySeconds;
                WeatherChanged?.Invoke(Weather.Clear);
                what = "Clear skies";
            }
            else if (d.Kind == CallKind.PayIdle)
            {
                double pay = CallPays(d);
                Earn(pay, false);
                what = "+" + Format.Money(pay);
            }
            else { c.until = State.time + CallSeconds; what = d.Call; }
            State.callsMade++;
            CrewCalled?.Invoke(d, what);
            Changed?.Invoke();
            return true;
        }

        /// <summary>Calls ready to make now (the HUD's count).</summary>
        public int CallsReady { get { int n = 0; for (int i = 0; i < State.duty.Count && i < DutyPlaces; i++) if (CallBlocked(State.duty[i]) == null) n++; return n; } }

        // ------------------------------------------------------------------ what they say

        /// <summary>Things that happen at the airport that someone on the team has a word about.</summary>
        public static readonly Dictionary<string, KeyValuePair<string, string>[]> Quips = new Dictionary<string, KeyValuePair<string, string>[]>
        {
            { "storm", new[] { Q("sam", "Told you Tuesday. Hold the big ones, send the small."), Q("priya", "I can still land them. Slowly.") } },
            { "fog", new[] { Q("sam", "It lifts within the hour. Probably."), Q("priya", "Instruments only. Nobody rush me.") } },
            { "snow", new[] { Q("luc", "De-icers out. Nobody leaves frosty."), Q("sam", "Snow. Lovely to look at, terrible to taxi in.") } },
            { "clear", new[] { Q("dot", "Blue sky. No excuses now."), Q("quill", "Perfect flying weather. Let's not waste it.") } },
            { "star", new[] { Q("aya", "The inspectors noticed. So did I."), Q("flint", "Another star. I knew I liked this one.") } },
            { "shift_won", new[] { Q("quill", "Every one of them out on time. As promised."), Q("luc", "That's how a ramp is run.") } },
            { "shift_lost", new[] { Q("dot", "We'll get them next time. Earlier on the tug."), Q("marnie", "I had them boarded. Just saying.") } },
            { "deal", new[] { Q("dmitri", "They wanted less. They got this."), Q("kit", "Told you they'd sign.") } },
            { "built", new[] { Q("tobias", "On time and under the quote. Mostly."), Q("ines", "More floor. I know just what goes there.") } },
            { "back", new[] { Q("hal", "Quiet night. The till says otherwise."), Q("zara", "While you were out, I took care of a few things.") } },
            { "fuel_low", new[] { Q("gus", "Tank's nearly dry. Buy before the price turns.") } },
            { "worn", new[] { Q("tobias", "That runway needs a new top. I know a crew.") } },
        };
        static KeyValuePair<string, string> Q(string who, string line) { return new KeyValuePair<string, string>(who, line); }

        /// <summary>Who on duty has something to say about it, and what (null: nobody here does).</summary>
        public KeyValuePair<CrewDef, string>? Quip(string about)
        {
            KeyValuePair<string, string>[] lines;
            if (Guest || !Quips.TryGetValue(about, out lines)) return null;
            foreach (var l in lines) if (OnDuty(l.Key)) return new KeyValuePair<CrewDef, string>(CrewById(l.Key), l.Value);
            return null;
        }

        // ------------------------------------------------------------------ the weather ahead

        public const int ForecastTower = 3;

        /// <summary>The control tower can see the next change in the weather coming (so can the Met Officer on duty).</summary>
        public bool ForecastKnown { get { return !Guest && State.weatherNext >= 0 && State.weatherUntil >= 300 && (Level("tower") >= ForecastTower || OnDuty("sam")); } }
        public Weather ForecastWeather { get { return (Weather)Math.Max(0, State.weatherNext); } }
        /// <summary>Game seconds until the weather turns.</summary>
        public double ForecastIn { get { return Math.Max(0, State.weatherUntil - State.time); } }

        // ------------------------------------------------------------------ today's dispatch

        public const int DispatchGems = 5;
        const string DayPrefix = "day";

        /// <summary>Today's dispatch: a challenge shift made from the date, the same for everyone that day.</summary>
        public string DispatchToday { get { return DayPrefix + Today; } }
        public static bool IsDispatch(string id) { return id != null && id.StartsWith(DayPrefix, StringComparison.Ordinal) && id.Length > DayPrefix.Length && id.Skip(DayPrefix.Length).All(char.IsDigit); }
        static int DispatchDayOf(string id) { int d; return IsDispatch(id) && int.TryParse(id.Substring(DayPrefix.Length), out d) ? d : -1; }
        /// <summary>Finishing this dispatch now pays its gems (one begun before midnight still does).</summary>
        public bool DispatchPays(string id) { int d = DispatchDayOf(id); return (d == Today || d == Today - 1) && State.dispatchDay < d; }
        public bool DispatchDone { get { return State.dispatchDay == Today; } }
        public int DispatchBest { get { return State.dispatchDay == Today ? State.dispatchBest : 0; } }

        static uint Mix(long x) { unchecked { ulong z = (ulong)x * 0x9E3779B97F4A7C15UL; z ^= z >> 31; z *= 0xBF58476D1CE4E5B9UL; z ^= z >> 29; return (uint)(z >> 16); } }

        /// <summary>A challenge by its id: one of the three weekly ones, or the dispatch of a day ("day20500").</summary>
        public static GuestDef GuestById(string id)
        {
            GuestDef d;
            if (id != null && Guests.TryGetValue(id, out d)) return d;
            if (!IsDispatch(id)) return null;
            int day = int.Parse(id.Substring(DayPrefix.Length), System.Globalization.CultureInfo.InvariantCulture);
            uint a = Mix(day), b = Mix(day * 7L + 3), c = Mix(day * 13L + 5);
            string[] routes = { "puffin_isles", "puffin_coast", "fjord_sound" };
            var wave = new string[6];
            for (int i = 0; i < wave.Length; i++) wave[i] = routes[(int)(Mix(day * 31L + i) % (uint)routes.Length)];
            // Five kinds of day, each asking something different of the ground crews.
            switch (a % 5)
            {
                case 0: return Day(id, day, "meadow", Weather.Clear, 3, wave, "A short-handed morning: one crew of each, six aircraft. Nothing may wait.", 2 + (int)(b % 2), 2 + (int)(c % 2), 0);
                case 1: return Day(id, day, "coral", Weather.Rain, 3, wave, "Rain on the island: the runway is slow, so every minute on the stand counts double.", 5, 3 + (int)(c % 2), 0);
                case 2: return Day(id, day, "polar", Weather.Snow, 3 + (int)(b % 2), wave, "Snow today: everything is sprayed before it leaves. Order the spray early.", 6, 4, 2 + (int)(c % 2));
                case 3: return Day(id, day, "dune", Weather.Clear, 2, wave, "Two stands and a full pattern: turn each one fast or the next has nowhere to park.", 6, 4, 0);
                default: return Day(id, day, "alpine", Weather.Fog, 4, wave, "Fog in the valley: they land slowly and all want to leave at once.", 4 + (int)(b % 3), 3, 0);
            }
        }

        static GuestDef Day(string id, int day, string map, Weather w, int stands, string[] wave, string twist, int fuel, int baggage, int deice)
        {
            var d = new GuestDef { Id = id, Name = "TODAY'S DISPATCH", Icon = "clock", Map = map, Weather = w, Stands = stands, Wave = wave, Twist = twist, Seed = 20261225 + day };
            d.Levels["fuel"] = fuel; d.Levels["baggage"] = baggage;
            if (deice > 0) d.Levels["deice"] = deice;
            return d;
        }

        /// <summary>Books a finished dispatch in the player's own save: gems the first time that day, and the day's best.</summary>
        bool NoteDispatch(string id, int score)
        {
            int day = DispatchDayOf(id);
            if (day < Today - 1 || day > Today || State.dispatchDay > day) return false;      // one begun before midnight still counts, for its own day
            bool first = State.dispatchDay != day && score > 0;      // something has to get away
            if (first) { State.dispatchDay = day; State.dispatchBest = 0; State.gems += DispatchGems; State.dispatches++; }
            bool best = score > State.dispatchBest;
            if (best) State.dispatchBest = score;
            Changed?.Invoke();
            return best && score > 0;
        }
    }
}
