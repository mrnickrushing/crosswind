using System.Collections.Generic;
using System.Linq;
using Crosswind.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Crosswind.Game
{
    /// <summary>
    /// The flight board at the top right, run as a dispatch queue: the aircraft that want a crew come first, the one
    /// with the least time left at the top, each with its stand, the job it wants next as a button (SEND when a crew
    /// is free; QUEUE for the dispatcher when it is busy or the job is still to come; QUEUED, tap to take back) and
    /// the time it has left to leave on time. The rest follow in the amber-on-black of a departures hall: flight
    /// number, stand, where it is going, what it is doing. A tap on a row swings the camera to the aircraft and
    /// opens its card, which holds the same action. A tap on the heading folds the board to its two most urgent rows.
    /// </summary>
    public sealed partial class Hud
    {
        const int BoardRows = 5, CompactRows = 2;
        const float BoardW = 580, RowH = 58;
        /// <summary>The board folded to the two flights that matter most (kept on this device): more of the airfield in view.</summary>
        static bool BoardCompact { get { return PlayerPrefs.GetInt("cw_board_compact", 0) == 1; } set { PlayerPrefs.SetInt("cw_board_compact", value ? 1 : 0); PlayerPrefs.Save(); } }
        Image _boardChev; int _boardShown = -1;
        RectTransform _board;
        sealed class BoardRow { public Text Code, Stand, Dest, Status, ActText; public Button Act; public Image ActBg, ActIcon; public int Flight = -1; public Service Service; public Job Do; }
        readonly List<BoardRow> _boardRows = new List<BoardRow>();
        Text _boardCount;
        float _boardIn;
        static readonly Color Amber = new Color(1f, 0.72f, 0.2f);
        static readonly Color QueuedTint = new Color(0.16f, 0.3f, 0.46f);

        /// <summary>What can be done about a flight's next job right now.</summary>
        enum Job { None, Send, Queue, Queued, Busy }

        /// <summary>
        /// The job to offer for a flight and what a tap would do: send the crew (it is wanted and one is free), give
        /// the dispatcher the order (the crew is busy, or the job is still to come), take an order back, or nothing
        /// yet (crew busy and no dispatcher).
        /// </summary>
        Job JobFor(FlightState f, out Service svc)
        {
            var s = _sim; svc = Service.Fuel;
            if (f == null) return Job.None;
            ServiceJob now = null;
            if (f.phase == Phase.Service) now = f.jobs.Find(j => !j.dispatched && !j.done && !s.Ordered(f, j.service));
            else if (f.phase == Phase.Board && f.boarded) { var j = f.jobs.Find(x => !x.done); if (j != null && !j.dispatched && !s.Ordered(f, j.service)) now = j; }
            if (now != null) { svc = now.service; return s.CrewFree(svc) ? Job.Send : s.DispatcherOpen && !s.Managed(f, svc) ? Job.Queue : Job.Busy; }
            if (!s.DispatcherOpen) return Job.None;
            // Something still to come, once it has a stand to come to.
            if (f.stand >= 0) { var next = s.NextJob(f); if (next != null && s.Crews(next.Value) > 0) { svc = next.Value; return Job.Queue; } }
            foreach (Service o in System.Enum.GetValues(typeof(Service))) if (s.Ordered(f, o)) { svc = o; return Job.Queued; }
            return Job.None;
        }

        /// <summary>Does it: sends, queues or takes back, with its sound and a word about the dispatcher's list.</summary>
        void DoJob(int flightId, Job job, Service svc)
        {
            var s = _sim; var f = s.State.flights.Find(x => x.id == flightId);
            if (f == null || job == Job.None) return;
            string crew = Content.Facilities[Content.ServiceFacility(svc)].Name.ToLower();
            if (job == Job.Queued)
            {
                if (Time.unscaledTime - _tookAt < 0.45f) return;
                if (s.CancelOrder(flightId, svc)) { Sfx.Play("close", 0.5f); Toast("Order taken back: " + ServiceWord(svc).ToLower() + " for " + s.FlightNo(f)); }
            }
            else if (job == Job.Queue && !s.WantedNow(f, svc))
            {
                string why = s.OrderBlocked(flightId, svc);
                if (s.Order(flightId, svc)) { Sfx.Play("click", 0.7f); Toast("Dispatcher: " + crew + " goes to " + s.FlightNo(f) + " as soon as it is wanted  ·  " + s.OrdersHeld + " of " + s.DispatcherSlots + " orders"); }
                else { Sfx.Play("error", 0.5f); Toast(why ?? "Can't queue that"); }
            }
            else if (s.Dispatch(flightId, svc))
            {
                TutorialDispatched();
                _tookAt = Time.unscaledTime;
                if (s.Ordered(f, svc)) { Sfx.Play("click", 0.7f); Toast("Dispatcher: the next free " + crew + " crew goes to " + s.FlightNo(f) + "  ·  " + s.OrdersHeld + " of " + s.DispatcherSlots + " orders"); }
                else Sfx.Play("dispatch", 0.7f);
            }
            else Sfx.Play("error", 0.5f);
            _dirty = true; _boardIn = 0;
        }

        /// <summary>Game seconds as the clock on a row: 1:05, 0:42.</summary>
        static string Clock(float seconds) { int t = Mathf.Max(0, Mathf.CeilToInt(seconds)); return t / 60 + ":" + (t % 60).ToString("00"); }

        /// <summary>The time a flight has left to be away on time, as its row and its bubble show it (red when it is short or gone).</summary>
        string TimeLeftText(FlightState f, out Color c)
        {
            float left = _sim.TimeLeft(f), all = Mathf.Max(1, _sim.OnTimeTarget(Content.Routes[f.route]));
            c = left <= 0 ? Ui.Red : left < all * 0.25f ? new Color(1f, 0.55f, 0.3f) : Amber;
            return left <= 0 ? "LATE" : Clock(left);
        }

        /// <summary>The top row is the status block, the clock and the board. Side by side at full size they need 1,944
        /// canvas units of safe width; a long phone with a camera island has about 1,777. Rather than shrink them (small
        /// text is the last thing a phone needs), a narrow screen stacks them: the clock moves to the top right corner at
        /// the board's width, which also gives its second line more room, and the board hangs under it.</summary>
        public enum TopRow { Row, Tight, Stacked }
        const float ClockLeft = 824, ClockW = 520, ClockH = 100, TopGap = 8, TopMargin = 12, TightBy = 40;
        public static TopRow TopRowFor(float safeWidth)
        {
            float need = ClockLeft + ClockW + TopGap + BoardW + TopMargin;
            return safeWidth >= need ? TopRow.Row : safeWidth >= need - TightBy ? TopRow.Tight : TopRow.Stacked;
        }

        float _topRowFor = -1, _topRowBoardH = -1;
        void FitTopRow()
        {
            // Inside the terminal the board is away: what would hang under it hangs under the clock instead.
            float w = _safe.rect.width, boardH = _board.gameObject.activeSelf ? _board.sizeDelta.y : -TopGap;
            if (Mathf.Approximately(w, _topRowFor) && Mathf.Approximately(boardH, _topRowBoardH)) return;
            _topRowFor = w; _topRowBoardH = boardH;
            var clock = (RectTransform)_weather.transform.parent;
            var mode = TopRowFor(w);
            if (mode == TopRow.Stacked)
            {
                clock.Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(-TopMargin, -TopMargin), new Vector2(BoardW, ClockH));
                _board.anchoredPosition = new Vector2(-TopMargin, -TopMargin - ClockH - TopGap);
                // What is running (a rush, a boost) goes under the board, wherever its foot is.
                _chips.rectTransform.Place(new Vector2(1, 1), new Vector2(0.5f, 1), new Vector2(-TopMargin - BoardW / 2, -TopMargin - ClockH - TopGap - boardH - 6), new Vector2(BoardW, 44));
                // Inside the terminal a tapped passenger's card has this corner: it goes under the clock too.
                if (_paxCard != null) _paxCard.anchoredPosition = new Vector2(-TopMargin, -TopMargin - ClockH - TopGap);
            }
            else
            {
                // A screen a few units short (a 16:9 phone, an iPad: 1,920) keeps the row and gives the clock what is left.
                float clockW = mode == TopRow.Row ? ClockW : w - ClockLeft - TopGap - BoardW - TopMargin;
                clock.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(ClockLeft, -TopMargin), new Vector2(clockW, ClockH));
                _board.anchoredPosition = new Vector2(-TopMargin, -TopMargin);
                _chips.rectTransform.Place(new Vector2(0, 1), new Vector2(0.5f, 1), new Vector2(ClockLeft + clockW / 2, -118), new Vector2(620, 44));
                if (_paxCard != null) _paxCard.anchoredPosition = new Vector2(-TopMargin, -TopMargin);
            }
        }

        void BuildBoard()
        {
            _board = Ui.ArtImg("Board", _safe, "panel", Color.white).rectTransform;
            _board.Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(-12, -12), new Vector2(BoardW, 76 + BoardRows * RowH));
            Ui.Label("Cap", _board, "FLIGHTS", 24, new Color(0.45f, 0.8f, 1f), TextAnchor.MiddleLeft).rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(20, -10), new Vector2(200, 34));
            // A tap on the heading folds the board to its two most urgent rows, or opens it out again.
            var head = Ui.Button("Head", _board, null, new Color(0, 0, 0, 0), () => { BoardCompact = !BoardCompact; Telemetry.Feature("board_compact", BoardCompact ? "compact" : "full"); _boardIn = 0; }, 20);
            ((RectTransform)head.transform).Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), Vector2.zero, new Vector2(BoardW, 52));
            _boardChev = Ui.Img("Chevron", _board, new Color(1, 1, 1, 0.55f)); _boardChev.preserveAspect = true;
            _boardChev.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(124, -16), new Vector2(22, 22));
            _boardCount = Ui.Label("Count", _board, "", 22, Ui.Dim, TextAnchor.MiddleRight, false);
            _boardCount.rectTransform.Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(-20, -10), new Vector2(380, 34));
            var well = Ui.ArtImg("Well", _board, "well", Color.white).rectTransform;
            well.Fill(); well.offsetMin = new Vector2(12, 12); well.offsetMax = new Vector2(-12, -50);
            for (int i = 0; i < BoardRows; i++)
            {
                var br = new BoardRow();
                var row = Ui.Button("Row", well, null, new Color(0, 0, 0, 0), () => OpenFlight(br.Flight), 20);
                var rt = (RectTransform)row.transform;
                rt.anchorMin = new Vector2(0, 1); rt.anchorMax = new Vector2(1, 1); rt.pivot = new Vector2(0.5f, 1);
                rt.offsetMin = new Vector2(8, 0); rt.offsetMax = new Vector2(-8, 0); rt.anchoredPosition = new Vector2(0, -6 - i * RowH); rt.sizeDelta = new Vector2(-16, RowH - 2);
                br.Code = Ui.Label("Code", rt, "", 26, Amber, TextAnchor.MiddleLeft); br.Code.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(6, 0), new Vector2(116, 36));
                br.Stand = Ui.Label("Stand", rt, "", 22, Ui.Dim, TextAnchor.MiddleCenter); br.Stand.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(124, 0), new Vector2(44, 36));
                br.Dest = Ui.Label("Dest", rt, "", 26, Color.white, TextAnchor.MiddleLeft, false); br.Dest.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(176, 0), new Vector2(206, 36));
                br.Dest.horizontalOverflow = HorizontalWrapMode.Overflow; br.Dest.resizeTextForBestFit = true; br.Dest.resizeTextMinSize = 16; br.Dest.resizeTextMaxSize = 26;
                br.Status = Ui.Label("Status", rt, "", 24, Amber, TextAnchor.MiddleRight); br.Status.rectTransform.Place(new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-6, 0), new Vector2(150, 36));
                // The job this aircraft wants next, as a button in the service's colour: icon and what a tap does.
                br.Act = Ui.Button("Act", rt, null, Color.white, () => DoJob(br.Flight, br.Do, br.Service), 22);
                var ar = (RectTransform)br.Act.transform; ar.Place(new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(174, 0), new Vector2(232, RowH - 6));
                br.ActBg = br.Act.GetComponent<Image>();
                br.ActIcon = Ui.Img("Icon", ar, Color.white); br.ActIcon.preserveAspect = true; br.ActIcon.raycastTarget = false;
                br.ActIcon.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(8, 0), new Vector2(32, 32));
                br.ActText = Ui.Label("T", ar, "", 24, Color.white, TextAnchor.MiddleLeft); br.ActText.raycastTarget = false;
                br.ActText.rectTransform.Fill(); br.ActText.rectTransform.offsetMin = new Vector2(46, 0); br.ActText.rectTransform.offsetMax = new Vector2(-6, 0);
                br.ActText.resizeTextForBestFit = true; br.ActText.resizeTextMinSize = 16; br.ActText.resizeTextMaxSize = 24;
                _boardRows.Add(br);
            }
        }

        /// <summary>What a flight is doing right now, in the board's words, and the colour it is shown in.</summary>
        string StatusOf(FlightState f, out Color c)
        {
            var s = _sim; var r = Content.Routes[f.route];
            bool late = f.phase >= Phase.Deplane && f.phase <= Phase.Board && s.State.time - f.parkedAt - f.held > s.OnTimeTarget(r);
            bool needs = NeedsCrew(f);
            var leavingJob = f.phase == Phase.Board && f.boarded ? f.jobs.Find(j => !j.done) : null;
            string st; c = Amber;
            switch (f.phase)
            {
                case Phase.Approach: st = "HOLDING"; c = Ui.Dim; break;
                case Phase.Landing: st = "LANDING"; break;
                case Phase.TaxiIn: st = "TAXI IN"; break;
                case Phase.Deplane: st = "ARRIVED"; break;
                case Phase.Service: st = needs ? "NEEDS CREW" : "SERVICING"; if (needs) c = Ui.Red; break;
                case Phase.Board:
                    if (!f.boarded) { st = "BOARDING"; c = Ui.Green; }
                    else if (leavingJob == null) { st = "GATE CLOSED"; c = Ui.Green; }
                    else if (needs) { st = leavingJob.service == Service.Deice ? "NEEDS DE-ICE" : "NEEDS TUG"; c = Ui.Red; }
                    else { st = leavingJob.service == Service.Deice ? "DE-ICING" : "PUSHBACK"; }
                    break;
                case Phase.TaxiOut: st = "TAXI OUT"; break;
                default: st = "DEPARTING"; c = Ui.Green; break;
            }
            if (late && !needs) { st = "DELAYED"; c = Ui.Red; }
            return st;
        }

        void UpdateBoard()
        {
            bool show = _tab < 0 && !CameraRig.Inside;
            if (_board.gameObject.activeSelf != show) _board.gameObject.SetActive(show);
            FitTopRow();
            var clock = _weather.transform.parent.gameObject; if (clock.activeSelf != (_tab < 0)) { clock.SetActive(_tab < 0); _chips.gameObject.SetActive(_tab < 0); }
            if (!show || (_boardIn -= Time.unscaledDeltaTime) > 0) return;
            _boardIn = 0.4f;
            int rows = BoardCompact ? CompactRows : BoardRows;
            if (_boardShown != rows)
            {
                _boardShown = rows;
                _board.sizeDelta = new Vector2(BoardW, 76 + rows * RowH);
                FitTopRow();        // what hangs under the board follows its new foot in the same frame
                _boardChev.sprite = Ui.Ic(rows < BoardRows ? "chevrondown" : "chevronup");
                for (int i = 0; i < BoardRows; i++) _boardRows[i].Code.transform.parent.gameObject.SetActive(i < rows);
            }
            var s = _sim;
            // The queue: those waiting for a crew first, the least time left at the top; then those with a job the
            // dispatcher could be given, the nearest to wanting it first; then the rest by how far along they are.
            bool shiftOn = s.ShiftOn;
            var flights = s.State.flights
                .OrderByDescending(f => shiftOn && f.shift ? 1 : 0)       // a shift's aircraft lead the board
                .ThenByDescending(f => NeedsCrew(f) ? 2 : QueueRank(f))
                .ThenBy(f => NeedsCrew(f) ? s.TimeLeft(f) : 0)
                .ThenByDescending(f => (int)f.phase).ThenBy(f => f.id).Take(rows).ToList();
            int waiting = s.State.flights.Count(NeedsCrew), held = s.OrdersHeld;
            string orders = s.DispatcherOpen && held > 0 ? "  ·  <color=#8FD0FF>" + held + "/" + s.DispatcherSlots + " QUEUED</color>" : "";
            _boardCount.text = (waiting > 0 ? "<color=#FF8070>" + waiting + " WAITING</color>  ·  " : "") + s.State.flights.Count + " OF " + s.TowerSlots + (rows < BoardRows || waiting > 0 || held > 0 ? "" : " IN THE PATTERN") + orders;
            for (int i = 0; i < rows; i++)
            {
                var t = _boardRows[i];
                if (i >= flights.Count)
                {
                    t.Code.text = ""; t.Stand.text = ""; t.Dest.text = i == 0 && flights.Count == 0 ? "No traffic" : ""; t.Dest.color = Ui.Dim; t.Status.text = ""; t.Flight = -1;
                    t.Dest.gameObject.SetActive(true); t.Act.gameObject.SetActive(false);
                    continue;
                }
                var f = flights[i]; var r = Content.Routes[f.route];
                t.Flight = f.id;
                bool mine = shiftOn && f.shift, vip = mine && f.id == s.State.shift.vip;
                t.Code.text = vip ? "<color=#FFC83D>VIP " + s.FlightNo(f) + "</color>" : mine ? "<color=#FFFFFF>" + s.FlightNo(f) + "</color>" : s.FlightNo(f);
                t.Stand.text = f.stand >= 0 ? "S" + (f.stand + 1) : "";
                Service svc; var job = JobFor(f, out svc);
                t.Do = job; t.Service = svc;
                bool act = job != Job.None;
                t.Act.gameObject.SetActive(act); t.Dest.gameObject.SetActive(!act);
                Color c; string st = StatusOf(f, out c);
                if (act)
                {
                    var tint = ServiceColor(svc);
                    t.ActBg.color = job == Job.Send ? tint : job == Job.Queue ? Color.Lerp(tint, Ui.Ink, 0.45f) : job == Job.Queued ? QueuedTint : Ui.Off;
                    t.ActIcon.sprite = Ui.Art(ServiceIcon(svc));
                    t.ActText.text = job == Job.Send ? "SEND " + ServiceWord(svc) : job == Job.Queue ? "QUEUE " + ServiceWord(svc) : job == Job.Queued ? ServiceWord(svc) + " QUEUED" : ServiceWord(svc) + " BUSY";
                    t.ActText.color = job == Job.Busy ? Ui.Dim : Color.white;
                    // Time left to leave on time, once it is parked; before that, what it is doing.
                    if (f.phase >= Phase.Deplane && f.phase <= Phase.Board) st = TimeLeftText(f, out c);
                }
                else { t.Dest.text = r.Destination; t.Dest.color = mine ? ShiftTint : f.contract != 0 ? Ui.Gold : Color.white; }
                t.Status.text = st; t.Status.color = c;
            }
        }

        /// <summary>Where a flight that isn't waiting for a crew stands in the queue: 1 with a job the dispatcher can be given or holds, else 0.</summary>
        int QueueRank(FlightState f)
        {
            Service svc; var job = JobFor(f, out svc);
            return job == Job.Queue || job == Job.Queued ? 1 : 0;
        }

        /// <summary>A crew is wanted and nobody has sent one or told the dispatcher to: a service at the stand, or the spray or the tug after boarding.</summary>
        static bool NeedsCrew(FlightState f)
        {
            if (f.phase == Phase.Service) return f.jobs.Any(j => !j.dispatched && !j.done && (f.orders & (1 << (int)j.service)) == 0);
            if (f.phase != Phase.Board || !f.boarded) return false;
            var j2 = f.jobs.Find(j => !j.done);
            return j2 != null && !j2.dispatched && (f.orders & (1 << (int)j2.service)) == 0;
        }

        /// <summary>From a board row: the camera goes to the aircraft and its card opens, with the job's button on it.</summary>
        void OpenFlight(int id)
        {
            if (id < 0) return;
            LookAtFlight(id);
            ShowFlightCard(id);
        }

        /// <summary>Swings the camera to an aircraft (from the board).</summary>
        void LookAtFlight(int id)
        {
            if (id < 0 || AirportView.Instance == null) return;
            var plane = AirportView.Instance.Planes.FirstOrDefault(p => p.Flight.id == id);
            if (plane == null) return;
            CameraRig.Instance.Focus = new Vector3(plane.Head.x, 0, plane.Head.z);
            Sfx.Play("open", 0.4f);
        }

        void OnInsideChanged() { _dirty = true; if (!CameraRig.Inside) { StopPlacing(); ClosePick(); } else if (_tab >= 0 && _tab != ShopTab) OpenTab(-1); }
    }
}
