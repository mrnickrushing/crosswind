using Crosswind.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace Crosswind.Game
{
    /// <summary>Boots the game in an empty scene: the simulation from the save, the light, the camera, the airport and the HUD.</summary>
    public sealed class GameRoot : MonoBehaviour
    {
        public static GameRoot Instance { get; private set; }
        public static Sim Sim { get; private set; }
        /// <summary>The player's own airport: the save. The same as <see cref="Sim"/> except during a challenge shift,
        /// when <see cref="Sim"/> is the challenge's airport. Purchases, saves, reminders and Game Center use this one.</summary>
        public static Sim Home { get { return _home ?? Sim; } }
        static Sim _home;
        /// <summary>A challenge shift's airport is on screen (Core/Sim.Guest); the player's own waits, untouched.</summary>
        public static bool Guesting { get { return _home != null; } }
        /// <summary>A challenge a link asked for, to open as soon as the game can (null: none).</summary>
        public static string PendingGuest;
        /// <summary>What the airport earned while the app was closed, waiting for the welcome-back card (0: nothing).</summary>
        /// <summary>The time away the waiting welcome-back payout covers (0: nothing waiting).</summary>
        public double AwaySeconds { get { return Sim != null ? Sim.AwayFor : 0; } }
        /// <summary>Game seconds per real second (the Editor play bot runs faster).</summary>
        public static float Speed = 1f;

        float _saveIn = 10f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Instance != null) return;
            new GameObject("Crosswind").AddComponent<GameRoot>();
        }

        void Awake()
        {
            Instance = this;
            // A link to a challenge shift (crosswind://shift/<id>, or a web address ending /shift/<id>): opened as soon
            // as the game is up, whoever it is, with nothing to sign in to first.
            Application.deepLinkActivated -= OnLink; Application.deepLinkActivated += OnLink;
            OnLink(Application.absoluteURL);
            Application.targetFrameRate = 60;
            QualitySettings.vSyncCount = 0;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;   // KeepAwake lets it sleep again after a while untouched
            foreach (var cam in FindObjectsByType<Camera>(FindObjectsSortMode.None)) Destroy(cam.gameObject);
            foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None)) Destroy(l.gameObject);

            AppleAccount.Start();
            GameCenter.Start();
            PlayHangar.Begin();     // Android: Play Games sign-in, the saved game, boards and achievements (nothing elsewhere)
            Reminders.Clear();
            var state = SaveSystem.Load();
            // The save in the player's iCloud: a new phone continues from it; a newer one from another device is offered.
            var cloud = Device.Android ? null : CloudSave.Fetch();
            if (cloud != null)
            {
                var meta = CloudSave.Meta();
                var step = CloudSave.AtLaunch(state != null, meta);
                if (step == CloudStep.Adopt) { cloud.Repair(); state = cloud; CloudSave.Seen = cloud.savedAt; CloudSave.Know(meta); _cameFromCloud = true; }
                else if (step == CloudStep.Offer) { PendingCloud = cloud; PendingMeta = meta; }
            }
            CloudSave.NewerElsewhere += OfferCloud;
            PlayHangar.Changed += InvalidateCloudOffer;
            bool fresh = state == null;
            // Android reads its cloud copy (Play Games) after launch: a game begun now never silently replaces it.
            if (fresh) { state = GameState.New(); CloudSave.BeganWithoutSave(); }
            Sim = new Sim(state);
            Sim.SettleLoadedSave(SaveSystem.Now);
            if (!fresh && state.savedAt > 0) SaveSystem.Save(state);
            if (Device.Android) CloudSave.Recheck();
            Store.Start();

            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.96f, 0.88f);
            sun.intensity = 1.35f;
            sun.shadowBias = 0.6f; sun.shadowNormalBias = 0.5f;
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(42, -128, 0);   // low from behind the camera's left: long shadows toward the viewer's right
            // The sky: an HDRI for the background, the ambient light and the reflections in glass and paint.
            var skyTex = Resources.Load<Cubemap>("Sky/sky");
            if (skyTex != null)
            {
                var sky = new Material(Shader.Find("Skybox/Cubemap"));
                sky.SetTexture("_Tex", skyTex); sky.SetFloat("_Exposure", 1.05f); sky.SetFloat("_Rotation", 120);
                RenderSettings.skybox = sky;
                RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
                RenderSettings.customReflectionTexture = skyTex;
                RenderSettings.reflectionIntensity = 0.9f;
            }
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.62f, 0.72f, 0.86f);
            RenderSettings.ambientEquatorColor = new Color(0.55f, 0.58f, 0.56f);
            RenderSettings.ambientGroundColor = new Color(0.3f, 0.32f, 0.26f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.74f, 0.83f, 0.92f);
            RenderSettings.fogStartDistance = 420; RenderSettings.fogEndDistance = 1100;

            Shader.SetGlobalFloat("_NightGlow", 0);
            gameObject.AddComponent<Telemetry>();   // anonymous play statistics (off in the Editor)
            if (_cameFromCloud) Telemetry.Track("Cloud.adopted");     // a new device took the iCloud airport at launch
            Reminders.NotedOpen();
            gameObject.AddComponent<FrameBudget>(); // on a device: the 3D view at no more than about 2000 px across, lower while frames run long
            Sfx.Init(transform);
            var rig = CameraRig.Create();
            Look.Create(rig.Cam, sun);
            StartCoroutine(Launch());
        }

        bool _ready;

        /// <summary>The launch, a step a frame behind the loading screen: the airport, then the interface.</summary>
        System.Collections.IEnumerator Launch()
        {
            var loading = LoadingScreen.Show();
            yield return null; yield return null;          // the screen is up before the heavy work starts
            loading.Progress = 0.25f;
            AirportView.Create(transform);
            loading.Progress = 0.7f;
            yield return null;
            Hud.Create();
            loading.Progress = 0.9f;
            yield return null;
            _ready = true;
            loading.Done = true;
        }

        void Update()
        {
            AppleAccount.Update();
            if (!_ready) return;
            // Photo mode hides the HUD: a running shift waits for the player rather than running out unseen.
            Sim.Tick(Hud.Instance != null && Hud.Instance.HoldsTime ? 0 : Time.deltaTime * (Guesting ? 1 : Speed));
            // A challenge link opens its briefing (what it is, the score to beat, READY), never the shift itself.
            if (PendingGuest != null && Hud.Instance != null && Hud.Instance.OfferGuestFromLink(PendingGuest, PendingGuestTarget)) PendingGuest = null;
            GameCenter.Sync(Home);
            if (Home.State.tutorialDone && (Home.State.flightsHandled >= 20 || Home.State.mapsRun.Count > 0)) Ads.Start();      // no advert SDK (nor its consent page) in the first minutes
            Ads.Tick();
            Sfx.TickMusic(Sim.Night, Time.unscaledDeltaTime);
            Sfx.TickAmbience(CameraRig.Inside, Interior.Instance != null ? Interior.Instance.Crowd : 0, Time.unscaledDeltaTime);
            if ((_saveIn -= Time.unscaledDeltaTime) <= 0) { _saveIn = 10f; Save(); }
            KeepAwake();
        }

        float _lastTouch;
        /// <summary>The screen stays on while the airport is being played and for five minutes after the last touch,
        /// then the device's own auto-lock applies again (an idle airport earns offline anyway).</summary>
        void KeepAwake()
        {
            var p = UnityEngine.InputSystem.Pointer.current;
            if (p != null && p.press.isPressed) _lastTouch = Time.unscaledTime;
            int want = Time.unscaledTime - _lastTouch < 300f ? SleepTimeout.NeverSleep : SleepTimeout.SystemSetting;
            if (Screen.sleepTimeout != want) Screen.sleepTimeout = want;
        }


        float _warnedAt = -999f;
        /// <summary>Saves; false when the write failed (the player is told, at most every five minutes).</summary>
        public bool Save(bool now = false)
        {
            // Always the player's own airport: a challenge shift's is never written anywhere.
            if (SaveSystem.Save(Home.State)) { if (PendingCloud == null) CloudSave.Push(Home.State, Home.Stars, now); return true; }
            // Said at most every five minutes: a full device fails every save until space is freed.
            if (Hud.Instance != null && Time.unscaledTime - _warnedAt > 300f)
            {
                _warnedAt = Time.unscaledTime;
                Hud.Instance.Toast(SaveSystem.NewerVersion
                    ? "Update Crosswind to save on this device. Your airport was saved by a newer version."
                    : "Couldn't save your airport. Free some space on this device.");
            }
            return false;
        }

        bool _cameFromCloud;

        /// <summary>A newer save from another device, waiting for the player's choice (null: none).</summary>
        public GameState PendingCloud { get; private set; }
        public CloudMeta PendingMeta { get; private set; }

        string _cloudPlayer, _cloudRevision;

        void InvalidateCloudOffer()
        {
            if (PendingCloud == null || CloudSave.OfferCurrent(_cloudPlayer, _cloudRevision)) return;
            PendingCloud = null;
            PendingMeta = null;
            if (Hud.Instance != null) Hud.Instance.CloseCloudOffer();
            CloudSave.Recheck();
        }

        void OfferCloud(CloudMeta meta)
        {
            if (PendingCloud != null)
            {
                if (CloudSave.OfferCurrent(_cloudPlayer, _cloudRevision)) return;
                PendingCloud = null;
                PendingMeta = null;
                if (Hud.Instance != null) Hud.Instance.CloseCloudOffer();
            }
            var cloud = CloudSave.Fetch();
            if (cloud == null) return;
            PendingCloud = cloud;
            PendingMeta = meta;
            _cloudPlayer = PlayHangar.PlayerId;
            _cloudRevision = PlayHangar.SlotRevision;
            if (Hud.Instance != null) Hud.Instance.OfferCloud();
        }

        /// <summary>The player's answer to "continue from your other device?".</summary>
        public void ResolveCloud(GameState offered, bool useCloud)
        {
            if (offered == null || offered != PendingCloud) return;
            InvalidateCloudOffer();
            if (offered != PendingCloud) return;
            var cloud = PendingCloud;
            double stamp = PendingMeta != null ? PendingMeta.SavedAt : cloud.savedAt; var answered = PendingMeta;
            Sim chosen = null;
            if (useCloud)
            {
                chosen = new Sim(cloud);
                chosen.SettleLoadedSave(SaveSystem.Now);
                Sim.CarryPurchases(Home.State, chosen);
                if (!SaveSystem.Save(cloud))
                {
                    if (Hud.Instance != null) Hud.Instance.Toast(SaveSystem.NewerVersion
                        ? "Update Crosswind to use this airport."
                        : "Couldn't save the chosen airport. Free some space and try again.");
                    return;
                }
            }
            PendingCloud = null;
            PendingMeta = null;
            if (Hud.Instance != null) Hud.Instance.CloseCloudOffer();
            CloudSave.Settle(stamp); CloudSave.Know(answered);
            if (chosen != null) { _home = null; Show(chosen); }
            else Save(true);
        }

        void OnApplicationPause(bool paused)
        {
            if (paused) { Save(true); Reminders.Schedule(); }
            else { Reminders.Clear(); Reminders.NotedOpen(); PlayHangar.Resume(); }
            if (!paused)
                if (Sim != null && Home.State.savedAt > 0) { Home.SettleClock(); Home.SettleAway(Home.State.savedAt, SaveSystem.Now); Save(); if (Hud.Instance != null && !Guesting) Hud.Instance.OfferAway(); }
        }

        void OnDestroy()
        {
            CloudSave.NewerElsewhere -= OfferCloud;
            PlayHangar.Changed -= InvalidateCloudOffer;
        }

        void OnApplicationQuit() { Save(true); }

        /// <summary>Starts over (Editor and Settings): deletes the save and rebuilds everything.</summary>
        public void Restart()
        {
            // A save from another device that was waiting for the player's answer goes too: kept, it would stop every
            // push to iCloud and could still bring the erased airport back from the offer card.
            var old = Home != null ? Home.State : null;
            PendingCloud = null; PendingMeta = null; _home = null;
            SaveSystem.Delete();
            CloudSave.Erase();
            // "Erase everything" means the pictures too: photos taken, challenge cards, the star before-and-afters.
            foreach (var folder in new[] { "Photos", "Stars" })
                try { var d = System.IO.Path.Combine(Application.persistentDataPath, folder); if (System.IO.Directory.Exists(d)) System.IO.Directory.Delete(d, true); }
                catch (System.Exception e) { Debug.LogWarning("[Crosswind] " + folder + " not removed: " + e.Message); }
            Hud.ForgetThumbs();
            // What the store still owes, and which payments are already settled, outlive the airport.
            var fresh = GameState.New();
            if (old != null)
            {
                fresh.pending = old.pending; fresh.transactions = old.transactions; fresh.lastAttemptAt = old.lastAttemptAt;
                fresh.knownAtAttempt = old.knownAtAttempt; fresh.knewAtAttempt = old.knewAtAttempt;
            }
            Rebuild(fresh);
        }

        static void OnLink(string url) { if (AppleAccount.OnReturn(url)) return; string id = Sim.GuestFromLink(url); if (id != null) { PendingGuest = id; PendingGuestTarget = Sim.GuestTargetFromLink(url); } }
        /// <summary>The score the waiting challenge link asks to be beaten (0: none).</summary>
        public static int PendingGuestTarget;

        /// <summary>Puts a challenge shift's airport on screen (again, for a retry). The player's own is saved first and
        /// stands still until <see cref="EndGuest"/>.</summary>
        public void BeginGuest(string id)
        {
            if (Sim.GuestById(id) == null || !_ready) return;
            // The player's airport is held by a simulation of its own with nobody listening: a purchase that lands during
            // the challenge is granted there without calling into the interface that has gone.
            if (!Guesting) { Save(true); _home = new Sim(Sim.State); }
            Speed = 1;
            Show(new Sim(Sim.GuestState(id)));
            Telemetry.Feature("guest_shift", "start_" + id);
        }

        /// <summary>Back to the player's own airport.</summary>
        public void EndGuest()
        {
            if (!Guesting) return;
            var home = _home; _home = null;
            Show(home);
            Save(true);
        }

        void Rebuild(GameState state) { var sim = new Sim(state); sim.SettleClock(); Show(sim); }

        void Show(Sim sim)
        {
            Sim = sim;
            Time.timeScale = 1;     // a card that was holding the game went with the old HUD
            // The new interface starts over the airfield: left inside the terminal (a challenge link opened there, an
            // erase or a cloud save taken from the drawer) the airfield's controls would be hidden with no way out.
            if (CameraRig.Instance != null) CameraRig.Instance.SetInside(false);
            CameraRig.Angle = null;         // and at the game's own angle, not one left by photo mode
            if (AirportView.Instance != null) Destroy(AirportView.Instance.gameObject);
            if (Hud.Instance != null) Destroy(Hud.Instance.gameObject);
            AirportView.Create(transform);
            Hud.Create();
            if (CameraRig.Instance != null) CameraRig.Instance.StartAt(CameraRig.HomeFocus, CameraRig.HomeDistance);
        }
    }
}
