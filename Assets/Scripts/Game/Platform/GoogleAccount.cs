using System;
using UnityEngine;

namespace Crosswind.Game
{
    /// <summary>
    /// Sign in with Google, the Android side of the player's account (<see cref="Account"/>). Android's Credential
    /// Manager (Plugins/Android/CrosswindGoogle.java) returns a Google ID token issued for the game's OAuth web client
    /// id; the friends server checks it with Google and knows the player by the token's subject, kept there only as a
    /// hash. The game asks Google for nothing else and keeps only that opaque id on the device.
    /// </summary>
    public static class GoogleAccount
    {
        /// <summary>The OAuth 2.0 **web** client id from the game's Google Cloud project (the same value the worker has
        /// as GOOGLE_CLIENT_ID). Empty: Sign in with Google is not offered.</summary>
        public const string WebClientId = "331293896956-5vlthd905dtoegn0qvfdtjpgc8v5nrkr.apps.googleusercontent.com";

        const string UserKey = "google.user";
        public static string UserId { get { return PlayerPrefs.GetString(UserKey, ""); } }
        public static bool SignedIn { get { return UserId.Length > 0; } }
        public static event Action Changed;

        /// <summary>Google's ID tokens are good for an hour; one is reused for fifty minutes.</summary>
        static string _idToken; static float _idTokenAt = -9999;
        const float TokenFor = 50 * 60, QuietRetry = 10 * 60;
        static float _quietFailedAt = -9999;

        public static bool Supported { get { return Device.Android && !Application.isEditor && WebClientId.Length > 0; } }

        public static void SignIn(Action<bool, string> done)
        {
            if (!Supported) { done(false, "Sign in with Google isn't available here."); return; }
            Ask(false, (token, why) =>
            {
                string user = token != null ? Subject(token) : null;
                if (user == null) { done(false, why == "cancelled" ? null : why == "none" ? "No Google account on this device" : why ?? "Sign in with Google failed. Please try again."); return; }
                _idToken = token; _idTokenAt = Time.realtimeSinceStartup; _quietFailedAt = -9999;
                PlayerPrefs.SetString(UserKey, user);
                PlayerPrefs.Save();
                Changed?.Invoke();
                done(true, null);
            });
        }

        /// <summary>A current ID token for the friends server: the last one while it is fresh, else one fetched quietly
        /// for the account already signed in here. done(null) when there is none (signed out, offline, another account).</summary>
        public static void IdentityToken(Action<string> done)
        {
            if (_idToken != null && Time.realtimeSinceStartup - _idTokenAt < TokenFor) { done(_idToken); return; }
            if (!Supported || !SignedIn) { done(null); return; }
            // With several Google accounts authorised, Android may show its chooser even for a quiet request: one the
            // player closed is not put in front of them again for ten minutes (signing in again asks at once).
            if (Time.realtimeSinceStartup - _quietFailedAt < QuietRetry) { done(null); return; }
            Ask(true, (token, why) =>
            {
                if (token == null || Subject(token) != UserId) { _quietFailedAt = Time.realtimeSinceStartup; done(null); return; }
                _idToken = token; _idTokenAt = Time.realtimeSinceStartup;
                done(token);
            });
        }

        public static void SignOut()
        {
            PlayerPrefs.DeleteKey(UserKey);
            PlayerPrefs.Save();
            _idToken = null;
            Native("signOut");
            if (FriendsClient.SignedIn) FriendsClient.Run(FriendsClient.SignOutHere());     // ends this device's session on the server
            else FriendsClient.Forget();
            Changed?.Invoke();
        }

        /// <summary>The token's subject (Google's opaque id for the account), read from the token's middle part. The
        /// game does not check the signature: the server does, and only its answer opens anything.</summary>
        public static string Subject(string jwt)
        {
            try
            {
                var parts = jwt.Split('.');
                if (parts.Length != 3) return null;
                string b = parts[1].Replace('-', '+').Replace('_', '/');
                while (b.Length % 4 != 0) b += "=";
                var claims = JsonUtility.FromJson<Claims>(System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(b)));
                return claims != null && !string.IsNullOrEmpty(claims.sub) ? claims.sub : null;
            }
            catch (Exception) { return null; }
        }

        [Serializable] sealed class Claims { public string sub; }

        // ---- the Android side ----

        static Receiver _receiver;
        static Action<string, string> _waiting;

        static void Ask(bool quiet, Action<string, string> then)
        {
            if (_waiting != null) { then(null, "cancelled"); return; }     // one sheet at a time
            if (_receiver == null)
            {
                var go = new GameObject("GoogleAccount");
                UnityEngine.Object.DontDestroyOnLoad(go);
                _receiver = go.AddComponent<Receiver>();
            }
            _waiting = then;
            if (!Native("signIn", WebClientId, _receiver.name, quiet)) Answer(null, "Sign in with Google isn't available on this device");
        }

        static void Answer(string token, string why)
        {
            var then = _waiting; _waiting = null;
            if (then != null) then(token, why);
        }

        static bool Native(string method, params object[] rest)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var google = new AndroidJavaClass("com.rushingtech.crosswind.CrosswindGoogle"))
                {
                    var args = new object[rest.Length + 1];
                    args[0] = activity; rest.CopyTo(args, 1);
                    google.CallStatic(method, args);
                }
                return true;
            }
            catch (Exception) { return false; }
#else
            return false;
#endif
        }

        sealed class Receiver : MonoBehaviour
        {
            public void OnGoogleToken(string token) { Answer(string.IsNullOrEmpty(token) ? null : token, null); }
            public void OnGoogleFailed(string why) { Answer(null, why); }
        }
    }

    /// <summary>
    /// The player's Crosswind account, whichever way they signed in: Sign in with Apple on iPhone and iPad
    /// (<see cref="AppleAccount"/>, also the Editor's stand-in), Sign in with Google on Android
    /// (<see cref="GoogleAccount"/>). The interface and the store talk to this.
    /// </summary>
    public static class Account
    {
        public static bool Google { get { return Device.Android && !Application.isEditor; } }
        /// <summary>"google" or "apple": what the friends server is told the identity token is.</summary>
        public static string Provider { get { return Google ? "google" : "apple"; } }
        /// <summary>"Google" or "Apple", for sentences.</summary>
        public static string With { get { return Google ? "Google" : "Apple"; } }
        public static bool Supported { get { return Google ? GoogleAccount.Supported : AppleAccount.Supported; } }
        public static bool SignedIn { get { return Google ? GoogleAccount.SignedIn : AppleAccount.SignedIn; } }
        /// <summary>The id purchases are filed under (RevenueCat): Apple's as it always was, Google's under its own prefix.</summary>
        public static string UserId { get { return Google ? (GoogleAccount.SignedIn ? "google:" + GoogleAccount.UserId : "") : AppleAccount.UserId; } }

        public static event Action Changed { add { AppleAccount.Changed += value; GoogleAccount.Changed += value; } remove { AppleAccount.Changed -= value; GoogleAccount.Changed -= value; } }

        public static void SignIn(Action<bool, string> done) { if (Google) GoogleAccount.SignIn(done); else AppleAccount.SignIn(done); }
        public static void IdentityToken(Action<string> done) { if (Google) GoogleAccount.IdentityToken(done); else AppleAccount.IdentityToken(done); }
        public static void SignOut() { if (Google) GoogleAccount.SignOut(); else AppleAccount.SignOut(); }
    }
}
