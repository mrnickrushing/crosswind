using System.Collections.Generic;
using Crosswind.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Crosswind.Game
{
    /// <summary>
    /// The team on duty along the bottom of the screen: a face each, tapped to make their call (Core/Sim.Calls.cs). A
    /// ring of their rarity's colour shows a call that is ready, a count shows a surge running or a rest. What they say,
    /// when called or when something of theirs happens, rises from their face in a bubble.
    /// </summary>
    public sealed partial class Hud
    {
        sealed class CallFace
        {
            public string Id; public RectTransform Root; public Image Ring, Shade; public Text Count; public CanvasGroup Group;
        }

        const float CallSize = 92, CallGap = 10, QuipEvery = 40f;
        RectTransform _callBar, _quip;
        readonly List<CallFace> _callFaces = new List<CallFace>();
        string _callKey = "";
        float _quipT, _quipQuiet;
        bool _backDue;
        Text _quipText; RectTransform _quipFace;

        void BuildCalls()
        {
            if (GameRoot.Guesting) return;
            _callBar = Ui.Rect("Calls", _safe);
            _callBar.Place(new Vector2(1, 0), new Vector2(1, 0), new Vector2(-24, 22), new Vector2(6 * (CallSize + CallGap), CallSize));
            _quip = Ui.ArtImg("Quip", _safe, "panel", Color.white).rectTransform;
            _quip.Place(new Vector2(1, 0), new Vector2(1, 0), new Vector2(-24, 22 + CallSize + 14), new Vector2(620, 104));
            _quipText = Ui.Label("Line", _quip, "", 26, Color.white, TextAnchor.MiddleLeft, false);
            _quipText.rectTransform.Fill(); _quipText.rectTransform.offsetMin = new Vector2(108, 8); _quipText.rectTransform.offsetMax = new Vector2(-16, -8);
            _quipText.resizeTextForBestFit = true; _quipText.resizeTextMinSize = 18; _quipText.resizeTextMaxSize = 26;
            _quip.gameObject.SetActive(false);
            _backDue = _sim.AwayFor >= 600;      // a word from the night staff once the welcome card is put away

            _sim.CrewCalled += (d, what) => { Say(d, "\"" + d.Says + "\"", what, true); Sfx.Play("confirm", 0.7f); Telemetry.Feature("crew_call", d.Id); _dirty = true; };
            _sim.WeatherChanged += w => About(w == Weather.Storm ? "storm" : w == Weather.Fog ? "fog" : w == Weather.Snow ? "snow" : w == Weather.Clear ? "clear" : null);
            _sim.StarGained += n => About("star");
            _sim.DealDone += (a, b, c) => About("deal");
            _sim.BuildDone += f => About("built");
            _sim.FuelLow += () => About("fuel_low");
            _sim.RunwayWorn += () => About("worn");
            _sim.ShiftChanged += s => { if (s != null && (s.stage == Sim.ShiftWon || s.stage == Sim.ShiftLost)) About(s.stage == Sim.ShiftWon ? "shift_won" : "shift_lost"); };
        }

        /// <summary>Someone on duty has a word about what just happened: not too often, and never while fast-forwarding.</summary>
        void About(string what)
        {
            if (what == null || _quipQuiet > 0 || GameRoot.Speed > 3 || _callBar == null) return;
            var q = _sim.Quip(what);
            if (q != null) Say(q.Value.Key, "\"" + q.Value.Value + "\"", null, false);
        }

        void Say(CrewDef d, string line, string what, bool called)
        {
            if (_quip == null) return;
            if (_quipFace != null) Destroy(_quipFace.gameObject);
            _quipFace = Face(_quip, d, new Vector2(0, 0.5f), new Vector2(56, 0), 84, true);
            string name = "<b><color=#" + ColorUtility.ToHtmlStringRGB(Color.Lerp(RarityColor[(int)d.Rarity], Color.white, 0.4f)) + ">" + d.Name.ToUpper() + (called ? "  ·  " + d.Call.ToUpper() : "") + "</color></b>";
            _quipText.text = name + "\n" + line + (called && what != null && what != d.Call ? "  <color=#7CE08A>" + what + "</color>" : "");
            _quipT = called ? 4.5f : 5.5f;
            _quipQuiet = QuipEvery;
        }

        void UpdateCalls()
        {
            if (_callBar == null) return;
            _quipQuiet -= Time.unscaledDeltaTime;
            bool show = TutStep == Tut.Done && _tab < 0 && !PhotoMode && !CameraRig.Inside && _placing == null && _guestCard == null && !OtherModal();
            if (_callBar.gameObject.activeSelf != show) _callBar.gameObject.SetActive(show);
            if (_quipT > 0) _quipT -= Time.unscaledDeltaTime;
            bool talk = show && _quipT > 0;
            if (_quip.gameObject.activeSelf != talk) _quip.gameObject.SetActive(talk);
            if (!show) return;
            if (_backDue) { _backDue = false; About("back"); }

            // Beside the offer or the decision, not over its button.
            float aside = _opp.gameObject.activeSelf || _incBtn.gameObject.activeSelf ? -350 : -24;
            _callBar.anchoredPosition = new Vector2(aside, _callBar.anchoredPosition.y); _quip.anchoredPosition = new Vector2(aside, _quip.anchoredPosition.y);

            var s = _sim;
            var on = new List<string>();
            for (int i = 0; i < s.State.duty.Count && i < s.DutyPlaces; i++) if (Sim.CrewById(s.State.duty[i]) != null) on.Add(s.State.duty[i]);
            string key = string.Join(",", on);
            if (key != _callKey)
            {
                _callKey = key;
                foreach (var f in _callFaces) Destroy(f.Root.gameObject);
                _callFaces.Clear();
                for (int i = 0; i < on.Count; i++)
                {
                    var d = Sim.CrewById(on[i]); string id = d.Id;
                    var b = Ui.Button("Call_" + id, _callBar, null, new Color(0, 0, 0, 0), () => TapCall(id), 20);
                    var rt = (RectTransform)b.transform;
                    rt.Place(new Vector2(1, 0), new Vector2(1, 0), new Vector2(-(on.Count - 1 - i) * (CallSize + CallGap), 0), new Vector2(CallSize, CallSize));
                    var ring = Ui.Img("Ring", rt, RarityColor[(int)d.Rarity]); ring.sprite = Ui.Circle; ring.raycastTarget = false; ring.rectTransform.Fill(-5);
                    var tile = Face(rt, d, new Vector2(0.5f, 0.5f), Vector2.zero, CallSize - 8, true);
                    foreach (var g in tile.GetComponentsInChildren<Graphic>()) g.raycastTarget = false;
                    var shade = Ui.Img("Rest", rt, new Color(0.03f, 0.05f, 0.09f, 0.72f), true); shade.raycastTarget = false; shade.rectTransform.Fill(4);
                    // The count sits on a dark tag across the foot of the face, so it reads over any portrait.
                    var tag = Ui.Img("Tag", rt, new Color(0.03f, 0.05f, 0.09f, 0.88f), true); tag.raycastTarget = false;
                    tag.rectTransform.Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, -2), new Vector2(CallSize - 8, 30));
                    var count = Ui.Label("Count", tag.transform, "", 22, Color.white); count.raycastTarget = false; count.rectTransform.Fill();
                    count.resizeTextForBestFit = true; count.resizeTextMinSize = 14; count.resizeTextMaxSize = 22;
                    _callFaces.Add(new CallFace { Id = id, Root = rt, Ring = ring, Shade = shade, Count = count });
                }
            }
            float pulse = 0.65f + 0.35f * Mathf.Sin(Time.unscaledTime * 4f);
            foreach (var f in _callFaces)
            {
                var d = Sim.CrewById(f.Id);
                bool calling = s.Calling(f.Id); double rest = s.CallReadyIn(f.Id);
                bool ready = !calling && s.CallBlocked(f.Id) == null;
                var tint = RarityColor[(int)d.Rarity];
                f.Ring.color = calling ? new Color(0.49f, 0.88f, 0.54f, pulse) : ready ? new Color(tint.r, tint.g, tint.b, pulse) : new Color(1, 1, 1, 0.12f);
                f.Shade.enabled = !calling && !ready;
                f.Count.transform.parent.gameObject.SetActive(calling || rest > 0);
                f.Count.text = calling ? "<color=#7CE08A>" + Mathf.CeilToInt((float)s.CallLeft(f.Id)) + "s</color>" : rest > 0 ? Format.Time(rest) : "";
            }
        }

        void TapCall(string id)
        {
            var d = Sim.CrewById(id);
            if (_sim.Calling(id)) { Toast(d.Call + ": " + Mathf.CeilToInt((float)_sim.CallLeft(id)) + " seconds left"); return; }
            string blocked = _sim.CallBlocked(id);
            if (blocked != null) { Toast(d.Name + ": " + (blocked == "Resting" ? "resting, back in " + Format.Time(_sim.CallReadyIn(id)) : blocked.ToLower()) + "  ·  " + d.Call + ": " + _sim.CallText(d)); Sfx.Play("close", 0.4f); return; }
            if (_sim.Call(id)) GameRoot.Instance.Save();
        }
    }
}
