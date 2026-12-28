using System.IO;
using Crosswind.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Crosswind.Game
{
    /// <summary>
    /// The challenge shift (rules in Core/Sim.Guest): ninety seconds at a fixed airport that is the same for everyone,
    /// played for a score. At the player's own airport a button at the foot of the airfield offers the week's
    /// challenge with their best; PLAY swaps the challenge's airport in (GameRoot.BeginGuest). There the rail and
    /// the money are gone: a header names the challenge, the shift panel carries the clock, and when it ends one card
    /// gives the score beside the best, the one thing that cost the most, and RETRY (one tap, straight back in),
    /// CHALLENGE A FRIEND (a portrait picture of the result with a line and a link, through the share sheet) and DONE.
    /// A link to a challenge (GameRoot.OnLink) opens it directly, tutorial or not.
    /// </summary>
    public sealed partial class Hud
    {
        /// <summary>Where a shared challenge sends people (the page opens the game on that shift, or the store).</summary>
        public const string GuestWeb = "https://crosswind-friends.mrnickrushing.workers.dev/shift/";
        public static readonly Color GuestTint = new Color(0.36f, 0.78f, 1f);

        RectTransform _guestPill, _guestCard, _guestHead, _guestEnd;
        Text _guestPillSub, _guestHeadBest;
        float _guestStartIn = -1;
        bool _guestNoted;

        void BuildGuest()
        {
            if (GameRoot.Guesting) { BuildGuestHead(); return; }
            _guestPill = GuestPill("Challenge", 16, "CHALLENGE SHIFT", GuestTint, () => ShowGuestOffer(_sim.GuestThisWeek), out _guestPillSub);
            _dayPill = GuestPill("Dispatch", 16, "TODAY'S DISPATCH", Ui.Gold, () => ShowGuestOffer(_sim.DispatchToday), out _dayPillSub);
        }

        RectTransform _dayPill; Text _dayPillSub;

        RectTransform GuestPill(string name, float y, string caption, Color tint, System.Action tap, out Text sub)
        {
            var b = Ui.Button(name, _safe, null, Ui.Card, tap, 20);
            var pill = (RectTransform)b.transform;
            pill.Place(new Vector2(0, 0), new Vector2(0, 0), new Vector2(152, y), new Vector2(380, 92));
            var bar = Ui.Img("Bar", pill, tint, true).rectTransform;
            bar.anchorMin = new Vector2(0, 0); bar.anchorMax = new Vector2(0, 1); bar.pivot = new Vector2(0, 0.5f); bar.offsetMin = new Vector2(8, 12); bar.offsetMax = new Vector2(14, -12);
            var ic = Ui.Img("Icon", pill, tint); ic.sprite = Ui.Ic("clock"); ic.preserveAspect = true; ic.raycastTarget = false;
            ic.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(26, 0), new Vector2(46, 46));
            var cap = Ui.Label("Cap", pill, caption, 30, Color.white, TextAnchor.UpperLeft);
            cap.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(86, -10), new Vector2(284, 38)); cap.raycastTarget = false;
            sub = Ui.Label("Sub", pill, "", 22, tint, TextAnchor.LowerLeft, false);
            sub.rectTransform.Place(new Vector2(0, 0), new Vector2(0, 0), new Vector2(86, 12), new Vector2(284, 30)); sub.raycastTarget = false;
            sub.resizeTextForBestFit = true; sub.resizeTextMinSize = 14; sub.resizeTextMaxSize = 22;
            pill.gameObject.SetActive(false);
            return pill;
        }

        /// <summary>At the challenge's airport: its name and the best to beat where the money would be, and the way out.</summary>
        void BuildGuestHead()
        {
            foreach (var n in new[] { "Rail", "Status" }) { var t = _safe.Find(n); if (t != null) t.gameObject.SetActive(false); }
            var cam = _safe.Find("Clock/Photo"); if (cam != null) cam.gameObject.SetActive(false);
            var d = _sim.GuestScenario;
            _guestHead = Ui.ArtImg("GuestHead", _safe, "panel", Color.white).rectTransform;
            _guestHead.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(152, -12), new Vector2(660, 132));
            _guestHead.GetComponent<Image>().raycastTarget = true;
            var bar = Ui.Img("Bar", _guestHead, GuestTint, true).rectTransform;
            bar.anchorMin = new Vector2(0, 0); bar.anchorMax = new Vector2(0, 1); bar.pivot = new Vector2(0, 0.5f); bar.offsetMin = new Vector2(8, 14); bar.offsetMax = new Vector2(14, -14);
            Ui.Label("Cap", _guestHead, "CHALLENGE SHIFT  ·  THE SAME FOR EVERYONE", 20, GuestTint, TextAnchor.UpperLeft).rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(26, -12), new Vector2(460, 26));
            var name = Ui.Label("Name", _guestHead, d != null ? d.Name : "", 54, Color.white, TextAnchor.MiddleLeft);
            name.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(26, 6), new Vector2(430, 52));
            name.resizeTextForBestFit = true; name.resizeTextMinSize = 28; name.resizeTextMaxSize = 46;
            _guestHeadBest = Ui.Label("Best", _guestHead, "", 24, Ui.Dim, TextAnchor.LowerLeft, false);
            _guestHeadBest.rectTransform.Place(new Vector2(0, 0), new Vector2(0, 0), new Vector2(26, 12), new Vector2(430, 30));
            var leave = Ui.Button("Leave", _guestHead, "LEAVE", new Color(1, 1, 1, 0.1f), LeaveGuest, 28);
            ((RectTransform)leave.transform).Place(new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-14, 0), new Vector2(170, 84));
            // The aircraft come as soon as the airfield has been seen (RETRY skips even that).
            // The first challenge ever played, or one asked for with SHOW ME HOW, is talked through (Hud.Coach).
            bool coach = !GuestQuick && (GuestCoachWanted || !GuestCoached);
            _guestStartIn = GuestQuick ? 0.6f : 2.6f; GuestQuick = false;
            if (coach) BeginGuestCoach();
            else if (d != null) { Toast(d.Twist); _toastT = 6f; }
        }

        /// <summary>RETRY: the next challenge airport starts its clock almost at once.</summary>
        static bool GuestQuick;

        void LeaveGuest()
        {
            Sfx.Play("close", 0.6f);
            if (_sim.ShiftOn) Telemetry.Feature("guest_shift", "left_" + _sim.State.guest);
            GameRoot.Instance.EndGuest();
        }

        void UpdateGuest()
        {
            if (!GameRoot.Guesting)
            {
                if (_guestPill == null) return;
                bool show = TutStep == Tut.Done && _tab < 0 && !PhotoMode && !CameraRig.Inside && _placing == null && !_sim.ShiftOn && _guestCard == null && _opp != null && !_opp.gameObject.activeSelf && !OtherModal();
                // One at a time: today's dispatch until it is flown, then the week's challenge.
                show &= Past(Tut.Done, "first_contract");
                bool dayUp = show && !_sim.DispatchDone; show &= !dayUp;
                if (_guestPill.gameObject.activeSelf != show) _guestPill.gameObject.SetActive(show);
                if (_dayPill.gameObject.activeSelf != dayUp) _dayPill.gameObject.SetActive(dayUp);
                if (!show && !dayUp) return;
                int today = _sim.DispatchBest;
                _dayPillSub.text = _sim.DispatchDone ? "DONE  ·  BEST " + today.ToString("N0") : "+" + Sim.DispatchGems + " GEMS  ·  90 SECONDS";
                string id = _sim.GuestThisWeek; int best = _sim.GuestBest(id);
                _guestPillSub.text = Sim.Guests[id].Name + (best > 0 ? "  ·  BEST " + best.ToString("N0") : "  ·  90 SECONDS");
                return;
            }
            if (_guestHeadBest == null) return;      // the home HUD's last frame after the challenge's airport was swapped in
            string gid = _sim.State.guest; int was = GameRoot.Home.GuestBest(gid);
            _guestHeadBest.text = was > 0 ? "YOUR BEST  <color=#FFFFFF>" + was.ToString("N0") + "</color>" : "FIRST TRY: SET A SCORE";
            if (_guestStartIn >= 0 && (_guestStartIn -= Time.unscaledDeltaTime) < 0 && _sim.Shift != null && _sim.Shift.stage == Sim.ShiftOffered) _sim.StartShift();
            var r = _sim.GuestOutcome();
            if (r != null && _guestEnd == null) ShowGuestEnd(r);
        }

        // ------------------------------------------------------------------ the offer, at the player's own airport

        /// <summary>A challenge link was opened: its briefing, as soon as the screen is clear (false: not yet). A link
        /// opened during a challenge or the first-run tutorial waits for it to end.</summary>
        public bool OfferGuestFromLink(string id, int target)
        {
            if (GameRoot.Guesting || TutStep != Tut.Done || OtherModal() || _guestCard != null || PhotoMode || _placing != null) return false;     // waits until the player is done there
            if (_tab >= 0) OpenTab(-1);
            Telemetry.Feature("guest_shift", "link_" + id);
            ShowGuestOffer(id, target, true);
            return true;
        }

        void ShowGuestOffer(string id, int target = 0, bool link = false)
        {
            var d = Sim.GuestById(id);
            if (_guestCard != null || d == null) return;
            int best = _sim.GuestBest(id); bool day = Sim.IsDispatch(id);
            Sfx.Play("open", 0.6f);
            if (!link) Telemetry.Feature("guest_shift", "offer_" + id);
            _guestCard = Ui.Img("GuestOffer", _root, new Color(0.02f, 0.04f, 0.08f, 0.8f)).rectTransform;
            _guestCard.Fill(); _guestCard.GetComponent<Image>().raycastTarget = true;
            var p = Ui.ArtImg("Panel", _guestCard, "panel", Color.white).rectTransform;
            p.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(980, 560));
            var rule = Ui.Img("Rule", p, GuestTint, true).rectTransform; rule.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(48, -44), new Vector2(8, 96));
            Ui.Label("Cap", p, link ? "A FRIEND SENT YOU THIS CHALLENGE SHIFT" : day ? (_sim.DispatchDone ? "THE SAME FOR EVERYONE TODAY  ·  BEAT YOUR BEST" : "THE SAME FOR EVERYONE TODAY  ·  +" + Sim.DispatchGems + " GEMS FOR FINISHING") : "THIS WEEK'S CHALLENGE SHIFT", 24, GuestTint, TextAnchor.UpperLeft).rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(74, -40), new Vector2(600, 30));
            var name = Ui.Label("Name", p, d.Name, 76, Color.white, TextAnchor.UpperLeft);
            name.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(72, -66), new Vector2(840, 84));
            var twist = Ui.Label("Twist", p, d.Twist, 32, new Color(1, 1, 1, 0.86f), TextAnchor.UpperLeft, false);
            twist.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(48, -176), new Vector2(884, 96)); twist.lineSpacing = 1.05f;
            // Three facts in a row: how long, how many, and that nobody has an easier one.
            // A friend's score, when the link carried one and it is still ahead of the player's own, is the one to beat.
            bool chase = target > best;
            string[] big = { Clock(d.Seconds), d.Wave.Length.ToString(), chase ? target.ToString("N0") : best > 0 ? best.ToString("N0") : "--" };
            string[] small = { "ON THE CLOCK", "AIRCRAFT", chase ? "SCORE TO BEAT" : best > 0 ? "YOUR BEST" : "NO SCORE YET" };
            for (int i = 0; i < 3; i++)
            {
                var w = Ui.ArtImg("Fact", p, "well", Color.white, 44, 3f).rectTransform;
                w.Place(new Vector2(0, 0), new Vector2(0, 0), new Vector2(48 + i * 300, 150), new Vector2(284, 124));
                Ui.Label("Big", w, big[i], 56, i == 2 && (best > 0 || chase) ? Ui.Gold : Color.white).rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -10), new Vector2(260, 64));
                Ui.Label("Small", w, small[i], 20, Ui.Dim).rectTransform.Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 14), new Vector2(260, 26));
            }
            var play = Ui.Button("Play", p, link ? "READY" : "PLAY", Ui.Green, () => { Sfx.Play("confirm"); Telemetry.Feature("guest_shift", "start_" + id); GuestCoachWanted = false; GameRoot.Instance.BeginGuest(id); }, 44);
            ((RectTransform)play.transform).Place(new Vector2(1, 0), new Vector2(1, 0), new Vector2(-48, 36), new Vector2(340, 96));
            // The same shift with Priya talking it through (the clock waits while she does).
            var how = Ui.Button("How", p, "SHOW ME HOW", Ui.Blue, () => { Sfx.Play("confirm"); Telemetry.Feature("guest_shift", "coached_" + id); GuestCoachWanted = true; GameRoot.Instance.BeginGuest(id); }, 30);
            ((RectTransform)how.transform).Place(new Vector2(1, 0), new Vector2(1, 0), new Vector2(-400, 36), new Vector2(280, 96));
            var ht = how.GetComponentInChildren<Text>(); ht.resizeTextForBestFit = true; ht.resizeTextMinSize = 18; ht.resizeTextMaxSize = 30;
            var no = Ui.Button("No", p, "NOT NOW", new Color(1, 1, 1, 0.1f), CloseGuestOffer, 30);
            ((RectTransform)no.transform).Place(new Vector2(0, 0), new Vector2(0, 0), new Vector2(48, 36), new Vector2(240, 96));
            var note = Ui.Label("Note", p, "Your airport waits exactly as it is.", 22, Ui.Dim, TextAnchor.UpperRight, false);
            note.rectTransform.Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(-48, -40), new Vector2(240, 60));
            note.resizeTextForBestFit = true; note.resizeTextMinSize = 16; note.resizeTextMaxSize = 22;
        }

        void CloseGuestOffer() { if (_guestCard != null) { Destroy(_guestCard.gameObject); _guestCard = null; Sfx.Play("close", 0.5f); } }

        // ------------------------------------------------------------------ how it went

        void ShowGuestEnd(GuestResult r)
        {
            var d = Sim.GuestById(r.Id);
            int before = GameRoot.Home.GuestBest(r.Id);
            bool best = false, day = Sim.IsDispatch(r.Id), paid = day && r.Score > 0 && GameRoot.Home.DispatchPays(r.Id);
            if (!_guestNoted && paid) Toast("Today's dispatch: +" + Sim.DispatchGems + " gems");
            if (!_guestNoted) { _guestNoted = true; best = GameRoot.Home.NoteGuest(r.Id, r.Score); GameRoot.Instance.Save(true); Telemetry.Feature("guest_shift", "done_" + r.Id + "_" + r.OnTime + "of" + r.Of); }
            bool all = r.OnTime >= r.Of;
            _guestEnd = Ui.Img("GuestEnd", _root, new Color(0.02f, 0.04f, 0.08f, 0.78f)).rectTransform;
            _guestEnd.Fill(); _guestEnd.GetComponent<Image>().raycastTarget = true;
            var p = Ui.ArtImg("Panel", _guestEnd, "panel", Color.white).rectTransform;
            p.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1060, 640));
            var tint = all ? Ui.Green : GuestTint;
            var rule = Ui.Img("Rule", p, tint, true).rectTransform; rule.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(48, -40), new Vector2(8, 60));
            Ui.Label("Cap", p, d.Name + "  ·  CHALLENGE SHIFT", 24, tint, TextAnchor.UpperLeft).rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(74, -38), new Vector2(700, 30));
            Ui.Label("Head", p, all ? "ALL " + r.Of + " AWAY ON TIME" : r.OnTime + " OF " + r.Of + " AWAY ON TIME", 40, Color.white, TextAnchor.UpperLeft).rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(74, -64), new Vector2(760, 46));

            // The score, with the best beside it: the number to beat is always in view.
            var score = Ui.Label("Score", p, r.Score.ToString("N0"), 150, best ? Ui.Gold : Color.white, TextAnchor.MiddleLeft);
            score.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(44, -122), new Vector2(520, 160));
            score.resizeTextForBestFit = true; score.resizeTextMinSize = 60; score.resizeTextMaxSize = 150;
            var well = Ui.ArtImg("Best", p, "well", Color.white, 44, 3f).rectTransform;
            well.Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(-48, -136), new Vector2(400, 132));
            Ui.Label("Cap", well, best ? (before > 0 ? "NEW BEST" : "FIRST SCORE") : before > 0 ? "YOUR BEST" : "NO SCORE YET", 22, best ? Ui.Gold : Ui.Dim).rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -14), new Vector2(360, 28));
            string beside = best ? (before > 0 ? "was " + before.ToString("N0") + "   <color=#7CE08A>+" + (r.Score - before).ToString("N0") + "</color>" : "that is the one to beat") : (before > 0 ? before.ToString("N0") : "get one away on time") + (before > r.Score ? "   <color=#FF8070>" + (r.Score - before).ToString("N0") + "</color>" : "");
            var bv = Ui.Label("Val", well, beside, best ? 34 : 50, Color.white);
            bv.rectTransform.Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 16), new Vector2(372, 64));
            bv.resizeTextForBestFit = true; bv.resizeTextMinSize = 20; bv.resizeTextMaxSize = best ? 34 : 50;
            // A pip for each aircraft: gone on time, gone late, still here.
            for (int i = 0; i < r.Of; i++)
            {
                var pip = Ui.Img("Pip", p, i < r.OnTime ? Ui.Green : i < r.Away ? Ui.Gold : new Color(1, 1, 1, 0.16f), true);
                pip.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(52 + i * 58, -296), new Vector2(50, 40));
                var plane = Ui.Img("P", pip.transform, Ui.Ink); plane.sprite = Ui.Ic("plane"); plane.preserveAspect = true; plane.rectTransform.Fill(5);
            }
            // The one thing to do differently.
            var why = Ui.ArtImg("Why", p, "well", Color.white, 44, 3f).rectTransform;
            why.Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 156), new Vector2(964, 124));
            var wi = Ui.Img("Icon", why, Ui.Gold); wi.sprite = Ui.Ic("clock"); wi.preserveAspect = true; wi.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(24, 0), new Vector2(52, 52));
            Ui.Label("Cap", why, "NEXT TIME", 20, Ui.Gold, TextAnchor.UpperLeft).rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(96, -14), new Vector2(400, 24));
            var wt = Ui.Label("Text", why, r.Why, 30, Color.white, TextAnchor.UpperLeft, false);
            wt.rectTransform.Fill(); wt.rectTransform.offsetMin = new Vector2(96, 12); wt.rectTransform.offsetMax = new Vector2(-24, -40);
            wt.resizeTextForBestFit = true; wt.resizeTextMinSize = 20; wt.resizeTextMaxSize = 30;

            var retry = Ui.Button("Retry", p, "RETRY", Ui.Green, () => { Sfx.Play("confirm"); Telemetry.Feature("guest_shift", "retry_" + r.Id); GuestQuick = true; GameRoot.Instance.BeginGuest(r.Id); }, 44);
            ((RectTransform)retry.transform).Place(new Vector2(0, 0), new Vector2(0, 0), new Vector2(48, 36), new Vector2(420, 96));
            var share = Ui.Button("Share", p, "CHALLENGE A FRIEND", Ui.Blue, () => ShareGuest(r), 32);
            ((RectTransform)share.transform).Place(new Vector2(0, 0), new Vector2(0, 0), new Vector2(484, 36), new Vector2(350, 96));
            var st = share.GetComponentInChildren<Text>(); st.resizeTextForBestFit = true; st.resizeTextMinSize = 18; st.resizeTextMaxSize = 32;
            // The share carries a link a friend opens in a browser: it is offered only once that page has answered
            // this session (GuestLinkLive), so nobody is sent to a page that isn't there.
            share.gameObject.SetActive(GuestLinkLive == 1 && !day);      // the web page knows the three weekly shifts, not a day's
            if (GuestLinkLive == 0 && !day) StartCoroutine(CheckGuestLink(r.Id, () => { if (share != null) share.gameObject.SetActive(GuestLinkLive == 1); }));
            var done = Ui.Button("Done", p, "DONE", new Color(1, 1, 1, 0.1f), LeaveGuest, 30);
            ((RectTransform)done.transform).Place(new Vector2(1, 0), new Vector2(1, 0), new Vector2(-48, 36), new Vector2(162, 96));
            Sfx.Play(best || all ? "claim" : "chime", 0.7f);
        }

        // ------------------------------------------------------------------ the picture that is shared

        /// <summary>Whether the challenge's web page answers: 0 not asked yet, 1 yes, -1 no (asked again next launch).</summary>
        public static int GuestLinkLive;

        System.Collections.IEnumerator CheckGuestLink(string id, System.Action done)
        {
            using (var req = UnityEngine.Networking.UnityWebRequest.Get(GuestWeb + id))
            {
                req.timeout = 6;
                yield return req.SendWebRequest();
                GuestLinkLive = req.result == UnityEngine.Networking.UnityWebRequest.Result.Success && req.responseCode == 200 ? 1 : -1;
            }
            done();
        }

        void ShareGuest(GuestResult r)
        {
            string file = null;
            try { file = GuestPicture(r); }
            catch (System.Exception e) { Debug.LogWarning("Challenge picture not made: " + e.Message); }
            if (file == null) { Toast("Couldn't make the picture. Try again."); return; }
            Telemetry.Feature("guest_shift", "share_" + r.Id);
            ShareFile(file, Sim.GuestBrag(r) + " " + GuestWeb + r.Id + "?s=" + System.Math.Max(0, System.Math.Min(99999, r.Score)));
        }

        /// <summary>
        /// A portrait card (1080 x 1350): the challenge's airfield across the top, the result under it. Laid out on a canvas
        /// of its own and drawn once by a camera of its own, far from the airport, into a file in Photos.
        /// </summary>
        string GuestPicture(GuestResult r)
        {
            const int W = 1080, H = 1350, ShotH = 620;
            var d = Sim.GuestById(r.Id);
            var shot = ShootAirfield(W, ShotH);
            var camGo = new GameObject("Card camera");
            camGo.transform.position = new Vector3(0, -6000, 0);
            var cam = camGo.AddComponent<Camera>();
            cam.enabled = false; cam.orthographic = true; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.05f, 0.07f, 0.11f); cam.nearClipPlane = 0.1f; cam.farClipPlane = 20;
            var rt = RenderTexture.GetTemporary(W, H, 24);
            cam.targetTexture = rt;
            var go = new GameObject("Card", typeof(RectTransform));
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = cam; canvas.planeDistance = 5;
            var root = (RectTransform)go.transform;
            Texture2D tex = null;
            try
            {
                var pic = new GameObject("Shot", typeof(RectTransform)).AddComponent<RawImage>();
                pic.transform.SetParent(root, false); pic.texture = shot;
                pic.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), Vector2.zero, new Vector2(W, ShotH));
                var fade = Ui.Img("Fade", root, new Color(0.05f, 0.07f, 0.11f, 0.55f)).rectTransform; fade.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -ShotH + 120), new Vector2(W, 120));
                Ui.Label("Game", root, "CROSSWIND", 44, Color.white, TextAnchor.MiddleLeft).rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(56, -ShotH + 96), new Vector2(500, 60));
                Ui.Label("Kind", root, "CHALLENGE SHIFT", 28, GuestTint, TextAnchor.MiddleRight).rectTransform.Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(-56, -ShotH + 90), new Vector2(460, 44));
                var bar = Ui.Img("Bar", root, GuestTint).rectTransform; bar.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(56, -ShotH - 56), new Vector2(10, 120));
                Ui.Label("Name", root, d.Name, 104, Color.white, TextAnchor.MiddleLeft).rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(90, -ShotH - 52), new Vector2(930, 128));
                var big = Ui.Label("Big", root, r.OnTime + "<size=110><color=#FFFFFF99> / " + r.Of + "</color></size>", 250, r.OnTime >= r.Of ? Ui.Green : Color.white, TextAnchor.MiddleLeft);
                big.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(52, -ShotH - 196), new Vector2(620, 250));
                Ui.Label("BigCap", root, "FLIGHTS AWAY\nON TIME", 44, new Color(1, 1, 1, 0.8f), TextAnchor.MiddleLeft).rectTransform.Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(-56, -ShotH - 226), new Vector2(380, 120));
                Ui.Label("Score", root, "SCORE  " + r.Score.ToString("N0"), 40, Ui.Gold, TextAnchor.MiddleLeft).rectTransform.Place(new Vector2(1, 1), new Vector2(1, 1), new Vector2(-56, -ShotH - 356), new Vector2(380, 56));
                for (int i = 0; i < r.Of; i++)
                {
                    var pip = Ui.Img("Pip", root, i < r.OnTime ? Ui.Green : i < r.Away ? Ui.Gold : new Color(1, 1, 1, 0.16f), true);
                    pip.rectTransform.Place(new Vector2(0, 0), new Vector2(0, 0), new Vector2(56 + i * 92, 176), new Vector2(80, 60));
                    var plane = Ui.Img("P", pip.transform, Ui.Ink); plane.sprite = Ui.Ic("plane"); plane.preserveAspect = true; plane.rectTransform.Fill(8);
                }
                var foot = Ui.Img("Foot", root, GuestTint).rectTransform; foot.Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), Vector2.zero, new Vector2(W, 132));
                Ui.Label("Dare", root, "BEAT MY SHIFT", 76, Ui.Ink).rectTransform.Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 18), new Vector2(W - 80, 96));
                Canvas.ForceUpdateCanvases();
                cam.Render();
                var was = RenderTexture.active;
                RenderTexture.active = rt;
                tex = new Texture2D(W, H, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
                tex.Apply();
                RenderTexture.active = was;
                string dir = Path.Combine(Application.persistentDataPath, "Photos");
                Directory.CreateDirectory(dir);
                string file = Path.Combine(dir, "shift_" + r.Id + ".png");
                File.WriteAllBytes(file, tex.EncodeToPNG());
                return file;
            }
            finally
            {
                cam.targetTexture = null;
                RenderTexture.ReleaseTemporary(rt);
                Destroy(go); Destroy(camGo); Destroy(shot);
                if (tex != null) Destroy(tex);
            }
        }
    }
}
