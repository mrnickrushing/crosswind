using System;

namespace Crosswind.Core
{
    /// <summary>
    /// The co-op week: you and your friends handle passengers toward one shared goal. Each airport counts its own
    /// passengers for the week (both ways, every flight that pays, at whichever airport is being run); the friends
    /// service (Tools/friends-worker, /v1/coop/report) adds the caller's count to their mutual friends' for the same
    /// week. The goal grows with the group, and each of its tiers pays a few gems once a week, claimed here: the
    /// server only ever reports totals, the save keeps what was claimed.
    ///
    /// The week has a second half, so two airports can each carry a different one: a run of on-time departures at
    /// any one airport of the group (<see cref="CoopStreaks"/>). A joint tier is reached when the group's passengers
    /// reach that tier and somebody's run reaches its length, and pays a few gems more (<see cref="CoopPairGems"/>).
    /// The server says which friend holds the longest run and which handled the most passengers, by the names
    /// already shown in the friends list, so the card can say who did which half.
    /// </summary>
    public sealed partial class Sim
    {
        /// <summary>A solo player's tiers (passengers in a week). Keep in step with COOP_BASE in worker.js.</summary>
        public static readonly long[] CoopBase = { 2500, 10000, 30000, 80000 };
        public static readonly int[] CoopGems = { 3, 5, 8, 12 };
        /// <summary>On-time departures in a row, at any one airport of the group, for each joint tier; and what the joint tier pays.</summary>
        public static readonly int[] CoopStreaks = { 10, 25, 50, 100 };
        public static readonly int[] CoopPairGems = { 2, 4, 6, 10 };
        /// <summary>You and every friend the server can count (the list holds at most 50).</summary>
        public const int CoopMaxMembers = FriendRules.MaxFriends + 1;

        /// <summary>
        /// Passengers the group needs for this tier: a solo goal, and four fifths of one more for every other member,
        /// so a group is a little easier per head than playing alone. Whole numbers only (the server works it out the
        /// same way and the two must agree to the passenger).
        /// </summary>
        public static long CoopTarget(int tier, int members)
        {
            members = Math.Max(1, Math.Min(CoopMaxMembers, members));
            return CoopBase[tier] * (5 + 4L * (members - 1)) / 5;
        }

        public static long[] CoopTargets(int members)
        {
            var t = new long[CoopBase.Length];
            for (int i = 0; i < t.Length; i++) t[i] = CoopTarget(i, members);
            return t;
        }

        /// <summary>A new week: tiers reached last week and not claimed are kept to claim (<see cref="CoopCarry"/>), then
        /// the count starts again.</summary>
        public int CoopCalendarWeek { get { return (int)Math.Floor((RealNow() + 3 * 86400.0) / (7 * 86400.0)); } }
        public int CoopWeek { get { return Math.Max(CoopCalendarWeek, State.coopWeek); } }

        void RollCoop()
        {
            if (State.coopWeek == CoopWeek) return;
            if (State.coopWeek >= 0)
            {
                int earned = Math.Max(State.coopEarned, ReachedNow());
                for (int i = Math.Max(0, State.coopClaimed); i < earned && i < CoopGems.Length; i++) State.coopCarryGems += CoopGems[i];
                int pairs = Math.Max(State.coopPairEarned, PairReachedNow(earned));
                for (int i = Math.Max(0, State.coopPairClaimed); i < pairs && i < CoopPairGems.Length; i++) State.coopCarryGems += CoopPairGems[i];
                // What the week was credited with, for when the server's final figures for it come in.
                State.coopPrevWeek = State.coopWeek; State.coopPrevMine = State.coopPassengers;
                State.coopPrevEarned = earned; State.coopPrevPairs = pairs; State.coopPrevBest = State.coopBestStreak;
                // The server may not have heard the end of that week (a Sunday played offline): it is owed the final
                // count, and friends' totals only include it once it has arrived.
                State.coopPrevOwed = State.coopPassengers > 0 || State.coopBestStreak > 0;
            }
            State.coopWeek = CoopWeek; State.coopPassengers = 0; State.coopFriends = 0; State.coopMembers = 1; State.coopClaimed = 0; State.coopEarned = 0;
            State.coopStreak = 0; State.coopBestStreak = 0; State.coopFriendStreak = 0; State.coopStreakBy = ""; State.coopTopName = ""; State.coopTopPassengers = 0;
            State.coopPairClaimed = 0; State.coopPairEarned = 0;
        }

        /// <summary>Tiers the group's count reaches against this week's goal as it stands (without the new-week check).</summary>
        int ReachedNow()
        {
            long g = State.coopPassengers + State.coopFriends; int n = 0;
            foreach (var t in CoopTargets(State.coopMembers)) if (g >= t) n++;
            return n;
        }

        /// <summary>Keeps the tiers reached: a goal that grows later (a friend joined) never takes back one already reached.</summary>
        void NoteCoop()
        {
            State.coopEarned = Math.Max(State.coopEarned, ReachedNow());
            State.coopPairEarned = Math.Max(State.coopPairEarned, PairReachedNow(State.coopEarned));
        }

