using System;
using System.Collections.Generic;

namespace Crosswind.Core
{
    /// <summary>Something sold for real money. Ids are the App Store product ids.</summary>
    public sealed class ProductDef
    {
        public string Id, Name, Blurb, FallbackPrice;
        public int Gems;
        public double WarpHours;        // a time warp: this many hours of income now, and every timer that far on
        public bool Once;               // non-consumable: bought once, restored on a new phone
    }

    /// <summary>A purchase this device started and hasn't been paid out for yet.</summary>
    [Serializable]
    public sealed class PendingPurchase
    {
        public string product;
        public double since;            // real time it was started
        public string attempt = "";     // this attempt's own id: a second try at the same product is a separate entry
        /// <summary>The account's transactions for this product that the store already listed when the attempt began:
        /// none of them can be this order (<see cref="knew"/>: the list was read; false on older saves and offline).</summary>
        public List<string> known = new List<string>();
        public bool knew;
        public string loose = "";       // no longer used (kept so older saves read)
    }

    /// <summary>A purchase attempt that has had its payout, and the transaction that paid it (Sim.Settle).</summary>
    [Serializable]
    public sealed class SettledAttempt
    {
        public string attempt = "", transaction = "";
        public double at;
    }

    /// <summary>One line of the purchase record (Sim.PurchaseLog).</summary>
    [Serializable]
    public sealed class PurchaseNote
    {
        public string product = "", transaction = "";
        public double at;               // real time of the purchase, seconds
        public int status;              // Sim.PurchasePaid, PurchaseLate (settled by an earlier-stamped receipt), PurchaseUnmatched (not paid)
    }

    /// <summary>One App Store transaction as the platform store reports it.</summary>
    public readonly struct StoreReceipt
    {
        public readonly string Product, Transaction;
        public readonly double At;      // real time of purchase, seconds
        public StoreReceipt(string product, string transaction, double at) { Product = product; Transaction = transaction; At = at; }
    }

    /// <summary>
    /// The shop. Purchases go through the platform (the game layer); this is what each one gives, granted once per
    /// transaction id so a retry or a restore never pays twice. Everything sold is a speed-up or a convenience:
    /// gems are also earned by playing, and nothing in the game needs a purchase.
    /// </summary>
    public sealed partial class Sim
    {
        public static readonly List<ProductDef> Products = new List<ProductDef>
        {
            new ProductDef { Id = "crosswind.gems.small", Name = "Handful of Gems", Blurb = "80 gems", Gems = 80, FallbackPrice = "$1.99" },
            new ProductDef { Id = "crosswind.gems.medium", Name = "Case of Gems", Blurb = "500 gems: best for a first upgrade spree", Gems = 500, FallbackPrice = "$9.99" },
            new ProductDef { Id = "crosswind.gems.large", Name = "Vault of Gems", Blurb = "1,400 gems", Gems = 1400, FallbackPrice = "$19.99" },
            new ProductDef { Id = "crosswind.starter", Name = "Founder's Pack", Blurb = "300 gems now and a third building crew for good. One time only.", Gems = 300, Once = true, FallbackPrice = "$4.99" },
            new ProductDef { Id = "crosswind.warp", Name = "Time Warp", Blurb = "Two hours in a moment: two hours of income now, and every build, study and timer two hours further on.", WarpHours = 2, FallbackPrice = "$0.99" },
            new ProductDef { Id = "crosswind.double", Name = "Golden Runway", Blurb = "All income doubled, for good, at every airport.", Once = true, FallbackPrice = "$9.99" },
            new ProductDef { Id = AdPass, Name = "Express Lane", Blurb = "Every advert reward without the advert: boosts and doubled earnings in one tap, for good. The same few a day.", Once = true, FallbackPrice = "$4.99" },
        };

        public bool Owns(string product) { return State.owned.Contains(product); }

        /// <summary>The Express Lane: rewarded adverts' rewards without the advert (same daily limits).</summary>
        public const string AdPass = "crosswind.adpass";
        public bool AdFree { get { return Owns(AdPass); } }

        public static bool PurchaseResultMatches(string requested, string returned, string transaction)
        {
            return Product(requested) != null && requested == returned && !string.IsNullOrEmpty(transaction);
        }

