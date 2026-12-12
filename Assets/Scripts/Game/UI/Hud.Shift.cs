using Crosswind.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Crosswind.Game
{
    /// <summary>
    /// The shift panel, under the guide card (rules in Core/Sim.Shifts). One panel for the whole of a shift, so the
    /// objective and how it went are read in the same place: on offer it says what is asked, what makes it hard and
    /// what it pays, with START and LATER; under way it shows a pip for every aircraft to get away (gold for a VIP),
    /// the clock and a bar that drains; when it ends the same panel says how it went, what cost it if it was lost,
    /// and pays out. The shift's aircraft lead the flight board, in the shift's colour.
    /// </summary>
    public sealed partial class Hud
    {
        const float ShiftH = 156, ShiftTallH = 206;
        public static readonly Color ShiftTint = new Color(1f, 0.62f, 0.2f);
        public const string ShiftHex = "#FFA040";

        RectTransform _shift, _shiftPips, _shiftBar;
        Image _shiftAccent, _shiftIcon, _shiftFill;
        Text _shiftCap, _shiftTitle, _shiftText, _shiftClock, _shiftSub;
        Button _shiftGo, _shiftLater;
        Text _shiftGoText;
        readonly Image[] _pips = new Image[12];
        string _shiftKey;
        // Where the panel can't be (OPS, placing in the terminal), a running shift keeps a chip with its clock in view.
        RectTransform _shiftMini; Text _shiftMiniText; Image _shiftMiniFill;

        /// <summary>A running shift's clock stops while photo mode is up: the HUD is hidden, so it can't be watched.</summary>
        public bool HoldsTime { get { return PhotoMode && _sim != null && _sim.ShiftOn; } }

        void BuildShiftMini()
        {
            _shiftMini = Ui.ArtImg("ShiftMini", _safe, "panel", Color.white).rectTransform;
            _shiftMini.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(944, -118), new Vector2(280, 64));
            var bar = Ui.Img("Bar", _shiftMini, new Color(0, 0, 0, 0.45f), true).rectTransform;
            bar.anchorMin = new Vector2(0, 0); bar.anchorMax = new Vector2(1, 0); bar.offsetMin = new Vector2(16, 8); bar.offsetMax = new Vector2(-16, 14);
            _shiftMiniFill = Ui.Img("Fill", bar, ShiftTint, true);
            _shiftMiniFill.rectTransform.anchorMin = Vector2.zero; _shiftMiniFill.rectTransform.anchorMax = Vector2.one; _shiftMiniFill.rectTransform.offsetMin = _shiftMiniFill.rectTransform.offsetMax = Vector2.zero;
            _shiftMiniText = Ui.Label("T", _shiftMini, "", 28, Color.white);
            _shiftMiniText.rectTransform.Fill(); _shiftMiniText.rectTransform.offsetMin = new Vector2(12, 14);
            _shiftMini.gameObject.SetActive(false);
        }

        void UpdateShiftMini(ShiftState s, bool panelShown)
        {
            bool show = s != null && s.stage == Sim.ShiftRunning && !panelShown && !PhotoMode && TutStep == Tut.Done;
            if (_shiftMini.gameObject.activeSelf != show) _shiftMini.gameObject.SetActive(show);
            if (!show) return;
            _shiftMini.SetAsLastSibling();
            // Under the clock, except in OPS, whose header runs across the top: there it sits at the foot of the screen.
            if (_tab == OpsTab) _shiftMini.Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(60, 20), new Vector2(280, 64));
            else _shiftMini.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(944, -118), new Vector2(280, 64));
            float left = _sim.ShiftLeft;
            string tint = left < 20 ? "#FF6A5A" : ShiftHex;
            _shiftMiniText.text = "<color=" + tint + ">SHIFT " + Clock(left) + "</color>  " + s.done + "/" + s.target + " AWAY";
            _shiftMiniFill.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(left / Mathf.Max(1, (float)s.seconds)), 1);
            _shiftMiniFill.color = left < 20 ? Ui.Red : ShiftTint;
        }

        void BuildShift()
        {
            BuildShiftMini();
            _shift = Ui.ArtImg("Shift", _safe, "panel", Color.white).rectTransform;
            _shift.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(152, -292), new Vector2(660, ShiftH));
            _shift.GetComponent<Image>().raycastTarget = true;
            _shiftAccent = Ui.Img("Accent", _shift, ShiftTint, true);
            var a = _shiftAccent.rectTransform; a.anchorMin = new Vector2(0, 0); a.anchorMax = new Vector2(0, 1); a.offsetMin = new Vector2(8, 14); a.offsetMax = new Vector2(14, -14);
            _shiftIcon = Ui.Img("Icon", _shift, ShiftTint); _shiftIcon.preserveAspect = true;
            _shiftIcon.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(26, -12), new Vector2(44, 44));
            _shiftCap = Ui.Label("Cap", _shift, "", 20, ShiftTint, TextAnchor.UpperLeft);
            _shiftCap.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(80, -10), new Vector2(560, 24));
            _shiftTitle = Ui.Label("Title", _shift, "", 34, Color.white, TextAnchor.UpperLeft);
            _shiftTitle.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(80, -30), new Vector2(380, 40));
            _shiftTitle.resizeTextForBestFit = true; _shiftTitle.resizeTextMinSize = 20; _shiftTitle.resizeTextMaxSize = 34;
            _shiftText = Ui.Label("Text", _shift, "", 24, Color.white, TextAnchor.UpperLeft, false);
            _shiftText.rectTransform.Fill(); _shiftText.rectTransform.offsetMin = new Vector2(26, 20); _shiftText.rectTransform.offsetMax = new Vector2(-204, -72);
            _shiftText.resizeTextForBestFit = true; _shiftText.resizeTextMinSize = 18; _shiftText.resizeTextMaxSize = 24; _shiftText.verticalOverflow = VerticalWrapMode.Truncate; _shiftText.lineSpacing = 0.9f;
            // Under way: a pip for each aircraft, and the clock at the right.
            _shiftPips = Ui.Rect("Pips", _shift);
            _shiftPips.Place(new Vector2(0, 0), new Vector2(0, 0), new Vector2(26, 30), new Vector2(430, 30));
            for (int i = 0; i < _pips.Length; i++)
            {
                _pips[i] = Ui.Img("Pip", _shiftPips, Color.white, true);
                _pips[i].rectTransform.Place(new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(i * 35, 0), new Vector2(29, 26));
                var plane = Ui.Img("P", _pips[i].transform, Ui.Ink); plane.sprite = Ui.Ic("plane"); plane.preserveAspect = true; plane.rectTransform.Fill(3);
            }
            _shiftBar = Ui.Img("Bar", _shift, new Color(0, 0, 0, 0.45f), true).rectTransform;
            _shiftBar.anchorMin = new Vector2(0, 0); _shiftBar.anchorMax = new Vector2(1, 0); _shiftBar.pivot = new Vector2(0, 0); _shiftBar.offsetMin = new Vector2(26, 12); _shiftBar.offsetMax = new Vector2(-204, 22);
            _shiftFill = Ui.Img("Fill", _shiftBar, ShiftTint, true);
            _shiftFill.rectTransform.anchorMin = Vector2.zero; _shiftFill.rectTransform.anchorMax = new Vector2(1, 1); _shiftFill.rectTransform.offsetMin = _shiftFill.rectTransform.offsetMax = Vector2.zero;
            _shiftClock = Ui.Label("Clock", _shift, "", 60, Color.white, TextAnchor.MiddleCenter);
            _shiftClock.rectTransform.Place(new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-14, 16), new Vector2(180, 70));
            _shiftSub = Ui.Label("Sub", _shift, "", 24, Ui.Dim, TextAnchor.MiddleCenter);
            _shiftSub.rectTransform.Place(new Vector2(1, 0), new Vector2(1, 0), new Vector2(-14, 14), new Vector2(180, 40));
            _shiftSub.resizeTextForBestFit = true; _shiftSub.resizeTextMinSize = 14; _shiftSub.resizeTextMaxSize = 24;

            _shiftGo = Ui.Button("Go", _shift, "START", Ui.Green, ShiftGo, 34);
            ((RectTransform)_shiftGo.transform).Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(-14, -42), new Vector2(180, 84));
            _shiftGoText = _shiftGo.GetComponentInChildren<Text>();
            _shiftGoText.resizeTextForBestFit = true; _shiftGoText.resizeTextMinSize = 18; _shiftGoText.resizeTextMaxSize = 34;
            _shiftLater = Ui.Button("Later", _shift, "LATER", new Color(1, 1, 1, 0.1f), () => { _sim.SkipShift(); Sfx.Play("close", 0.5f); Telemetry.Feature("shift", "later"); _dirty = true; }, 24);
            ((RectTransform)_shiftLater.transform).Place(new Vector2(1, 0), new Vector2(1, 0), new Vector2(-14, 12), new Vector2(180, 40));
            _shift.gameObject.SetActive(false);

            _sim.ShiftChanged += s =>
            {
                _dirty = true; _shiftKey = null;
                if (GameRoot.Speed > 3) return;
                if (s.stage == Sim.ShiftOffered) { if (TutStep == Tut.Done) { Sfx.Play("chime", 0.6f); Toast("A shift is on offer: " + _sim.Brief(s).Name); } }
                else if (s.stage == Sim.ShiftRunning) Sfx.Play("confirm");
                else if (s.stage == Sim.ShiftWon) Sfx.Play("claim");
                else Sfx.Play("error", 0.6f);
            };
        }

        void ShiftGo()
        {
            var s = _sim.Shift;
            if (s == null) return;
            if (s.stage == Sim.ShiftOffered)
            {
                string why = _sim.ShiftBlocked();
                if (!_sim.StartShift()) { Toast(why ?? "Not right now"); Sfx.Play("error", 0.5f); return; }
                Telemetry.Feature("shift", "start_" + s.id);
                if (CameraRig.Inside) Toast("The shift's aircraft are on the airfield");
                if (_sim.Automated(Service.Fuel)) { Toast("Your managers leave the shift's aircraft to you: send or queue each crew"); _toastT = 5f; }
            }
            else if (s.stage == Sim.ShiftWon || s.stage == Sim.ShiftLost)
            {
                double paid = s.paid; int gems = s.gems; bool won = s.stage == Sim.ShiftWon; string id = s.id;
                if (!_sim.CollectShift()) return;
                Telemetry.Feature("shift", (won ? "won_" : "lost_") + id);
                if (paid > 0 || gems > 0) Reward(paid, gems);
                Sfx.Play(won ? "claim" : "close", 0.8f);
                GameRoot.Instance.Save();
            }
            _dirty = true;
        }

        void UpdateShift()
        {
            var s = _sim.Shift;
            bool show = s != null && TutStep == Tut.Done && !PhotoMode && _placing == null && _tab != OpsTab && (s.stage != Sim.ShiftOffered || !CameraRig.Inside);
            if (GameRoot.Guesting && s != null && s.stage != Sim.ShiftRunning) show = false;      // a challenge has its own card before and after (Hud.Guest)
            if (_shift.gameObject.activeSelf != show) _shift.gameObject.SetActive(show);
            UpdateShiftMini(s, show);
            if (!show) return;
            // Under the guide card, whatever its height (it folds).
            float y = _goal.gameObject.activeSelf ? _goal.anchoredPosition.y - _goal.sizeDelta.y - 8 : -152;
            // And under the ambition card when that is showing too (it sits in the same place otherwise, and took the taps).
            if (_amb != null && _amb.gameObject.activeSelf) y -= _amb.sizeDelta.y + 8;
            if (Mathf.Abs(_shift.anchoredPosition.y - y) > 0.5f) _shift.anchoredPosition = new Vector2(152, y);

            var brief = _sim.Brief(s);
            bool offered = s.stage == Sim.ShiftOffered, running = s.stage == Sim.ShiftRunning, won = s.stage == Sim.ShiftWon, lost = s.stage == Sim.ShiftLost;
            string key = s.id + s.stage + ":" + s.done + ":" + s.target + ":" + (s.vipLate ? 1 : 0);
            if (key != _shiftKey)
            {
                _shiftKey = key;
                var tint = won ? Ui.Green : lost ? Ui.Red : offered ? Ui.Gold : ShiftTint;
                _shiftAccent.color = tint; _shiftIcon.color = tint; _shiftCap.color = tint;
                _shiftIcon.sprite = Ui.Ic(brief.Icon) ?? Ui.Ic("clock");
                _shiftCap.text = offered ? "SHIFT ON OFFER  ·  " + Clock((float)ShiftLength(s)) : running ? "SHIFT UNDER WAY" : won ? "SHIFT WON" : "SHIFT LOST";
                _shiftTitle.text = brief.Name;
                string pay = "<color=#FFC83D>" + Format.Money(s.reward) + "</color>" + (s.gems > 0 ? " <color=#8FD0FF>+" + s.gems + " gems</color>" : "");
                if (offered) { _shiftCap.text += "  ·  PAYS " + pay; _shiftText.text = brief.Goal + "\n<color=#FFFFFFB0>" + brief.Twist + "</color>"; }
                else if (running) _shiftText.text = brief.Goal;
                else if (won) _shiftText.text = "All " + s.target + " away with <color=#7CE08A>" + Clock(s.spare) + " to spare</color>" + (s.vip != 0 ? ", the VIP on time." : ".") + "\n<color=#FFFFFFB0>The next shift is offered in about " + Mathf.RoundToInt((float)Sim.ShiftGap / 60) + " minutes.</color>";
                else _shiftText.text = (s.vipLate ? "<color=#FF8070>The VIP left late.</color> " : "<color=#FF8070>Out of time: " + s.done + " of " + s.target + " away.</color> ") + ShiftAdvice(s);
                _shiftText.rectTransform.offsetMin = new Vector2(26, running ? 62 : 14);
                _shift.sizeDelta = new Vector2(660, running ? ShiftH : ShiftTallH);
                _shiftPips.gameObject.SetActive(running); _shiftBar.gameObject.SetActive(running);
                _shiftClock.gameObject.SetActive(running); _shiftSub.gameObject.SetActive(running);
                _shiftGo.gameObject.SetActive(!running); _shiftLater.gameObject.SetActive(offered);
                _shiftGo.GetComponent<Image>().color = offered ? Ui.Green : won ? Ui.Gold : Ui.Blue;
                _shiftGoText.color = won ? Ui.Ink : Color.white;
                _shiftGoText.text = offered ? "START" : s.paid > 0 || s.gems > 0 ? "COLLECT\n<size=24>" + Format.Money(s.paid) + (s.gems > 0 ? " +" + s.gems + " gems" : "") + "</size>" : "OK";
                ((RectTransform)_shiftGo.transform).sizeDelta = new Vector2(180, offered ? 94 : 146);
                for (int i = 0; i < _pips.Length; i++)
                {
                    bool on = i < s.target;
                    _pips[i].gameObject.SetActive(on);
                    if (!on) continue;
                    // The VIP is the last pip, in gold; those away are lit.
                    bool vip = s.vip != 0 && i == s.target - 1, gone = vip ? VipGone(s) : i < s.done - (s.vip != 0 && VipGone(s) ? 1 : 0);
                    _pips[i].color = gone ? (vip ? Ui.Gold : Ui.Green) : vip ? new Color(1f, 0.78f, 0.24f, 0.35f) : new Color(1, 1, 1, 0.22f);
                }
            }
            if (running)
            {
                float left = _sim.ShiftLeft;
                _shiftClock.text = Clock(left);
                _shiftClock.color = left < 20 ? (Mathf.Repeat(Time.unscaledTime, 0.6f) < 0.3f ? Ui.Red : Color.white) : left < 45 ? ShiftTint : Color.white;
                _shiftSub.text = s.done + " OF " + s.target + " AWAY";
                _shiftFill.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(left / Mathf.Max(1, (float)s.seconds)), 1);
                _shiftFill.color = left < 20 ? Ui.Red : ShiftTint;
            }
        }

        /// <summary>The clock a shift on offer would get (worked out when it starts; before that, shown from the last one of its kind or not at all).</summary>
        double ShiftLength(ShiftState s) { return s.seconds > 0 ? s.seconds : _sim.ShiftPreviewSeconds(); }

        /// <summary>The VIP has left (it is no longer among the flights).</summary>
        bool VipGone(ShiftState s) { return s.vip != 0 && !_sim.State.flights.Exists(f => f.id == s.vip); }

        /// <summary>What would have won it, by kind.</summary>
        static string ShiftAdvice(ShiftState s)
        {
            if (s.vipLate) return "Give the VIP the tug first: QUEUE TUG on its row before the others have boarded.";
            if (s.id == "freight") return "They all want the same crews: queue the next aircraft's job while a crew is busy.";
            return "The top rows of the board are the shift's: send or queue each crew as its aircraft parks.";
        }
    }
}
