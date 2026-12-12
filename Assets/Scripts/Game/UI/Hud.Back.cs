using UnityEngine;

namespace Crosswind.Game
{
    /// <summary>
    /// Android's back button (and gesture): closes whatever is on top, one layer a press: a question, an offer, the
    /// rating card, photo mode, the open sheet, a moment card, the terminal view. With nothing left to close it puts
    /// the game in the background, as Android apps do, instead of quitting it.
    /// </summary>
    public sealed partial class Hud
    {
        void UpdateBack()
        {
#if UNITY_ANDROID
            var keys = UnityEngine.InputSystem.Keyboard.current;        // Android reports back as Escape
            if (keys == null || !keys.escapeKey.wasPressedThisFrame) return;
            if (_prompt != null) { Destroy(_prompt.gameObject); _prompt = null; }
            else if (_confirm != null) { Destroy(_confirm.gameObject); _confirm = null; }
            // Cards that ask for an answer of their own (time away to collect, the charter's debrief, the tutorial's
            // cards) stay: back neither closes what is behind them nor leaves the game with them up.
            else if (_away != null || _charter != null || (_tutCard != null && _tutCard.gameObject.activeInHierarchy)) return;
            else if (_beforeAfter != null) CloseBeforeAfter();
            else if (_crateCard != null) { Destroy(_crateCard.gameObject); _crateCard = null; _dirty = true; }
            else if (_incCard != null) CloseIncident();
            else if (_guestCard != null) { CloseGuestOffer(); return; }
            else if (_offer != null) CloseOffer();
            else if (_rateCard != null) CloseRateCard();
            else if (PhotoMode) { SetPhotoMode(false); return; }        // has its own sound
            else if (_tab >= 0) { OpenTab(-1); return; }                // before leaving a challenge: the sheet is what is on top
            else if (GameRoot.Guesting) { LeaveGuest(); return; }
            else if (_moment != null) CloseMoment();
            else if (_placing != null) StopPlacing();
            else if (_picked != null || _bay >= 0 || _need >= 0) ClosePick();
            else if (_pax != null) { _pax = null; _paxCard.gameObject.SetActive(false); }
            else if (CameraRig.Inside) { GoInside(false); return; }
            else
            {
#if !UNITY_EDITOR
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                    activity.Call<bool>("moveTaskToBack", true);
#endif
                return;
            }
            Sfx.Play("close", 0.5f);
#endif
        }
    }
}