        /// <summary>Grants a purchase (idempotent per transaction). Returns false if it gave nothing (this transaction was
        /// already granted, or a one-time purchase already owned with its contents paid). A restore (<paramref name="restored"/>)
        /// brings back what is kept for good (the crew, the doubled income) but not a pack's gems: those come only with a
        /// paid transaction, so erasing the game and restoring can't mint more. A one-time pack's gems are tracked apart from
        /// owning it (<c>State.oncePaid</c>): a restore that arrives before its own purchase is settled still lets that
        /// purchase pay them. <paramref name="attempt"/>: the purchase attempt this settles (null: the oldest for the product).</summary>
        public bool Grant(string product, string transaction, bool restored = false, string attempt = null)
        {
            var p = Products.Find(x => x.Id == product);
            if (p == null) return false;
            // One payout for each attempt, whichever path gets there first (the store's answer or recovery): an attempt
            // that was already settled by another transaction pays nothing more. The late transaction is written in
            // the purchase record as not added, with its reference, and is never taken for a later attempt.
            if (!restored && !string.IsNullOrEmpty(attempt))
            {
                var done = State.settled.Find(x => x.attempt == attempt);
                if (done != null)
                {
                    if (!string.IsNullOrEmpty(transaction) && done.transaction != transaction && !State.transactions.Contains(transaction))
                        LogPurchase(product, transaction, RealNow(), PurchaseUnmatched);
                    return false;
                }
            }
            if (!string.IsNullOrEmpty(transaction)) { if (State.transactions.Contains(transaction)) return false; State.transactions.Add(transaction); }
            if (!restored && !string.IsNullOrEmpty(transaction))
                State.paidPurchases.Add(new PurchaseNote { product = product, transaction = transaction, at = RealNow(), status = PurchasePaid });
            if (!restored && !string.IsNullOrEmpty(transaction) && !State.purchaseLog.Exists(x => x.transaction == transaction)) LogPurchase(product, transaction, RealNow(), PurchasePaid);
            bool gave = false;
            if (p.Once && !State.owned.Contains(product)) { State.owned.Add(product); gave = true; }
            if (!restored)
            {
                if (!p.Once) { State.gems += p.Gems; if (p.WarpHours > 0) Warp(p.WarpHours * 3600); gave = true; }
                else if (p.Gems > 0 && !State.oncePaid.Contains(product)) { State.gems += p.Gems; State.oncePaid.Add(product); gave = true; }
            }
            if (!restored)
            {
                if (attempt == null) { int i = State.pending.FindIndex(x => x.product == product); attempt = i >= 0 ? State.pending[i].attempt : ""; }
                Settle(attempt, transaction);
            }
            if (gave) Changed?.Invoke();
            return gave;
        }

        /// <summary>What a time warp would do if bought now: the money it pays (after the bank's share), and what it finishes.</summary>
        public sealed class WarpPreview
        {
            public double Money, ToBank;
            public readonly List<string> Finishes = new List<string>();
        }

        /// <summary>Everything a warp of this long would bring, worked out without changing anything.</summary>
        public WarpPreview PreviewWarp(double seconds)
        {
            var p = new WarpPreview();
            double got = WarpEarnings(seconds);
            p.ToBank = InDebt ? Math.Min(State.loanOwed, got * LoanShare) : 0;
            p.Money = got - p.ToBank;
            double now = RealNow();
            foreach (var b in State.builds)
                if (b.doneAt - now <= seconds) p.Finishes.Add(Content.Facilities[b.facility].Name + " level " + (Level(b.facility) + 1));
            if (State.research != null && State.research.doneAt - now <= seconds) p.Finishes.Add(Content.ResearchById(State.research.id).Name + " (research)");
            if (!FreeCrateReady && State.freeCrateAt - now <= seconds) p.Finishes.Add("the free crate");
            if (ContractsOpen && State.marketAt - now <= seconds) p.Finishes.Add("new contract offers");
            return p;
        }

        /// <summary>What a product gives, split into what is spent once and what is kept for good (the purchase card).</summary>
        public void ProductContents(ProductDef p, List<string> once, List<string> forGood)
        {
            if (p.Gems > 0) once.Add(p.Gems + " gems");
            if (p.WarpHours > 0) once.Add(p.WarpHours + " hours of the airport in a moment");
            if (p.Id == "crosswind.starter") forGood.Add("a third building crew: three builds at once, at every airport");
            if (p.Id == "crosswind.double") forGood.Add("all income doubled, at every airport");
            if (p.Id == AdPass) forGood.Add("every advert reward without watching one (" + AdsPerDay + " a day, as now)");
        }

