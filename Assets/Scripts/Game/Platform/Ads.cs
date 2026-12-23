using System;
using Crosswind.Core;
using UnityEngine;
#if (UNITY_IOS || UNITY_ANDROID) && !UNITY_EDITOR
using GoogleMobileAds.Api;
using GoogleMobileAds.Ump.Api;
#endif

namespace Crosswind.Game
{
    /// <summary>
    /// Rewarded adverts (Google AdMob): only ever shown because the player tapped a WATCH button, and paid out through
    /// <c>Sim.Ads</c>. Requests are non-personalised ("npa"), so nothing is tracked and iOS never asks
    /// for tracking permission (on Android the manifest drops the advertising-ID permission). In the Editor an advert is "watched" at once so the rewards can be tried.
    /// Consent comes first (Google's User Messaging Platform): before the SDK starts or any advert is asked for, the
    /// consent state is refreshed and, where the player's region needs one, Google's own consent form is shown. No
    /// advert is requested until <c>ConsentInformation.CanRequestAds()</c> says so; where the form must stay reachable,
    /// Settings has a row that reopens it (<see cref="PrivacyOptionsRequired"/>, <see cref="ShowPrivacyOptions"/>).
    /// The messages themselves are set up in the AdMob account (Privacy and messaging).
    /// </summary>
    public static class Ads
    {
        // The rewarded unit from the AdMob account, and Google's public test unit, which only ever serves test
        // adverts: debug and TestFlight builds use that one, so nobody testing taps a real advert (Google closes
        // accounts for that).
#if UNITY_ANDROID
        const string LiveUnit = "ca-app-pub-2509790196257770/5895281230", TestUnit = "ca-app-pub-3940256099942544/5224354917";
#else
        const string LiveUnit = "ca-app-pub-2509790196257770/1461715811", TestUnit = "ca-app-pub-3940256099942544/1712485313";
#endif
        static string RewardedUnit { get { return Telemetry.TestBuild ? TestUnit : LiveUnit; } }

        static bool _started, _loading;
        static float _retryAt, _startAfter;
#if (UNITY_IOS || UNITY_ANDROID) && !UNITY_EDITOR
        static RewardedAd _ad;
        static int _adRevision;
        static readonly AdConsent Consent = new AdConsent();
#endif

        /// <summary>An advert is loaded and can be shown this moment.</summary>
        public static bool Ready
        {
            get
            {
#if UNITY_EDITOR
                return true;
#elif UNITY_IOS || UNITY_ANDROID
                return _ad != null && Consent.Allows(_adRevision, ConsentInformation.CanRequestAds()) && _ad.CanShowAd();
#else
                return false;
#endif
            }
        }

        /// <summary>Starts the SDK and loads the first advert. Called once the game is running, never at launch.</summary>
        public static void Start()
        {
            if (_started || Time.unscaledTime < _startAfter) return;
            _started = true;
#if (UNITY_IOS || UNITY_ANDROID) && !UNITY_EDITOR
            MobileAds.RaiseAdEventsOnUnityMainThread = true;
            // The consent callbacks below are delivered through the plugin's main-thread queue. That queue is normally
            // created when the advert SDK starts, which here waits on those callbacks: create it now, or adverts never begin.
            GoogleMobileAds.Common.MobileAdsEventExecutor.Initialize();
            // Ask where consent stands (a network call), show Google's form if this player needs to answer one, and only
            // then start the advert SDK. Offline or on an error, a consent given earlier still counts (CanRequestAds).
            ConsentInformation.Update(new ConsentRequestParameters { TagForUnderAgeOfConsent = false }, updateError =>
            {
                if (updateError != null)
                {
                    // Offline at launch with no earlier answer: ask again in a while instead of going without adverts
                    // until the next launch.
                    Debug.LogWarning("[Ads] consent update: " + updateError.Message);
                    Begin();
                    if (!_sdk) { _started = false; _startAfter = Time.unscaledTime + 120; }
                    return;
                }
                ConsentForm.LoadAndShowConsentFormIfRequired(formError =>
                {
                    if (formError != null) Debug.LogWarning("[Ads] consent form: " + formError.Message);
                    Begin();
                });
            });
#endif
        }

#if (UNITY_IOS || UNITY_ANDROID) && !UNITY_EDITOR
        static bool _sdk, _initialized;
        /// <summary>Starts the advert SDK once consent allows adverts to be requested (never before).</summary>
        static void Begin()
        {
            if (_sdk || !ConsentInformation.CanRequestAds()) return;
            _sdk = true;
#if UNITY_IOS
            MobileAds.SetiOSAppPauseOnBackground(true);
#endif
            MobileAds.SetRequestConfiguration(new RequestConfiguration { MaxAdContentRating = MaxAdContentRating.G });      // family-safe adverts only
            MobileAds.Initialize(_ => { _initialized = true; Load(); });
        }
#endif

