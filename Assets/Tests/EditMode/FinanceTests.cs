using Crosswind.Core;
using NUnit.Framework;

namespace Crosswind.Tests
{
    public class FinanceTests
    {
        static Sim Fresh(int stars = 3) { var s = new Sim(GameState.New()); s.RealNow = () => 1_800_000_000; s.BuildTimeScale = 0; s.State.ratingXp = Content.StarXp[stars]; return s; }

        [Test]
        public void FeePolicyTradesPayAgainstFlightsAndGoodwill()
        {
            var early = Fresh(2);
            Assert.IsFalse(early.SetFees(4), "opens at three stars");
            var s = Fresh();
            Assert.AreEqual(1f, s.FeePay); Assert.AreEqual(1f, s.FeeFlights);
            Assert.IsTrue(s.SetFees(4));
            Assert.Greater(s.FeePay, 1f); Assert.Less(s.FeeFlights, 1f); Assert.Less(s.FeeMoodPerFlight, 0f);
            Assert.IsTrue(s.SetFees(0));
            Assert.Less(s.FeePay, 1f); Assert.Greater(s.FeeFlights, 1f); Assert.Greater(s.FeeMoodPerFlight, 0f);
            for (int i = 0; i < 5; i++) Assert.IsNotEmpty(Sim.FeeBlurb(i));
        }

        [Test]
        public void ALoanIsRepaidFromAFifthOfEveryPayment()
        {
            var s = Fresh();
            s.State.money = 1e5; s.Hire("fuel");
            double before = s.State.money;
            Assert.IsTrue(s.TakeLoan("bridge"));
            double lent = s.State.money - before;
            Assert.Greater(lent, 0);
            Assert.AreEqual(System.Math.Floor(lent * 1.08), s.State.loanOwed, 1e-6);
            Assert.IsFalse(s.TakeLoan("growth"), "one at a time");
            double owed = s.State.loanOwed;
            for (int i = 0; i < 4000; i++) s.Tick(0.25f);
            Assert.Less(s.State.loanOwed, owed, "flights pay it down");
            s.State.money = 1e9;
            Assert.IsTrue(s.RepayLoan());
            Assert.IsFalse(s.InDebt);
            Assert.IsNull(s.LoanBlocked(Sim.Loans[1]));
        }

        [Test]
        public void WithALoanTheAwayPayoutSaysWhatReachesTheAirport()
        {
            var s = Fresh();
            s.State.money = 1e5;
            Assert.IsTrue(s.TakeLoan("bridge"));
            s.State.awayOwed = 1000; s.State.awayFor = 3600;
            double bank = s.BankShare(1000), money = s.State.money;
            Assert.AreEqual(200, bank, 1e-6, "a fifth to the bank");
            double got = s.CollectAway();
            Assert.AreEqual(1000 - bank, got, 1e-6, "COLLECT reports what was banked");
            Assert.AreEqual(money + got, s.State.money, 1e-6, "and that is what arrived");
        }

        [Test]
        public void ASoldPieceNeverGivesBackMoreThanHalfItsPrice()
        {
            var s = Fresh(5);
            s.State.money = 1e9;
            string id = Sim.Amenities[0].Id;
            Assert.IsTrue(s.PlaceAnywhere(id), "placed");
            var p = s.State.terminal[s.State.terminal.Count - 1];
            Assert.Greater(p.paid, 0, "what it cost is kept");
            p.paid = 10;                              // bought at a blueprint's or a discount's price
            Assert.LessOrEqual(s.SellValue(p), 5);
        }

        [Test]
        public void IncomeIsBrokenDownBySource()
        {
            var s = Fresh();
            s.State.money = 1e5; s.Hire("fuel");
            for (int i = 0; i < 4000; i++) s.Tick(0.25f);
            double sum = 0; foreach (var v in s.State.incomeBy) { Assert.GreaterOrEqual(v, 0); sum += v; }
            Assert.Greater(sum, 0);
            Assert.Greater(s.State.incomeBy[0], 0, "landing fees");
        }
    }
}