        /// <summary>Joint tiers reached with this many passenger tiers: each needs its passenger tier and a run of its length.</summary>
        int PairReachedNow(int passengerTiers)
        {
            int best = Math.Max(State.coopBestStreak, State.coopFriendStreak), n = 0;
            while (n < CoopStreaks.Length && n < passengerTiers && best >= CoopStreaks[n]) n++;
            return n;
        }

        /// <summary>A flight left: on time it lengthens your run, late it ends it.</summary>
        void CountCoopStreak(bool onTime)
        {
            RollCoop();
            State.coopStreak = onTime ? State.coopStreak + 1 : 0;
            State.coopBestStreak = Math.Max(State.coopBestStreak, State.coopStreak);
            NoteCoop();
        }

        /// <summary>Your run of on-time departures now, and your longest this week.</summary>
        public int CoopStreak { get { RollCoop(); return State.coopStreak; } }
        public int CoopMyBest { get { RollCoop(); return State.coopBestStreak; } }
        /// <summary>The longest run in the group this week.</summary>
        public int CoopBestStreak { get { RollCoop(); return Math.Max(State.coopBestStreak, State.coopFriendStreak); } }
        /// <summary>The friend who holds it ("" when it is yours).</summary>
        public string CoopStreakBy { get { RollCoop(); return State.coopFriendStreak > State.coopBestStreak ? State.coopStreakBy ?? "" : ""; } }
        /// <summary>The friend who handled the most passengers this week ("" with none), and how many.</summary>
        public string CoopTopFriend { get { RollCoop(); return State.coopTopName ?? ""; } }
        public long CoopTopPassengers { get { RollCoop(); return State.coopTopPassengers; } }

        /// <summary>Joint tiers reached this week (kept once reached), and claimed.</summary>
        public int CoopPairReached { get { RollCoop(); return Math.Max(State.coopPairEarned, PairReachedNow(CoopReached)); } }
        public int CoopPairClaimed { get { RollCoop(); return State.coopPairClaimed; } }
        public int CoopPairWaiting { get { return Math.Max(0, CoopPairReached - CoopPairClaimed); } }

        /// <summary>Who did each half of a joint tier, in words: "Passengers: you and Sam. The run of 25: Sam's airport."</summary>
        public string CoopHelpers(int tier)
        {
            string run = CoopStreakBy, top = CoopTopFriend;
            string pax = top == "" ? "you" : CoopMine >= CoopTopPassengers ? "you, with " + top : top + ", with you";
            return "Passengers: " + pax + ". The run of " + CoopStreaks[Math.Max(0, Math.Min(CoopStreaks.Length - 1, tier))] + ": " + (run == "" ? "your airport" : run + "'s airport") + ".";
        }

        /// <summary>Claims the next joint tier reached; its gems, or 0.</summary>
        public int ClaimCoopPair()
        {
            if (CoopPairWaiting <= 0) return 0;
            int gems = CoopPairGems[State.coopPairClaimed];
            State.coopPairClaimed++;
            State.gems += gems;
            Changed?.Invoke();
            return gems;
        }

        void CountCoop(long passengers)
        {
            RollCoop();
            State.coopPassengers += Math.Max(0, passengers);
            NoteCoop();
        }

        /// <summary>Passengers this airport has handled this week.</summary>
        public long CoopMine { get { RollCoop(); return State.coopPassengers; } }
        /// <summary>Your count now plus the friends' as the server last said: your own share never waits for the server.</summary>
        public long CoopGroup { get { RollCoop(); return State.coopPassengers + State.coopFriends; } }
        public int CoopMembers { get { RollCoop(); return State.coopMembers; } }
        public long[] CoopGoal { get { return CoopTargets(CoopMembers); } }
        /// <summary>Your part of the group's passengers, 0..1 (1 alone).</summary>
        public double CoopShareOfGroup { get { long g = CoopGroup; return g > 0 ? (double)CoopMine / g : 1; } }

        /// <summary>Tiers the group has reached this week (0..4): the most it has reached at any point, so a tier reached
        /// stays reached when the goal grows with a friend joining.</summary>
        public int CoopReached { get { RollCoop(); return Math.Max(State.coopEarned, ReachedNow()); } }

        /// <summary>Gems from earlier weeks' tiers that were reached and never claimed, waiting for <see cref="ClaimCoopCarry"/>.</summary>
        public int CoopCarry { get { RollCoop(); return State.coopCarryGems; } }

        /// <summary>Claims what earlier weeks' unclaimed tiers paid; the gems, or 0.</summary>
        public int ClaimCoopCarry()
        {
            int gems = CoopCarry;
            if (gems <= 0) return 0;
            State.coopCarryGems = 0;
            State.gems += gems;
            Changed?.Invoke();
            return gems;
        }

        public int CoopClaimed { get { RollCoop(); return State.coopClaimed; } }
        /// <summary>Tiers reached but not yet claimed this week.</summary>
        public int CoopWaiting { get { return Math.Max(0, CoopReached - CoopClaimed); } }

