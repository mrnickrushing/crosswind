using Crosswind.Core;
using NUnit.Framework;

namespace Crosswind.Tests
{
    /// <summary>Real-money purchases: paid out once per transaction, delivered after a crash, restored on a new phone.</summary>
    public class StoreTests
    {
        double _clock;

        Sim Airport()
        {
            _clock = 1_800_000_000;
            var s = new Sim(GameState.New()) { BuildTimeScale = 0 };
            s.RealNow = () => _clock;
            return s;
        }

        [Test]
        public void PrivacyOptionsInvalidateCachedAndInFlightAds()
        {
            var consent = new AdConsent();
            int old = consent.Revision;
            Assert.IsTrue(consent.Allows(old, true));
            consent.Open();
            Assert.IsFalse(consent.Allows(old, true));
            Assert.IsFalse(consent.Allows(consent.Revision, true));
            consent.Close();
            Assert.IsFalse(consent.Allows(old, true), "a load from before the form stays stale");
            Assert.IsFalse(consent.Allows(consent.Revision, false));
            Assert.IsTrue(consent.Allows(consent.Revision, true));
        }

        [Test]
        public void TheTimeWarpPreviewIsWhatTheWarpDoes()
        {
            var s = Airport();
            s.State.incomeRate = 50;                    // 50 a second
            s.State.money = 1e6;
            int level = s.Level("runway");
            s.State.builds.Add(new BuildJob { facility = "runway", doneAt = _clock + 3600, total = 3600 });     // an hour to go: inside a two-hour warp
            s.State.loanOwed = 1000; s.State.loanTotal = 1000;
            double before = s.State.money;
            var p = s.PreviewWarp(2 * 3600);
            Assert.AreEqual(before, s.State.money, "a preview changes nothing");
            Assert.AreEqual(1000, s.State.loanOwed);
            Assert.That(p.Finishes, Has.Some.StartsWith(Content.Facilities["runway"].Name));
            Assert.AreEqual(1000, p.ToBank, 0.01, "the bank's share comes out first");
            s.Warp(2 * 3600);
            Assert.AreEqual(before + p.Money, s.State.money, 1, "it pays what it said");
            s.Tick(0.1f);
            Assert.IsNull(s.Building("runway"), "and the runway is finished");
            Assert.AreEqual(level + 1, s.Level("runway"));
        }

        [Test]
        public void EveryProductSaysWhatIsSpentAndWhatIsKept()
        {
            var s = Airport();
            foreach (var prod in Sim.Products)
            {
                var once = new System.Collections.Generic.List<string>(); var keep = new System.Collections.Generic.List<string>();
                s.ProductContents(prod, once, keep);
                Assert.IsTrue(once.Count + keep.Count > 0, prod.Id + " says what it gives");
                if (prod.Once) Assert.IsNotEmpty(keep, prod.Id + " is bought once and kept: it must say what is kept");
            }
        }

        [Test]
        public void TheExpressLaneGivesAdvertRewardsWithinTheSameDailyLimit()
        {
            var s = Airport();
            Assert.IsFalse(s.AdFree);
            Assert.IsTrue(s.Grant(Sim.AdPass, "tx-pass"));
            Assert.IsTrue(s.AdFree);
            int boosts = 0;
            while (s.AdOffered(AdReward.Boost) && s.BoostByAd()) { boosts++; s.State.boostUntil = 0; }
            Assert.AreEqual(Sim.AdsPerDay, boosts, "no more than the adverts would have given");
            Assert.AreEqual(0, s.AdsLeft);
            // Kept for good: a restore brings it back.
            var again = Airport();
            Assert.AreEqual(1, again.RestoreOwned(new[] { Sim.AdPass }));
            Assert.IsTrue(again.AdFree);
        }

        [Test]
        public void ATransactionPaysOnce()
        {
            var s = Airport(); int gems = s.State.gems;
            Assert.IsTrue(s.Grant("crosswind.gems.small", "tx1"));
            Assert.IsFalse(s.Grant("crosswind.gems.small", "tx1"));
            Assert.AreEqual(gems + 80, s.State.gems);
            Assert.IsTrue(s.Grant("crosswind.gems.small", "tx2"), "a second purchase is a new transaction");
            Assert.AreEqual(gems + 160, s.State.gems);
        }