        /// <summary>What a warp of this long would pay right now: the airport's income for that time, managers or not.</summary>
        public double WarpEarnings(double seconds) { return Math.Floor(Math.Max(IdleRate(), State.incomeRate) * Math.Max(0, seconds)); }

        /// <summary>
        /// A time warp: pays the income of the time skipped and brings every running timer that much nearer (builds,
        /// research, the next free crate, the contract market, the next shift, the specialism cooldown). A boost that is running is left
        /// alone: skipping time must never cost the player anything. Returns what was paid.
        /// </summary>
        public double Warp(double seconds)
        {
            if (seconds <= 0) return 0;
            double got = WarpEarnings(seconds);
            if (got > 0) Earn(AfterLoan(got), false);
            foreach (var b in State.builds) b.doneAt -= seconds;
            if (State.research != null) State.research.doneAt -= seconds;
            State.freeCrateAt -= seconds; State.marketAt -= seconds;
            State.shiftNextAt -= seconds; State.specialismAt -= seconds;        // "every timer": the next shift and the specialism cooldown too
            Changed?.Invoke();
            return got;
        }

        public static ProductDef Product(string id) { return Products.Find(x => x.Id == id); }

        /// <summary>How long a started purchase is watched for (Ask to Buy can take days).</summary>
        public const double PendingFor = 7 * 86400;
        /// <summary>A receipt may be stamped a little before our own clock said the purchase began.</summary>
        public const double ClockSlack = 120;
        /// <summary>How far ahead this device's clock may have been for a receipt to still be written in the purchase record.</summary>
        public const double SkewAllowed = 2 * 86400;

        public bool HasPendingPurchases { get { return State.pending.Count > 0; } }

        /// <summary>This transaction has been paid out here already.</summary>
        public bool Granted(string transaction) { return !string.IsNullOrEmpty(transaction) && State.transactions.Contains(transaction); }

        /// <summary>Notes that a purchase is starting, so it can be paid out later if the app dies before the store answers.
        /// <paramref name="known"/>: the account's transactions as the store lists them right now (null: couldn't be
        /// read); whatever is in it was bought before this attempt and is never taken for it.
        /// Returns this attempt's id (null for an unknown product): settle or cancel it with <see cref="EndAttempt"/>.</summary>
        public string BeginPurchase(string product, IEnumerable<StoreReceipt> known = null)
        {
            if (Product(product) == null) return null;
            string id = Guid.NewGuid().ToString("N");
            var pend = new PendingPurchase { product = product, since = RealNow(), attempt = id, knew = known != null };
            if (known != null)
                foreach (var r in known)
                    if (r.Product == product && !string.IsNullOrEmpty(r.Transaction) && !pend.known.Contains(r.Transaction)) pend.known.Add(r.Transaction);
            State.pending.Add(pend);
            State.lastAttemptAt = pend.since;
            State.knownAtAttempt.Clear(); State.knownAtAttempt.AddRange(pend.known);
            State.knewAtAttempt = pend.knew;
            return id;
        }

        /// <summary>How many settled attempts are remembered.</summary>
        public const int SettledKept = 24;

        /// <summary>This attempt has had its one payout (by this transaction): kept in the save, so the other path
        /// (a late answer from the store, or recovery) finds it settled. Then stops watching for it.</summary>
        void Settle(string attempt, string transaction)
        {
            if (string.IsNullOrEmpty(attempt)) return;
            if (!State.settled.Exists(x => x.attempt == attempt))
            {
                State.settled.Add(new SettledAttempt { attempt = attempt, transaction = transaction ?? "", at = RealNow() });
                if (State.settled.Count > SettledKept) State.settled.RemoveRange(0, State.settled.Count - SettledKept);
            }
            EndAttempt(attempt);
        }

        /// <summary>This attempt already had its payout.</summary>
        public bool AttemptSettled(string attempt) { return !string.IsNullOrEmpty(attempt) && State.settled.Exists(x => x.attempt == attempt); }

        /// <summary>Receipts are still worth reading: an attempt is open, or one was made recently enough that a receipt
        /// arriving now should at least be written in the purchase record (<see cref="PendingFor"/>).</summary>
        public bool WatchingReceipts { get { return State.pending.Count > 0 || (State.lastAttemptAt > 0 && RealNow() - State.lastAttemptAt < PendingFor); } }

