using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Crosswind.Game
{
    /// <summary>
    /// Keeps a phone cool and the frame rate steady. On a device the 3D view renders at no more than about 2000 pixels
    /// across (an iPhone's own 2556 or an iPad's 2732 cost half again in fill for detail nobody sees at arm's length;
    /// the HUD stays sharp, it isn't scaled), and steps down further, 0.05 at a time, while frames run long, and back
    /// up once they've been comfortably quick for a while. Battery saver (Settings) runs at 30 fps.
    /// Nothing changes in the Editor: the URP asset there is the project's file. (The same script as Last Tide's.)
    /// </summary>
    public sealed class FrameBudget : MonoBehaviour
    {
        const string SaverKey = "cw_battery_saver";
        const float Floor = 0.6f, Step = 0.05f;

        public static FrameBudget Instance { get; private set; }
        public static bool BatterySaver
        {
            get { return PlayerPrefs.GetInt(SaverKey, 0) == 1; }
            set { PlayerPrefs.SetInt(SaverKey, value ? 1 : 0); PlayerPrefs.Save(); Apply(); }
        }

        /// <summary>The 3D view's resolution as a share of the screen's (1 in the Editor).</summary>
        public static float Scale { get; private set; } = 1f;

        float _ceiling = 1f, _sum, _slowFor, _quickFor;
        int _frames;

        public static void Apply()
        {
            Application.targetFrameRate = BatterySaver ? 30 : 60;
#if UNITY_ANDROID && !UNITY_EDITOR
            // A 90 Hz screen can't show 60 frames evenly: Android rounds it down to 45. Ask for the screen's 60 Hz.
            try
            {
                var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                var act = player.GetStatic<AndroidJavaObject>("currentActivity");
                act.Call("runOnUiThread", new AndroidJavaRunnable(() =>
                {
                    try
                    {
                        using (var window = act.Call<AndroidJavaObject>("getWindow"))
                        using (var at = window.Call<AndroidJavaObject>("getAttributes")) { at.Set("preferredRefreshRate", 60f); window.Call("setAttributes", at); }
                    }
                    catch (System.Exception e) { Debug.LogWarning("refresh rate: " + e.Message); }
                }));
            }
            catch (System.Exception e) { Debug.LogWarning("refresh rate: " + e.Message); }
#endif
        }

        /// <summary>The rate the phone will really give: a screen shows whole steps of its own rate (60 asked of 90 Hz is 45), and
        /// iOS holds every app at 30 in Low Power Mode. Neither is slowness, and neither is mended by a blurrier picture.</summary>
        public static float TargetRate
        {
            get
            {
                float want = Mathf.Max(1, Application.targetFrameRate);
#if UNITY_IOS && !UNITY_EDITOR
                if (UnityEngine.iOS.Device.lowPowerModeEnabled) return Mathf.Min(30, want);
#endif
                float hz = (float)Screen.currentResolution.refreshRateRatio.value;
                return hz < want ? want : hz / Mathf.Ceil(hz / want - 0.01f);
            }
        }

        bool _msaaOff, _aoOff;

        static UniversalRenderPipelineAsset Urp { get { return GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset; } }

        /// <summary>Turns the screen-space ambient occlusion on or off: it draws everything once more.</summary>
        static void Ambient(bool on)
        {
            var f = typeof(UniversalRenderPipelineAsset).GetField("m_RendererDataList", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            if (Urp == null || !(f?.GetValue(Urp) is ScriptableRendererData[] list)) return;
            foreach (var data in list)
                if (data != null)
                    foreach (var feat in data.rendererFeatures)
                        if (feat != null && feat.GetType().Name.Contains("AmbientOcclusion")) feat.SetActive(on);
        }

        void Awake()
        {
            Instance = this;
            Apply();
            if (Application.isEditor) { enabled = false; return; }
            int wide = Mathf.Max(Screen.width, Screen.height);
            _ceiling = Mathf.Clamp(2000f / Mathf.Max(1, wide), Floor, 1f);
            SetScale(_ceiling);
            if (Application.platform == RuntimePlatform.Android) { _aoOff = true; Ambient(false); }      // most of those phones pay too much for it
        }

        void Update()
        {
            // Half-second windows of unscaled frame time against the frame the target rate allows.
            if (_held >= 0) return;          // a photo is being taken: leave the full resolution alone
            _sum += Time.unscaledDeltaTime; _frames++;
            if (_sum < 0.5f) return;
            float avg = _sum / _frames, budget = 1f / TargetRate;
            _sum = 0; _frames = 0;
            if (avg > budget * 1.12f) { _slowFor += 0.5f; _quickFor = 0; }
            else if (avg < budget * 1.03f) { _quickFor += 0.5f; _slowFor = 0; }
            else { _slowFor = 0; _quickFor = 0; }
            // Two slow seconds lower it; twenty steady ones raise it (so it doesn't hunt up and down).
            // First the second anti-aliasing and the soft corner shadows, which hardly show; then the resolution.
            if (_slowFor >= 2f && !_msaaOff) { _msaaOff = true; if (Urp != null) Urp.msaaSampleCount = 1; _slowFor = 0; }
            else if (_slowFor >= 2f && !_aoOff) { _aoOff = true; Ambient(false); _slowFor = 0; }
            else if (_slowFor >= 2f && Scale > Floor + 0.001f) { SetScale(Scale - Step); _slowFor = 0; }
            else if (_quickFor >= 20f && Scale < _ceiling - 0.001f) { SetScale(Scale + Step); _quickFor = 0; }
        }

        static float _held = -1;
        /// <summary>
        /// Photo mode: the 3D view at the screen's full resolution while a picture is taken (on), then back to the budget
        /// (off). Nothing in the Editor.
        /// </summary>
        public static void Sharp(bool on)
        {
            if (Instance == null || !Instance.enabled) return;
            if (on && _held < 0) { _held = Scale; SetScale(1f); }
            else if (!on && _held >= 0) { SetScale(_held); _held = -1; Instance._slowFor = Instance._quickFor = 0; }
        }

        static void SetScale(float s)
        {
            Scale = Mathf.Clamp(s, Floor, 1f);
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (urp != null) urp.renderScale = Scale;
        }

        void OnApplicationPause(bool paused)
        {
            // Back from the background: a fresh start, so the pause isn't read as one very long frame.
            _sum = 0; _frames = 0; _slowFor = 0;
        }
    }
}