        [Test]
        public void APurchaseCutShortArrivesLater()
        {
            var s = Airport(); int gems = s.State.gems;
            s.BeginPurchase("crosswind.gems.medium");
            Assert.IsTrue(s.HasPendingPurchases);
            _clock += 30;
            var got = s.ReconcilePurchases(new[] { new StoreReceipt("crosswind.gems.medium", "tx9", _clock - 20) });
            Assert.AreEqual(1, got.Count);
            Assert.AreEqual(gems + 500, s.State.gems);
            Assert.IsFalse(s.HasPendingPurchases);
            Assert.AreEqual(0, s.ReconcilePurchases(new[] { new StoreReceipt("crosswind.gems.medium", "tx9", _clock - 20) }).Count);
            Assert.AreEqual(gems + 500, s.State.gems);
        }

        [Test]
        public void AnOldPurchaseFromAnotherPhoneIsNotPaidAgain()
        {
            var s = Airport(); int gems = s.State.gems;
            s.BeginPurchase("crosswind.gems.small");
            var got = s.ReconcilePurchases(new[] { new StoreReceipt("crosswind.gems.small", "old", _clock - 86400) });
            Assert.AreEqual(0, got.Count);
            Assert.AreEqual(gems, s.State.gems);
            Assert.IsTrue(s.HasPendingPurchases, "still waiting for the real one");
            _clock += Sim.PendingFor + 1;
            s.ReconcilePurchases(new StoreReceipt[0]);
            Assert.IsFalse(s.HasPendingPurchases, "given up after a week");
        }

        [Test]
        public void AnOlderReceiptNeverUsesUpANewAttempt()
        {
            // The fourth audit's case: a receipt this save has never seen, stamped a minute before a new order, turned
            // up first. It was paid against the new attempt, and the order's own receipt was then ignored.
            var s = Airport();
            string a = s.BeginPurchase("crosswind.gems.small");
            var older = new StoreReceipt("crosswind.gems.small", "tx-older", _clock - 60);
            _clock += 30;
            Assert.IsEmpty(s.ReconcilePurchases(new[] { older }), "it may be another order: nothing is paid yet");
            Assert.IsTrue(s.HasPendingPurchases, "and the attempt is still watched");
            _clock += 30;
            var real = new StoreReceipt("crosswind.gems.small", "tx-real", _clock - 55);
            Assert.AreEqual(1, s.ReconcilePurchases(new[] { older, real }).Count, "the order's own receipt is paid");
            Assert.AreEqual(80, s.State.gems);
            Assert.IsTrue(s.Granted("tx-real"));
            Assert.IsFalse(s.Granted("tx-older"), "the older one was somebody else's order");
            Assert.IsFalse(s.HasPendingPurchases);
            Assert.IsNotNull(a);
        }

        [Test]
        public void AReceiptTheStoreAlreadyListedIsNeverTakenForANewOrder()
        {
            var s = Airport();
            var listed = new StoreReceipt("crosswind.gems.small", "tx-listed", _clock - 10);      // bought on another device ten seconds ago
            s.BeginPurchase("crosswind.gems.small", new[] { listed });
            _clock += Sim.AmbiguousWait + 60;
            Assert.IsEmpty(s.ReconcilePurchases(new[] { listed }), "however long the attempt waits");
            Assert.AreEqual(0, s.State.gems);
            var real = new StoreReceipt("crosswind.gems.small", "tx-real", _clock - 30);
            Assert.AreEqual(1, s.ReconcilePurchases(new[] { listed, real }).Count);
            Assert.AreEqual(80, s.State.gems);
        }

        [Test]
        public void APhoneWithAFastClockIsPaidOnceAndTheAttemptIsThenClosed()
        {
            // The phone's clock runs more than an hour fast, so the order's receipt looks older than the attempt. The list was
            // read before the attempt began and did not have it: that is enough to know whose it is.
            var s = Airport();
            s.BeginPurchase("crosswind.gems.small", new StoreReceipt[0]);
            var early = new StoreReceipt("crosswind.gems.small", "tx-early", _clock - 4300);
            Assert.AreEqual(1, s.ReconcilePurchases(new[] { early }).Count);
            Assert.AreEqual(80, s.State.gems);
            Assert.IsFalse(s.HasPendingPurchases, "and that was the attempt's one payout");
            Assert.AreEqual(0, s.ReconcilePurchases(new[] { early }).Count);
            Assert.AreEqual(80, s.State.gems, "never two payouts for one attempt");
        }

