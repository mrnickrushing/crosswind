using Crosswind.Core;
using UnityEngine;

namespace Crosswind.Game
{
    /// <summary>
    /// The co-op week on the FRIENDS sheet: one goal for you and your friends (passengers handled this week, set for
    /// how many of you have flown), the group's total and your part of it, and four tiers that each pay a few gems
    /// once a week (Core/Sim.Coop.cs). This week's count goes to the friends service every few minutes while signed
    /// in; nothing about any one friend is shown, only the group's total and how many flew.
    /// </summary>
    public sealed partial class Hud
    {
        const float CoopEvery = 180, CoopEveryOpen = 60;     // seconds between reports while playing / with the sheet open
        float _coopSent = -999;

        /// <summary>Every frame: reports this week's passengers when it is time (signed in only).</summary>
        void UpdateCoop()
        {
            if (!FriendsClient.SignedIn || GameRoot.Guesting) return;      // a challenge shift's passengers are nobody's week
            float every = _tab == FriendsTab ? CoopEveryOpen : CoopEvery;
            if (Time.unscaledTime - _coopSent < every) return;
            _coopSent = Time.unscaledTime;
            var s = _sim;
            if (s.CoopWeek != s.CoopCalendarWeek) return;
            // Last week's own count rides along until the server has it: a Sunday played offline still reaches friends' totals.
            int owedWeek; long owedPassengers; int owedStreak;
            if (!s.CoopOwed(out owedWeek, out owedPassengers, out owedStreak)) owedWeek = -1;
            FriendsClient.Run(FriendsClient.ReportCoop(s.CoopWeek, s.CoopMine, s.CoopMyBest, owedWeek, owedPassengers, owedStreak, g =>
            {
                if (s.SetCoopGroup(g.Week, g.Total, g.Mine, g.Members, g.Streak, g.FriendStreak, g.StreakBy, g.TopName, g.TopPassengers)) _dirty = true;
                bool save = g.LastWeek >= 0 && s.AckCoopPrev(g.LastWeek, g.LastMine, g.LastFinal);
                if (g.LastWeek >= 0 && s.SettleCoopWeek(g.LastWeek, g.LastTotal, g.LastMine, g.LastMembers, g.LastStreak, g.LastFriendStreak) > 0) { _dirty = true; save = true; }
                if (save) GameRoot.Instance.Save();
            }));
        }

