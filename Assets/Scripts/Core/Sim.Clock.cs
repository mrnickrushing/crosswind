using System;

namespace Crosswind.Core
{
    public sealed partial class Sim
    {
        public void SettleLoadedSave(double now)
        {
            SettleClock();
            SettleAway(State.savedAt, now);
        }

        /// <summary>
        /// Called once when a save is loaded: no real-time timer may stand further ahead than it could have been set
        /// from now. A device whose date was ahead for a while (set wrong, or moved on and back) would otherwise leave
        /// builds, research, the free crate, the market, the next shift and the pay for time away waiting for a date
        /// that is days off. Timers the right way round are untouched. Returns how many were brought back.
        /// </summary>
        public int SettleClock()
        {
            double now = RealNow(); int n = 0;
            foreach (var b in State.builds) n += Cap(ref b.doneAt, now + Math.Max(0, b.total));
            if (State.research != null)
            {
                var r = Content.ResearchById(State.research.id);
                n += Cap(ref State.research.doneAt, now + (r != null ? r.Seconds : 0));
            }
            n += Cap(ref State.boostUntil, now + 4 * 3600);
            n += Cap(ref State.freeCrateAt, now + FreeCrateHours * 3600);
            n += Cap(ref State.marketAt, now + MarketSeconds);
            n += Cap(ref State.shiftNextAt, now + Math.Max(ShiftGap, ShiftSkipGap));
            n += Cap(ref State.specialismAt, now);
            n += Cap(ref State.awaySettledTo, now);
            if (State.reachGraceUntil > 0) n += Cap(ref State.reachGraceUntil, now + ReachGraceHours * 3600);
            foreach (var g in State.gifts) n += Cap(ref g.doneAt, now);
            foreach (var c in State.calls) { var d = CrewById(c.id); n += Cap(ref c.readyAt, now + (d != null ? CallRest[(int)d.Rarity] * 60 : 0)); }
            // A clock that ran ahead leaves days and weeks counted that are still to come: sign-in, tasks, adverts and the paid lane stood
            // still until then. Once it has stayed back for twenty hours the count comes back too (not at once: that would pay a day twice).
            int day = CalendarDay, week = (int)Math.Floor((day + 3) / 7.0);
            if (Today <= day + 1 && State.eventWeek <= week && State.boardWeek <= week && State.coopWeek <= CoopCalendarWeek) { State.clockBackAt = 0; return n; }
            if (State.clockBackAt <= 0 || State.clockBackAt > now) { State.clockBackAt = now; return n; }
            if (now - State.clockBackAt < 20 * 3600) return n;
            State.clockBackAt = 0;
            State.taskDay = Math.Min(State.taskDay, day - 1); State.signInDay = Math.Min(State.signInDay, day - 1); State.adDay = Math.Min(State.adDay, day - 1);
            State.shiftGemDay = Math.Min(State.shiftGemDay, day - 1); State.dispatchDay = Math.Min(State.dispatchDay, day - 1);
            State.boardWeek = Math.Min(State.boardWeek, week - 1);
            if (State.eventWeek > week) { PayEvent(); State.eventWeek = week; State.eventId = EventOfWeek(week).Id; State.eventProgress = 0; State.eventClaimed = 0; }
            if (State.coopWeek > CoopCalendarWeek) State.coopWeek = CoopCalendarWeek;
            return n;
        }

        static int Cap(ref double at, double most)
        {
            if (!(at > most)) return 0;
            at = most;
            return 1;
        }
    }
}