        [Test]
        public void OneAttemptIsOnePayoutHoweverManyReceiptsTurnUp()
        {
            var s = Airport();
            s.BeginPurchase("crosswind.gems.small", new StoreReceipt[0]);
            var one = new StoreReceipt("crosswind.gems.small", "tx-one", _clock - 4);
            var two = new StoreReceipt("crosswind.gems.small", "tx-two", _clock + 1);
            _clock += 4;
            Assert.AreEqual(1, s.ReconcilePurchases(new[] { one, two }).Count);
            Assert.AreEqual(80, s.State.gems);
            Assert.IsFalse(s.HasPendingPurchases);
            Assert.AreEqual(0, s.ReconcilePurchases(new[] { one, two }).Count);
            Assert.AreEqual(80, s.State.gems);
        }

        [Test]
        public void OnePaymentUnderTwoIdsIsPaidOnce()
        {
            // The store's answer names the payment its way, RevenueCat's list another. An earlier declined try is still open: it
            // used to take the list's line and be paid as well.
            var s = Airport();
            const string product = "crosswind.gems.small";
            s.BeginPurchase(product, new StoreReceipt[0]);
            _clock += 60;
            string paid = s.BeginPurchase(product, new StoreReceipt[0]);
            _clock += 5;
            Assert.IsTrue(s.Grant(product, "GPA.1234", attempt: paid));
            var listed = new StoreReceipt(product, "rc-77", _clock - 2);
            Assert.AreEqual(0, s.ReconcilePurchases(new[] { listed }).Count);
            Assert.AreEqual(80, s.State.gems);
            Assert.IsFalse(s.PurchaseUnplaced, "nor shown as a payment that never arrived");
        }

        [Test]
        public void OnePaymentUnderTwoIdsIsCarriedToAnotherSaveOnce()
        {
            var s = Airport();
            const string product = "crosswind.gems.small";
            var before = GameState.New();
            string attempt = s.BeginPurchase(product, new StoreReceipt[0]);
            Assert.IsTrue(s.Grant(product, "GPA.1234", attempt: attempt));
            s.ReconcilePurchases(new[] { new StoreReceipt(product, "rc-77", _clock + 1) });
            int had = before.gems;
            Sim.CarryPurchases(s.State, before);
            Assert.AreEqual(had + 80, before.gems);
        }

        [Test]
        public void ADeclinedTryDoesNotKeepTheNextPaymentFromArriving()
        {
            var s = Airport();
            const string product = "crosswind.gems.small";
            s.BeginPurchase(product, new StoreReceipt[0]);      // declined: the attempt stays open
            _clock += 60;
            s.BeginPurchase(product, new StoreReceipt[0]);      // paid, and the app died before the answer
            Assert.AreEqual(1, s.ReconcilePurchases(new[] { new StoreReceipt(product, "tx", _clock + 3) }).Count);
            Assert.AreEqual(80, s.State.gems);
        }

        [Test]
        public void AnotherPhonesOldHistoryIsNeitherPaidNorRecorded()
        {
            var s = Airport();
            var old = new StoreReceipt("crosswind.gems.small", "tx-last-year", _clock - 400 * 86400.0);
            Assert.AreEqual(0, s.ReconcilePurchases(new[] { old }).Count);
            s.BeginPurchase("crosswind.gems.small", new[] { old }); _clock += 2;
            var real = new StoreReceipt("crosswind.gems.small", "tx-real", _clock);
            Assert.AreEqual(1, s.ReconcilePurchases(new[] { old, real }).Count);
            Assert.AreEqual(1, s.PurchaseLog.Count);
            Assert.IsFalse(s.PurchaseUnplaced);
        }

        [Test]
        public void TwoQuickPurchasesEachGetTheirOwnReceipt()
        {
            var s = Airport();
            s.BeginPurchase("crosswind.gems.small"); _clock += 3;
            var r1 = new StoreReceipt("crosswind.gems.small", "tx-1", _clock); _clock += 100;
            s.BeginPurchase("crosswind.gems.small"); _clock += 3;
            var r2 = new StoreReceipt("crosswind.gems.small", "tx-2", _clock);
            Assert.AreEqual(1, s.ReconcilePurchases(new[] { r1 }).Count, "the first receipt settles the first attempt");
            Assert.IsTrue(s.HasPendingPurchases, "the second is still owed");
            Assert.AreEqual(1, s.ReconcilePurchases(new[] { r2, r1 }).Count);
            Assert.AreEqual(160, s.State.gems);
            Assert.IsFalse(s.HasPendingPurchases);
            Assert.AreEqual(0, s.ReconcilePurchases(new[] { r1, r2 }).Count, "and neither pays twice");
        }

