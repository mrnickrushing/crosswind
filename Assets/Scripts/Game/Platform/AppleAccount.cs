using System;
using Crosswind.Core;
using UnityEngine;
#if UNITY_IOS
using AppleAuth;
using AppleAuth.Enums;
using AppleAuth.Extensions;
using AppleAuth.Interfaces;
using AppleAuth.Native;
#endif

namespace Crosswind.Game
{
    /// <summary>
    /// The player's account: Sign in with Apple (optional), on iPhone and iPad through the system's own sheet and on
    /// Android through Apple's sign-in page. Signing in creates the account the friends service knows
    /// (Apple's opaque user id goes to it over HTTPS and is stored there only as a hash), and names the manager from the first name Apple
    /// sends if none was chosen. The airport itself travels through iCloud (<see cref="CloudSave"/>). In the Editor a
    /// stand-in account lets the whole flow be played without an iPhone.
    /// </summary>
    public static class AppleAccount
    {
        const string UserKey = "apple.user";
        public static string UserId { get { return PlayerPrefs.GetString(UserKey, ""); } }
        public static bool SignedIn { get { return UserId.Length > 0; } }
        public static event Action Changed;

        /// <summary>The identity token from the last sign-in with Apple (a signed JWT the friends server checks with
        /// Apple), and when it came: Apple's tokens are good for ten minutes.</summary>
        static string _idToken; static float _idTokenAt = -999;
        const float TokenFor = 8 * 60;

#if UNITY_IOS
        static IAppleAuthManager _auth;
        public static bool Supported { get { return Application.isEditor || (Application.platform == RuntimePlatform.IPhonePlayer && AppleAuthManager.IsCurrentPlatformSupported); } }

        /// <summary>Call once at startup: checks a saved sign-in is still valid.</summary>
        public static void Start()
        {
            if (Application.isEditor || !AppleAuthManager.IsCurrentPlatformSupported) return;
            _auth = new AppleAuthManager(new PayloadDeserializer());
            if (!SignedIn) return;
            _auth.GetCredentialState(UserId, state => { if (state != CredentialState.Authorized) SignOut(); }, error => { });   // offline: keep the saved sign-in
        }

        /// <summary>Pumps the native callbacks (call every frame).</summary>
        public static void Update() { if (_auth != null) _auth.Update(); }

        public static void SignIn(int attempt, Action<bool, string> done)
        {
            if (Application.isEditor) { EditorSignIn(done); return; }
            if (_auth == null) { done(false, "Sign in with Apple works on iPhone and iPad."); return; }
            _auth.LoginWithAppleId(new AppleAuthLoginArgs(LoginOptions.IncludeFullName), credential =>
            {
                if (attempt != Account.Attempt) return;     // a newer attempt or a sign-out came first
                var apple = credential as IAppleIDCredential;
                if (GoogleAccount.SignedIn) { done(false, "Sign out of Google first."); return; }
                Keep(apple);
                if (FriendsClient.SignedIn && credential.User != UserId) FriendsClient.Forget();    // a new account registers afresh
                PlayerPrefs.SetString(UserKey, credential.User);
                PlayerPrefs.Save();
                // Apple sends the name only on the very first sign-in.
                if (apple != null && apple.FullName != null && !string.IsNullOrEmpty(apple.FullName.GivenName)
                    && GameRoot.Home != null && string.IsNullOrEmpty(GameRoot.Home.State.playerName))
                    GameRoot.Home.Rename(apple.FullName.GivenName);
                Changed?.Invoke();
                done(true, null);
            }, error =>
            {
                var cancelled = error.GetAuthorizationErrorCode() == AuthorizationErrorCode.Canceled;
                done(false, cancelled ? null : "Sign in with Apple failed. Please try again.");
            });
        }

        static void Keep(IAppleIDCredential apple)
        {
            if (apple == null || apple.IdentityToken == null || apple.IdentityToken.Length == 0) return;
            _idToken = System.Text.Encoding.UTF8.GetString(apple.IdentityToken); _idTokenAt = Time.realtimeSinceStartup;
        }