        /// <summary>This attempt was cancelled or has been paid out: stop watching for it (and only it).</summary>
        public void EndAttempt(string attempt)
        {
            if (string.IsNullOrEmpty(attempt)) return;
            int i = State.pending.FindIndex(x => x.attempt == attempt);
            if (i >= 0) State.pending.RemoveAt(i);
        }

        /// <summary>The oldest attempt at this product has been settled: stop watching for it.</summary>
        public void EndPurchase(string product)
        {
            int i = State.pending.FindIndex(x => x.product == product);
            if (i >= 0) State.pending.RemoveAt(i);
        }

        /// <summary>How long an attempt waits for a receipt of its own before one stamped up to <see cref="ClockSlack"/>
        /// earlier is taken for it.</summary>
        public const double AmbiguousWait = 15 * 60;
        /// <summary>How many lines the purchase record keeps.</summary>
        public const int PurchaseLogKept = 12;

        /// <summary>
        /// Pays out purchases this device started that the store charged but never reported back (a crash, a lost
        /// connection, Ask to Buy approved later). Returns the names of what arrived.
        /// The rule is one payout for each attempt, never more:
        ///  - a receipt stamped at or after an attempt can settle it if it was unseen when the order began and
        ///    no other pending attempt can use it. A complete batch can settle all overlapping attempts together;
        ///  - while a native callback is outstanding for a product, its orders wait for that explicit answer;
        ///  - a receipt stamped up to <see cref="ClockSlack"/> BEFORE the attempt is ambiguous: this phone's clock may run
        ///    fast, or it is an earlier order (another device, a second try). It is left alone while the attempt's own
        ///    receipt could still come. Only after <see cref="AmbiguousWait"/> with nothing better does it settle the
        ///    attempt, and the attempt is then closed, so a receipt that turns up later is not paid a second time;
        ///  - a new receipt near one of this device's attempts that no attempt is left to take is not paid: it is written
        ///    in the purchase record (<see cref="PurchaseLog"/>) with its reference, for the player and support to see.
        /// Anything older is another phone's history and is neither paid nor recorded here.
        /// </summary>
        public List<string> ReconcilePurchases(IEnumerable<StoreReceipt> receipts, string buyingProduct = null)
        {
            var got = new List<string>();
            if (receipts == null) return got;
            var list = new List<StoreReceipt>(receipts);
            list.Sort((a, b) => a.At.CompareTo(b.At));
            double now = RealNow();
            // The store's answer and RevenueCat's list name one payment by two different ids. What was paid under the store's
            // is matched to its line in the list first, or that line would be paid out again.
            foreach (var x in State.paidPurchases)
            {
                if (list.Exists(r => r.Transaction == x.transaction)) continue;
                StoreReceipt? mine = null; bool mineSure = false;
                foreach (var r in list)
                {
                    if (r.Product != x.product || string.IsNullOrEmpty(r.Transaction) || State.transactions.Contains(r.Transaction) || Math.Abs(r.At - x.at) > 86400) continue;
                    if (State.pending.Exists(m => m.product == x.product && !(m.knew && m.known.Contains(r.Transaction)) && Math.Abs(r.At - m.since) < Math.Abs(r.At - x.at))) continue;
                    bool sure = State.pending.Exists(m => m.product == x.product && m.knew && m.known.Contains(r.Transaction));
                    if (mine == null || sure && !mineSure || sure == mineSure && Math.Abs(r.At - x.at) < Math.Abs(mine.Value.At - x.at)) { mine = r; mineSure = sure; }
                }
                if (mine == null) continue;
                // The record and the settled attempt take the list's id too: carried to another save under two ids it would be two payments.
                string was = x.transaction, now_ = mine.Value.Transaction;
                State.transactions.Add(now_); x.transaction = now_;
                foreach (var n in State.purchaseLog) if (n.transaction == was) n.transaction = now_;
                foreach (var d in State.settled) if (d.transaction == was) d.transaction = now_;
            }
            var pend0 = State.pending.ToArray();
            System.Array.Sort(pend0, (a, b) => a.since.CompareTo(b.since));     // the oldest attempt takes the oldest receipt
            var taken = new HashSet<string>();
            foreach (var pend in pend0)                                         // receipts that are certainly this attempt's or later
            {
                if (pend.product == buyingProduct) continue;
                foreach (var r in list)
                {
                    if (!Candidate(pend, r, taken) || (!pend.knew && r.At < pend.since)) continue;
                    taken.Add(r.Transaction);
                    if (Grant(r.Product, r.Transaction, attempt: pend.attempt)) { got.Add(Product(r.Product).Name); LogPurchase(r, PurchasePaid); }
                    else Settle(pend.attempt, r.Transaction);     // owned already, its contents paid
                    break;
                }
            }
            // On relaunch, several approved orders may have the same receipt time. Only settle a shared
            // batch when every remaining attempt for this product can be paired with a distinct receipt.
            foreach (var product in Products)
            {
                if (product.Id == buyingProduct) continue;
                var batch = new List<(PendingPurchase Attempt, StoreReceipt Receipt)>();
                var reserved = new HashSet<string>(taken);
                for (int i = pend0.Length - 1; i >= 0; i--)
                {
                    var pend = pend0[i];
                    if (pend.product != product.Id || !State.pending.Contains(pend)) continue;
                    int match = list.FindLastIndex(r => r.At >= pend.since && Candidate(pend, r, reserved));
                    if (match < 0) { batch.Clear(); break; }
                    var receipt = list[match];
                    reserved.Add(receipt.Transaction);
                    batch.Add((pend, receipt));
                }
                foreach (var pair in batch)
                {
                    var receipt = pair.Receipt;
                    taken.Add(receipt.Transaction);
                    if (Grant(receipt.Product, receipt.Transaction, attempt: pair.Attempt.attempt))
                    {
                        got.Add(product.Name);
                        LogPurchase(receipt, PurchasePaid);
                    }
                    else Settle(pair.Attempt.attempt, receipt.Transaction);
                }
            }
            foreach (var pend in pend0)                                         // then the ambiguous ones, for attempts that have waited
            {
                if (pend.product == buyingProduct || !State.pending.Contains(pend) || now - pend.since < AmbiguousWait) continue;
                foreach (var r in list)
                {
                    if (!Candidate(pend, r, taken) || r.At < pend.since - ClockSlack) continue;
                    taken.Add(r.Transaction);
                    if (Grant(r.Product, r.Transaction, attempt: pend.attempt)) { got.Add(Product(r.Product).Name); LogPurchase(r, PurchaseLate); }
                    else Settle(pend.attempt, r.Transaction);
                    break;
                }
            }
            // What is left near an attempt of this device, with no attempt to take it: recorded, never paid.
            foreach (var r in list)
            {
                if (Product(r.Product) == null || string.IsNullOrEmpty(r.Transaction) || taken.Contains(r.Transaction) || State.transactions.Contains(r.Transaction)) continue;
                // Stamped before the attempt: normally another order's. But when the store's list was read as the attempt
                // began and this receipt was not in it, it is newer than the attempt whatever its stamp says (this
                // device's clock runs fast): it is still never paid on a guess, but it is recorded, with its reference,
                // instead of vanishing.
                double early = State.knewAtAttempt ? SkewAllowed : ClockSlack;
                if (State.lastAttemptAt <= 0 || r.At < State.lastAttemptAt - early || r.At > State.lastAttemptAt + PendingFor) continue;
                if (State.pending.Exists(x => x.product == r.Product && r.At >= x.since - ClockSlack)) continue;   // an attempt may still take it
                if (State.purchaseLog.Exists(x => x.transaction == r.Transaction)) continue;
                if (State.knownAtAttempt.Contains(r.Transaction)) continue;                       // it was there before the attempt began
                LogPurchase(r, PurchaseUnmatched);
            }
            State.pending.RemoveAll(x => x.product != buyingProduct && now - x.since > PendingFor);
            return got;
        }

