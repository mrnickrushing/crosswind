using System;
using System.Collections.Generic;
using System.Linq;
using Crosswind.Core;
using UnityEngine;

namespace Crosswind.Game
{
    public enum PurchaseOutcome { Paid, Cancelled, Failed }

    /// <summary>The real-money store as the game sees it.</summary>
    public interface IStore
    {
        /// <summary>Purchases can be made (in a release build: the App Store answered with the products).</summary>
        bool Ready { get; }
        /// <summary>The App Store's own price text ("$4.99", "4,99 €"), or null until it is known.</summary>
        string Price(string productId);
        /// <summary>Calls back with the outcome and the transaction id (Paid) or a message for the player.</summary>
        void Purchase(string productId, Action<PurchaseOutcome, string> done);
        /// <summary>Brings back the account's one-time purchases; calls back with how many were added, or -1 if it failed.</summary>
        void Restore(Action<int> done);
        /// <summary>The account's transactions, for <see cref="Sim.ReconcilePurchases"/> (null if they can't be read now).</summary>
        void Receipts(Action<List<StoreReceipt>> done);
        /// <summary>Ties purchases to the signed-in account (Sign in with Apple user id), or null to go anonymous.</summary>
        void Identify(string appUserId);
    }

    /// <summary>
    /// Buying things. On an iPhone or iPad (development builds too) purchases go through the App Store by way of
    /// RevenueCat (the package defines CROSSWIND_REVENUECAT; see docs/STORE.md; TestFlight uses the sandbox). In the
    /// Editor a test store grants at once so the shop can be tried; a device without a working store sells nothing,
    /// never gives for free.
    /// Every grant goes through <see cref="Sim.Grant"/>, once per App Store transaction, and a purchase is noted
    /// before it starts so one cut short by a crash is paid out at the next launch.
    /// </summary>
    public static class Store
    {
        static IStore _store;
        public static IStore Current
        {
            get
            {
                if (_store != null) return _store;
#if CROSSWIND_REVENUECAT
                _store = RevenueCatStore.Configured && !Application.isEditor ? RevenueCatStore.Create() : (IStore)new TestStore();
#else
                _store = new TestStore();
#endif
                return _store;
            }
        }

        /// <summary>Call once the save is loaded: starts the store, so prices load and anything owed is delivered.</summary>
        public static void Start()
        {
            var s = Current;
            if (Account.SignedIn) s.Identify(Account.UserId);
            Account.Changed -= OnAccount; Account.Changed += OnAccount;
        }

        static void OnAccount()
        {
            _ask++;
            _asking = false;
            Current.Identify(Account.SignedIn ? Account.UserId : null);
        }

        /// <summary>The test store is in use (the Editor): purchases are pretend.</summary>
        public static bool Testing { get { return Current is TestStore; } }
        public static bool Available { get { return Current.Ready; } }

        /// <summary>The App Store's price in the player's own currency; until it has loaded, "..." (the fallback US
        /// price only in the test store, where nothing is charged).</summary>
        public static string Price(ProductDef p) { var s = Current.Price(p.Id); return !string.IsNullOrEmpty(s) ? s : Testing ? p.FallbackPrice : "..."; }

        /// <summary>The purchase under way (null: none) and when it began. Its answer frees the shop; an answer that never
        /// comes frees it after <see cref="AnswerWait"/> seconds instead of locking it until the app is restarted. The
        /// attempt stays noted, and a late answer for another product is told apart by the product it names.</summary>
        static string _buying; static float _buyingAt;
        static string _buyingProduct;
        public const float AnswerWait = 90f;
        public static bool Buying { get { return _buying != null && Time.realtimeSinceStartup - _buyingAt < AnswerWait; } }

