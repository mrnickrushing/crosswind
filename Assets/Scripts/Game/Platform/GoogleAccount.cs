using System;
using UnityEngine;

namespace Crosswind.Game
{
    /// <summary>
    /// Sign in with Google, on both platforms (<see cref="Account"/>). On Android the system's Credential Manager
    /// (Plugins/Android/CrosswindGoogle.java) returns a Google ID token issued for the game's OAuth web client id. On
    /// iPhone and iPad Google's sign-in page opens in the system's secure browser sheet (Plugins/iOS/CrosswindGoogleSheet.mm)
    /// for the game's iOS client, and the code it returns is exchanged here (PKCE, no secret) for an ID token and a
    /// refresh token, which later fetches fresh ID tokens without asking again. The friends server checks the token with
    /// Google and knows the player by its subject (the same on both platforms), kept there only as a hash. The game asks
    /// Google for nothing but "openid" and keeps only that opaque id (and on iPhone the refresh token) on the device.
    /// </summary>
    public static class GoogleAccount
    {
        /// <summary>The OAuth 2.0 **web** client id from the game's Google Cloud project (the same value the worker has
        /// as GOOGLE_CLIENT_ID). Empty: Sign in with Google is not offered.</summary>
        public const string WebClientId = "331293896956-5vlthd905dtoegn0qvfdtjpgc8v5nrkr.apps.googleusercontent.com";
        /// <summary>The OAuth 2.0 **iOS** client (bundle com.rushingtech.crosswind) in the same Google Cloud project; the
        /// worker lists it in GOOGLE_CLIENT_ID too.</summary>
        public const string IosClientId = "331293896956-k6ort2jdbuierpneqpg2k3njb8l2dggk.apps.googleusercontent.com";
        /// <summary>The iOS client's redirect: its id reversed, which Google accepts for this client only.</summary>
        static string IosScheme { get { return "com.googleusercontent.apps." + IosClientId.Replace(".apps.googleusercontent.com", ""); } }

        const string UserKey = "google.user";
        public static string UserId { get { return PlayerPrefs.GetString(UserKey, ""); } }
        public static bool SignedIn { get { return UserId.Length > 0; } }
        public static event Action Changed;
        /// <summary>Google's sheet (or a token exchange) is open.</summary>
        public static bool Busy { get { return _waiting != null; } }

        /// <summary>Google's ID tokens are good for an hour; one is reused for fifty minutes.</summary>
        static string _idToken; static float _idTokenAt = -9999;
        const float TokenFor = 50 * 60, QuietRetry = 10 * 60;
        static float _quietFailedAt = -9999;

        public static bool Supported
        {
            get
            {
                if (Application.isEditor) return false;
                if (Application.platform == RuntimePlatform.IPhonePlayer) return IosClientId.Length > 0;
                return Device.Android && WebClientId.Length > 0;
            }
        }
        static bool OnIos { get { return Application.platform == RuntimePlatform.IPhonePlayer; } }
        const string RefreshKey = "google.refresh";

        public static void SignIn(int attempt, Action<bool, string> done)
        {
            if (!Supported) { done(false, "Sign in with Google isn't available here."); return; }
            Ask(false, (token, why) =>
            {
                if (attempt != Account.Attempt) return;     // a newer attempt or a sign-out came first
                string user = token != null ? Jwt.Subject(token) : null;
                if (user == null) { done(false, why == "cancelled" ? null : why == "none" ? "No Google account on this device" : why ?? "Sign in with Google failed. Please try again."); return; }
                if (AppleAccount.SignedIn) { done(false, "Sign out of Apple first."); return; }
                _idToken = token; _idTokenAt = Time.realtimeSinceStartup; _quietFailedAt = -9999;
                if (FriendsClient.SignedIn && user != UserId) FriendsClient.Forget();    // a new account registers afresh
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
                if (token == null || Jwt.Subject(token) != UserId) { _quietFailedAt = Time.realtimeSinceStartup; done(null); return; }
                _idToken = token; _idTokenAt = Time.realtimeSinceStartup;
                done(token);
            });
        }

        public static void SignOut()
        {
            PlayerPrefs.DeleteKey(UserKey);
            PlayerPrefs.Save();
            _idToken = null;
            if (OnIos) ForgetRefresh(); else Native("signOut");
            if (FriendsClient.SignedIn) FriendsClient.Run(FriendsClient.SignOutHere());     // ends this device's session on the server
            else FriendsClient.Forget();
            Changed?.Invoke();
        }


        // ---- asking the platform ----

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
            if (OnIos) { if (quiet) _receiver.StartCoroutine(Refresh()); else OpenSheet(); return; }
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

        // ---- iPhone and iPad: Google's page in the secure browser sheet, then the code exchanged with PKCE ----