        /// <summary>Claims the next tier reached; its gems, or 0 when none is waiting. Each tier pays once a week, in order,
        /// even if the goal later grows past it (a friend joined) or the week's total is reported lower.</summary>
        public int ClaimCoop()
        {
            if (CoopWaiting <= 0) return 0;
            int gems = CoopGems[State.coopClaimed];
            State.coopClaimed++;
            State.gems += gems;
            Changed?.Invoke();
            return gems;
        }

        /// <summary>
        /// What the server said of the group: the week it counted, the total over you and your friends, your own count
        /// as it holds it, and the members counted. A reply for another week (Monday came while it was on its way) is
        /// ignored. The friends' part is kept, so the group total moves with your own flights between reports.
        /// </summary>
        public bool SetCoopGroup(int week, long total, long mine, int members) { return SetCoopGroup(week, total, mine, members, 0, 0, "", "", 0); }

        /// <summary>Last week's own count still to be sent (false: nothing is owed). It goes with every report until the
        /// server says it holds it (<see cref="AckCoopPrev"/>); only the week just ended can still be sent.</summary>
        public bool CoopOwed(out int week, out long passengers, out int streak)
        {
            RollCoop();
            week = State.coopPrevWeek; passengers = State.coopPrevMine; streak = State.coopPrevBest;
            if (State.coopPrevOwed && State.coopPrevWeek != CoopWeek - 1) State.coopPrevOwed = false;     // too old for any server to take
            return State.coopPrevOwed;
        }

        /// <summary>The server's word on last week: it holds this many of yours, and whether the week is now final.
        /// Either one settles what was owed. Returns true if that changed.</summary>
        public bool AckCoopPrev(int week, long held, bool final)
        {
            if (!State.coopPrevOwed || week != State.coopPrevWeek) return false;
            if (!final && held < State.coopPrevMine) return false;
            State.coopPrevOwed = false;
            return true;
        }

        /// <summary>
        /// Last week's final figures from the server (the group's total, yours, the head count, your run and the
        /// longest of your friends'). The week was credited from what this device last heard before it turned over, so
        /// a friend who reported after that could have taken the group over another tier: those tiers are added to the
        /// gems waiting to be claimed (<see cref="CoopCarry"/>), once. Returns the gems added.
        /// </summary>
        public int SettleCoopWeek(int week, long total, long mine, int members, int myStreak, int friendStreak)
        {
            RollCoop();
            if (week < 0 || week != State.coopPrevWeek) return 0;
            long friends = Math.Max(0, total - Math.Max(0, mine));
            long group = Math.Max(State.coopPrevMine, mine) + friends;
            int m = Math.Max(1, Math.Min(CoopMaxMembers, members)), earned = 0;
            foreach (var t in CoopTargets(m)) if (group >= t) earned++;
            earned = Math.Max(earned, State.coopPrevEarned);
            int best = Math.Max(State.coopPrevBest, Math.Max(myStreak, friendStreak)), pairs = 0;
            while (pairs < CoopStreaks.Length && pairs < earned && best >= CoopStreaks[pairs]) pairs++;
            pairs = Math.Max(pairs, State.coopPrevPairs);
            int gems = 0;
            for (int i = State.coopPrevEarned; i < earned && i < CoopGems.Length; i++) gems += CoopGems[i];
            for (int i = State.coopPrevPairs; i < pairs && i < CoopPairGems.Length; i++) gems += CoopPairGems[i];
            State.coopPrevEarned = earned; State.coopPrevPairs = pairs; State.coopPrevBest = best;
            if (gems > 0)
            {
                State.coopCarryGems += gems;
                Toast?.Invoke("Last week's co-op goal finished higher than it looked: +" + gems + " gems to claim");
                Changed?.Invoke();
            }
            return gems;
        }

        /// <summary>The same with the week's second half: your longest run as the server holds it, the longest among your
        /// friends and whose it is, and the friend who handled the most passengers.</summary>
        public bool SetCoopGroup(int week, long total, long mine, int members, int myStreak, int friendStreak, string streakBy, string topName, long topPassengers)
        {
            RollCoop();
            if (week != CoopWeek) return false;
            State.coopBestStreak = Math.Max(State.coopBestStreak, Math.Max(0, myStreak));
            State.coopFriendStreak = Math.Max(0, friendStreak);
            State.coopStreakBy = friendStreak > 0 ? streakBy ?? "" : "";
            State.coopTopName = topPassengers > 0 ? topName ?? "" : "";
            State.coopTopPassengers = Math.Max(0, topPassengers);
            mine = Math.Max(0, mine);
            // The server may hold more of yours than this save does (another device, or a save restored from earlier in
            // the week): the higher count is yours. The friends' part is what the total holds beyond the server's.
            State.coopPassengers = Math.Max(State.coopPassengers, mine);
            State.coopFriends = Math.Max(0, total - mine);
            State.coopMembers = Math.Max(1, Math.Min(CoopMaxMembers, members));
            NoteCoop();
            Changed?.Invoke();
            return true;
        }
    }
}