        public static void Buy(ProductDef p, Action<bool, string> done)
        {
            if (!Available) { Telemetry.Track("Purchase.failed", ("Purchase.product", p.Id), ("Purchase.reason", "storeUnavailable")); done(false, "The shop can't reach " + Device.StoreName + " right now. Check your connection and try again."); return; }
            if (Buying || Opening) { done(false, "A purchase is already under way"); return; }
            if (p.Once && GameRoot.Home.Owns(p.Id)) { done(false, "You already own this"); return; }
            // The account's transactions as they stand now are read first: an earlier attempt that never answered is
            // settled from them, and none of them can be taken for the order about to be made.
            int ask = ++_ask; _asking = true; _askedAt = Time.realtimeSinceStartup;
            Current.Receipts(known =>
            {
                if (ask != _ask) return;        // this answer came after the wait ran out and another try began
                _asking = false;
                if (known != null) Deliver(known);
                Open(p, known, done);
            });
        }
        /// <summary>The account's transactions are being read before the App Store opens (a few seconds at most: an
        /// answer that never comes stops blocking the shop after <see cref="OpenWait"/>).</summary>
        static int _ask; static bool _asking; static float _askedAt = -999;
        public const float OpenWait = 12f;
        static bool Opening { get { return _asking && Time.realtimeSinceStartup - _askedAt < OpenWait; } }

        static void Open(ProductDef p, List<StoreReceipt> known, Action<bool, string> done)
        {
            if (!Available || Buying) { done(false, "The shop is busy. Try again in a moment."); return; }
            var sim = GameRoot.Home;
            if (p.Once && sim.Owns(p.Id)) { done(false, "You already own this"); return; }
            string attempt = sim.BeginPurchase(p.Id, known);
            // The attempt must be on disk before anyone can be charged: if the app then dies mid-purchase, the receipt
            // that turns up later is matched to it. A save that fails ends the attempt before the App Store opens.
            if (!GameRoot.Instance.Save(true))
            {
                sim.EndAttempt(attempt);
                done(false, SaveSystem.NewerVersion
                    ? "Update Crosswind to save your airport before buying."
                    : "Couldn't save your airport, so nothing was bought. Free some space on this device and try again.");
                return;
            }
            _buying = attempt; _buyingProduct = p.Id; _buyingAt = Time.realtimeSinceStartup;
            Telemetry.Track("Purchase.started", ("Purchase.product", p.Id));
            Current.Purchase(p.Id, (outcome, txOrMessage) =>
            {
                if (_buying == attempt) { _buying = null; _buyingProduct = null; }
                bool ok = false; string msg;
                switch (outcome)
                {
                    case PurchaseOutcome.Paid:
                        ok = GameRoot.Home.Grant(p.Id, txOrMessage, attempt: attempt);
                        msg = ok ? p.Name + (Testing ? " added (test purchase)" : " added. Thank you!")
                            : GameRoot.Home.PurchaseUnplaced ? "This purchase was already settled. See Your purchases in the shop." : "Already delivered";
                        if (!ok) GameRoot.Home.EndAttempt(attempt);
                        Telemetry.Track("Purchase.completed", ("Purchase.product", p.Id), ("Purchase.granted", ok ? "true" : "false"));
                        break;
                    case PurchaseOutcome.Cancelled:
                        GameRoot.Home.EndAttempt(attempt);       // this attempt only: an earlier one may still be paid for
                        msg = txOrMessage;
                        Telemetry.Track("Purchase.cancelled", ("Purchase.product", p.Id));
                        break;
                    default:        // the App Store may still have charged (a dropped connection, Ask to Buy): keep watching
                        msg = txOrMessage;
                        Telemetry.Track("Purchase.failed", ("Purchase.product", p.Id), ("Purchase.reason", FailureKind(txOrMessage)));
                        break;
                }
                GameRoot.Instance.Save();
                Reconcile();
                done(ok, msg);
            });
        }

        /// <summary>The store's failure message boiled down to a fixed word for the statistics (its own text never leaves
        /// the device: it can carry account or order details).</summary>
        static string FailureKind(string message)
        {
            string m = (message ?? "").ToLowerInvariant();
            if (m.Length == 0) return "unknown";
            if (m.Contains("network") || m.Contains("internet") || m.Contains("connection") || m.Contains("offline") || m.Contains("timed out")) return "network";
            if (m.Contains("pending") || m.Contains("deferred") || m.Contains("ask to buy") || m.Contains("approval")) return "pending";
            if (m.Contains("not allowed") || m.Contains("restricted") || m.Contains("permission")) return "notAllowed";
            if (m.Contains("already") || m.Contains("owned")) return "alreadyOwned";
            if (m.Contains("not available") || m.Contains("unavailable") || m.Contains("product")) return "productUnavailable";
            if (m.Contains("payment") || m.Contains("billing") || m.Contains("declined")) return "payment";
            if (m.Contains("store") || m.Contains("configuration") || m.Contains("receipt")) return "storeProblem";
            return "other";
        }

