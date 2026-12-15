using Crosswind.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Crosswind.Game
{
    /// <summary>
    /// The player's picture at the left of the status block (top left of the airfield) and the ACCOUNT sheet it opens:
    /// who you are (name, picture, friend code), signing in and out, deleting the account, and help (HOW TO PLAY, a
    /// guided challenge shift). FRIENDS keeps the friends; this is where the account lives.
    /// </summary>
    public sealed partial class Hud
    {
        const int AccountTab = 7;
        RectTransform _me, _meFace; int _meIcon = -1; Image _meRing;

        /// <summary>The picture button: the face the player chose, a small badge that says "account", the whole tile a button.</summary>
        void BuildMe(RectTransform top)
        {
            var b = Ui.Button("Me", top, null, new Color(0, 0, 0, 0), () => { if (TutStep == Tut.Done) OpenTab(_tab == AccountTab ? -1 : AccountTab); }, 20);
            _me = (RectTransform)b.transform;
            _me.Place(new Vector2(0, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(66, 0), new Vector2(108, 108));
            _meRing = Ui.ArtImg("Ring", _me, "button", Ui.Blue, 44); _meRing.raycastTarget = false;
            _meRing.rectTransform.Fill(-3);
            _meRing.gameObject.SetActive(false);
        }

        void UpdateMe()
        {
            if (_me == null) return;
            if (_meIcon != _sim.State.playerIcon)
            {
                _meIcon = _sim.State.playerIcon;
                if (_meFace != null) Destroy(_meFace.gameObject);
                _meFace = FaceTile(_me, _sim.Face, "", TintSocial, new Vector2(0.5f, 0.5f), Vector2.zero, 100);
                foreach (var g in _meFace.GetComponentsInChildren<Graphic>()) g.raycastTarget = false;
                // A small plate at the corner: the person glyph, so the picture reads as "you" and not as decoration.
                var badge = Ui.Img("Badge", _meFace, Ui.Blue); badge.sprite = Ui.Circle; badge.raycastTarget = false;
                badge.rectTransform.Place(new Vector2(1, 0), new Vector2(0.5f, 0.5f), new Vector2(-10, 10), new Vector2(34, 34));
                var glyph = Ui.Img("Glyph", badge.transform, Color.white); glyph.sprite = Ui.Ic("user"); glyph.preserveAspect = true; glyph.raycastTarget = false;
                glyph.rectTransform.Fill(7);
            }
            bool open = _tab == AccountTab;
            if (_meRing.gameObject.activeSelf != open) _meRing.gameObject.SetActive(open);
        }

        void AccountSheet()
        {
            var s = _sim;
            _sheetTitle.text = "ACCOUNT";
            bool signed = Account.SignedIn;
            if (signed) { EnsureRegistered(); SyncProfile(); }
            Header("YOU");
            ProfileRows(signed);
            if (!signed)
            {
                Header("YOUR CROSSWIND ACCOUNT");
                // Both, on every platform, with equal weight (App Review 4.8): the platform's own first.
                bool appleFirst = !Device.Android;
                for (int i = 0; i < 2; i++)
                {
                    bool google = (i == 0) != appleFirst;
                    if (google ? !GoogleAccount.Supported : !AppleAccount.Supported) continue;
                    Ico("user", TintSocial).Entry("Sign in with " + (google ? "Google" : "Apple"), null, "Your Crosswind account: add friends by code, compare airports, swap a daily gift. The same account on iPhone, iPad and Android. We never see your email.",
                        "SIGN IN", null, () => Account.SignIn(google, (ok, msg) => { if (ok) { Telemetry.Track("Account.signedIn", ("Account.provider", google ? "google" : "apple")); Toast("Signed in"); EnsureRegistered(); } else if (msg != null) Toast(msg); _dirty = true; }), Ui.Ink + new Color(0.1f, 0.1f, 0.1f, 0));
                }
                if (!Account.Supported)
                    Ico("user", TintSocial).Entry("Sign in isn't available here", null, "Friend codes, the weekly co-op goal and daily gifts need a Crosswind account; everything else in the game is here.", null, null, null);
            }
            else
            {
                Header("SIGNED IN WITH " + Account.With.ToUpperInvariant());
                Ico("signout").Entry("Sign out", null, Device.Android ? "Your airport stays on this device. Your friends keep you on their list." : "Your airport stays on this device and in your iCloud. Your friends keep you on their list.", "SIGN OUT", null, () => { Telemetry.Track("Account.signedOut", ("Account.provider", Account.Google ? "google" : "apple")); Account.SignOut(); Toast("Signed out"); }, Ui.Card);
                Ico("trash", TintRed).Entry("Delete account", null, "Erases your account, your code and every friendship from our server for good. Your airport stays on this device (Settings > Erase everything removes that too).", "DELETE", null, ConfirmDeleteAccount, Ui.Red);
            }
            Header("HELP");
            Ico("book", TintGreen).Entry("How to play", null, "Priya's short guide to running the airport: flights, crews, the clock and growing.", "OPEN", null, () => ShowHowTo(0), Ui.Green);
            string held = TutStep != Tut.Done ? "After the tutorial" : GameRoot.Guesting ? "In a challenge now" : s.ShiftOn ? "Finish your shift first" : null;
            Ico("clock", TintAir).Entry("Guided challenge shift", null, "Play this week's ninety-second challenge with Priya talking you through every step. Your airport waits exactly as it is.", "PLAY", held,
                () => { GuestCoachWanted = true; OpenTab(-1); GameRoot.Instance.BeginGuest(s.GuestThisWeek); }, Ui.Blue);
            Header("ELSEWHERE");
            Ico("users", TintSocial).Entry("Friends", null, "Add friends by code, compare airports and swap a daily gift.", "OPEN", null, () => OpenTab(FriendsTab), Ui.Card);
            Ico("gear").Entry("Settings", null, "Sound, music, reminders, your save and Erase everything are at the foot of EMPIRE.", "OPEN", null, () => OpenTab(EmpireTab), Ui.Card);
        }
    }
}
