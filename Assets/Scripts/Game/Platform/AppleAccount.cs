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
    /// The player's account: Sign in with Apple (optional). Signing in creates the account the friends service knows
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

        public static void SignIn(Action<bool, string> done)
        {
            if (Application.isEditor) { EditorSignIn(done); return; }
            if (_auth == null) { done(false, "Sign in with Apple works on iPhone and iPad."); return; }
            _auth.LoginWithAppleId(new AppleAuthLoginArgs(LoginOptions.IncludeFullName), credential =>
            {
                var apple = credential as IAppleIDCredential;
                Keep(apple);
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
#else
        public static void AuthorizationCode(Action<string> done) { done(null); }
        public static void IdentityToken(Action<string> done) { done(null); }
        public static bool Supported { get { return Application.isEditor; } }
        public static void Start() { }
        public static void Update() { }
        public static void SignIn(Action<bool, string> done) { if (Application.isEditor) EditorSignIn(done); else done(false, "Sign in with Apple works on iPhone and iPad."); }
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
            PlayerPrefs.Save();
            _idToken = null;
            if (FriendsClient.SignedIn) FriendsClient.Run(FriendsClient.SignOutHere());     // ends this device's session on the server
            else FriendsClient.Forget();
            Changed?.Invoke();
        }
    }
}