        /// <summary>A current identity token for the friends server: the one from a sign-in a few minutes ago, else one
        /// from a quick sign-in with the Apple ID already used here (no form; at most Apple's own short confirmation).
        /// done(null) when there is none to be had (signed out, offline, or not an iPhone or iPad).</summary>
        public static void IdentityToken(Action<string> done)
        {
            if (_idToken != null && Time.realtimeSinceStartup - _idTokenAt < TokenFor) { done(_idToken); return; }
            if (_auth == null || !SignedIn) { done(null); return; }
            _auth.QuickLogin(credential =>
            {
                var apple = credential as IAppleIDCredential;
                if (apple == null || apple.User != UserId) { done(null); return; }
                Keep(apple);
                done(_idToken);
            }, error => done(null));
        }

        /// <summary>A fresh authorization code from the Apple ID signed in here, for the server to end Sign in with Apple
        /// when the account is deleted (it is used once, at once, and never kept). done(null) when there is none.</summary>
        public static void AuthorizationCode(Action<string> done)
        {
            if (_auth == null || !SignedIn) { done(null); return; }
            _auth.QuickLogin(credential =>
            {
                var apple = credential as IAppleIDCredential;
                if (apple == null || apple.User != UserId || apple.AuthorizationCode == null || apple.AuthorizationCode.Length == 0) { done(null); return; }
                Keep(apple);
                done(System.Text.Encoding.UTF8.GetString(apple.AuthorizationCode));
            }, error => done(null));
        }
#elif UNITY_ANDROID
        // Android has no Sign in with Apple of its own: the game opens Apple's sign-in page in the browser for the
        // Services ID below (grouped under the app, so it is the same Apple account and the same Crosswind account as on
        // an iPhone). The game makes a secret and keeps it (also across Android closing the game while the browser is
        // open); Apple gets only its SHA-256 as the state. Apple posts its answer to the friends server's /apple/return,
        // which keeps the identity token and sends the game back through crosswind://signin/apple?state=... carrying
        // nothing else (GameRoot.OnLink -> OnReturn). The game then claims the token with the secret
        // (FriendsClient.ClaimApple). The server also keeps what it needs to revoke Sign in with Apple on deletion.
        public const string WebClient = "com.rushingtech.crosswind.signin";
        public static bool Supported { get { return true; } }
        public static bool ViaWeb { get { return !Application.isEditor; } }
        public static void Start() { }
        public static void Update() { }

        const string HandoffKey = "apple.handoff";   // "secret|unix time"
        static int _attempt;
        const long HandoffFor = 10 * 60;
        static Action<bool, string> _pending;