        const string TokenUrl = "https://oauth2.googleapis.com/token";
        static string _verifier, _state;

        static void OpenSheet()
        {
            _verifier = Random64(64); _state = Random64(24);
            string challenge;
            using (var sha = System.Security.Cryptography.SHA256.Create())
                challenge = Convert.ToBase64String(sha.ComputeHash(System.Text.Encoding.ASCII.GetBytes(_verifier))).TrimEnd('=').Replace('+', '-').Replace('/', '_');
            string url = "https://accounts.google.com/o/oauth2/v2/auth?response_type=code&scope=openid&prompt=select_account"
                + "&client_id=" + Uri.EscapeDataString(IosClientId)
                + "&redirect_uri=" + Uri.EscapeDataString(IosScheme + ":/oauth2redirect")
                + "&code_challenge=" + challenge + "&code_challenge_method=S256&state=" + _state;
#if UNITY_IOS && !UNITY_EDITOR
            CrosswindGoogleOpen(url, IosScheme, _receiver.name);
#else
            Answer(null, "Sign in with Google isn't available on this device");
#endif
        }

#if UNITY_IOS && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern void CrosswindGoogleOpen(string url, string scheme, string receiver);
#endif

        static void OnSheetReturned(string url)
        {
            string code = null, state = null, error = null;
            int at = url.IndexOf('?');
            if (at >= 0)
                foreach (var pair in url.Substring(at + 1).Split('&'))
                {
                    int eq = pair.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = pair.Substring(0, eq), v = Uri.UnescapeDataString(pair.Substring(eq + 1));
                    if (k == "code") code = v; else if (k == "state") state = v; else if (k == "error") error = v;
                }
            if (error != null || code == null) { Answer(null, error == "access_denied" ? "cancelled" : null); return; }
            if (state != _state) { Answer(null, null); return; }
            _receiver.StartCoroutine(Exchange("grant_type=authorization_code&code=" + Uri.EscapeDataString(code)
                + "&code_verifier=" + _verifier + "&redirect_uri=" + Uri.EscapeDataString(IosScheme + ":/oauth2redirect")));
        }

        static System.Collections.IEnumerator Refresh()
        {
            string refresh = Vault.Get(RefreshKey);
            if (string.IsNullOrEmpty(refresh)) { Answer(null, null); yield break; }
            yield return Exchange("grant_type=refresh_token&refresh_token=" + Uri.EscapeDataString(refresh));
        }

        static System.Collections.IEnumerator Exchange(string form)
        {
            var body = System.Text.Encoding.UTF8.GetBytes("client_id=" + Uri.EscapeDataString(IosClientId) + "&" + form);
            using (var req = new UnityEngine.Networking.UnityWebRequest(TokenUrl, "POST"))
            {
                req.uploadHandler = new UnityEngine.Networking.UploadHandlerRaw(body);
                req.downloadHandler = new UnityEngine.Networking.DownloadHandlerBuffer();
                req.SetRequestHeader("Content-Type", "application/x-www-form-urlencoded");
                req.timeout = 20;
                yield return req.SendWebRequest();
                if (req.result != UnityEngine.Networking.UnityWebRequest.Result.Success)
                {
                    // A refresh token Google no longer honours (the player removed the game from their Google Account) is dropped.
                    if (req.responseCode == 400 && form.StartsWith("grant_type=refresh_token", StringComparison.Ordinal)) Vault.Delete(RefreshKey);
                    Answer(null, req.responseCode == 0 ? "Couldn't reach Google. Check your connection." : null);
                    yield break;
                }
                TokenReply reply = null;
                try { reply = JsonUtility.FromJson<TokenReply>(req.downloadHandler.text); } catch (Exception) { reply = null; }
                if (reply == null || string.IsNullOrEmpty(reply.id_token)) { Answer(null, null); yield break; }
                if (!string.IsNullOrEmpty(reply.refresh_token)) Vault.Set(RefreshKey, reply.refresh_token);
                Answer(reply.id_token, null);
            }
        }

        [Serializable] sealed class TokenReply { public string id_token; public string refresh_token; }

        /// <summary>The refresh token lives in the iOS Keychain (this device only, after first unlock), never in PlayerPrefs.</summary>
        static class Vault
        {
#if UNITY_IOS && !UNITY_EDITOR
            [System.Runtime.InteropServices.DllImport("__Internal")] static extern void CrosswindVaultSet(string key, string value);
            [System.Runtime.InteropServices.DllImport("__Internal")] static extern string CrosswindVaultGet(string key);
            [System.Runtime.InteropServices.DllImport("__Internal")] static extern void CrosswindVaultDelete(string key);
            public static void Set(string key, string value) { CrosswindVaultSet(key, value); }
            public static string Get(string key) { return CrosswindVaultGet(key); }
            public static void Delete(string key) { CrosswindVaultDelete(key); }
#else
            public static void Set(string key, string value) { }
            public static string Get(string key) { return null; }
            public static void Delete(string key) { }
#endif
        }

