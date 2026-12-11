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
        /// <summary>A receipt stamped just before the attempt began was paid out against it (see
        /// <see cref="Sim.ReconcilePurchases"/>): the attempt stays watched in case its own receipt still turns up.</summary>
        public string loose = "";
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
            if (!string.IsNullOrEmpty(transaction)) { if (State.transactions.Contains(transaction)) return false; State.transactions.Add(transaction); }
            bool gave = false;
            if (p.Once && !State.owned.Contains(product)) { State.owned.Add(product); gave = true; }
            if (!restored)
            {
                if (!p.Once) { State.gems += p.Gems; if (p.WarpHours > 0) Warp(p.WarpHours * 3600); gave = true; }
                else if (p.Gems > 0 && !State.oncePaid.Contains(product)) { State.gems += p.Gems; State.oncePaid.Add(product); gave = true; }
            }
            if (!restored) { if (attempt != null) EndAttempt(attempt); else EndPurchase(product); }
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
        /// research, the next free crate, the contract market). A boost that is running is left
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
            Changed?.Invoke();
            return got;
        }

        public static ProductDef Product(string id) { return Products.Find(x => x.Id == id); }

        /// <summary>How long a started purchase is watched for (Ask to Buy can take days).</summary>
        public const double PendingFor = 7 * 86400;
        /// <summary>A receipt may be stamped a little before our own clock said the purchase began.</summary>
        public const double ClockSlack = 120;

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
            string id = "a" + (++_attempts).ToString() + "-" + ((long)(RealNow() * 1000)).ToString();
            var pend = new PendingPurchase { product = product, since = RealNow(), attempt = id, knew = known != null };
            if (known != null)
                foreach (var r in known)
                    if (r.Product == product && !string.IsNullOrEmpty(r.Transaction) && !pend.known.Contains(r.Transaction)) pend.known.Add(r.Transaction);
            State.pending.Add(pend);
            return id;
        }
        int _attempts;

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

        /// <summary>A receipt stamped this close before the attempt began is taken as made after it (clocks differ a little).</summary>
        public const double ClockTight = 5;
        /// <summary>How long an attempt waits for a receipt of its own before one stamped up to <see cref="ClockSlack"/>
        /// earlier is taken for it.</summary>
        public const double AmbiguousWait = 15 * 60;

        /// <summary>
        /// Pays out purchases this device started that the store charged but never reported back (a crash, a lost
        /// connection, Ask to Buy approved later). Returns the names of what arrived.
        /// A receipt settles an attempt when it is certainly that attempt's or a later one's: not paid out here before, not
        /// in the store's list when the attempt began, and stamped after it began. The oldest attempt takes the oldest
        /// such receipt. A receipt stamped up to <see cref="ClockSlack"/> BEFORE the attempt is ambiguous: this phone's clock
        /// may run fast, or it may be an earlier order (another device, a second try). It never uses up the attempt:
        /// it is paid only after <see cref="AmbiguousWait"/> with no receipt of the attempt's own, and the attempt then
        /// stays watched, so the real receipt is still paid when it turns up. Anything older is another phone's history
        /// and is never paid here.
        /// </summary>
        public List<string> ReconcilePurchases(IEnumerable<StoreReceipt> receipts)
        {
            var got = new List<string>();
            if (receipts == null) return got;
            var list = new List<StoreReceipt>(receipts);
            list.Sort((a, b) => a.At.CompareTo(b.At));
            double now = RealNow();
            var pend0 = State.pending.ToArray();
            System.Array.Sort(pend0, (a, b) => a.since.CompareTo(b.since));     // the oldest attempt takes the oldest receipt
            var taken = new HashSet<string>();
            foreach (var pend in pend0)                                         // receipts that are certainly this attempt's or later
            {
                foreach (var r in list)
                {
                    if (!Candidate(pend, r, taken) || r.At < pend.since - ClockTight) continue;
                    taken.Add(r.Transaction);
                    if (Grant(r.Product, r.Transaction, attempt: pend.attempt)) got.Add(Product(r.Product).Name);
                    else EndAttempt(pend.attempt);     // owned already, its contents paid
                    break;
                }
            }
            foreach (var pend in pend0)                                         // then the ambiguous ones, for attempts that have waited
            {
                if (!State.pending.Contains(pend) || !string.IsNullOrEmpty(pend.loose) || now - pend.since < AmbiguousWait) continue;
                foreach (var r in list)
                {
                    if (!Candidate(pend, r, taken) || r.At < pend.since - ClockSlack) continue;
                    taken.Add(r.Transaction);
                    pend.loose = r.Transaction;
                    if (Grant(r.Product, r.Transaction, attempt: "")) got.Add(Product(r.Product).Name);     // "": the attempt stays watched
                    break;
                }
            }
            State.pending.RemoveAll(x => now - x.since > PendingFor);
            return got;
        }

        /// <summary>This receipt could settle this attempt: the same product, not paid out before, not already in the
        /// store's list when the attempt began, and not just used for another attempt.</summary>
        bool Candidate(PendingPurchase pend, StoreReceipt r, HashSet<string> taken)
        {
            if (r.Product != pend.product || string.IsNullOrEmpty(r.Transaction)) return false;
            if (State.transactions.Contains(r.Transaction) || taken.Contains(r.Transaction)) return false;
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
