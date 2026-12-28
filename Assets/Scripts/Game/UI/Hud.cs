using System.Collections.Generic;
using System.Linq;
using Crosswind.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Crosswind.Game
{
    /// <summary>
    /// The screen: money, income and stars at the top; the guide card under them; service buttons floating over the
    /// aircraft that are waiting for a crew; BUILD, AIRLINES and STAFF sheets from the bottom bar; pay pop-ups, toasts,
    /// the star banner and the welcome-back card.
    /// </summary>
    public sealed partial class Hud : MonoBehaviour
    {
        public static Hud Instance { get; private set; }

        Sim _sim;
        RectTransform _root, _world, _sheet, _sheetList, _toast, _goal, _banner, _away;
        Text _money, _rate, _starText, _goalText, _goalCount, _toastText, _sheetTitle;
        Image _starFill, _goalFill;
        Button _goalClaim;
        readonly List<Button> _tabs = new List<Button>();
        readonly List<ServiceButton> _serviceButtons = new List<ServiceButton>();
        readonly List<Pop> _pops = new List<Pop>();
        int _tab = -1;
        bool _dirty = true;
        float _refreshIn, _toastT, _bannerT;
        ScrollRect _sheetScroll;
        const int EmpireTab = 4;

        /// <summary>A finger is on the screen, or the drawer's list is still coasting.</summary>
        bool SheetInHand()
        {
            var p = UnityEngine.InputSystem.Pointer.current;
            if (p != null && p.press.isPressed) return true;
            return _sheetScroll != null && Mathf.Abs(_sheetScroll.velocity.y) > 20f;
        }
        double _shownMoney;

        sealed class ServiceButton { public RectTransform Rt; public Image Bg, Tail, Icon; public Text Label, Clock; public int Flight; public Service Service; }
        sealed class Pop { public RectTransform Rt; public CanvasGroup Group; public Vector3 World; public Vector2 At, Drift; public bool Screen; public float Age, Life = 1.7f; }

        static readonly string[] TabNames = { "BUILD", "AIRLINES", "STAFF", "RESEARCH", "EMPIRE", "FRIENDS", "OPS" };
        static readonly string[] TabIcons = { "wrench", "plane", "gear", "zoom", "trophy", "multiplayer", null };
        /// <summary>Where each tab sits on the rail, top to bottom (OPS, the newest, is second).</summary>
        static readonly int[] TabPlace = { 0, 2, 3, 4, 5, 6, 1 };
        static readonly string[] RailArt = { "rail_build", "rail_airlines", "rail_staff", "rail_research", "rail_empire", "rail_friends", "rail_ops" };
        Text _gems, _weather, _chips, _oppText, _vitals;
        readonly Dictionary<Text, string> _fitted = new Dictionary<Text, string>();

        /// <summary>Shrinks a one-line label until it fits its width (only when its text has changed).</summary>
        void FitOneLine(Text t, int max, int min)
        {
            float room = t.rectTransform.rect.width;
            if (room <= 1) return;                                   // not laid out yet
            string key = t.text + "|" + (int)room, was;
            if (_fitted.TryGetValue(t, out was) && was == key) return;
            _fitted[t] = key;
            t.fontSize = max;
            while (t.fontSize > min && t.preferredWidth > room) t.fontSize--;
        }
        RectTransform _opp, _empireDot, _staffDot;

        public static Hud Create()
        {
            var go = new GameObject("HUD");
            var h = go.AddComponent<Hud>();
            Instance = h;
            h._sim = GameRoot.Sim;
            h.Build();
            h._sim.Changed += h.OnChanged;
            h._sim.Toast += h.Toast;
            h._sim.FlightPaid += h.OnPaid;
            h._sim.StarGained += h.OnStar;
            h._sim.Moment += h.OnMoment;
            h._sim.RouteLost += r => { h._dirty = true; Sfx.Play("error"); };
            h._sim.ContractDone += r => { h._dirty = true; if (GameRoot.Speed <= 3) Sfx.Play(r.dropped ? "close" : "claim", 0.7f); };
            h._sim.BuildDone += f => { h._dirty = true; if (GameRoot.Speed <= 3) Sfx.Play("build"); };
            h._sim.FuelLow += () => { h.Toast(h._sim.State.managers.Contains("fuel") ? "Fuel is low and the price is high: your manager is waiting" : "Fuel is running low: fill the tanks in BUILD"); h._dirty = true; };
            h._sim.RunwayWorn += () => { h.Toast("The runway is worn: it clears slower until it is resurfaced (BUILD)"); h._dirty = true; };
            h._sim.RunwayReopened += () => { h.Toast("Runway open: a fresh surface"); Sfx.Play("build"); h._dirty = true; };
            h._sim.DayEnded += r => { if (GameRoot.Speed <= 3) { h.Toast("Day " + r.day + ": grade " + r.grade + (r.bonus > 0 ? ". Collect your bonus in EMPIRE" : "")); Sfx.Play("chime", 0.6f); } h._dirty = true; };
            h._sim.CheckDue += c => { h.Toast("Your " + Content.Aircraft[c].Name + " fleet is due a maintenance check (AIRLINES)"); h._dirty = true; };
            h._sim.OpportunityAppeared += o => Sfx.Play("chime", 0.6f);
            h._sim.WeatherChanged += w => { if (w != Weather.Clear) h.Toast(w + ": the runway slows down"); };
            h._shownMoney = h._sim.State.money;
            h.OfferAway();
            h.OfferCloud();
            Account.Changed += h.OnAccountChanged;
            PlayHangar.Changed += h.OnChanged;     // Android: Play Games signed in or out, or its saved game read
            if (AppleAccount.TakeColdSignIn()) h.OnAccountChanged();     // finished while the game was still loading
            return h;
        }

        void OnDestroy()
        {
            if (_sim != null) { _sim.Changed -= OnChanged; _sim.Toast -= Toast; _sim.FlightPaid -= OnPaid; _sim.StarGained -= OnStar; }
            Account.Changed -= OnAccountChanged;
            PlayHangar.Changed -= OnChanged;
            // What this interface made outside its own canvas, or holds that Unity does not free with it.
            foreach (var go in new[] { _ghost, _ghostItem, _paxRing })
                if (go != null) { var mr = go.GetComponent<MeshRenderer>(); if (go == _paxRing && mr != null && mr.sharedMaterial != null) Destroy(mr.sharedMaterial); Destroy(go); }
            foreach (var m in new[] { _ghostMat, _ghostItemMat, _tutMat }) if (m != null) Destroy(m);
            if (_photoTex != null) Destroy(_photoTex);
            FreeBeforeAfter();
            if (Instance == this) Instance = null;
        }

        void OnChanged() { _dirty = true; }

        /// <summary>A sign-in that finished with no screen waiting for it (Android's Sign in with Apple when the game was
        /// closed while the browser was open) still gets its friends account, while the identity token is fresh.</summary>
        void OnAccountChanged() { _dirty = true; AppleAccount.TakeColdSignIn(); if (Account.SignedIn && !FriendsClient.SignedIn) EnsureRegistered(); }

        // ------------------------------------------------------------------ layout

        void Build()
        {
            _root = Ui.Canvas("Canvas", transform);
            // Everything not covered by a control drags the camera.
            var pad = Ui.Img("Pad", _root, new Color(0, 0, 0, 0));
            pad.rectTransform.Fill(); pad.raycastTarget = true;
            pad.gameObject.AddComponent<DragPad>();
            _world = Ui.Rect("World", _root); _world.Fill();
            // The controls keep clear of the notch and the home bar.
            _safe = Ui.Rect("Safe", _root); _safe.Fill();
            _safe.gameObject.AddComponent<SafeArea>();

            // Left: the navigation rail.
            var rail = _rail = Ui.ArtImg("Rail", _safe, "panel", Color.white).rectTransform;
            rail.anchorMin = new Vector2(0, 0); rail.anchorMax = new Vector2(0, 1); rail.pivot = new Vector2(0, 0.5f);
            rail.offsetMin = new Vector2(12, 12); rail.offsetMax = new Vector2(140, -12);
            rail.GetComponent<Image>().raycastTarget = true;
            for (int i = 0; i < TabNames.Length; i++)
            {
                int k = i;
                var b = Ui.Button(TabNames[i], rail, TabNames[i], Ui.Card, () => OpenTab(_tab == k ? -1 : k), 22);
                var lab = b.GetComponentInChildren<Text>().rectTransform; lab.anchorMin = new Vector2(0, 0); lab.anchorMax = new Vector2(1, 0.36f); lab.offsetMin = new Vector2(2, 8); lab.offsetMax = new Vector2(-2, 0);
                // A picture of the thing itself: a hard hat, the tower, an aircraft, a member of staff...
                var art = RailArt[i] == "rail_staff" ? Portraits.Of("quill") : IconArt.Of(RailArt[i]);
                if (art != null) { var pic = Ui.Img("Icon", b.transform, Color.white); pic.sprite = art; pic.preserveAspect = true; pic.rectTransform.Place(new Vector2(0.5f, 0.63f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(RailArt[i] == "rail_staff" ? 58 : 68, RailArt[i] == "rail_staff" ? 58 : 68)); }
                else if (TabIcons[i] != null) Ui.IconImg(TabIcons[i], b.transform, Color.white, new Vector2(0.5f, 0.62f), Vector2.zero, 44);
                ((RectTransform)b.transform).Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -10 - TabPlace[i] * 104), new Vector2(112, 100));      // seven tabs and the terminal button fit a 940-high phone canvas
                _tabs.Add(b);
            }
            var dot3 = Ui.Img("Dot", _tabs[OpsTab].transform, Ui.Red); dot3.sprite = Ui.Circle;
            _opsDot = dot3.rectTransform; _opsDot.Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(-4, -4), new Vector2(26, 26));
            var dot = Ui.Img("Dot", _tabs[4].transform, Ui.Red); dot.sprite = Ui.Circle;
            _empireDot = dot.rectTransform; _empireDot.Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(-4, -4), new Vector2(26, 26));
            var dot2 = Ui.Img("Dot", _tabs[2].transform, Ui.Red); dot2.sprite = Ui.Circle;
            _staffDot = dot2.rectTransform; _staffDot.Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(-4, -4), new Vector2(26, 26));
            // INSIDE / OUTSIDE at the foot of the rail: look into the terminal, or back over the airfield.
            var inside = Ui.Button("Inside", rail, "TERMINAL", Ui.Blue, null, 22); _insideBtn = inside.gameObject;
            ((RectTransform)inside.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 10), new Vector2(112, 104));
            _insideText = inside.GetComponentInChildren<Text>();
            var il = _insideText.rectTransform; il.anchorMin = new Vector2(0, 0); il.anchorMax = new Vector2(1, 0.36f); il.offsetMin = new Vector2(2, 8); il.offsetMax = new Vector2(-2, 0);
            _insidePic = Ui.Img("Icon", inside.transform, Color.white); _insidePic.sprite = IconArt.Of("rail_terminal"); _insidePic.preserveAspect = true;
            _insidePic.rectTransform.Place(new Vector2(0.5f, 0.63f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(70, 70));
            inside.onClick.AddListener(() => GoInside(!CameraRig.Inside));

            // Top left: the airport's vital signs in one compact block (cash, income, gems, rating).
            var top = _statusRt = Ui.ArtImg("Status", _safe, "panel", Color.white).rectTransform;
            top.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(152, -12), new Vector2(660, 132));
            // At its left the player's own picture: a tap opens ACCOUNT (Hud.Account).
            BuildMe(top);
            var coin = Ui.ArtImg("Coin", top, "coin", Color.white, 0);
            coin.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(128, -16), new Vector2(56, 56));
            _money = Ui.Label("Money", top, "0", 60, Color.white, TextAnchor.MiddleLeft);
            _money.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(192, -8), new Vector2(230, 74));
            _money.horizontalOverflow = HorizontalWrapMode.Overflow;
            _rate = Ui.Label("Rate", top, "", 28, Ui.Green, TextAnchor.MiddleLeft, false);
            _rate.rectTransform.Place(new Vector2(0, 0), new Vector2(0, 0), new Vector2(130, 12), new Vector2(290, 38));
            var div1 = Ui.Img("Div", top, new Color(1, 1, 1, 0.12f)).rectTransform; div1.Place(new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(428, 0), new Vector2(2, 96));
            var gem = Ui.ArtImg("Gem", top, "gem", Color.white, 0);
            gem.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(438, -20), new Vector2(44, 44));
            _gems = Ui.Label("Gems", top, "0", 36, Color.white, TextAnchor.MiddleLeft);
            _gems.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(486, -18), new Vector2(60, 50));
            _gems.horizontalOverflow = HorizontalWrapMode.Overflow;
            Ui.Label("GemsCap", top, "GEMS", 20, Ui.Dim, TextAnchor.MiddleLeft).rectTransform.Place(new Vector2(0, 0), new Vector2(0, 0), new Vector2(440, 14), new Vector2(100, 30));
            var div2 = Ui.Img("Div", top, new Color(1, 1, 1, 0.12f)).rectTransform; div2.Place(new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(548, 0), new Vector2(2, 96));
            var starIcon = Ui.ArtImg("Star", top, "star", Color.white, 0);
            starIcon.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(556, -16), new Vector2(48, 48));
            _starText = Ui.Label("Stars", top, "", 44, Ui.Gold, TextAnchor.MiddleLeft);
            _starText.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(606, -14), new Vector2(50, 56));
            _starText.horizontalOverflow = HorizontalWrapMode.Overflow;
            var bar = Ui.ArtImg("StarBar", top, "well", Color.white, 44, 3f).rectTransform;
            bar.Place(new Vector2(0, 0), new Vector2(0, 0), new Vector2(558, 18), new Vector2(92, 20));
            var barIn = Ui.Rect("In", bar); barIn.Fill(4);
            _starFill = Ui.Img("Fill", barIn, Ui.Gold, true);
            _starFill.rectTransform.anchorMin = Vector2.zero; _starFill.rectTransform.anchorMax = new Vector2(0, 1); _starFill.rectTransform.offsetMin = _starFill.rectTransform.offsetMax = Vector2.zero;
            // The money and the gems open the STORE at their own section.
            var moneyTap = Ui.Button("MoneyTap", top, null, new Color(0, 0, 0, 0), () => { if (TutStep == Tut.Done) { Sfx.Play("click", 0.5f); OpenStore("money"); } }, 20);
            ((RectTransform)moneyTap.transform).Place(new Vector2(0, 0), new Vector2(0, 0), new Vector2(122, 6), new Vector2(304, 120));
            var gemTap = Ui.Button("GemTap", top, null, new Color(0, 0, 0, 0), () => { if (TutStep == Tut.Done) { Sfx.Play("click", 0.5f); OpenStore("gems"); } }, 20);
            ((RectTransform)gemTap.transform).Place(new Vector2(0, 0), new Vector2(0, 0), new Vector2(432, 6), new Vector2(112, 120));

            // The guide card under it.
            _goal = Ui.ArtImg("Goal", _safe, "panel", Color.white).rectTransform;
            _goal.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(152, -152), new Vector2(660, 132));
            // A tap on the card goes to where the goal is done (Hud.Help); the NEXT ^ corner folds it to one line and back.
            var go = Ui.Button("Go", _goal, null, new Color(0, 0, 0, 0), () => { if (TutStep == Tut.Done) GoToGoal(); }, 20);
            ((RectTransform)go.transform).Fill();
            var fold = Ui.Button("Fold", _goal, null, new Color(0, 0, 0, 0), () => { GoalFolded = !GoalFolded; Sfx.Play("click", 0.4f); Telemetry.Feature("goal_fold", GoalFolded ? "folded" : "open"); }, 20);
            ((RectTransform)fold.transform).Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 0), new Vector2(130, 48));
            var accent = Ui.Img("Accent", _goal, Ui.Green, true).rectTransform; accent.anchorMin = new Vector2(0, 0); accent.anchorMax = new Vector2(0, 1); accent.offsetMin = new Vector2(8, 14); accent.offsetMax = new Vector2(14, -14);
            _goalCap = Ui.Label("Cap", _goal, "NEXT", 20, Ui.Green, TextAnchor.UpperLeft);
            _goalCap.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(26, -10), new Vector2(200, 26));
            _goalChev = Ui.Img("Chevron", _goal, new Color(1, 1, 1, 0.55f)); _goalChev.sprite = Ui.Ic("chevronup"); _goalChev.preserveAspect = true;
            _goalChev.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(84, -12), new Vector2(22, 22));
            _goalText = Ui.Label("Text", _goal, "", 30, Color.white, TextAnchor.UpperLeft, false);
            _goalText.rectTransform.Fill(); _goalText.rectTransform.offsetMin = new Vector2(26, 30); _goalText.rectTransform.offsetMax = new Vector2(-200, -34);
            _goalText.resizeTextForBestFit = true; _goalText.resizeTextMinSize = 20; _goalText.resizeTextMaxSize = 28; _goalText.verticalOverflow = VerticalWrapMode.Truncate;
            var gbar = _goalBar = Ui.Img("Bar", _goal, new Color(0, 0, 0, 0.45f), true).rectTransform;
            gbar.anchorMin = new Vector2(0, 0); gbar.anchorMax = new Vector2(1, 0); gbar.pivot = new Vector2(0, 0); gbar.offsetMin = new Vector2(26, 12); gbar.offsetMax = new Vector2(-200, 24);
            _goalFill = Ui.Img("Fill", gbar, Ui.Green, true);
            _goalFill.rectTransform.anchorMin = Vector2.zero; _goalFill.rectTransform.anchorMax = new Vector2(0, 1); _goalFill.rectTransform.offsetMin = _goalFill.rectTransform.offsetMax = Vector2.zero;
            _goalCount = Ui.Label("Count", _goal, "", 28, Ui.Dim, TextAnchor.MiddleCenter);
            _goalCount.rectTransform.Place(new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-14, 0), new Vector2(176, 84));
            _goalClaim = Ui.Button("Claim", _goal, "CLAIM", Ui.Green, ClaimNow, 36);
            ((RectTransform)_goalClaim.transform).Place(new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-14, 0), new Vector2(176, 84));

            // Top centre: the clock and the weather; under it what is running (a boost, a rush).
            var clock = _clockRt = Ui.ArtImg("Clock", _safe, "panel", Color.white).rectTransform;
            clock.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(824, -12), new Vector2(520, 100));      // beside the status block, whatever the width
            _weather = Ui.Label("Weather", clock, "", 30, Color.white);
            _weather.rectTransform.anchorMin = new Vector2(0, 0.46f); _weather.rectTransform.anchorMax = new Vector2(1, 1); _weather.rectTransform.offsetMin = new Vector2(10, 0); _weather.rectTransform.offsetMax = new Vector2(-10, -6);
            _weather.horizontalOverflow = HorizontalWrapMode.Overflow;
            // Under the clock: how the airport is doing, always in view (tap for the books).
            var vitals = Ui.Button("Vitals", clock, null, new Color(0, 0, 0, 0), () => { if (!GameRoot.Guesting) OpenOps(4); }, 20);
            ((RectTransform)vitals.transform).Fill();
            _vitals = Ui.Label("Vitals", clock, "", 24, Ui.Dim, TextAnchor.MiddleCenter, false);
            _vitals.rectTransform.anchorMin = new Vector2(0, 0); _vitals.rectTransform.anchorMax = new Vector2(1, 0.46f); _vitals.rectTransform.offsetMin = new Vector2(10, 8); _vitals.rectTransform.offsetMax = new Vector2(-10, 0);
            // One line always: best fit would rather wrap ("REPUTATION" over "124") than shrink, so the size is set by hand.
            _vitals.horizontalOverflow = HorizontalWrapMode.Overflow;
            // Photo mode: a camera at the clock's right-hand end; the clock's lines keep clear of it.
            _weather.rectTransform.offsetMax = new Vector2(-74, -6); _vitals.rectTransform.offsetMax = new Vector2(-74, 0);
            var cam = Ui.Button("Photo", clock, null, Ui.Blue, () => { if (_sim.State.tutorialDone) SetPhotoMode(true); else Toast("Photo mode opens after the tutorial"); }, 20);
            ((RectTransform)cam.transform).Place(new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-10, 0), new Vector2(64, 76));
            var camIcon = Ui.Img("Icon", cam.transform, Color.white); camIcon.sprite = Ui.Ic("camera"); camIcon.preserveAspect = true;
            camIcon.rectTransform.Place(new Vector2(0.5f, 0.55f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(38, 38));
            _chips = Ui.Label("Chips", _safe, "", 30, Ui.Gold);
            _chips.rectTransform.Place(new Vector2(0, 1), new Vector2(0.5f, 1), new Vector2(1084, -118), new Vector2(620, 44));
            Outline(_chips);

            BuildBoard();
            BuildShift();

            // An opportunity: a button at the bottom right that counts down.
            var opp = Ui.Button("Opportunity", _safe, "", Ui.Gold, () => { if (_sim.TakeOpportunity()) { _dirty = true; Sfx.Play("confirm"); } }, 34);
            _opp = (RectTransform)opp.transform;
            _opp.Place(new Vector2(1, 0), new Vector2(1, 0), new Vector2(-20, 20), new Vector2(310, 140));
            _oppText = opp.GetComponentInChildren<Text>(); _oppText.color = Ui.Ink;
            _opp.gameObject.SetActive(false);
            BuildIncidentUi();

            // The drawer the rail opens: down the right-hand side, the airfield still in view beside it.
            _sheet = Ui.ArtImg("Sheet", _safe, "panel", Color.white).rectTransform;
            _sheet.anchorMin = new Vector2(1, 0); _sheet.anchorMax = new Vector2(1, 1); _sheet.pivot = new Vector2(1, 0.5f);
            _sheet.offsetMin = new Vector2(-892, 12); _sheet.offsetMax = new Vector2(-12, -12);
            _sheet.GetComponent<Image>().raycastTarget = true;
            _sheetTitle = Ui.Label("Title", _sheet, "", 44, Color.white, TextAnchor.MiddleLeft);
            _sheetTitle.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(30, -10), new Vector2(600, 70));
            var rule = Ui.Img("Rule", _sheet, new Color(0.25f, 0.76f, 1f, 0.9f)).rectTransform; rule.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(30, -78), new Vector2(90, 4));
            var close = Ui.Button("Close", _sheet, "X", new Color(0, 0, 0, 0), () => OpenTab(-1), 46);
            ((RectTransform)close.transform).Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(-8, -6), new Vector2(90, 80));
            var view = Ui.Img("View", _sheet, new Color(0, 0, 0, 0.001f)).rectTransform;
            view.Fill(); view.offsetMin = new Vector2(16, 16); view.offsetMax = new Vector2(-16, -92);
            view.GetComponent<Image>().raycastTarget = true;
            view.gameObject.AddComponent<RectMask2D>();
            _sheetList = Ui.Rect("List", view);
            _sheetList.anchorMin = new Vector2(0, 1); _sheetList.anchorMax = new Vector2(1, 1); _sheetList.pivot = new Vector2(0.5f, 1);
            _sheetList.offsetMin = Vector2.zero; _sheetList.offsetMax = Vector2.zero;
            var scroll = _sheetScroll = view.gameObject.AddComponent<ScrollRect>();
            scroll.content = _sheetList; scroll.viewport = view; scroll.horizontal = false; scroll.movementType = ScrollRect.MovementType.Clamped; scroll.scrollSensitivity = 40;
            _sheet.gameObject.SetActive(false);

            BuildTerminalUi();
            BuildOps();
            BuildGuide();
            BuildTutorial();
            // Toast and the star banner.
            BuildFeedback();
            BuildPhoto();
            BuildGuest();
            BuildCalls();
        }

        RectTransform _safe;
        Text _insideText; Image _insidePic;

        // ------------------------------------------------------------------ the goal card, folded or open

        float _needsIn, _paysIn, _satIn, _satShown = 1;
        float _tookAt = -9;
        /// <summary>A second tap right after one that changed what lies under the finger: it was meant for the first.</summary>
        bool TooSoon() { if (Time.unscaledTime - _tookAt < 0.45f) return true; _tookAt = Time.unscaledTime; return false; }
        void ClaimNow() { TooSoon(); var g = _sim.CurrentGoal; if (_sim.ClaimGoal()) { Reward(g.Money * _sim.Map.IncomeScale, g.Gems); Sfx.Play("claim"); _dirty = true; } }

        Text _goalCap; Image _goalChev; RectTransform _goalBar;
        int _goalShown = -1;
        /// <summary>The player folded the guide card to one line (kept on this device).</summary>
        static bool GoalFolded { get { return PlayerPrefs.GetInt("cw_goal_folded", 0) == 1; } set { PlayerPrefs.SetInt("cw_goal_folded", value ? 1 : 0); PlayerPrefs.Save(); } }

        /// <summary>Lays the goal card out folded (one line: the goal and its count) or open (caption, two lines, bar).</summary>
        void FoldGoal(bool folded)
        {
            if (_goalShown == (folded ? 1 : 0)) return;
            _goalShown = folded ? 1 : 0;
            _goal.sizeDelta = new Vector2(660, folded ? 64 : 132);
            _goalCap.gameObject.SetActive(!folded);
            _goalBar.gameObject.SetActive(!folded);
            _goalChev.sprite = Ui.Ic(folded ? "chevrondown" : "chevronup");
            _goalChev.rectTransform.Place(new Vector2(0, folded ? 0.5f : 1), new Vector2(0, folded ? 0.5f : 1), folded ? new Vector2(26, 0) : new Vector2(84, -12), new Vector2(22, 22));
            var t = _goalText.rectTransform;
            t.offsetMin = folded ? new Vector2(58, 6) : new Vector2(26, 30); t.offsetMax = folded ? new Vector2(-200, -6) : new Vector2(-200, -34);
            _goalText.alignment = folded ? TextAnchor.MiddleLeft : TextAnchor.UpperLeft;
            _goalText.resizeTextMaxSize = folded ? 24 : 28; _goalText.resizeTextMinSize = folded ? 16 : 20;
            ((RectTransform)_goalCount.transform).sizeDelta = new Vector2(176, folded ? 52 : 84);
            ((RectTransform)_goalClaim.transform).sizeDelta = new Vector2(176, folded ? 52 : 84);
            _goalClaim.GetComponentInChildren<Text>().fontSize = folded ? 28 : 36;
        }

        /// <summary>Into the terminal or back out over the airfield (the rail's button, and anything that points inside).</summary>
        void GoInside(bool inside)
        {
            if (inside == CameraRig.Inside) return;
            Sfx.Play("open", 0.5f);
            CameraRig.Instance.SetInside(inside);
            _insideText.text = CameraRig.Inside ? "AIRFIELD" : "TERMINAL";
            _insidePic.sprite = IconArt.Of(CameraRig.Inside ? "rail_airfield" : "rail_terminal");
            OnInsideChanged();
        }

        /// <summary>The middle of a control, as a position on the canvas (for pointers and chips that fly from it).</summary>
        Vector2 CanvasPos(RectTransform rt) { var p = _root.InverseTransformPoint(rt.TransformPoint(rt.rect.center)); return new Vector2(p.x, p.y); }

        // ------------------------------------------------------------------ every frame

        void Update()
        {
            // Money counts up to its value instead of jumping.
            _shownMoney += (_sim.State.money - _shownMoney) * (1 - Mathf.Exp(-10 * Time.unscaledDeltaTime));
            if (System.Math.Abs(_sim.State.money - _shownMoney) < 0.6) _shownMoney = _sim.State.money;
            _money.text = Format.Money(_shownMoney);
            FitOneLine(_money, 60, 34);
            UpdateMe();
            _rate.text = "+" + Format.Money(_sim.State.incomeRate * 60) + " / min";
            int stars = _sim.Stars;
            _starText.text = stars.ToString();
            _starFill.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(_sim.StarProgress), 1);

            var g = _sim.CurrentGoal;
            _goal.gameObject.SetActive(g != null && !(_sim.Shift != null && _sim.Shift.stage == Sim.ShiftRunning));      // a shift's panel takes its place, clear of the stands
            FoldGoal(GoalFolded && _sim.State.tutorialDone);
            if (g != null)
            {
                bool done = _sim.GoalDone;
                // The first steps pay by themselves a moment after they are done: the guide used to stand still until CLAIM was found.
                if (done && _sim.State.goalIndex < Goals.At("two_stars") && _sim.State.mapsRun.Count == 0 && !GameRoot.Guesting && !OtherModal()) { _paysIn += Time.unscaledDeltaTime; if (_paysIn > 0.8f) { _paysIn = 0; ClaimNow(); return; } }
                else _paysIn = 0;
                _goalText.text = g.Text;
                _goalFill.rectTransform.anchorMax = new Vector2(Mathf.Clamp01((float)(_sim.GoalProgress / g.Target)), 1);
                _goalClaim.gameObject.SetActive(done);
                _goalCount.gameObject.SetActive(!done);
                _goalCount.text = g.Target > 1 ? Format.Money(_sim.GoalProgress) + " / " + Format.Money(g.Target) : "+" + Format.Money(g.Money * _sim.Map.IncomeScale);
            }

            _gems.text = _sim.State.gems.ToString();
            FitOneLine(_gems, 36, 22); FitOneLine(_starText, 44, 28);
            var w = _sim.Weather;
            int hh = (int)_sim.Hour, mm = (int)((_sim.Hour - hh) * 60) / 10 * 10;
            string clock = Sim.Weekdays[_sim.Weekday].Substring(0, 3) + "  " + hh.ToString("00") + ":" + mm.ToString("00") + (w == Weather.Clear ? "   CLEAR" : "   ");
            if ((_satIn -= Time.unscaledDeltaTime) <= 0) { _satIn = 0.5f; _satShown = _sim.Satisfaction; }      // reads every item in the hall: not every frame
            float otp = _sim.OnTimeToday, sat = _satShown;
            _vitals.text = "ON TIME <color=" + (otp >= 0.9f ? "#7CE08A" : otp >= 0.75f ? "#FFC83D" : "#FF8070") + ">" + Mathf.RoundToInt(otp * 100) + "%</color>   PASSENGERS <color=" + (sat >= 0.8f ? "#7CE08A" : sat >= 0.6f ? "#FFC83D" : "#FF8070") + ">" + Format.Satisfied(sat) + "</color>"
                + (_sim.ContractsOpen ? "   REPUTATION <color=#FFFFFF>" + _sim.RepTotal + "</color>" : "");
            FitOneLine(_vitals, 24, 15);
            _weather.text = clock + (w == Weather.Clear ? "" : (w == Weather.Rain ? "RAIN" : w == Weather.Fog ? "FOG" : w == Weather.Storm ? "STORM" : "SNOW") + (_sim.ForecastKnown && _sim.ForecastWeather != w ? "" : "  <size=24>runway " + Mathf.RoundToInt(_sim.WeatherFactor * 100) + "%</size>"))      // one line: the forecast or the runway's pace
                // The tower's forecast: what the weather turns to next, and when.
                + (_sim.ForecastKnown && _sim.ForecastWeather != w ? "  <size=22><color=#" + (_sim.ForecastWeather == Weather.Clear ? "7CE08A" : "FFC83D") + ">then " + _sim.ForecastWeather.ToString().ToUpper() + " in " + Format.Time(_sim.ForecastIn) + "</color></size>" : "");
            FitOneLine(_weather, 30, 17);
            _chips.text = (_sim.Rush ? "RUSH x2  " + Format.Time(_sim.State.rushUntil - _sim.State.time) + "   " : "") + (_sim.Boosted ? "BOOST x2  " + Format.Time(_sim.BoostLeft) : "");
            var o = _sim.State.opportunity;
            _opp.gameObject.SetActive(o != null && _tab < 0);
            if (o != null)
            {
                _oppText.text = (o.kind == "charter" ? "CHARTER\n<size=44>+" + Format.Money(o.value) + "</size>" : o.kind == "rush" ? "RUSH HOUR\n<size=34>double pay</size>" : "LUCKY FIND\n<size=34>+" + (int)o.value + " gems</size>")
                    + "\n<size=26>" + Mathf.CeilToInt((float)(o.expiresAt - _sim.State.time)) + "s</size>";
                _opp.localScale = Vector3.one * (1 + Mathf.Sin(Time.unscaledTime * 6) * 0.03f);
                _opp.anchoredPosition = new Vector2(-20, CameraRig.Inside ? 124 : 20);      // clear of the ratings strip indoors
            }
            _staffDot.gameObject.SetActive(_sim.State.crates > 0 || _sim.FreeCrateReady);
            _opsDot.gameObject.SetActive(_tab != OpsTab && OpsWaiting);
            _empireDot.gameObject.SetActive(_sim.ReportWaiting || _sim.AmbitionsWaiting > 0 || _sim.PagesWaiting > 0 || _sim.SignInReady || _sim.EventWaiting > 0 || _sim.AchievementsWaiting > 0 || _sim.State.tasks.Exists(x => !x.claimed && x.progress >= x.target));
            UpdateIncidentUi();
            UpdateBoard();
            UpdateTerminalUi();
            UpdateServiceButtons();
            UpdatePops();
            UpdateGuide();
            UpdateAmbition();
            UpdateStarShots();
            UpdateTutorial();
            // A drawer is rebuilt row by row: never on the clock while a finger is down or the list is still moving
            // (EMPIRE's seventy rows took the frame a flick happened in), and the long EMPIRE list less often.
            _refreshIn -= Time.unscaledDeltaTime;
            if (!SheetInHand() && (_dirty || _refreshIn <= 0)) { _refreshIn = _tab == EmpireTab ? 2f : 0.5f; if (_tab >= 0) RefreshSheet(); _dirty = false; }
            UpdatePoint();
            UpdateFeedback();
            UpdateRate();
            UpdateCoop();
            UpdateCharter();
            UpdateShift();
            UpdateMoment();
            UpdateGuest();
            UpdateCalls();
            UpdateBack();
            UpdateCalm();
        }

        static void Outline(Text t) { var o = t.gameObject.AddComponent<Outline>(); o.effectColor = new Color(0, 0, 0, 0.75f); o.effectDistance = new Vector2(2, -2); }


        /// <summary>A point in the world as a position on the canvas (z under 0: behind the camera).</summary>
        Vector3 ToCanvas(Vector3 world)
        {
            var cam = CameraRig.Instance.Cam;
            var sp = cam.WorldToScreenPoint(world);
            Vector2 local;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_root, sp, null, out local);
            return new Vector3(local.x, local.y, sp.z);
        }

        // ------------------------------------------------------------------ service buttons over waiting aircraft

        static Color ServiceColor(Service s) { return s == Service.Fuel ? Palette.Fuel : s == Service.Baggage ? Palette.Baggage : s == Service.Catering ? Palette.Catering : s == Service.Pushback ? Palette.Pushback : s == Service.Deice ? Palette.Deice : Palette.Cleaning; }
        static string ServiceWord(Service s) { return s == Service.Fuel ? "FUEL" : s == Service.Baggage ? "BAGS" : s == Service.Catering ? "FOOD" : s == Service.Pushback ? "TUG" : s == Service.Deice ? "DE-ICE" : "CLEAN"; }
        static string ServiceIcon(Service s) { return s == Service.Fuel ? "svc_fuel" : s == Service.Baggage ? "svc_bags" : s == Service.Catering ? "svc_food" : s == Service.Pushback ? "svc_tug" : s == Service.Deice ? "svc_deice" : "svc_clean"; }

        void UpdateServiceButtons()
        {
            int used = 0;
            if (AirportView.Instance != null && !CameraRig.Inside)
                foreach (var plane in AirportView.Instance.Planes)
                {
                    var f = plane.Flight;
                    bool leaving = f.phase == Phase.Board && f.boarded;
                    if (f.phase != Phase.Service && !leaving) continue;
                    // After boarding the jobs go one at a time (the spray, then the tug): only the next one is offered.
                    var first = leaving ? f.jobs.Find(j => !j.done) : null;
                    int k = 0, waiting = leaving ? 1 : f.jobs.Count(j => !j.dispatched && !j.done);
                    foreach (var j in f.jobs)
                    {
                        if (j.dispatched || j.done || (leaving && j != first)) continue;
                        var c = ToCanvas(plane.Head);
                        if (c.z < 0) { k++; continue; }
                        var b = ButtonAt(used++);
                        b.Flight = f.id; b.Service = j.service;
                        // Held by the dispatcher: a quiet bubble (tap to take the order back). A busy crew: grey, and with a
                        // dispatcher a tap queues it.
                        bool ordered = _sim.Ordered(f, j.service);
                        b.Bg.color = ordered ? QueuedTint : _sim.CrewFree(j.service) ? ServiceColor(j.service) : Ui.Off;
                        b.Tail.color = b.Bg.color;
                        b.Label.text = ordered ? "QUEUED" : ServiceWord(j.service);
                        // From the second flight on, the time it has left to leave on time rides on the bubble.
                        bool clock = _sim.DispatcherOpen && k == 0;
                        if (b.Clock.gameObject.activeSelf != clock) b.Clock.gameObject.SetActive(clock);
                        if (clock) { Color tc; b.Clock.text = TimeLeftText(f, out tc); b.Clock.color = tc; }
                        b.Icon.sprite = Ui.Art(ServiceIcon(j.service));
                        b.Rt.anchoredPosition = new Vector2(c.x + (k - (waiting - 1) / 2f) * 150, c.y + 20 + Mathf.Sin(Time.unscaledTime * 5 + f.id) * 6);
                        k++;
                    }
                }
            for (int i = used; i < _serviceButtons.Count; i++) _serviceButtons[i].Rt.gameObject.SetActive(false);
        }

        ServiceButton ButtonAt(int i)
        {
            while (_serviceButtons.Count <= i)
            {
                var sb = new ServiceButton();
                // A painted speech bubble in the service's colour: its icon large, its word small beneath, a tail to the aircraft.
                var b = Ui.Button("Service", _world, "", new Color(0, 0, 0, 0), null, 36);
                sb.Rt = (RectTransform)b.transform; sb.Label = b.GetComponentInChildren<Text>();
                sb.Rt.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0), Vector2.zero, new Vector2(150, 164));
                sb.Tail = Ui.ArtImg("Tail", sb.Rt, "tail", Color.white, 0);
                sb.Tail.rectTransform.Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0.5f), new Vector2(0, 10), new Vector2(46, 46));
                sb.Bg = Ui.ArtImg("Bubble", sb.Rt, "bubble", Color.white);
                sb.Bg.rectTransform.Fill(); sb.Bg.rectTransform.offsetMin = new Vector2(0, 18);
                // A dark edge round the bubble and its tail, so it holds its shape over snow, fog and wet concrete.
                foreach (var img in new[] { sb.Bg, sb.Tail })
                {
                    var edge = img.gameObject.AddComponent<UnityEngine.UI.Outline>();
                    edge.effectColor = new Color(0.03f, 0.05f, 0.09f, 0.8f); edge.effectDistance = new Vector2(3, -3); edge.useGraphicAlpha = true;
                }
                sb.Icon = Ui.Img("Icon", sb.Bg.transform, Color.white); sb.Icon.preserveAspect = true;
                sb.Icon.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 18), new Vector2(84, 84));
                sb.Label.transform.SetParent(sb.Bg.transform, false); sb.Label.transform.SetAsLastSibling();
                sb.Label.rectTransform.Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 16), new Vector2(140, 34));
                sb.Label.fontSize = 28; Outline(sb.Label);
                sb.Clock = Ui.Label("Clock", sb.Rt, "", 30, Amber, TextAnchor.MiddleCenter); sb.Clock.raycastTarget = false;
                sb.Clock.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 0), new Vector2(0, 2), new Vector2(150, 36));
                Outline(sb.Clock);
                b.onClick.AddListener(() =>
                {
                    var fl = _sim.State.flights.Find(x => x.id == sb.Flight);
                    DoJob(sb.Flight, _sim.Ordered(fl, sb.Service) ? Job.Queued : Job.Send, sb.Service);
                });
                _serviceButtons.Add(sb);
            }
            _serviceButtons[i].Rt.gameObject.SetActive(true);
            return _serviceButtons[i];
        }
    }
}
