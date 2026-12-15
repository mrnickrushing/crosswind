using UnityEngine;
#if UNITY_IOS && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

namespace Crosswind.Game
{
    /// <summary>
    /// The phone answering a touch: a light tick for taps and sheets, a firmer knock for a placement or a dispatch, a
    /// double for good news and a buzz for a refusal. iOS uses its Taptic Engine (Plugins/iOS/CrosswindTaps.mm); Android
    /// asks the game's own view for the system's haptic feedback, which needs no VIBRATE permission and follows the
    /// phone's own touch-vibration setting. Settings > Vibration turns it off. Driven from <see cref="Sfx.Play"/>: a cue
    /// played in answer to a finger (in the frame a touch lands or lifts, which is when buttons act) is felt, even with the sound off; the airport's own
    /// cues (a flight paid, a build finishing by itself) are not, so the phone doesn't buzz in a pocket. Big moments
    /// that come by themselves (a new star) call <see cref="Feel"/> directly.
    /// </summary>
    public static class Taps
    {
        public enum Kind { Tick = 0, Knock = 1, Good = 2, Refused = 3 }
        const string OffPref = "cw_taps_off";

        public static bool On
        {
            get { return PlayerPrefs.GetInt(OffPref, 0) == 0; }
            set { PlayerPrefs.SetInt(OffPref, value ? 0 : 1); PlayerPrefs.Save(); if (value) Feel(Kind.Knock); }
        }

        /// <summary>The interface's sound cues, read as a feel; null for cues that shouldn't be felt (ambience, music).</summary>
        public static Kind? ForCue(string cue)
        {
            switch (cue)
            {
                case "click": case "open": case "close": return Kind.Tick;
                case "confirm": case "build": case "dispatch": return Kind.Knock;
                case "claim": case "coin": case "star": case "chime": return Kind.Good;
                case "error": return Kind.Refused;
                default: return null;
            }
        }

        static float _lastAt = -1;

        /// <summary>A finger (or the Editor's mouse) landed or lifted this frame: a cue now is the answer to a touch. A
        /// finger merely resting on the screen (dragging the camera) doesn't count, so the airport's own cues stay unfelt.</summary>
        public static bool Touching
        {
            get
            {
                var press = UnityEngine.InputSystem.Pointer.current?.press;
                return press != null && (press.wasPressedThisFrame || press.wasReleasedThisFrame);
            }
        }

        /// <summary>From Sfx.Play: feels the cue when it answers a touch. Never throws: a sound must always play.</summary>
        public static void Cue(string cue)
        {
            if (!On) return;
            var kind = ForCue(cue);
            try { if (kind.HasValue && Touching) Feel(kind.Value); }
            catch (System.Exception) { }
        }

        public static void Feel(Kind kind)
        {
            if (!On) return;
            // Several cues in one moment (a sheet opening on a click, a star's sound and its own feel) are felt once.
            if (Time.unscaledTime - _lastAt < 0.05f) return;
            _lastAt = Time.unscaledTime;
#if UNITY_IOS && !UNITY_EDITOR
            CWTapFeel((int)kind);
#elif UNITY_ANDROID && !UNITY_EDITOR
            AndroidFeel(kind);
#endif
        }

#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")] static extern void CWTapFeel(int kind);
#elif UNITY_ANDROID && !UNITY_EDITOR
        static AndroidJavaObject _view;

        // android.view.HapticFeedbackConstants: CONFIRM (16) and REJECT (17) exist from Android 11; older phones get
        // KEYBOARD_TAP (3) and LONG_PRESS (0). The flag 2 ignores the old "global setting" override only for the view.
        static void AndroidFeel(Kind kind)
        {
            int sdk;
            using (var v = new AndroidJavaClass("android.os.Build$VERSION")) sdk = v.GetStatic<int>("SDK_INT");
            int effect = kind == Kind.Tick ? 3 : kind == Kind.Knock ? 1 : kind == Kind.Good ? (sdk >= 30 ? 16 : 1) : (sdk >= 30 ? 17 : 0);
            try
            {
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                {
                    var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                    activity.Call("runOnUiThread", new AndroidJavaRunnable(() =>
                    {
                        try
                        {
                            if (_view == null) _view = activity.Call<AndroidJavaObject>("getWindow").Call<AndroidJavaObject>("getDecorView");
                            _view.Call<bool>("performHapticFeedback", effect);
                        }
                        catch (System.Exception) { _view = null; }
                    }));
                }
            }
            catch (System.Exception) { }
        }
#endif
    }
}
