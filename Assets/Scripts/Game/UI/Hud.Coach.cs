using System.Linq;
using Crosswind.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Crosswind.Game
{
    /// <summary>
    /// Learning the game after the first-run tutorial. Two things:
    /// the guided challenge shift, where Priya talks the player through a challenge with the same spotlight and hand as
    /// the tutorial (the first challenge ever played, and whenever SHOW ME HOW or ACCOUNT > Guided challenge shift asks):
    /// the clock holds while she explains, so the lesson costs no time; and HOW TO PLAY, five cards on how the airport
    /// works, opened from ACCOUNT.
    /// </summary>
    public sealed partial class Hud
    {
        enum GC { Off, Intro, Arrive, Send, Board, Last, Clock }
        GC _gc = GC.Off, _gcShown = GC.Off;
        bool _gcHeld;

        /// <summary>The next challenge started is a guided one (asked for by the player).</summary>
        public static bool GuestCoachWanted;
        /// <summary>A guided challenge has been played or skipped on this device: the next ones start at once.</summary>
        static bool GuestCoached { get { return PlayerPrefs.GetInt("cw_guest_coached", 0) == 1; } set { PlayerPrefs.SetInt("cw_guest_coached", value ? 1 : 0); PlayerPrefs.Save(); } }

        void BeginGuestCoach()
        {
            _gc = GC.Intro; _gcShown = GC.Off; _dispatchedFirst = false;
            _guestStartIn = -1;       // the aircraft come when Priya has said hello
            Telemetry.Feature("guest_coach", "start");
        }

        void EndGuestCoach(bool finished)
        {
            _gc = GC.Off; GuestCoached = true; GuestCoachWanted = false;
            HoldForCoach(false);
            _tutLayer.gameObject.SetActive(false);
            // Skipped before the aircraft were called: they come now.
            if (_sim.Shift != null && _sim.Shift.stage == Sim.ShiftOffered) _guestStartIn = 0.4f;
            Telemetry.Feature("guest_coach", finished ? "done" : "skipped");
        }

        /// <summary>The challenge's clock (and everything else) stands still while Priya is explaining.</summary>
        void HoldForCoach(bool hold) { if (hold != _gcHeld) { _gcHeld = hold; Time.timeScale = hold ? 0 : 1; } }

        void CoachNext()
        {
            switch (_gc)
            {
                case GC.Intro:
                    _gc = GC.Arrive;
                    if (_sim.Shift != null && _sim.Shift.stage == Sim.ShiftOffered) _sim.StartShift();
                    break;
                case GC.Board: _gc = GC.Last; break;
                case GC.Last: _gc = GC.Clock; break;
                case GC.Clock: Sfx.Play("confirm", 0.7f); EndGuestCoach(true); break;
            }
        }

        void UpdateGuestCoach()
        {
            // The shift ended under her (every aircraft away while a card was up), or the challenge was left.
            if (!GameRoot.Guesting || _guestEnd != null) { EndGuestCoach(false); return; }
            if (OtherModal()) { _tutLayer.gameObject.SetActive(false); return; }
            var d = _sim.GuestScenario; var sh = _sim.Shift;
            int n = d != null ? d.Wave.Length : 6;

            var waiting = _serviceButtons.FirstOrDefault(b => b.Rt.gameObject.activeSelf);
            if (_gc == GC.Arrive && waiting != null) _gc = GC.Send;
            if (_gc == GC.Send && _dispatchedFirst) _gc = GC.Board;
            if (_gc == GC.Send && waiting == null && _gcShown == GC.Send) _gc = GC.Arrive;      // it was sent some other way and nothing else waits yet
            if (_gc != _gcShown) { _gcShown = _gc; Sfx.Play("open", 0.35f); }

            _tutLayer.gameObject.SetActive(true);
            _tutLayer.SetAsLastSibling();
            if (_tutCard != null) { Destroy(_tutCard.gameObject); _tutCard = null; }
            _coach.gameObject.SetActive(true);
            HoldForCoach(_gc != GC.Arrive);

            RectTransform target = null; Vector2? point = null; Vector2 size = Vector2.zero;
            string say, nextLabel = "NEXT"; bool block = true, next = true, hand = false; float dim = Dim.a; int dot;
            const string Y = "<color=#FFD15C>", E = "</color>";
            switch (_gc)
            {
                case GC.Intro:
                    say = "This is a challenge shift: " + Y + n + " aircraft" + E + ", " + Y + Clock(d != null ? d.Seconds : 90) + E + " on the clock, and the same airport for everyone who plays it. Get them all away on time. I'll talk you through this one, and the clock waits while I do.";
                    dot = 0;
                    break;
                case GC.Arrive:
                {
                    var plane = AirportView.Instance != null ? AirportView.Instance.Planes.FirstOrDefault() : null;
                    if (plane != null) { var c = ToCanvas(plane.Head); if (c.z > 0) { point = new Vector2(c.x, c.y); size = new Vector2(260, 200); } }
                    say = "Here comes the first one. When it parks at a stand, its crews can get to work.";
                    block = false; next = false; dim = 0.35f; dot = 1;
                    break;
                }
                case GC.Send:
                {
                    target = waiting != null ? waiting.Rt : null;
                    // If the player looked away while it flew in, bring it back: the hole must be on screen to be tapped.
                    var parked = waiting != null && AirportView.Instance != null ? AirportView.Instance.Planes.FirstOrDefault(x => x.Flight.id == waiting.Flight) : null;
                    if (parked != null && CameraRig.Instance != null && Camera.main != null)
                    {
                        var v = Camera.main.WorldToViewportPoint(parked.Head);
                        if (v.z <= 0 || v.x < 0.2f || v.x > 0.85f || v.y < 0.15f || v.y > 0.8f)
                        {
                            CameraRig.Instance.Focus = new Vector3(parked.Head.x, 0, parked.Head.z);
                            CameraRig.Instance.Distance = Mathf.Min(CameraRig.Instance.Distance, 230f);
                        }
                    }
                    say = "Parked. It can't leave until its crews have been. Tap " + Y + (waiting != null ? waiting.Label.text : "the bubble") + E + " to send that crew out to it.";
                    next = false; hand = true; dot = 1;
                    break;
                }
                case GC.Board:
                    target = _board.gameObject.activeSelf ? _board : null;
                    say = "On its way. Every aircraft is also a row up here, the most urgent first. The coloured button is the " + Y + "next job" + E + " it needs: tap it and the crew goes. Crew busy? Tap anyway and it is queued. The time is what it has left to leave on time.";
                    block = false; dot = 2;
                    break;
                case GC.Last:
                {
                    bool spray = d != null && d.Levels.ContainsKey("deice");
                    say = "When its crews are done it boards, then it needs " + (spray ? "the " + Y + "de-ice spray" + E + " and then " : "") + "the " + Y + "tug" + E + " to push it back. Keep tapping each job as it comes up." + (d != null ? "\n\nToday: " + d.Twist : "");
                    block = false; dot = 3;
                    break;
                }
                default: // Clock
                    target = _shift != null && _shift.gameObject.activeSelf ? _shift : null;
                    say = "A pip fills here for every aircraft that gets away, and this clock runs down. On time scores " + Y + Sim.GuestOnTimePoints.ToString("N0") + E + " each, late only " + Y + Sim.GuestLatePoints + E + ". Ready?";
                    block = false; nextLabel = "GO"; dot = 4;
                    break;
            }
            Spotlight(target, point, size, say, block, next, hand, dim, dot, nextLabel);
        }

        // ------------------------------------------------------------------ HOW TO PLAY

        sealed class HowPage { public string Title, Body; public string[] Icons; public Color[] Tints; }

        static HowPage[] HowPages()
        {
            var svc = new[] { Service.Fuel, Service.Baggage, Service.Catering, Service.Cleaning, Service.Deice, Service.Pushback };
            return new[]
            {
                new HowPage { Title = "FLIGHTS COME TO YOU", Icons = new[] { "ic:arrival", "ic:stands" }, Tints = new[] { TintAir, TintPlain },
                    Body = "Every airline you sign in AIRLINES flies in on its own timetable. An aircraft lands, taxis to a free stand and parks.\n\nNo free stand and it has to wait: that is the first reason to build a second one." },
                new HowPage { Title = "SEND THE CREWS", Icons = svc.Select(x => "art:" + ServiceIcon(x)).ToArray(), Tints = svc.Select(ServiceColor).ToArray(),
                    Body = "A parked aircraft shows a bubble for each job it needs: fuel, bags, food, a clean. Tap a bubble and that crew drives out to it.\n\nThe same jobs are the coloured buttons on the FLIGHTS board, top right. Crew busy? Tap anyway and your dispatcher queues it." },
                new HowPage { Title = "AWAY ON TIME", Icons = new[] { "ic:clock", "ic:money" }, Tints = new[] { TintGold, TintGreen },
                    Body = "Each flight has a clock, on its bubble and on its row of the board. Away before it runs out and the airline pays the full fare and thinks better of you. Late pays less and costs reputation.\n\nAfter boarding the tug pushes it back. In snow it is sprayed first." },
                new HowPage { Title = "GROW THE AIRPORT", Icons = new[] { "ic:hammer", "ic:manager", "ic:flask", "ic:couch" }, Tints = new[] { TintAir, TintSocial, TintLab, TintTerm },
                    Body = "BUILD adds stands, crews, a better runway and a bigger terminal. STAFF hires managers who send the crews for you, even while you're away. RESEARCH makes it all a little quicker.\n\nTERMINAL takes you inside, to look after the passengers." },
                new HowPage { Title = "GOALS AND CHALLENGES", Icons = new[] { "ic:target", "ic:trophy" }, Tints = new[] { TintGreen, TintGold },
                    Body = "The goal card under your money always says what to do next, and pays when you claim it.\n\nThe weekly challenge shift is ninety seconds at an airport that is the same for everyone. Play it for a score, then dare a friend to beat it." },
            };
        }

        /// <summary>The HOW TO PLAY cards, one page at a time, with Priya beside them.</summary>
        void ShowHowTo(int page)
        {
            var pages = HowPages();
            page = Mathf.Clamp(page, 0, pages.Length - 1);
            if (_confirm != null) Destroy(_confirm.gameObject);
            if (page == 0) { Sfx.Play("open", 0.5f); Telemetry.Feature("how_to_play", "open"); }
            _confirm = Ui.Img("Confirm", _root, new Color(0.02f, 0.04f, 0.08f, 0.8f)).rectTransform;
            _confirm.Fill(); _confirm.GetComponent<Image>().raycastTarget = true;
            const float W = 1180, H = 660, Left = 400;
            var box = Ui.ArtImg("Box", _confirm, "panel", Color.white).rectTransform;
            box.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(W, H));
            Ui.Img("Back", box, new Color(0.06f, 0.09f, 0.14f, 0.98f), true).rectTransform.Fill(10);

            // Priya, on her side of the card.
            var rays = Ui.ArtImg("Rays", box, "rays", new Color(1f, 0.82f, 0.3f, 0.14f), 0).rectTransform;
            rays.Place(new Vector2(0, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(210, 40), new Vector2(480, 480));
            rays.gameObject.AddComponent<Spin>().Speed = 10;
            var face = FaceTile(box, Mentor, "P", Palette.Hex(0x3F78C2), new Vector2(0, 0.5f), new Vector2(210, 40), 260);
            face.gameObject.AddComponent<Bob>();
            var tag = Ui.ArtImg("Tag", box, "plate", Color.white).rectTransform;
            tag.Place(new Vector2(0, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(210, -130), new Vector2(300, 60));
            Ui.Label("T", tag, "PRIYA NAND", 26, Color.white).rectTransform.Fill();
            Ui.Label("R", box, "CONTROL TOWER", 20, Ui.Gold).rectTransform.Place(new Vector2(0, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(210, -176), new Vector2(300, 28));

            var p = pages[page];
            Ui.Label("Kicker", box, "HOW TO PLAY  ·  " + (page + 1) + " OF " + pages.Length, 22, new Color(0.45f, 0.8f, 1f), TextAnchor.UpperLeft)
                .rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(Left, -42), new Vector2(W - Left - 140, 28));
            var head = Ui.Label("H", box, p.Title, 58, Ui.Gold, TextAnchor.UpperLeft);
            head.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(Left, -70), new Vector2(W - Left - 40, 70));
            head.resizeTextForBestFit = true; head.resizeTextMinSize = 36; head.resizeTextMaxSize = 58; head.horizontalOverflow = HorizontalWrapMode.Overflow;
            Outline(head);
            // What the page is about, as a row of the game's own icons.
            for (int i = 0; i < p.Icons.Length; i++)
            {
                var tile = Ui.ArtImg("Tile", box, "button", p.Tints[i], 44).rectTransform;
                tile.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(Left + i * 92, -152), new Vector2(80, 80));
                string name = p.Icons[i].Substring(p.Icons[i].IndexOf(':') + 1);
                var pic = Ui.Img("Icon", tile, Color.white); pic.sprite = p.Icons[i].StartsWith("art:") ? Ui.Art(name) : Ui.Ic(name); pic.preserveAspect = true;
                pic.rectTransform.Fill(14);
            }
            var body = Ui.Label("B", box, p.Body, 30, Color.white, TextAnchor.UpperLeft, false);
            body.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(Left, -252), new Vector2(W - Left - 48, 270));
            body.lineSpacing = 1.06f; body.resizeTextForBestFit = true; body.resizeTextMinSize = 22; body.resizeTextMaxSize = 30; body.verticalOverflow = VerticalWrapMode.Truncate;

            System.Action close = () => { if (_confirm != null) Destroy(_confirm.gameObject); _confirm = null; Sfx.Play("close", 0.5f); };
            var x = Ui.Button("Close", box, "X", new Color(0, 0, 0, 0), close, 44);
            ((RectTransform)x.transform).Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(-10, -8), new Vector2(90, 80));
            for (int i = 0; i < pages.Length; i++)
            {
                var dotImg = Ui.Img("Dot", box, i == page ? Ui.Gold : i < page ? new Color(1, 0.82f, 0.35f, 0.5f) : new Color(1, 1, 1, 0.18f)); dotImg.sprite = Ui.Circle;
                dotImg.rectTransform.Place(new Vector2(0, 0), new Vector2(0, 0.5f), new Vector2(Left + i * 30, 84), new Vector2(16, 16));
            }
            bool last = page == pages.Length - 1;
            var go = Ui.Button("Next", box, last ? "GOT IT" : "NEXT", last ? Ui.Gold : Ui.Green, () =>
            {
                if (last) { Telemetry.Feature("how_to_play", "finished"); close(); }
                else { Sfx.Play("click", 0.5f); ShowHowTo(page + 1); }
            }, 40);
            ((RectTransform)go.transform).Place(new Vector2(1, 0), new Vector2(1, 0), new Vector2(-40, 36), new Vector2(300, 96));
            if (last) go.GetComponentInChildren<Text>().color = Ui.Ink;
            if (page > 0)
            {
                var back = Ui.Button("Back", box, "BACK", Ui.Off, () => { Sfx.Play("click", 0.5f); ShowHowTo(page - 1); }, 36);
                ((RectTransform)back.transform).Place(new Vector2(1, 0), new Vector2(1, 0), new Vector2(-356, 36), new Vector2(220, 96));
            }
        }
    }
}
