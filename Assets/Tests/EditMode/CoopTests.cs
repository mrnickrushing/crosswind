using System.Linq;
using Crosswind.Core;
using NUnit.Framework;

namespace Crosswind.Tests
{
    /// <summary>The co-op week with friends: what counts, the tiers by group size, claims once per tier per week.</summary>
    public class CoopTests
    {
        static Sim Airport(System.Func<double> clock)
        {
            var st = GameState.New(); st.money = 1e6;
            return new Sim(st) { BuildTimeScale = 0, RealNow = clock };
        }

        static void Run(Sim s, float seconds)
        {
            for (float t = 0; t < seconds; t += 0.25f)
            {
                foreach (var (f, j) in s.Waiting.ToList()) s.Dispatch(f.id, j.service);
                s.Tick(0.25f);
            }
        }

        [Test]
        public void AFriendsLateReportStillPaysLastWeeksTier()
        {
            double clock = 1_800_000_000;
            var s = Airport(() => clock);
            int week = s.Week;
            // This device last heard 4,000 of 4,500 (two of you): no tier yet when the week turns.
            Assert.IsTrue(s.SetCoopGroup(week, 4000, 1000, 2));
            s.State.coopPassengers = 1000;
            Assert.AreEqual(0, s.CoopReached);
            clock += 7 * 86400;
            Assert.AreEqual(week + 1, s.Week);
            Assert.AreEqual(0, s.CoopCarry, "nothing reached as far as this device knew");
            // The friend's last report of that week arrived later: the server's final total is 5,000.
            Assert.AreEqual(Sim.CoopGems[0], s.SettleCoopWeek(week, 5000, 1000, 2, 0, 0));
            Assert.AreEqual(Sim.CoopGems[0], s.CoopCarry, "the tier waits to be claimed");
            Assert.AreEqual(0, s.SettleCoopWeek(week, 5000, 1000, 2, 0, 0), "paid once");
            Assert.AreEqual(0, s.SettleCoopWeek(week - 1, 99999, 0, 1, 0, 0), "only the week that just ended");
            Assert.AreEqual(0, s.SettleCoopWeek(week, 100, 100, 1, 0, 0), "a lower total never takes one back");
            Assert.AreEqual(Sim.CoopGems[0], s.CoopCarry);
        }

        [Test]
        public void TheGoalGrowsWithTheGroup()
        {
            CollectionAssert.AreEqual(new long[] { 2500, 10000, 30000, 80000 }, Sim.CoopTargets(1), "alone");
            CollectionAssert.AreEqual(new long[] { 4500, 18000, 54000, 144000 }, Sim.CoopTargets(2), "each friend adds four fifths");
            CollectionAssert.AreEqual(new long[] { 10500, 42000, 126000, 336000 }, Sim.CoopTargets(5));
            CollectionAssert.AreEqual(Sim.CoopTargets(1), Sim.CoopTargets(0), "never fewer than you");
            CollectionAssert.AreEqual(Sim.CoopTargets(Sim.CoopMaxMembers), Sim.CoopTargets(500), "never more than you and a full friend list");
            Assert.AreEqual(3_280_000, Sim.CoopTarget(3, 51));
            for (int m = 1; m < Sim.CoopMaxMembers; m++)
                for (int i = 0; i < Sim.CoopBase.Length; i++)
                {
                    Assert.Greater(Sim.CoopTarget(i, m + 1), Sim.CoopTarget(i, m), "a bigger group needs more");
                    Assert.LessOrEqual(Sim.CoopTarget(i, m + 1) / (double)(m + 1), Sim.CoopTarget(i, m) / (double)m, "but no more per head");
                    if (i > 0) Assert.Greater(Sim.CoopTarget(i, m), Sim.CoopTarget(i - 1, m));
                }
            Assert.AreEqual(Sim.CoopBase.Length, Sim.CoopGems.Length);
            Assert.LessOrEqual(Sim.CoopGems.Sum(), 40, "small rewards: the weekly event pays more");
        }

        [Test]
        public void EveryFlightThatPaysCountsItsPassengersBothWays()
        {
            double clock = 1_800_000_000;
            var s = Airport(() => clock);
            long expected = 0;
            s.FlightPaid += (f, paid, onTime) => expected += Content.Aircraft[Content.Routes[f.route].Class].Seats * 2;
            Run(s, 300);
            Assert.Greater(s.State.flightsHandled, 0, "flights have flown");
            Assert.AreEqual(expected, s.CoopMine);
            Assert.AreEqual(expected, s.CoopGroup, "alone, the group is you");
            Assert.AreEqual(1.0, s.CoopShareOfGroup);
        }