        /// <summary>This player's region requires a way back to the advert privacy choices (a Settings row).</summary>
        public static bool PrivacyOptionsRequired
        {
            get
            {
#if (UNITY_IOS || UNITY_ANDROID) && !UNITY_EDITOR
                return _started && ConsentInformation.PrivacyOptionsRequirementStatus == PrivacyOptionsRequirementStatus.Required;
#else
                return false;
#endif
            }
        }

        /// <summary>Reopens Google's privacy choices; afterwards adverts start (or stay off) by the new answer.</summary>
        public static void ShowPrivacyOptions(Action<string> done)
        {
#if (UNITY_IOS || UNITY_ANDROID) && !UNITY_EDITOR
            if (Consent.Editing) { done("The privacy choices are already open."); return; }
            Consent.Open();
            _ad?.Destroy();
            _ad = null;
            ConsentForm.ShowPrivacyOptionsForm(error =>
            {
                Consent.Close();
                Begin();
                Load();
                done(error == null ? null : "Couldn't open the privacy choices. Try again in a moment.");
            });
#else
            done(null);
#endif
        }

        /// <summary>Keeps an advert waiting: tries again a while after a failed load.</summary>
        public static void Tick()
        {
#if (UNITY_IOS || UNITY_ANDROID) && !UNITY_EDITOR
            if (_started && _sdk && _ad == null && !_loading && _retryAt > 0 && Time.unscaledTime >= _retryAt) Load();
#endif
        }

#if (UNITY_IOS || UNITY_ANDROID) && !UNITY_EDITOR
        static void Load()
        {
            int revision = Consent.Revision;
            if (!_initialized || _loading || _ad != null || !Consent.Allows(revision, ConsentInformation.CanRequestAds())) return;
            _loading = true; _retryAt = 0;
            var request = new AdRequest();
            request.Extras.Add("npa", "1");       // non-personalised: no tracking
            RewardedAd.Load(RewardedUnit, request, (ad, error) =>
            {
                _loading = false;
                if (!Consent.Allows(revision, ConsentInformation.CanRequestAds()))
                {
                    ad?.Destroy();
                    Load();
                    return;
                }
                if (error != null || ad == null) { _retryAt = Time.unscaledTime + 60; return; }
                _ad = ad;
                _adRevision = revision;
            });
        }
#endif

        static System.Collections.IEnumerator AfterClose(Func<bool> earned, Action finish)
        {
            float until = Time.realtimeSinceStartup + 1.5f;
            while (!earned() && Time.realtimeSinceStartup < until) yield return null;
            finish();
        }

        static readonly System.Collections.Generic.HashSet<string> _offeredOnce = new System.Collections.Generic.HashSet<string>();

        /// <summary>A WATCH button for <paramref name="reward"/> is on screen. Sheets redraw often, so it is counted once a
        /// launch per reward: how many players see the offer, set against Ad.requested and Ad.completed.</summary>
        public static void Offering(string reward) { if (_offeredOnce.Add(reward)) Telemetry.Track("Ad.offered", ("Ad.reward", reward)); }

        /// <summary><see cref="Offering"/> for a row chosen inside a condition; always true.</summary>
        public static bool OfferingNow(string reward) { Offering(reward); return true; }

        /// <summary>Shows an advert; <paramref name="done"/> hears true only if it was watched to the reward.</summary>
        public static void Show(Action<bool> done, string reward = "")
        {
            // A finished advert is counted (anonymously, with what it was for); one that wasn't finished, as offered but not finished.
            var inner = done;
            Telemetry.Track("Ad.requested", ("Ad.reward", reward));
            done = watched => { Telemetry.Track(watched ? "Ad.completed" : "Ad.unfinished", ("Ad.reward", reward)); inner(watched); };
#if UNITY_EDITOR
            done(true);
#elif UNITY_IOS || UNITY_ANDROID
            if (!Ready) { Telemetry.Track("Ad.unavailable", ("Ad.reward", reward)); inner(false); return; }
            var ad = _ad; _ad = null;
            bool earned = false, told = false;
            Action finish = () => { if (told) return; told = true; ad.Destroy(); AudioListener.volume = Sfx.Muted ? 0 : 1; Load(); done(earned); };
            // Android can report the advert closed a moment before it reports the reward: a watched advert waits
            // briefly for it rather than being counted as unfinished.
            Action closed = () => { if (earned || GameRoot.Instance == null) finish(); else GameRoot.Instance.StartCoroutine(AfterClose(() => earned, finish)); };
            ad.OnAdFullScreenContentClosed += closed;
            ad.OnAdFullScreenContentFailed += _ => finish();
            AudioListener.volume = 0;
            ad.Show(_ => earned = true);
#else
            done(false);
#endif
        }
    }
}