        [Test]
        public void OverlappingOrdersArePaidOncePerReceipt()
        {
            var s = Airport();
            const string product = "crosswind.gems.small";
            s.BeginPurchase(product);
            _clock += 1;
            string second = s.BeginPurchase(product);
            var receipt = new StoreReceipt(product, "second", ++_clock);
            Assert.IsEmpty(s.ReconcilePurchases(new[] { receipt }, product), "the store's own answer is still to come");
            Assert.AreEqual(1, s.ReconcilePurchases(new[] { receipt }).Count);
            Assert.IsTrue(Sim.PurchaseResultMatches(product, receipt.Product, receipt.Transaction));
            Assert.IsFalse(Sim.PurchaseResultMatches("crosswind.warp", receipt.Product, receipt.Transaction));
            Assert.IsFalse(s.Grant(product, "second", attempt: second), "already paid");
            Assert.IsTrue(s.Grant(product, "first", attempt: second));
            Assert.AreEqual(160, s.State.gems);
        }

        [Test]
        public void RelaunchRecoversACompleteBatchOfOverlappingOrders()
        {
            var s = Airport();
            const string product = "crosswind.gems.small";
            s.BeginPurchase(product);
            s.BeginPurchase(product);
            var first = new StoreReceipt(product, "first", ++_clock);
            var second = new StoreReceipt(product, "second", _clock);
            Assert.AreEqual(1, s.ReconcilePurchases(new[] { second }).Count);
            Assert.AreEqual(1, s.ReconcilePurchases(new[] { second, first }).Count);
            Assert.AreEqual(160, s.State.gems);
            Assert.IsFalse(s.HasPendingPurchases);
        }

        [Test]
        public void PaidOrdersMissingFromTheChosenSaveCarryExactlyOnce()
        {
            var here = Airport();
            const string product = "crosswind.gems.small";
            var attempt = here.BeginPurchase(product);
            var cloud = GameState.New();
            cloud.pending.Add(here.State.pending[0]);
            here.Grant(product, "paid", attempt: attempt);
            here.State.purchaseLog.Clear(); // the recent history may have rolled over
            int gems = cloud.gems;
            Sim.CarryPurchases(here.State, cloud);
            Sim.CarryPurchases(here.State, cloud);
            var there = new Sim(cloud);
            Assert.AreEqual(gems + 80, cloud.gems);
            Assert.IsFalse(there.HasPendingPurchases);
            Assert.IsFalse(there.Grant(product, "paid", attempt: attempt));
        }

        [Test]
        public void AnAnswerThatComesAfterItsReceiptWasPaidGivesNothingMore()
        {
            var s = Airport();
            string a = s.BeginPurchase("crosswind.gems.small"); _clock += 2;
            var r = new StoreReceipt("crosswind.gems.small", "tx-1", _clock);
            Assert.AreEqual(1, s.ReconcilePurchases(new[] { r }).Count);
            Assert.IsFalse(s.Grant("crosswind.gems.small", "tx-1", attempt: a), "the lost answer arrives late");
            Assert.AreEqual(80, s.State.gems);
        }

        [Test]
        public void CancellingStopsTheWatch()
        {
            var s = Airport();
            s.BeginPurchase("crosswind.double");
            s.EndPurchase("crosswind.double");
            Assert.IsFalse(s.HasPendingPurchases);
            s.BeginPurchase("no.such.product");
            Assert.IsFalse(s.HasPendingPurchases);
        }

        [Test]
        public void CancellingASecondTryLeavesTheFirstToArrive()
        {
            var s = Airport(); int gems = s.State.gems;
            string first = s.BeginPurchase("crosswind.gems.medium");      // the App Store never answers this one
            _clock += 60;
            string second = s.BeginPurchase("crosswind.gems.medium");     // tried again, then cancelled
            Assert.AreNotEqual(first, second);
            s.EndAttempt(second);
            Assert.IsTrue(s.HasPendingPurchases, "the first attempt is still watched");
            _clock += 600;
            var got = s.ReconcilePurchases(new[] { new StoreReceipt("crosswind.gems.medium", "late-tx", _clock - 640) });
            Assert.AreEqual(1, got.Count, "its late receipt pays");
            Assert.AreEqual(gems + 500, s.State.gems);
            Assert.IsFalse(s.HasPendingPurchases);
        }