        [Test]
        public void TheWeekStartsAgainOnMonday()
        {
            double clock = 1_800_000_000;
            var s = Airport(() => clock);
            int week = s.Week;
            Assert.AreEqual(0, s.CoopMine, "opens the week");
            s.State.coopPassengers = 12000;
            Assert.IsTrue(s.SetCoopGroup(week, 40000, 11000, 3));
            Assert.AreEqual(12000 + 29000, s.CoopGroup, "the friends' part, plus your own count as it is now");
            Assert.AreEqual(3, s.CoopMembers);
            s.ClaimCoop();
            Assert.AreEqual(1, s.CoopClaimed);

            // Monday at midnight (UTC, as the server counts it): a fresh week.
            int today = s.Today;
            while (s.Week == week) clock += 3600;
            Assert.AreEqual(week + 1, s.Week);
            Assert.LessOrEqual(s.Today - today, 7);
            Assert.AreEqual(0, s.CoopMine);
            Assert.AreEqual(0, s.CoopGroup);
            Assert.AreEqual(1, s.CoopMembers);
            Assert.AreEqual(0, s.CoopClaimed);
            Assert.IsFalse(s.SetCoopGroup(week, 99999, 0, 4), "a reply about last week changes nothing");
            Assert.AreEqual(0, s.CoopGroup);
            Assert.AreEqual(1, s.CoopMembers);
        }

        [Test]
        public void EachTierPaysOncePerWeek()
        {
            double clock = 1_800_000_000;
            var s = Airport(() => clock);
            int week = s.Week, gems = s.State.gems;
            Assert.AreEqual(0, s.ClaimCoop(), "nothing reached");
            s.State.coopPassengers = 2500;      // as if flown (the week was opened by the claim above)
            Assert.AreEqual(1, s.CoopWaiting);
            Assert.AreEqual(Sim.CoopGems[0], s.ClaimCoop());
            Assert.AreEqual(0, s.ClaimCoop(), "the same tier doesn't pay twice");
            Assert.AreEqual(gems + Sim.CoopGems[0], s.State.gems);

            // Two friends join in: the goal grows, and the group's total carries it past two more tiers.
            s.SetCoopGroup(week, 60000, 2500, 3);
            CollectionAssert.AreEqual(new long[] { 6500, 26000, 78000, 208000 }, s.CoopGoal);
            Assert.AreEqual(2, s.CoopReached);
            Assert.AreEqual(1, s.CoopWaiting);
            Assert.AreEqual(Sim.CoopGems[1], s.ClaimCoop());
            Assert.AreEqual(0, s.ClaimCoop());

            // More friends: the goal outgrows the total. Tiers reached stay reached; what was claimed doesn't pay again.
            s.SetCoopGroup(week, 60000, 2500, 40);
            Assert.AreEqual(2, s.CoopReached, "reached this week, whatever the goal does now");
            Assert.AreEqual(0, s.CoopWaiting);
            Assert.AreEqual(0, s.ClaimCoop());
            s.SetCoopGroup(week, 60000, 2500, 3);
            Assert.AreEqual(0, s.CoopWaiting, "back to two tiers reached, both claimed");

            // Everything at once: the rest pay one at a time, in order, then nothing.
            s.SetCoopGroup(week, 1_000_000, 2500, 3);
            Assert.AreEqual(2, s.CoopWaiting);
            Assert.AreEqual(Sim.CoopGems[2], s.ClaimCoop());
            Assert.AreEqual(Sim.CoopGems[3], s.ClaimCoop());
            Assert.AreEqual(0, s.ClaimCoop());
            Assert.AreEqual(gems + Sim.CoopGems.Sum(), s.State.gems);

            // Next week, the tiers pay again.
            while (s.Week == week) clock += 3600;
            Assert.AreEqual(0, s.CoopMine);
            s.State.coopPassengers = 2500;
            Assert.AreEqual(Sim.CoopGems[0], s.ClaimCoop());
        }

        [Test]
        public void AFriendJoiningNeverTakesBackATierReached()
        {
            double clock = 1_800_000_000;
            var s = Airport(() => clock);
            int week = s.Week;
            s.State.coopWeek = week; s.State.coopPassengers = 3000;
            Assert.IsTrue(s.SetCoopGroup(week, 3000, 3000, 1));
            Assert.AreEqual(1, s.CoopWaiting, "3,000 alone reaches tier one (2,500)");
            Assert.IsTrue(s.SetCoopGroup(week, 3050, 3000, 2));       // a friend adds 50: the goal becomes 4,500
            CollectionAssert.AreEqual(Sim.CoopTargets(2), s.CoopGoal);
            Assert.AreEqual(1, s.CoopWaiting, "the claim is still there");
            Assert.AreEqual(Sim.CoopGems[0], s.ClaimCoop());
        }

