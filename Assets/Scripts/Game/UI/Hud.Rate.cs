using UnityEngine;
using UnityEngine.UI;

namespace Crosswind.Game
{
    /// <summary>
    /// Asking for a rating, once, the stores' way: after a star-up banner (three stars and up, the tutorial done, the
    /// screen clear) iOS is asked for Apple's own rating sheet directly. The game shows no question of its own first
    /// (App Review Guideline 5.6.1 disallows custom review prompts; Apple decides whether its sheet appears). Android
    /// asks Google Play's in-app review the same way (Plugins/Android/CrosswindReview.java; Play decides whether its card
    /// appears and nothing is reported back). Settings keeps a Rate row that opens the store page on both.
    /// </summary>
    public sealed partial class Hud
    {
        const string RateAskedPref = "cw_rate_asked";
        const int RateFromStars = 3;
#if UNITY_ANDROID
        public const string ReviewUrl = "https://play.google.com/store/apps/details?id=com.rushingtech.crosswind";      // opens in the Play Store app
#else
        public const string ReviewUrl = "https://apps.apple.com/app/id6833564340?action=write-review";
#endif

        public const string PrivacyUrl = "https://mrnickrushing.github.io/crosswind/privacy.html";
        public const string SupportUrl = "https://mrnickrushing.github.io/crosswind/support.html";
        public const string FeedbackInbox = "nickrushing@rushingtechnologies.com";

        /// <summary>Settings → Send feedback: the phone's mail app, addressed to the studio, with the build and device
        /// already written under the space for the player's report.</summary>
        void FileAReport()
        {
            Telemetry.Track("Feedback.opened");
            string tail = "\r\n\r\n\r\n---\r\nCrosswind " + Application.version + "\r\nPhone: " + SystemInfo.deviceModel + "\r\nSystem: " + SystemInfo.operatingSystem;
            Application.OpenURL("mailto:" + FeedbackInbox + "?subject=" + System.Uri.EscapeDataString("Crosswind feedback") + "&body=" + System.Uri.EscapeDataString(tail));
        }

        float _rateIn = -1;
        RectTransform _rateCard;

        static bool RateAsked { get { return PlayerPrefs.GetInt(RateAskedPref, 0) == 1; } }

        static void MarkRateAsked() { PlayerPrefs.SetInt(RateAskedPref, 1); PlayerPrefs.Save(); }

        /// <summary>A good moment just happened (a new star): ask once the screen is clear again.</summary>
        void RateSoon(int stars)
        {
            if (RateAsked || stars < RateFromStars) return;
            _rateIn = 2f;
        }

        void UpdateRate()
        {
            if (_rateIn < 0 || GameRoot.Guesting) return;
            // Wait for the star banner, the tutorial, a sheet, and any card of the game's own (welcome back, a crate...).
            if (_bannerT > 0 || TutStep != Tut.Done || _tab >= 0 || OtherModal() || _crateCard != null || _incCard != null || _placing != null) return;
            if ((_rateIn -= Time.unscaledDeltaTime) > 0) return;
            _rateIn = -1;
            if (RateAsked) return;
#if UNITY_IOS && !UNITY_EDITOR
            MarkRateAsked();
            UnityEngine.iOS.Device.RequestStoreReview();
            Telemetry.Feature("rate", "native_sheet_asked");
#elif UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var review = new AndroidJavaClass("com.rushingtech.crosswind.CrosswindReview"))
                    review.CallStatic("ask", player.GetStatic<AndroidJavaObject>("currentActivity"));
                MarkRateAsked();        // only once the ask reached Play; a call that failed is tried at the next star
                Telemetry.Feature("rate", "play_card_asked");
            }
            catch (System.Exception) { }
#endif
        }

        void CloseRateCard()
        {
            if (_rateCard != null) Destroy(_rateCard.gameObject);
            _rateCard = null;
        }

        /// <summary>The Settings row: straight to the App Store's review page.</summary>
        static void OpenStoreReview()
        {
            MarkRateAsked();
            Application.OpenURL(ReviewUrl);
        }
    }
}