        /// <summary>The player is switching to another copy of their save (the one from iCloud) while orders this device
        /// started are still open: the open attempts and the purchase record go with them, so a receipt that arrives
        /// afterwards is still paid, once, into the save they chose.</summary>
        public static void CarryPurchases(GameState from, GameState to)
        {
            CarryPurchases(from, new Sim(to));
        }

        public static void CarryPurchases(GameState from, Sim destination)
        {
            var to = destination.State;
            if (from == null || ReferenceEquals(from, to)) return;
            foreach (var paid in from.paidPurchases)
                if (!from.settled.Exists(d => d.transaction == paid.transaction && to.settled.Exists(e => e.attempt == d.attempt))) CarryPaid(paid, destination);
            // Older saves only have the recent purchase record with both product and transaction.
            for (int i = from.purchaseLog.Count - 1; i >= 0; i--)
                if (!from.settled.Exists(d => d.transaction == from.purchaseLog[i].transaction && to.settled.Exists(e => e.attempt == d.attempt))) CarryPaid(from.purchaseLog[i], destination);
            foreach (var p in from.pending)
                if (p != null && !to.settled.Exists(x => x.attempt == p.attempt) && !to.pending.Exists(x => x.attempt == p.attempt)) to.pending.Add(p);
            if (from.lastAttemptAt > to.lastAttemptAt) { to.lastAttemptAt = from.lastAttemptAt; to.knownAtAttempt = new List<string>(from.knownAtAttempt); to.knewAtAttempt = from.knewAtAttempt; }
            // What this device already paid out is not "unmatched" in the save taken over: it is remembered as seen.
            foreach (var n in from.purchaseLog)
                if (n != null && n.status != PurchaseUnmatched && !string.IsNullOrEmpty(n.transaction) && !to.knownAtAttempt.Contains(n.transaction)) to.knownAtAttempt.Add(n.transaction);
            foreach (var d in from.settled)
                if (d != null) destination.Settle(d.attempt, d.transaction);
            foreach (var n in from.purchaseLog)
                if (n != null && n.status == PurchaseUnmatched && !to.purchaseLog.Exists(x => x.transaction == n.transaction)) to.purchaseLog.Add(n);
        }