        /// <summary>Restores one-time purchases. Receipts for purchases this device started are settled first, so a pack
        /// that is restored and also waiting to be delivered still pays what it contains.</summary>
        public static void Restore(Action<string> done)
        {
            Telemetry.Track("Purchase.restorePressed");
            if (GameRoot.Home != null && GameRoot.Home.WatchingReceipts) Current.Receipts(r => { Deliver(r); RestoreNow(done); });
            else RestoreNow(done);
        }

        static void RestoreNow(Action<string> done)
        {
            Current.Restore(n =>
            {
                Telemetry.Track("Purchase.restored", ("Purchase.count", n.ToString(System.Globalization.CultureInfo.InvariantCulture)));
                if (n > 0) GameRoot.Instance.Save();
                done(n < 0 ? "Couldn't reach " + Device.StoreName + ". Try again in a moment." : n == 0 ? "Nothing to restore: one-time purchases you own are already here" : n == 1 ? "1 purchase restored" : n + " purchases restored");
            });
        }

        /// <summary>Delivers purchases this device started that never got their reward.</summary>
        public static void Reconcile()
        {
            if (GameRoot.Home == null || !GameRoot.Home.WatchingReceipts) return;
            Current.Receipts(Deliver);
        }

        public static void Deliver(List<StoreReceipt> receipts)
        {
            var sim = GameRoot.Home;
            if (sim == null || !sim.WatchingReceipts || receipts == null) return;
            var got = sim.ReconcilePurchases(receipts, Buying ? _buyingProduct : null);      // an attempt that was given up on is looked for like any other
            GameRoot.Instance.Save();
            if (got.Count > 0) Telemetry.Track("Purchase.reconciled", ("Purchase.count", got.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            if (got.Count > 0 && Hud.Instance != null) Hud.Instance.Toast("Your purchase arrived: " + string.Join(", ", got));
        }
    }

    /// <summary>Pretend purchases for the Editor and development builds. A release build never uses it to give anything.</summary>
    public sealed class TestStore : IStore
    {
        static bool Allowed { get { return Application.isEditor || Debug.isDebugBuild; } }
        public bool Ready { get { return Allowed; } }
        public string Price(string productId) { return null; }

        public void Purchase(string productId, Action<PurchaseOutcome, string> done)
        {
            if (!Allowed) { done(PurchaseOutcome.Cancelled, "The shop isn't open yet"); return; }
            done(PurchaseOutcome.Paid, "dev-" + Guid.NewGuid().ToString("N"));
        }

        public void Restore(Action<int> done) { done(0); }
        public void Receipts(Action<List<StoreReceipt>> done) { done(new List<StoreReceipt>()); }
        public void Identify(string appUserId) { }
    }

#if CROSSWIND_REVENUECAT
    /// <summary>
    /// App Store purchases through RevenueCat. The product ids are <see cref="Sim.Products"/>; the game buys and
    /// restores by product id, so RevenueCat needs no entitlements or offerings.
    /// </summary>
    public sealed class RevenueCatStore : IStore
    {
        /// <summary>RevenueCat, project Crosswind, API keys: the Apple App Store public SDK key (made to ship in the app).</summary>
        public const string ApiKey = "appl_OHyIQYGESuVukxcactrmtOmAnjx"; // public by design (ships in the app)
        /// <summary>The same project's Google Play public SDK key, for the Android app.</summary>
        public const string GoogleKey = "goog_jPvXbDhjCjdFoenZzPoXUyqYAME"; // public by design (ships in the app)
#if UNITY_ANDROID
        public static bool Configured { get { return GoogleKey.StartsWith("goog_") && !GoogleKey.Contains("REPLACE"); } }
#else
        public static bool Configured { get { return ApiKey.StartsWith("appl_") && !ApiKey.Contains("REPLACE"); } }
#endif

        Purchases _purchases;
        bool _booted;                               // Purchases configures itself in its Start(); calls before that fail
        string _pendingUser; bool _hasPendingUser;  // Identify() before boot
        float _pricesAskedAt = -999, _identityRetryAt, _purchasingAt;
        int _purchaseCall;
        readonly Dictionary<string, string> _prices = new Dictionary<string, string>();
        bool _loaded, _identifying, _identityFailed, _purchasing;
        int _identityRevision, _receiptRevision;
        readonly List<Action<List<StoreReceipt>>> _receiptReaders = new List<Action<List<StoreReceipt>>>();
        bool IdentityReady { get { return _booted && !_hasPendingUser && !_identifying && !_identityFailed; } }

        /// <summary>Asks again for the products while they haven't arrived (the first try can be offline).</summary>
        public bool Ready
        {
            get
            {
                float now = Time.realtimeSinceStartup;
                if (_identityFailed && !_identifying && now >= _identityRetryAt) Identify(_pendingUser);
                if (!_loaded && _booted && now - _pricesAskedAt > 15) LoadPrices();
                return _loaded && IdentityReady;
            }
        }

        sealed class Boot : MonoBehaviour
        {
            public RevenueCatStore Store;
            System.Collections.IEnumerator Start()
            {
                yield return null;
                Store._booted = true;
                if (Store._hasPendingUser) Store.Identify(Store._pendingUser);
                else Crosswind.Game.Store.Reconcile();
                Store.LoadPrices();
            }
        }

        /// <summary>Transactions the App Store delivers again at launch (after a crash mid-purchase) arrive here.</summary>
        sealed class Listener : Purchases.UpdatedCustomerInfoListener
        {
            public RevenueCatStore Store;
            public override void CustomerInfoReceived(Purchases.CustomerInfo info)
            {
                if (Store.IdentityReady && GameRoot.Home != null && GameRoot.Home.WatchingReceipts) Crosswind.Game.Store.Deliver(ToReceipts(info));
            }
        }

        static readonly DateTime Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        static List<StoreReceipt> ToReceipts(Purchases.CustomerInfo info)
        {
            if (info == null || info.NonSubscriptionTransactions == null) return null;
            return info.NonSubscriptionTransactions.Where(t => t != null)
                .Select(t => new StoreReceipt(t.ProductIdentifier, t.TransactionIdentifier, (t.PurchaseDate.ToUniversalTime() - Epoch).TotalSeconds)).ToList();
        }

        static string[] Ids { get { return Sim.Products.Select(p => p.Id).ToArray(); } }

        public static RevenueCatStore Create()
        {
            var s = new RevenueCatStore();
            var go = new GameObject("RevenueCat");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.SetActive(false);
            s._purchases = go.AddComponent<Purchases>();
            s._purchases.revenueCatAPIKeyApple = ApiKey;
            s._purchases.revenueCatAPIKeyGoogle = GoogleKey;
            s._purchases.useRuntimeSetup = false;
            s._purchases.productIdentifiers = Ids;
            var listener = go.AddComponent<Listener>();
            listener.Store = s;
            s._purchases.listener = listener;
            go.AddComponent<Boot>().Store = s;      // prices load one frame after Purchases.Start has configured the SDK
            go.SetActive(true);
            return s;
        }

        void LoadPrices()
        {
            _pricesAskedAt = Time.realtimeSinceStartup;
            _purchases.GetProducts(Ids, (products, error) =>
            {
                if (error != null) { Debug.LogWarning("[RevenueCat] products: " + error.Message); return; }
                foreach (var p in products) _prices[p.Identifier] = p.PriceString;
                _loaded = products.Count > 0;
            }, "inapp");
        }

        public string Price(string productId) { string p; return _prices.TryGetValue(productId, out p) ? p : null; }

        public void Purchase(string productId, Action<PurchaseOutcome, string> done)
        {
            bool stuck = _purchasing && Time.realtimeSinceStartup - _purchasingAt >= Crosswind.Game.Store.AnswerWait;      // the store never answered the last one
            if (!IdentityReady || (_purchasing && !stuck)) { done(PurchaseOutcome.Cancelled, "The shop is still loading. Try again in a moment."); return; }
            _purchasing = true; _purchasingAt = Time.realtimeSinceStartup;
            int call = ++_purchaseCall;
            Action<PurchaseOutcome, string> finish = (outcome, message) =>
            {
                if (call == _purchaseCall) _purchasing = false;
                done(outcome, message);
                ApplyIdentity();
            };
            _purchases.PurchaseProduct(productId, result =>
            {
                if (result.UserCancelled) { finish(PurchaseOutcome.Cancelled, "Purchase cancelled"); return; }
                if (result.Error != null) { finish(PurchaseOutcome.Failed, result.Error.Message); return; }
                var tx = result.StoreTransaction;
                string id = Sim.PurchaseResultMatches(productId, tx?.ProductIdentifier, tx?.TransactionIdentifier)
                    ? tx.TransactionIdentifier : null;
                if (string.IsNullOrEmpty(id))
                {
                    // The store says paid but names no transaction. Nothing is guessed and no id is made up: either
                    // would let the same order be paid again by recovery or a restore. The account's receipts go
                    // through the recovery rules instead (Sim.ReconcilePurchases: one payout for this attempt, by its
                    // own receipt), now and again at the next launch until it has arrived.
                    Debug.LogWarning("[RevenueCat] purchase reported without a matching transaction: " + productId);
                    Crosswind.Game.Store.Deliver(ToReceipts(result.CustomerInfo));
                    finish(PurchaseOutcome.Failed, "The store is confirming your purchase. It will arrive here as soon as it does.");
                    return;
                }
                // The list's own id for this payment when the list already has it: every later look at the list shows that one.
                // Only when that can be no other: with an earlier try at the same pack still open, a new line may be its approval.
                var open = GameRoot.Home.State.pending.FindAll(x => x.product == productId); var try_ = open.Count == 1 ? open[0] : null;
                var fresh = (ToReceipts(result.CustomerInfo) ?? new List<StoreReceipt>()).Where(x => x.Product == productId && !GameRoot.Home.State.transactions.Contains(x.Transaction)
                    && try_ != null && try_.knew && !try_.known.Contains(x.Transaction)).OrderByDescending(x => x.At).ToList();
                if (fresh.Count > 0) id = fresh[0].Transaction;
                finish(PurchaseOutcome.Paid, id);
            }, "inapp");
        }

        public void Receipts(Action<List<StoreReceipt>> done)
        {
            if (!IdentityReady) { done(null); return; }
            if (_receiptReaders.Count > 0 && _receiptRevision != _identityRevision) { done(null); return; }
            _receiptReaders.Add(done);
            if (_receiptReaders.Count > 1) return;
            _receiptRevision = _identityRevision;
            _purchases.GetCustomerInfo((info, error) =>
            {
                int revision = _receiptRevision;
                var readers = _receiptReaders.ToArray();
                _receiptReaders.Clear();
                foreach (var reader in readers)
                    reader(revision == _identityRevision && IdentityReady && error == null ? ToReceipts(info) : null);
            });
        }

        public void Identify(string appUserId)
        {
            _pendingUser = appUserId;
            _hasPendingUser = true;
            _identityRevision++;
            ApplyIdentity();
        }

        void ApplyIdentity()
        {
            if (!_booted || _purchasing || _identifying || !_hasPendingUser) return;
            _hasPendingUser = false;
            _identifying = true;
            Action<Purchases.CustomerInfo, Purchases.Error> finish = (info, error) =>
            {
                _identifying = false;
                _identityFailed = error != null;
                if (_hasPendingUser) { ApplyIdentity(); return; }
                if (error != null)
                {
                    _identityRetryAt = Time.realtimeSinceStartup + 15;
                    Debug.LogWarning("[RevenueCat] identity: " + error.Message);
                    return;
                }
                Crosswind.Game.Store.Deliver(ToReceipts(info));
                if (info != null && GameRoot.Home != null && GameRoot.Home.RestoreOwned(info.AllPurchasedProductIdentifiers) > 0)
                    GameRoot.Instance.Save();
                Crosswind.Game.Store.Reconcile();
            };
            if (!string.IsNullOrEmpty(_pendingUser))
                _purchases.LogIn(_pendingUser, (info, created, error) => finish(info, error));
            else if (!_purchases.IsAnonymous()) _purchases.LogOut((info, error) => finish(info, error));
            else finish(null, null);
        }

        public void Restore(Action<int> done)
        {
            if (!IdentityReady || _purchasing) { done(-1); return; }
            int revision = _identityRevision;
            _purchases.RestorePurchases((info, error) =>
            {
                if (revision != _identityRevision || !IdentityReady) { done(-1); return; }
                if (error != null) { Debug.LogWarning("[RevenueCat] restore: " + error.Message); done(-1); return; }
                done(GameRoot.Home.RestoreOwned(info.AllPurchasedProductIdentifiers));
            });
        }
    }
#endif
}