        /// <summary>Signing out on iPhone: the refresh token is revoked with Google (best effort) and forgotten.</summary>
        static void ForgetRefresh()
        {
            string refresh = Vault.Get(RefreshKey);
            Vault.Delete(RefreshKey);
            if (!string.IsNullOrEmpty(refresh) && _receiver != null) _receiver.StartCoroutine(Revoke(refresh));
        }

        static System.Collections.IEnumerator Revoke(string token)
        {
            using (var req = UnityEngine.Networking.UnityWebRequest.PostWwwForm("https://oauth2.googleapis.com/revoke?token=" + Uri.EscapeDataString(token), ""))
            {
                req.timeout = 15;
                yield return req.SendWebRequest();
            }
        }

        static string Random64(int n)
        {
            const string Chars = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_";
            var bytes = new byte[n];
            using (var rng = System.Security.Cryptography.RandomNumberGenerator.Create()) rng.GetBytes(bytes);
            var sb = new System.Text.StringBuilder(n);
            foreach (var b in bytes) sb.Append(Chars[b & 63]);
            return sb.ToString();
        }

        sealed class Receiver : MonoBehaviour
        {
            public void OnGoogleToken(string token) { Answer(string.IsNullOrEmpty(token) ? null : token, null); }
            public void OnGoogleFailed(string why) { Answer(null, why); }
            public void OnGoogleReturn(string url) { OnSheetReturned(url); }
        }
    }

    /// <summary>
    /// The player's Crosswind account, whichever way they signed in: Sign in with Apple (<see cref="AppleAccount"/>, also
    /// the Editor's stand-in) or Sign in with Google (<see cref="GoogleAccount"/>), both offered on iPhone, iPad and
    /// Android. One at a time: signed in with one, the other isn't offered until the player signs out. The interface
    /// and the store talk to this.
    /// </summary>
    public static class Account
    {
        /// <summary>Signed in with Google (else Apple, or nobody).</summary>
        public static bool Google { get { return GoogleAccount.SignedIn; } }
        /// <summary>"google" or "apple": what the friends server is told the identity token is.</summary>
        public static string Provider { get { return Google ? "google" : "apple"; } }
        /// <summary>"Google" or "Apple", for sentences.</summary>
        public static string With { get { return Google ? "Google" : "Apple"; } }
        public static bool Supported { get { return AppleAccount.Supported || GoogleAccount.Supported; } }
        public static bool SignedIn { get { return AppleAccount.SignedIn || GoogleAccount.SignedIn; } }
        /// <summary>The id purchases are filed under (RevenueCat): Apple's as it always was, Google's under its own prefix.</summary>
        public static string UserId { get { return GoogleAccount.SignedIn ? "google:" + GoogleAccount.UserId : AppleAccount.UserId; } }

        public static event Action Changed { add { AppleAccount.Changed += value; GoogleAccount.Changed += value; } remove { AppleAccount.Changed -= value; GoogleAccount.Changed -= value; } }

        /// <summary>Counts sign-in attempts and sign-outs: a provider's answer is taken only while it is still the
        /// latest attempt, so one started earlier (a browser left open, the other provider used meanwhile) can't land.</summary>
        public static int Attempt { get; private set; }

        public static void SignIn(bool google, Action<bool, string> done)
        {
            if (SignedIn) { done(false, "Already signed in with " + With + "."); return; }
            if (GoogleAccount.Busy) return;     // a second tap while Google's sheet is up: the first attempt carries on
            int mine = ++Attempt;
            Action<bool, string> once = (ok, msg) => { if (mine == Attempt) done(ok, msg); };
            if (google) GoogleAccount.SignIn(mine, once); else AppleAccount.SignIn(mine, once);
        }
        public static void IdentityToken(Action<string> done) { if (Google) GoogleAccount.IdentityToken(done); else AppleAccount.IdentityToken(done); }
        public static void SignOut()
        {
            Attempt++;
            PlayerPrefs.DeleteKey("apple.handoff");     // an Android Sign in with Apple still open in the browser can't land after this
            if (GoogleAccount.SignedIn) GoogleAccount.SignOut();
            if (AppleAccount.SignedIn) AppleAccount.SignOut();
            PlayerPrefs.Save();
        }
    }

    /// <summary>Reads an identity token's subject (the account's opaque id) from its middle part. The game does not
    /// check the signature: the friends server does, and only its answer opens anything.</summary>
    public static class Jwt
    {
        public static string Subject(string jwt)
        {
            try
            {
                if (string.IsNullOrEmpty(jwt)) return null;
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
    }
}