        [Test]
        public void TheServersCountOfYoursWinsWhenItIsHigher()
        {
            double clock = 1_800_000_000;
            var s = Airport(() => clock);
            int week = s.Week;
            s.State.coopWeek = week; s.State.coopPassengers = 1100;     // an older save from earlier in the week
            Assert.IsTrue(s.SetCoopGroup(week, 4000, 4000, 1));
            Assert.AreEqual(4000, s.CoopMine, "the 4,000 the server holds for you, not 1,100");
            Assert.AreEqual(4000, s.CoopGroup);
            Assert.AreEqual(1, s.CoopReached);
        }

        [Test]
        public void TiersLeftUnclaimedAtTheWeeksEndAreKept()
        {
            double clock = 1_800_000_000;
            var s = Airport(() => clock);
            int week = s.Week, gems = s.State.gems;
            s.State.coopWeek = week; s.State.coopPassengers = 100_000;     // every tier reached, none claimed
            Assert.AreEqual(4, s.CoopWaiting);
            while (s.Week == week) clock += 3600;
            Assert.AreEqual(0, s.CoopWaiting, "a new week");
            Assert.AreEqual(Sim.CoopGems.Sum(), s.CoopCarry, "last week's four tiers are still to claim");
            Assert.AreEqual(Sim.CoopGems.Sum(), s.ClaimCoopCarry());
            Assert.AreEqual(0, s.ClaimCoopCarry());
            Assert.AreEqual(gems + Sim.CoopGems.Sum(), s.State.gems);
        }

        [Test]
        public void AReplyIsReadCarefully()
        {
            double clock = 1_800_000_000;
            var s = Airport(() => clock);
            Assert.AreEqual(0, s.CoopMine);
            s.State.coopPassengers = 500;
            s.SetCoopGroup(s.Week, 100, 400, 0);
            Assert.AreEqual(500, s.CoopGroup, "a total under your own count adds nothing");
            Assert.AreEqual(1, s.CoopMembers, "never fewer than you");
            s.SetCoopGroup(s.Week, 5000, -10, 9999);
            Assert.AreEqual(5500, s.CoopGroup);
            Assert.AreEqual(Sim.CoopMaxMembers, s.CoopMembers);
            Assert.AreEqual(500 / 5500.0, s.CoopShareOfGroup, 1e-9);
        }

        [Test]
        public void AnOlderSaveStartsTheWeekClean()
        {
            var st = GameState.New();
            Assert.AreEqual(-1, st.coopWeek);
            Assert.AreEqual(1, st.coopMembers);
            st.coopMembers = 0; st.coopClaimed = -2;
            st.Repair();
            Assert.AreEqual(1, st.coopMembers);
            Assert.AreEqual(0, st.coopClaimed);
            var s = new Sim(st) { RealNow = () => 1_800_000_000 };
            Assert.AreEqual(0, s.CoopMine);
            Assert.AreEqual(s.Week, s.State.coopWeek);
        }