        static void CarryPaid(PurchaseNote paid, Sim destination)
        {
            if (paid == null || paid.status == PurchaseUnmatched || string.IsNullOrEmpty(paid.transaction)) return;
            destination.Grant(paid.product, paid.transaction, attempt: "");
        }

        public const int PurchasePaid = 1, PurchaseLate = 2, PurchaseUnmatched = 3;

        /// <summary>The last purchases this device settled or could not place, newest first: what, when, how it ended and
        /// a short reference to quote to support.</summary>
        public IReadOnlyList<PurchaseNote> PurchaseLog { get { return State.purchaseLog; } }
        /// <summary>There is a receipt on record that was not paid (the shop says so and gives its reference).</summary>
        public bool PurchaseUnplaced { get { return State.purchaseLog.Exists(x => x.status == PurchaseUnmatched); } }

        void LogPurchase(StoreReceipt r, int status) { LogPurchase(r.Product, r.Transaction, r.At, status); }

        void LogPurchase(string product, string transaction, double at, int status)
        {
            if (string.IsNullOrEmpty(transaction)) return;
            State.purchaseLog.RemoveAll(x => x.transaction == transaction);
            State.purchaseLog.Insert(0, new PurchaseNote { product = product, transaction = transaction, at = at, status = status });
            if (State.purchaseLog.Count > PurchaseLogKept) State.purchaseLog.RemoveRange(PurchaseLogKept, State.purchaseLog.Count - PurchaseLogKept);
        }

        /// <summary>A short reference for a transaction, safe to show and to read out (not the store's own id).</summary>
        public static string PurchaseRef(string transaction)
        {
            uint h = 2166136261;
            foreach (char c in transaction ?? "") { h ^= c; h *= 16777619; }
            return "CW-" + (h % 1000000).ToString("000000");
        }

        /// <summary>This receipt could settle this attempt: the same product, not paid out before, not already in the
        /// store's list when the attempt began, and not just used for another attempt.</summary>
        bool Candidate(PendingPurchase pend, StoreReceipt r, HashSet<string> taken)
        {
            if (r.Product != pend.product || string.IsNullOrEmpty(r.Transaction)) return false;
            if (State.transactions.Contains(r.Transaction) || taken.Contains(r.Transaction)) return false;
            if (State.purchaseLog.Exists(x => x.transaction == r.Transaction && x.status == PurchaseUnmatched)) return false;     // on record as not this device's to pay
            return pend.known == null || !pend.known.Contains(r.Transaction);
        }

        /// <summary>One-time purchases the App Store account owns come back on a new phone. Returns how many were added.</summary>
        public int RestoreOwned(IEnumerable<string> productIds)
        {
            int n = 0;
            if (productIds == null) return 0;
            foreach (var id in productIds)
            {
                var p = Product(id);
                if (p == null || !p.Once || State.owned.Contains(id)) continue;
                if (Grant(id, null, restored: true)) n++;
            }
            return n;
        }
    }
}
