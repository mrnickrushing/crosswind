using System.Linq;
using Crosswind.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Crosswind.Game
{
    /// <summary>
    /// Tapping an aircraft opens a small card about its flight (the first-run tutorial is in Hud.Tutorial).
    /// </summary>
    public sealed partial class Hud
    {
        RectTransform _info;
        Text _infoText, _infoActText;
        Button _infoAct; Image _infoActBg, _infoActIcon;
        Job _infoJob; Service _infoService;
        int _infoFlight = -1;
        float _infoT;
        const float InfoW = 520, InfoH = 190, InfoActH = 78;

        void BuildGuide()
        {
            // Solid, with a light edge: the card floats over the airfield and must read as one thing, apart from the
            // panels of the interface, which it is kept clear of (PlaceInfo).
            var bg = Ui.Img("Info", _root, new Color(Ui.Panel.r, Ui.Panel.g, Ui.Panel.b, 1f), true);
            var edge = bg.gameObject.AddComponent<Outline>(); edge.effectColor = new Color(0.45f, 0.8f, 1f, 0.9f); edge.effectDistance = new Vector2(2, -2);
            _info = bg.rectTransform;
            _info.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0), Vector2.zero, new Vector2(InfoW, 190));
            _infoText = Ui.Label("T", _info, "", 30, Color.white, TextAnchor.UpperLeft, false);
            _infoText.rectTransform.Fill(18);
            // The job it wants next, as on its board row: send the crew, or give the dispatcher the order.
            _infoAct = Ui.Button("Act", _info, null, Color.white, () => { DoJob(_infoFlight, _infoJob, _infoService); _infoT = 5f; }, 26);
            ((RectTransform)_infoAct.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 12), new Vector2(488, InfoActH - 12));
            _infoActBg = _infoAct.GetComponent<Image>();
            _infoActIcon = Ui.Img("Icon", _infoAct.transform, Color.white); _infoActIcon.preserveAspect = true; _infoActIcon.raycastTarget = false;
            _infoActIcon.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(14, 0), new Vector2(46, 46));
            _infoActText = Ui.Label("T", _infoAct.transform, "", 28, Color.white, TextAnchor.MiddleLeft); _infoActText.raycastTarget = false;
            _infoActText.rectTransform.Fill(); _infoActText.rectTransform.offsetMin = new Vector2(72, 0); _infoActText.rectTransform.offsetMax = new Vector2(-10, 0);
            _infoActText.resizeTextForBestFit = true; _infoActText.resizeTextMinSize = 18; _infoActText.resizeTextMaxSize = 28;
            _info.gameObject.SetActive(false);
        }

        void UpdateGuide()
        {
            // The flight card follows its aircraft and closes by itself.
            if (_infoFlight >= 0)
            {
                var plane = AirportView.Instance != null ? AirportView.Instance.Planes.FirstOrDefault(p => p.Flight.id == _infoFlight) : null;
                if (plane == null || (_infoT -= Time.unscaledDeltaTime) <= 0) { _infoFlight = -1; _info.gameObject.SetActive(false); }
                else
                {
                    var c = ToCanvas(plane.Head);
                    var r = plane.Route; var f = plane.Flight; var ac = Content.Aircraft[r.Class];
                    string phase = f.phase == Phase.Approach ? "Holding for the runway" : f.phase == Phase.Landing ? "Landing" : f.phase == Phase.TaxiIn ? "Taxiing to stand " + (f.stand + 1)
                        : f.phase == Phase.Deplane ? "Passengers getting off" : f.phase == Phase.Service ? "Being serviced: " + string.Join(", ", f.jobs.Where(j => !j.done).Select(j => ServiceWord(j.service).ToLower()))
                        : f.phase == Phase.Board ? "Boarding" : f.phase == Phase.TaxiOut ? "Taxiing out" : "Taking off";
                    bool parked = f.phase >= Phase.Deplane && f.phase <= Phase.Board;
                    float left = _sim.TimeLeft(f);
                    bool late = parked && left <= 0;
                    _infoText.text = "<size=38>" + Content.Airlines[r.Airline].Name + "</size>" + (f.stand >= 0 ? "  <color=#FFFFFF90>stand " + (f.stand + 1) + "</color>" : "") + "\n" + ac.Name + " to " + r.Destination + "\n" + phase
                        + "\n<color=" + (late ? "#FF7A6B>Running late" : "#7BD88F>" + (parked ? Clock(left) + " left to leave on time" : "On time")) + "</color>  ·  worth " + Format.Money(_sim.FlightValue(r, !late));
                    // Its next job, with the same button as its row on the board.
                    Service svc; var job = JobFor(f, out svc);
                    _infoJob = job; _infoService = svc;
                    bool act = job != Job.None;
                    if (_infoAct.gameObject.activeSelf != act) _infoAct.gameObject.SetActive(act);
                    _info.sizeDelta = new Vector2(InfoW, InfoH + (act ? InfoActH : 0));
                    PlaceInfo(c, _info.sizeDelta.y);
                    _infoText.rectTransform.offsetMin = new Vector2(18, 18 + (act ? InfoActH : 0));
                    if (act)
                    {
                        var tint = ServiceColor(svc);
                        string crew = Content.Facilities[Content.ServiceFacility(svc)].Name.ToLower();
                        _infoActBg.color = job == Job.Send ? tint : job == Job.Queue ? Color.Lerp(tint, Ui.Ink, 0.45f) : job == Job.Queued ? QueuedTint : Ui.Off;
                        _infoActIcon.sprite = Ui.Art(ServiceIcon(svc));
                        _infoActText.text = job == Job.Send ? "SEND " + ServiceWord(svc) + "\n<size=20>a crew is free</size>"
                            : job == Job.Queue ? "QUEUE " + ServiceWord(svc) + "\n<size=20>" + (_sim.WantedNow(f, svc) ? "every crew is busy: the next one free goes" : "the dispatcher sends it when it is wanted") + "</size>"
                            : job == Job.Queued ? ServiceWord(svc) + " QUEUED\n<size=20>tap to take the order back</size>"
                            : ServiceWord(svc) + " BUSY\n<size=20>every " + crew + " crew is out</size>";
                    }
                }
            }
        }

        /// <summary>Where the flight card goes: beside its aircraft (above it first, then below, right, left), inside the
        /// safe area, on whichever side covers the least of the interface's panels. On a phone the top of the screen is
        /// all panels, and a card that always sat above its aircraft landed on the shift card, the clock and the board.</summary>
        void PlaceInfo(Vector2 plane, float h)
        {
            Vector2 mid = _root.rect.center;
            Rect safe = CanvasRect(_safe, mid);
            var taken = _infoTaken; taken.Clear();
            for (int i = 0; i < _safe.childCount; i++)
            {
                var t = _safe.GetChild(i) as RectTransform;
                if (t == null || !t.gameObject.activeInHierarchy || t.GetComponent<Image>() == null) continue;
                Rect r = CanvasRect(t, mid);
                if (r.width > safe.width * 0.7f && r.height > safe.height * 0.5f) continue;     // a sheet or a backdrop, not a panel
                taken.Add(r);
            }
            // The aircraft itself counts as taken (it sits under the point its card hangs from), so a card pushed back
            // from the screen's edge onto its own aircraft loses to a side that leaves it in view.
            taken.Add(new Rect(plane.x - 100, plane.y - 180, 200, 180));
            float best = float.MaxValue; Vector2 at = Vector2.zero;
            for (int side = 0; side < 4; side++)
            {
                // The card's bottom centre for this side of the aircraft.
                Vector2 p = side == 0 ? new Vector2(plane.x, plane.y + 90) : side == 1 ? new Vector2(plane.x, plane.y - 190 - h)       // under the aircraft itself, not on it
                    : new Vector2(plane.x + (side == 2 ? 1 : -1) * (InfoW * 0.5f + 110), plane.y - h * 0.5f);
                p.x = Mathf.Clamp(p.x, safe.xMin + InfoW * 0.5f + 8, safe.xMax - InfoW * 0.5f - 8);
                p.y = Mathf.Clamp(p.y, safe.yMin + 8, safe.yMax - h - 8);
                var card = new Rect(p.x - InfoW * 0.5f, p.y, InfoW, h);
                float covered = 0;
                foreach (var r in taken)
                {
                    float w = Mathf.Min(card.xMax, r.xMax) - Mathf.Max(card.xMin, r.xMin), hh = Mathf.Min(card.yMax, r.yMax) - Mathf.Max(card.yMin, r.yMin);
                    if (w > 0 && hh > 0) covered += w * hh;
                }
                if (covered < best - 1) { best = covered; at = p; }       // a tie keeps the earlier side
            }
            _info.anchoredPosition = at;
        }

        readonly System.Collections.Generic.List<Rect> _infoTaken = new System.Collections.Generic.List<Rect>();
        static readonly Vector3[] _corners = new Vector3[4];
        /// <summary>A rectangle on the canvas, in the coordinates the flight card is placed in (from the canvas's centre).</summary>
        Rect CanvasRect(RectTransform t, Vector2 mid)
        {
            t.GetWorldCorners(_corners);
            Vector2 a = (Vector2)_root.InverseTransformPoint(_corners[0]) - mid, b = (Vector2)_root.InverseTransformPoint(_corners[2]) - mid;
            return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
        }

        /// <summary>A tap on the world (the drag pad saw a touch that didn't move): the nearest aircraft under it, if any.</summary>
        public void TapWorld(Vector2 screen)
        {
            if (PhotoMode) return;          // in photo mode a tap only looks
            if (CameraRig.Instance != null && CameraRig.Inside) { TerminalTap(screen); return; }
            if (AirportView.Instance == null || CameraRig.Instance == null) return;
            // The first flight of all: a tap anywhere near will do.
            if (TutStep == Tut.FirstFlight)
            {
                var first = _serviceButtons.Find(b => b.Rt.gameObject.activeSelf);
                if (first != null) DoJob(first.Flight, Job.Send, first.Service);
                return;
            }
            PlaneView best = null; float bestD = 120f * 120f * (Screen.height / 1080f) * (Screen.height / 1080f);
            foreach (var p in AirportView.Instance.Planes)
            {
                var sp = CameraRig.Instance.Cam.WorldToScreenPoint(p.transform.position + Vector3.up);
                if (sp.z < 0) continue;
                float d = ((Vector2)sp - screen).sqrMagnitude;
                if (d < bestD) { bestD = d; best = p; }
            }
            if (best == null) { _infoFlight = -1; _info.gameObject.SetActive(false); return; }
            ShowFlightCard(best.Flight.id);
            Sfx.Play("click", 0.4f);
        }

        /// <summary>Opens the card about a flight (a tap on its aircraft, or on its row of the board).</summary>
        void ShowFlightCard(int flightId)
        {
            _infoFlight = flightId; _infoT = 6f;
            _info.gameObject.SetActive(true); _info.SetAsLastSibling();
        }
    }
}