        [Test]
        public void AJointTierNeedsBothHalvesAndSaysWhoHelped()
        {
            double clock = 1_800_000_000;
            var s = Airport(() => clock);
            Assert.AreEqual(Sim.CoopStreaks.Length, Sim.CoopPairGems.Length);
            Assert.AreEqual(Sim.CoopStreaks.Length, Sim.CoopBase.Length, "a run for every passenger tier");

            // On-time departures lengthen your run; the best of the week is kept.
            Run(s, 400);
            int handled = s.State.onTime + s.State.late;
            Assert.Greater(handled, 3);
            Assert.AreEqual(s.State.late == 0 ? handled : s.CoopMyBest, s.CoopMyBest);
            Assert.GreaterOrEqual(s.CoopMyBest, s.CoopStreak);
            Assert.Greater(s.CoopMyBest, 0);

            // Passengers alone are not a joint tier, nor is a run alone.
            s.State.coopPassengers = Sim.CoopTarget(0, 1); s.State.coopBestStreak = 0; s.State.coopStreak = 0; s.State.coopEarned = 0; s.State.coopPairEarned = 0;
            Assert.AreEqual(1, s.CoopReached); Assert.AreEqual(0, s.CoopPairReached);
            s.State.coopPassengers = 0; s.State.coopEarned = 0; s.State.coopBestStreak = Sim.CoopStreaks[0];
            Assert.AreEqual(0, s.CoopPairReached);

            // A friend's run and your passengers: the two halves from two airports.
            s.State.coopBestStreak = 3;
            int week = s.Week;
            Assert.IsTrue(s.SetCoopGroup(week, Sim.CoopTarget(0, 2) + 10, Sim.CoopTarget(0, 2), 2, 3, Sim.CoopStreaks[0] + 2, "Sam", "Sam", 10));
            Assert.AreEqual(1, s.CoopPairReached);
            Assert.AreEqual("Sam", s.CoopStreakBy);
            Assert.AreEqual(Sim.CoopStreaks[0] + 2, s.CoopBestStreak);
            StringAssert.Contains("Sam's airport", s.CoopHelpers(0));
            StringAssert.Contains("you, with Sam", s.CoopHelpers(0));
            int gems = s.State.gems;
            Assert.AreEqual(Sim.CoopPairGems[0], s.ClaimCoopPair());
            Assert.AreEqual(gems + Sim.CoopPairGems[0], s.State.gems);
            Assert.AreEqual(0, s.ClaimCoopPair(), "once");

            // The friend leaves the list: the tier reached stays reached, and the run shown is yours again.
            Assert.IsTrue(s.SetCoopGroup(week, Sim.CoopTarget(0, 2), Sim.CoopTarget(0, 2), 1, 3, 0, "", "", 0));
            Assert.AreEqual(1, s.CoopPairReached);
            Assert.AreEqual("", s.CoopStreakBy);
            StringAssert.Contains("your airport", s.CoopHelpers(0));

            // A second joint tier reached and not claimed waits for next week with the rest.
            s.State.coopPassengers = Sim.CoopTarget(1, 1); s.State.coopBestStreak = Sim.CoopStreaks[1];
            Assert.AreEqual(2, s.CoopPairReached);
            int carry = s.CoopCarry;
            clock += 8 * 86400;
            Assert.AreEqual(0, s.CoopPairReached, "a new week");
            Assert.AreEqual(0, s.CoopMyBest);
            Assert.GreaterOrEqual(s.CoopCarry - carry, Sim.CoopPairGems[1], "the unclaimed joint tier is kept to claim");
        }

        [Test]
        public void ASundayPlayedOfflineIsOwedToTheServerUntilItSaysItHasIt()
        {
            double _clock = 1_800_000_000;
            var s = Airport(() => _clock);
            int w, st; long pax;
            Assert.IsFalse(s.CoopOwed(out w, out pax, out st), "nothing before a week has ended");
            s.State.coopWeek = s.Week; s.State.coopPassengers = 3700; s.State.coopBestStreak = 12;
            int last = s.Week;
            _clock += 7 * 86400;                    // Monday comes with the last report never sent
            Assert.IsTrue(s.CoopOwed(out w, out pax, out st));
            Assert.AreEqual(last, w); Assert.AreEqual(3700, pax); Assert.AreEqual(12, st);
            Assert.AreEqual(0, s.CoopMine, "this week starts at nothing");
            Assert.IsFalse(s.AckCoopPrev(last, 1200, false), "the server holds less than was played: still owed");
            Assert.IsFalse(s.AckCoopPrev(last - 1, 9999, true), "an answer about another week settles nothing");
            Assert.IsTrue(s.CoopOwed(out w, out pax, out st));
            Assert.IsTrue(s.AckCoopPrev(last, 3700, false), "it has all of it");
            Assert.IsFalse(s.CoopOwed(out w, out pax, out st));
        }

        [Test]
        public void WhatIsOwedStopsWhenTheWeekIsFinalOrTooOld()
        {
            double _clock = 1_800_000_000;
            var s = Airport(() => _clock);
            s.State.coopWeek = s.Week; s.State.coopPassengers = 500;
            int last = s.Week;
            _clock += 7 * 86400;
            int w, st; long pax;
            Assert.IsTrue(s.CoopOwed(out w, out pax, out st));
            Assert.IsTrue(s.AckCoopPrev(last, 0, true), "the server has closed that week: nothing more to send");
            Assert.IsFalse(s.CoopOwed(out w, out pax, out st));

            var s2 = Airport(() => _clock);
            s2.State.coopWeek = s2.Week; s2.State.coopPassengers = 500;
            _clock += 21 * 86400;                   // three weeks away: the week it was played in is long closed
            Assert.IsFalse(s2.CoopOwed(out w, out pax, out st));
            Assert.IsFalse(s2.State.coopPrevOwed);
        }
    }
}
