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
        const float InfoH = 190, InfoActH = 78;

        void BuildGuide()
        {
            _info = Ui.Img("Info", _root, Ui.Panel, true).rectTransform;
            _info.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0), Vector2.zero, new Vector2(520, 190));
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
                    _info.anchoredPosition = new Vector2(Mathf.Clamp(c.x, -_root.rect.width * 0.5f + 280, _root.rect.width * 0.5f - 280), c.y + 90);
                    var r = plane.Route; var f = plane.Flight; var ac = Content.Aircraft[r.Class];
                    string phase = f.phase == Phase.Approach ? "Holding for the runway" : f.phase == Phase.Landing ? "Landing" : f.phase == Phase.TaxiIn ? "Taxiing to stand " + (f.stand + 1)
                        : f.phase == Phase.Deplane ? "Passengers getting off" : f.phase == Phase.Service ? "Being serviced: " + string.Join(", ", f.jobs.Where(j => !j.done).Select(j => ServiceWord(j.service).ToLower()))
                        : f.phase == Phase.Board ? "Boarding" : f.phase == Phase.TaxiOut ? "Taxiing out" : "Taking off";
                    bool parked = f.phase >= Phase.Deplane && f.phase <= Phase.Board;
                    float left = _sim.TimeLeft(f);
                    bool late = parked && left <= 0;
                    _infoText.text = "<size=38><b>" + Content.Airlines[r.Airline].Name + "</b></size>" + (f.stand >= 0 ? "  <color=#FFFFFF90>stand " + (f.stand + 1) + "</color>" : "") + "\n" + ac.Name + " to " + r.Destination + "\n" + phase
                        + "\n<color=" + (late ? "#FF7A6B>Running late" : "#7BD88F>" + (parked ? Clock(left) + " left to leave on time" : "On time")) + "</color>  ·  worth " + Format.Money(_sim.FlightValue(r, !late));
                    // Its next job, with the same button as its row on the board.
                    Service svc; var job = JobFor(f, out svc);
                    _infoJob = job; _infoService = svc;
                    bool act = job != Job.None;
                    if (_infoAct.gameObject.activeSelf != act) _infoAct.gameObject.SetActive(act);
                    _info.sizeDelta = new Vector2(520, InfoH + (act ? InfoActH : 0));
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

        /// <summary>A tap on the world (the drag pad saw a touch that didn't move): the nearest aircraft under it, if any.</summary>
        public void TapWorld(Vector2 screen)
        {
            if (PhotoMode) return;          // in photo mode a tap only looks
            if (CameraRig.Instance != null && CameraRig.Inside) { TerminalTap(screen); return; }
            if (AirportView.Instance == null || CameraRig.Instance == null) return;
            PlaneView best = null; float bestD = 120f * 120f * (Screen.height / 1920f) * (Screen.height / 1920f);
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