        void CoopSection()
        {
            var s = _sim;
            if (!FriendsClient.SignedIn) return;
            var goal = s.CoopGoal;
            long group = s.CoopGroup, mine = s.CoopMine;
            int members = s.CoopMembers, claimed = s.CoopClaimed, reached = s.CoopReached;
            Header("CO-OP WEEK  ·  ENDS IN " + Format.Time(s.EventLeft).ToUpper());

            int next = Mathf.Min(reached, goal.Length - 1);
            bool all = reached >= goal.Length;
            bool alone = members == 1 && group == mine;
            string body = alone
                ? "You have handled " + Format.Money(mine) + " passengers this week. Every passenger your friends handle counts too; the goal grows as they join in."
                : "Together you have handled " + Format.Money(group) + " passengers this week; your share is " + Format.Money(mine) + " (" + Mathf.RoundToInt((float)s.CoopShareOfGroup * 100) + "%). Set for " + members + " of you: you and the friends who have flown this week.";
            Ico("users", TintSocial).Bar(all ? 1 : group / (double)goal[next], TintGreen).Entry(
                all ? "Every tier reached this week" : "Handle " + Format.Money(goal[next]) + " passengers together",
                Format.Money(group) + (all ? "" : " / " + Format.Money(goal[next])),
                body, null, null, null);

            if (s.CoopCarry > 0)
                Ico("gift", TintGold).Entry("Last week's tiers", null, "Your group reached tiers last week that weren't claimed before the week turned. They're still yours.",
                    "CLAIM\n+" + Gems(s.CoopCarry), null, () =>
                    {
                        int got = s.ClaimCoopCarry();
                        if (got <= 0) return;
                        Reward(0, got); Sfx.Play("claim"); Toast("Last week's co-op tiers: +" + Gems(got));
                        GameRoot.Instance.Save();
                    }, Ui.Gold);

            // The week's two halves, and who is carrying which.
            int best = s.CoopBestStreak, pairClaimed = s.CoopPairClaimed, pairReached = s.CoopPairReached;
            string holder = s.CoopStreakBy, top = s.CoopTopFriend;
            int pairNext = Mathf.Min(pairReached, Sim.CoopStreaks.Length - 1);
            Ico("clock", TintSocial).Bar(Mathf.Clamp01(best / (float)Sim.CoopStreaks[pairNext]), TintGold).Entry(
                "On-time relay: " + Sim.CoopStreaks[pairNext] + " departures in a row", best + " / " + Sim.CoopStreaks[pairNext],
                "The other half of the week. One airport of the group keeps a run of on-time departures going while the rest bring the passengers: reach both for a joint tier. "
                + (holder != "" ? "<color=#FFC83D>" + holder + " holds the longest run: " + best + ".</color> Yours is " + s.CoopMyBest + " (now " + s.CoopStreak + ")."
                    : "<color=#FFC83D>Your airport holds the longest run: " + best + "</color> (now " + s.CoopStreak + ").")
                + (top != "" ? " " + top + " has handled " + Format.Money(s.CoopTopPassengers) + " passengers." : ""), null, null, null);
            for (int i = 0; i < Sim.CoopPairGems.Length; i++)
            {
                int k = i, gems = Sim.CoopPairGems[i];
                bool hit = i < pairReached, done = i < pairClaimed, ready = i == pairClaimed && hit;
                bool pax = i < reached, run = best >= Sim.CoopStreaks[i];
                string blocked = ready ? null : hit ? "Claim joint tier " + (pairClaimed + 1) + " first" : !pax && !run ? "Both halves to go" : !pax ? "Passengers to go" : "The run to go";
                if (done || (!hit && i > pairReached)) continue;       // one line: the next to reach or to claim
                Ico(hit ? "handshake" : "target", hit ? TintGold : TintSocial).Entry("Joint tier " + (i + 1), Format.Money(goal[i]) + " PASSENGERS + " + Sim.CoopStreaks[i] + " IN A ROW",
                    (pax ? "<color=#7CE08A>Passengers done.</color> " : "") + (run ? "<color=#7CE08A>Run done.</color> " : "") + (hit ? s.CoopHelpers(i) : "Both halves, by anyone in the group: " + Gems(gems) + " more for you."),
                    "CLAIM\n+" + Gems(gems), blocked, () =>
                    {
                        string who = s.CoopHelpers(k);
                        int got = s.ClaimCoopPair();
                        if (got <= 0) return;
                        Reward(0, got); Sfx.Play("claim"); Toast("Joint tier " + (k + 1) + ": +" + Gems(got) + ". " + who); _toastT = 5f;
                        GameRoot.Instance.Save();
                    }, Ui.Gold);
            }

            for (int i = 0; i < goal.Length; i++)
            {
                int gems = Sim.CoopGems[i];
                bool hit = i < reached;      // reached this week: stays reached when the goal grows
                bool done = i < claimed, ready = i == claimed && hit;
                string blocked = ready ? null : hit ? "Claim tier " + (claimed + 1) + " first" : Format.Money(System.Math.Max(0, goal[i] - group)) + " to go";
                Ico(done ? "medal" : "target", done ? TintPlain : hit ? TintGold : TintSocial).Entry("Tier " + (i + 1), done ? "CLAIMED" : Format.Money(goal[i]) + " passengers",
                    "Together, " + Format.Money(goal[i]) + " passengers this week: " + Gems(gems) + " for you, once a week.",
                    done ? null : "CLAIM\n+" + Gems(gems), blocked, () =>
                    {
                        int got = s.ClaimCoop();
                        if (got <= 0) return;
                        Reward(0, got); Sfx.Play("claim"); Toast("Co-op tier reached: +" + Gems(got));
                        GameRoot.Instance.Save();
                    }, Ui.Gold);
            }
        }
    }
}