        [Test]
        public void APackRestoredBeforeItsPurchaseSettlesStillPaysItsGems()
        {
            var s = Airport(); int gems = s.State.gems;
            s.BeginPurchase("crosswind.starter");
            _clock += 30;
            Assert.AreEqual(1, s.RestoreOwned(new[] { "crosswind.starter" }), "the account shows it owned before the purchase is settled");
            Assert.IsTrue(s.Owns("crosswind.starter"));
            Assert.AreEqual(gems, s.State.gems);
            var got = s.ReconcilePurchases(new[] { new StoreReceipt("crosswind.starter", "pack-tx", _clock - 10) });
            Assert.AreEqual(1, got.Count);
            Assert.AreEqual(gems + 300, s.State.gems, "the paid purchase still brings its 300 gems");
            Assert.IsFalse(s.HasPendingPurchases);
            Assert.IsFalse(s.Grant("crosswind.starter", "pack-tx-2"), "and never twice");
            Assert.AreEqual(gems + 300, s.State.gems);
        }

        [Test]
        public void AnOlderSavesPacksCountAsPaid()
        {
            var st = GameState.New(); st.oncePaidSet = false; st.owned.Add("crosswind.starter");
            st.pending.Add(new PendingPurchase { product = "crosswind.gems.small", since = 1_800_000_000 });
            var s = new Sim(st) { BuildTimeScale = 0 }; _clock = 1_800_000_000; s.RealNow = () => _clock;
            st.Repair();
            Assert.Contains("crosswind.starter", st.oncePaid, "its gems came with it back then");
            Assert.IsFalse(string.IsNullOrEmpty(st.pending[0].attempt), "an older pending purchase gets an attempt id");
            int gems = st.gems;
            Assert.IsFalse(s.Grant("crosswind.starter", "again"));
            Assert.AreEqual(gems, st.gems);
        }

        [Test]
        public void OneTimePurchasesComeBackOnANewPhone()
        {
            var s = Airport(); int gems = s.State.gems;
            Assert.AreEqual(2, s.RestoreOwned(new[] { "crosswind.starter", "crosswind.double", "crosswind.gems.large", "something.else" }));
            Assert.IsTrue(s.Owns("crosswind.starter")); Assert.IsTrue(s.Owns("crosswind.double"));
            Assert.AreEqual(gems, s.State.gems, "a restore brings the crew back, never the pack's gems again");
            Assert.AreEqual(0, s.RestoreOwned(new[] { "crosswind.starter", "crosswind.double" }));
            Assert.AreEqual(gems, s.State.gems);
        }

        [Test]
        public void ErasingAndRestoringMintsNoGems()
        {
            var s = Airport(); int gems = s.State.gems;
            Assert.IsTrue(s.Grant("crosswind.starter", "tx-pack"));
            Assert.AreEqual(gems + 300, s.State.gems, "the purchase itself pays the gems");
            var fresh = Airport(); int start = fresh.State.gems;      // Erase everything, then RESTORE
            Assert.AreEqual(1, fresh.RestoreOwned(new[] { "crosswind.starter" }));
            Assert.IsTrue(fresh.Owns("crosswind.starter"));
            Assert.AreEqual(start, fresh.State.gems);
        }

        [Test]
        public void AnOlderSaveHasNoPendingList()
        {
            var s = Airport();
            s.State.pending = null;
            s.State.Repair();
            Assert.IsFalse(s.HasPendingPurchases);
        }