        public static void SignIn(int attempt, Action<bool, string> done)
        {
            if (Application.isEditor) { EditorSignIn(done); return; }
            _attempt = attempt;
            string secret = Random64(43);
            PlayerPrefs.SetString(HandoffKey, secret + "|" + DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            PlayerPrefs.Save();
            _pending = done;
            Application.OpenURL("https://appleid.apple.com/auth/authorize?response_type=code%20id_token&response_mode=form_post&scope=name"
                + "&client_id=" + Uri.EscapeDataString(WebClient)
                + "&redirect_uri=" + Uri.EscapeDataString(FriendsClient.Endpoint + "/apple/return")
                + "&state=" + StateOf(secret) + "&nonce=" + StateOf("nonce:" + secret));   // checked by the server at the claim; never in the link
        }

        /// <summary>Takes Apple's answer when the link is one (true). A link whose state isn't this game's own waiting
        /// request is ignored and leaves that request waiting.</summary>
        public static bool OnReturn(string url)
        {
            const string Prefix = "crosswind://signin/apple?";
            if (string.IsNullOrEmpty(url) || !url.StartsWith(Prefix, StringComparison.Ordinal)) return false;
            var q = Query(url);
            string state, error, secret = WaitingSecret();
            q.TryGetValue("state", out state);
            if (secret == null || string.IsNullOrEmpty(state) || state != StateOf(secret)) return true;
            PlayerPrefs.DeleteKey(HandoffKey); PlayerPrefs.Save();
            var done = _pending; _pending = null;
            // A warm return lands only while it is still the latest attempt; a cold one (the game was closed meanwhile)
            // only if nothing happened since it came back. Either way the generation is fixed now and checked again
            // when the claim answers.
            if (done != null && _attempt != Account.Attempt) return true;
            int at = Account.Attempt;
            if (q.TryGetValue("error", out error)) { done?.Invoke(false, error == "cancelled" ? null : "Sign in with Apple failed. Please try again."); return true; }
            FriendsClient.Run(FriendsClient.ClaimApple(secret, (token, name) =>
            {
                string user = Jwt.Subject(token);
                if (user == null) { done?.Invoke(false, "Sign in with Apple failed. Please try again."); return; }
                if (at != Account.Attempt) return;
                if (Account.SignedIn) { done?.Invoke(false, "Sign out first."); return; }
                _idToken = token; _idTokenAt = Time.realtimeSinceStartup;
                if (FriendsClient.SignedIn) FriendsClient.Forget();    // a new sign-in registers afresh
                PlayerPrefs.SetString(UserKey, user);
                PlayerPrefs.Save();
                if (!string.IsNullOrEmpty(name) && GameRoot.Home != null && string.IsNullOrEmpty(GameRoot.Home.State.playerName)) GameRoot.Home.Rename(name);
                if (done == null) _coldSignIn = true;
                Changed?.Invoke();
                done?.Invoke(true, null);
            }));
            return true;
        }

        static bool _coldSignIn;
        /// <summary>A sign-in finished with no screen waiting for it (the HUD registers it once, when it can).</summary>
        public static bool TakeColdSignIn() { bool was = _coldSignIn; _coldSignIn = false; return was; }

        static string WaitingSecret()
        {
            var parts = PlayerPrefs.GetString(HandoffKey, "").Split('|');
            long at;
            if (parts.Length != 2 || parts[0].Length != 43 || !long.TryParse(parts[1], out at)) return null;
            return DateTimeOffset.UtcNow.ToUnixTimeSeconds() - at <= HandoffFor ? parts[0] : null;
        }

        static string StateOf(string secret)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
                return Convert.ToBase64String(sha.ComputeHash(System.Text.Encoding.ASCII.GetBytes(secret))).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        /// <summary>The identity token from a sign-in a few minutes ago, else null: the browser can't be opened quietly,
        /// and the friends server's own session carries the player after the first registration.</summary>
        public static void IdentityToken(Action<string> done)
        {
            done(_idToken != null && Time.realtimeSinceStartup - _idTokenAt < TokenFor ? _idToken : null);
        }

        /// <summary>None on Android: the server revokes with the refresh token it kept at sign-in.</summary>
        public static void AuthorizationCode(Action<string> done) { done(null); }

        static string Random64(int n)
        {
            const string Chars = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_";
            var bytes = new byte[n];
            using (var rng = System.Security.Cryptography.RandomNumberGenerator.Create()) rng.GetBytes(bytes);
            var sb = new System.Text.StringBuilder(n);
            foreach (var b in bytes) sb.Append(Chars[b & 63]);
            return sb.ToString();
        }

        static System.Collections.Generic.Dictionary<string, string> Query(string url)
        {
            var d = new System.Collections.Generic.Dictionary<string, string>();
            int at = url.IndexOf('?');
            if (at < 0) return d;
            foreach (var pair in url.Substring(at + 1).Split('&'))
            {
                int eq = pair.IndexOf('=');
                if (eq <= 0) continue;
                d[Uri.UnescapeDataString(pair.Substring(0, eq).Replace('+', ' '))] = Uri.UnescapeDataString(pair.Substring(eq + 1).Replace('+', ' '));
            }
            return d;
        }
#else
        public static void AuthorizationCode(Action<string> done) { done(null); }
        public static void IdentityToken(Action<string> done) { done(null); }
        public static bool Supported { get { return Application.isEditor; } }
        public static void Start() { }
        public static void Update() { }
        public static void SignIn(int attempt, Action<bool, string> done) { if (Application.isEditor) EditorSignIn(done); else done(false, "Sign in with Apple works on iPhone and iPad."); }
#endif

#if !UNITY_ANDROID
        public static bool TakeColdSignIn() { return false; }
        public const string WebClient = "";
        public static bool ViaWeb { get { return false; } }
        public static bool OnReturn(string url) { return false; }
#endif

        static void EditorSignIn(Action<bool, string> done)
        {
            PlayerPrefs.SetString(UserKey, "editor-" + SystemInfo.deviceUniqueIdentifier);
            PlayerPrefs.Save();
            Changed?.Invoke();
            done(true, null);
        }

        public static void SignOut()
        {
            PlayerPrefs.DeleteKey(UserKey);
            PlayerPrefs.DeleteKey("apple.handoff");     // an Android sign-in still open in the browser can't land after this
            PlayerPrefs.Save();
            _idToken = null;
            if (FriendsClient.SignedIn) FriendsClient.Run(FriendsClient.SignOutHere());     // ends this device's session on the server
            else FriendsClient.Forget();
            Changed?.Invoke();
        }
    }
}