        [Test]
        public void AnOrderStillOpenFollowsThePlayerIntoTheSaveTheyChoose()
        {
            // Bought on this phone, then "continue from your other device" accepted before the store answered.
            var here = Airport();
            string a = here.BeginPurchase("crosswind.gems.small", new StoreReceipt[0]);
            var cloud = GameState.New(); cloud.gems = 7;
            Sim.CarryPurchases(here.State, cloud);
            var there = new Sim(cloud) { RealNow = () => _clock };
            Assert.IsTrue(there.HasPendingPurchases);
            _clock += 5;
            // The store's answer for that attempt lands in the chosen save, once.
            Assert.IsTrue(there.Grant("crosswind.gems.small", "tx-1", attempt: a));
            Assert.AreEqual(87, there.State.gems);
            Assert.IsFalse(there.HasPendingPurchases);
            Assert.AreEqual(0, there.ReconcilePurchases(new[] { new StoreReceipt("crosswind.gems.small", "tx-1", _clock) }).Count);
            Sim.CarryPurchases(here.State, cloud);
            Assert.AreEqual(0, cloud.pending.Count, "carrying again does not reopen a settled attempt");
        }

        [Test]
        public void RecoveryThenALateAnswerFromTheStorePaysTheAttemptOnce()
        {
            // The recheck's race: an older unseen receipt settles the attempt after the wait; then the store's own
            // answer for that attempt arrives with the real receipt and went through Grant a second time.
            var s = Airport();
            string a = s.BeginPurchase("crosswind.gems.small", new StoreReceipt[0]);
            var older = new StoreReceipt("crosswind.gems.small", "tx-older", _clock - 60);
            _clock += Sim.AmbiguousWait + 1;
            Assert.AreEqual(1, s.ReconcilePurchases(new[] { older }).Count);
            Assert.AreEqual(80, s.State.gems);
            Assert.IsTrue(s.AttemptSettled(a));
            _clock += 30;
            Assert.IsFalse(s.Grant("crosswind.gems.small", "tx-real", attempt: a), "the attempt has had its payout");
            Assert.AreEqual(80, s.State.gems);
            Assert.IsFalse(s.Granted("tx-real"));
            Assert.IsTrue(s.PurchaseUnplaced, "and the late one is on record");
            Assert.AreEqual("tx-real", s.PurchaseLog[0].transaction);
            Assert.AreEqual(Sim.PurchaseUnmatched, s.PurchaseLog[0].status);
            // It is never taken for a later attempt either, even one that could not read the store's list.
            _clock += 60;
            s.BeginPurchase("crosswind.gems.small");
            _clock += Sim.AmbiguousWait + 1;
            Assert.AreEqual(0, s.ReconcilePurchases(new[] { older, new StoreReceipt("crosswind.gems.small", "tx-real", _clock - Sim.AmbiguousWait - 50) }).Count);
            Assert.AreEqual(80, s.State.gems);
            // The outcome is in the save (SaveTests checks every saved class is serializable), not in memory.
            var again = new Sim(s.State) { RealNow = () => _clock };
            Assert.IsTrue(again.AttemptSettled(a));
            Assert.IsFalse(again.Grant("crosswind.gems.small", "tx-real", attempt: a));
            Assert.AreEqual(80, again.State.gems);
        }

        [Test]
        public void TheStoresAnswerThenALateReceiptPaysOnceAndIsStillRecordedWithNothingPending()
        {
            // The other order: the store answers, the attempt is paid and closed; an unseen receipt then turns up in
            // the account with no attempt open. Receipts are still read (WatchingReceipts), and it is written down.
            var s = Airport();
            string a = s.BeginPurchase("crosswind.gems.small", new StoreReceipt[0]);
            _clock += 3;
            Assert.IsTrue(s.Grant("crosswind.gems.small", "tx-real", attempt: a));
            Assert.IsFalse(s.HasPendingPurchases);
            Assert.IsTrue(s.WatchingReceipts, "the app keeps reading receipts for a while after an attempt");
            var stray = new StoreReceipt("crosswind.gems.small", "tx-stray", _clock + 20);
            _clock += 60;
            Assert.AreEqual(0, s.ReconcilePurchases(new[] { new StoreReceipt("crosswind.gems.small", "tx-real", _clock - 57), stray }).Count);
            Assert.AreEqual(80, s.State.gems);
            Assert.IsTrue(s.PurchaseUnplaced);
            Assert.AreEqual("tx-stray", s.PurchaseLog[0].transaction);
            Assert.IsFalse(s.Grant("crosswind.gems.small", "tx-real", attempt: a), "a duplicate answer gives nothing");
            Assert.AreEqual(80, s.State.gems);
            _clock += Sim.PendingFor;
            Assert.IsFalse(s.WatchingReceipts, "and stops once the attempt is long past");
        }
    }
}
