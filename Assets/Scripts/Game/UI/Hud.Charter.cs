using Crosswind.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Crosswind.Game
{
    /// <summary>
    /// The first charter's three cards (rules in Core/Sim.FirstCharter): the offer when contracts open (SIGN AND PLAN
    /// goes straight to the planner with it picked up, because choosing its stand and hour is the point); the card
    /// when it has left, with its three marks and the decision that earned or lost each; and the airline's
    /// follow-up, a choice between a well-paid charter in the busiest part of the day and an easier one in the
    /// quietest. One card at a time, never over another card, and none during the first-run tutorial.
    /// </summary>
    public sealed partial class Hud
    {
        RectTransform _charter;
        int _charterShown = -1;         // the stage the open card is for
        bool _charterLater;             // LATER on the offer: not again this session (it stays at the top of the market)

        void UpdateCharter()
        {
            var s = _sim;
            int stage = s.FirstCharterStage;
            bool want = (stage == Sim.CharterOffered && !_charterLater && s.FirstCharter != null) || (stage == Sim.CharterDebriefing && s.Debrief != null) || (stage == Sim.CharterChoosing && s.CharterChoice.Count == 2);
            if (_charter != null && (!want || _charterShown != stage)) CloseCharter();
            if (!want || _charter != null) return;
            if (TutStep != Tut.Done || OtherModal() || PhotoMode || _placing != null) return;
            // The offer waits for a quiet moment on the airfield; the other two follow the flight wherever the player is.
            if (stage == Sim.CharterOffered && (_tab >= 0 || CameraRig.Inside || !Past(Tut.Done, "first_contract"))) return;
            _charterShown = stage;
            if (stage == Sim.CharterOffered) CharterOfferCard(s.FirstCharter);
            else if (stage == Sim.CharterDebriefing) CharterDebriefCard(s.Debrief);
            else CharterChoiceCard();
        }

        void CloseCharter() { if (_charter != null) { Destroy(_charter.gameObject); _charter = null; } _charterShown = -1; }

        RectTransform CharterBox(string title, Vector2 size)
        {
            _charter = Ui.Img("Confirm", _root, new Color(0, 0, 0, 0.72f)).rectTransform;      // "Confirm": the tutorial and the other cards step aside for it
            _charter.Fill(); _charter.GetComponent<Image>().raycastTarget = true;
            var box = Ui.ArtImg("Box", _charter, "panel", Color.white).rectTransform;
            box.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, size);
            Ui.Img("Back", box, new Color(0.07f, 0.1f, 0.15f, 1f), true).rectTransform.Fill(10);
            var plate = Ui.ArtImg("Plate", box, "plate", Color.white).rectTransform;
            plate.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 0.5f), new Vector2(0, -6), new Vector2(Mathf.Min(size.x - 120, 860), 100));
            var t = Ui.Label("T", plate, title, 46, Color.white); t.rectTransform.Fill(12);
            t.resizeTextForBestFit = true; t.resizeTextMinSize = 24; t.resizeTextMaxSize = 46;
            _charter.SetAsLastSibling();
            Sfx.Play("open", 0.5f);
            return box;
        }

        /// <summary>A coloured plate with an airline's name, as in the OPS tables.</summary>
        static void AirlinePlate(RectTransform parent, string airline, Vector2 at, Vector2 size)
        {
            var c = Models.AirlineColor(airline);
            var bg = Ui.Img("Plate", parent, c, true); bg.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), at, size);
            bool pale = c.r * 0.3f + c.g * 0.6f + c.b * 0.1f > 0.62f;
            var l = Ui.Label("Name", bg.transform, Content.Airlines[airline].Name.ToUpper(), 32, pale ? Ui.Ink : Color.white);
            l.rectTransform.Fill(8); l.resizeTextForBestFit = true; l.resizeTextMinSize = 16; l.resizeTextMaxSize = 32;
        }

        // ------------------------------------------------------------------ the offer

        void CharterOfferCard(Booking b)
        {
            var s = _sim; int id = b.id;
            var plane = Content.Aircraft[(AircraftClass)b.plane];
            var box = CharterBox("A CHARTER FOR YOU", new Vector2(1040, 690));
            AirlinePlate(box, b.airline, new Vector2(-300, -84), new Vector2(360, 70));
            var what = Ui.Label("What", box, "<color=#FFC83D>" + s.FlightNo(b) + "</color>  ·  one " + plane.Name + " to " + Content.Places[b.place % Content.Places.Length], 34, Color.white, TextAnchor.MiddleLeft, false);
            what.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(190, -84), new Vector2(580, 70));
            what.resizeTextForBestFit = true; what.resizeTextMinSize = 20; what.resizeTextMaxSize = 34;
            var part = Ui.Img("Part", box, PartColor[b.part], true).rectTransform;
            part.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(-300, -170), new Vector2(360, 60));
            Ui.Label("L", part, "THIS " + Sim.SlotName[b.part] + "  ·  " + Sim.SlotHours[b.part], 28, Color.white).rectTransform.Fill();
            var pay = Ui.Label("Pay", box, "<color=#FFC83D>" + Format.Money(b.reward) + "</color>  <size=26>and +" + b.rep + " reputation at full marks</size>", 38, Color.white, TextAnchor.MiddleLeft);
            pay.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(190, -170), new Vector2(580, 60));

            // The three things it asks of the player, in order.
            string[] step =
            {
                "<color=#FFC83D>Sign it.</color> It goes into your contract book.",
                "<color=#FFC83D>Choose its stand and its hour</color> in the planner. A quiet hour and a free stand get it away on time.",
                "<color=#FFC83D>Turn it round.</color> When it has left, you'll see which choice earned each of its three marks.",
            };
            for (int i = 0; i < 3; i++)
            {
                var row = Ui.Img("Step", box, new Color(1, 1, 1, 0.05f), true).rectTransform;
                row.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -250 - i * 86), new Vector2(940, 78));
                var num = Ui.Img("N", row, Ui.Gold, true).rectTransform; num.Place(new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(12, 0), new Vector2(54, 54));
                Ui.Label("L", num, (i + 1).ToString(), 36, Ui.Ink).rectTransform.Fill();
                var l = Ui.Label("T", row, step[i], 28, Color.white, TextAnchor.MiddleLeft, false);
                l.rectTransform.Fill(); l.rectTransform.offsetMin = new Vector2(84, 4); l.rectTransform.offsetMax = new Vector2(-14, -4);
                l.resizeTextForBestFit = true; l.resizeTextMinSize = 18; l.resizeTextMaxSize = 28;
            }
            string blocked = s.SignContractBlocked(id);
            var go = Ui.Button("Go", box, "SIGN AND PLAN", blocked == null ? Ui.Green : Locked, () =>
            {
                if (!s.SignContract(id)) { ShowBlocked(blocked ?? s.SignContractBlocked(id) ?? "Can't sign that"); return; }
                Sfx.Play("confirm"); Telemetry.Feature("first_charter", "signed");
                CloseCharter();
                _opsPick = id; OpenOps(1);
                Toast("Signed. Now tap an hour on a stand to try it there, and again to set it down");
            }, 40);
            ((RectTransform)go.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(190, 36), new Vector2(480, 108));
            var later = Ui.Button("Later", box, "LATER", Ui.Off, () => { _charterLater = true; CloseCharter(); Toast("It waits at the top of OPS > CONTRACTS"); }, 36);
            ((RectTransform)later.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(-260, 36), new Vector2(340, 108));
        }

        // ------------------------------------------------------------------ what happened

        void CharterDebriefCard(CharterDebrief d)
        {
            var s = _sim;
            int marks = (d.punctual ? 1 : 0) + (d.serviced ? 1 : 0) + (d.standards ? 1 : 0);
            var box = CharterBox(Content.Airlines[d.airline].Code + " " + d.number + "  ·  " + marks + " OF 3 MARKS", new Vector2(1160, 760));
            var sub = Ui.Label("Sub", box, "Stand " + (d.stand + 1) + " at " + Hh(d.hour) + ", turned round in " + Format.Time(d.used) + " of the " + Format.Time(d.allowed) + " it had", 30, Ui.Dim, TextAnchor.MiddleCenter, false);
            sub.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -66), new Vector2(1040, 44));
            string[] name = { "PUNCTUAL", "SERVICED", "STANDARDS" };
            string[] rule = { "away on time", "never fuelled by a supplier", "passengers at the airline's grade" };
            bool[] got = { d.punctual, d.serviced, d.standards };
            var why = Sim.DebriefWhy(d);
            for (int i = 0; i < 3; i++)
            {
                var row = Ui.Img("Mark", box, new Color(1, 1, 1, 0.05f), true).rectTransform;
                row.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -122 - i * 142), new Vector2(1070, 132));
                var edge = Ui.Img("Edge", row, got[i] ? Ui.Green : Ui.Red, true).rectTransform; edge.anchorMin = new Vector2(0, 0); edge.anchorMax = new Vector2(0, 1); edge.offsetMin = new Vector2(0, 0); edge.offsetMax = new Vector2(10, 0);
                var mark = Ui.Img("Box", row, got[i] ? Ui.Green : Ui.Red, true).rectTransform; mark.Place(new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(28, 0), new Vector2(72, 72));
                if (got[i]) { var tick = Ui.Img("Tick", mark, Color.white); tick.sprite = Ui.Icon("checkmark"); tick.preserveAspect = true; tick.rectTransform.Fill(12); }
                else Ui.Label("X", mark, "X", 46, Color.white).rectTransform.Fill();
                var head = Ui.Label("H", row, name[i] + "  <size=24><color=#FFFFFF90>" + rule[i] + "</color></size>", 34, got[i] ? Ui.Green : new Color(1f, 0.55f, 0.47f), TextAnchor.UpperLeft);
                head.rectTransform.Fill(); head.rectTransform.offsetMin = new Vector2(122, 0); head.rectTransform.offsetMax = new Vector2(-180, -12);
                var body = Ui.Label("W", row, why[i], 27, Color.white, TextAnchor.UpperLeft, false);
                body.rectTransform.Fill(); body.rectTransform.offsetMin = new Vector2(122, 8); body.rectTransform.offsetMax = new Vector2(-180, -54);
                body.resizeTextForBestFit = true; body.resizeTextMinSize = 18; body.resizeTextMaxSize = 27; body.verticalOverflow = VerticalWrapMode.Truncate;
                var share = Ui.Label("S", row, got[i] ? "+" + Format.Money(d.reward * 0.2) : "<color=#FFFFFF60>-" + Format.Money(d.reward * 0.2) + "</color>", 32, Ui.Gold, TextAnchor.MiddleRight);
                share.rectTransform.Fill(); share.rectTransform.offsetMin = new Vector2(880, 0); share.rectTransform.offsetMax = new Vector2(-20, 0);
            }
            var paid = Ui.Label("Paid", box, "Paid <color=#FFC83D>" + Format.Money(d.paid) + "</color> of " + Format.Money(d.reward) + "  ·  <color=#7CE08A>+" + d.rep + " reputation</color> with " + Content.Airlines[d.airline].Name
                + "\n<size=24><color=#FFFFFF90>Two fifths for flying it, a fifth for each mark. Every contract is marked this way: see OPS > RECORD.</color></size>", 32, Color.white, TextAnchor.MiddleLeft, false);
            paid.rectTransform.Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(-190, 40), new Vector2(690, 108));
            paid.resizeTextForBestFit = true; paid.resizeTextMinSize = 18; paid.resizeTextMaxSize = 32;
            var ok = Ui.Button("Ok", box, "WHAT'S NEXT", Ui.Green, () => { Sfx.Play("claim"); Reward(d.paid, 0); s.CloseDebrief(); CloseCharter(); GameRoot.Instance.Save(); }, 38);
            ((RectTransform)ok.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(360, 40), new Vector2(350, 108));
        }

        // ------------------------------------------------------------------ the follow-up

        void CharterChoiceCard()
        {
            var s = _sim; var two = s.CharterChoice;
            var box = CharterBox(Content.Airlines[two[0].airline].Name.ToUpper() + " ASKS AGAIN: PICK ONE", new Vector2(1160, 720));
            var load = s.HourlyTraffic(); float cap = s.HourlyCapacity();
            for (int i = 0; i < 2; i++)
            {
                int k = i; var b = two[i];
                var plane = Content.Aircraft[(AircraftClass)b.plane];
                float sum = 0; for (int h = Sim.PartStart(b.part); h < Sim.PartStart(b.part) + 6; h++) sum += load[h];
                var col = Ui.Img("Col", box, new Color(1, 1, 1, 0.05f), true).rectTransform;
                col.anchorMin = new Vector2(i * 0.5f, 0); col.anchorMax = new Vector2(i * 0.5f + 0.5f, 1);
                col.offsetMin = new Vector2(i == 0 ? 40 : 12, 130); col.offsetMax = new Vector2(i == 0 ? -12 : -40, -76);
                var head = Ui.Img("Head", col, i == 0 ? Ui.Gold : Ui.Blue, true).rectTransform; head.Band(true, 0, 62);
                Ui.Label("H", head, i == 0 ? "THE PEAK CHARTER" : "THE QUIET CHARTER", 32, i == 0 ? Ui.Ink : Color.white).rectTransform.Fill();
                var part = Ui.Img("Part", col, PartColor[b.part], true).rectTransform;
                part.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -78), new Vector2(430, 58));
                Ui.Label("L", part, Sim.SlotName[b.part] + "  ·  " + Sim.SlotHours[b.part], 28, Color.white).rectTransform.Fill();
                var pay = Ui.Label("Pay", col, "<color=#FFC83D>" + Format.Money(b.reward) + "</color>\n<size=26>+" + b.rep + " reputation at full marks</size>", 60, Color.white);
                pay.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -150), new Vector2(480, 130));
                string busy = cap > 0 ? Mathf.RoundToInt(sum / 6f) + " flights an hour then, of the " + Mathf.RoundToInt(cap) + " you turn round" : "";
                var say = Ui.Label("Say", col, (i == 0 ? "The busiest part of your day. The runway, the stands and the crews are all in demand, so its hour matters." : "The quietest part of your day. Room on the apron and crews to spare.")
                    + "\n<color=#FFFFFF90>" + s.FlightNo(b) + ", one " + plane.Name + (busy != "" ? "  ·  " + busy : "") + "</color>", 26, Color.white, TextAnchor.UpperCenter, false);
                say.rectTransform.Fill(); say.rectTransform.offsetMin = new Vector2(22, 120); say.rectTransform.offsetMax = new Vector2(-22, -292);
                say.resizeTextForBestFit = true; say.resizeTextMinSize = 18; say.resizeTextMaxSize = 26; say.verticalOverflow = VerticalWrapMode.Truncate;
                string blocked = s.CharterChoiceBlocked(i);
                var take = Ui.Button("Take", col, "TAKE IT", blocked == null ? Ui.Green : Locked, () =>
                {
                    string why = s.CharterChoiceBlocked(k);
                    if (!s.TakeCharterChoice(k)) { Toast(why ?? "Can't take that now"); Sfx.Play("error", 0.5f); return; }
                    Sfx.Play("confirm"); Telemetry.Feature("first_charter", k == 0 ? "peak" : "quiet");
                    var nb = s.State.bookings.Find(x => x.tag == k + 1);
                    Toast(nb != null && nb.hour >= 0 ? s.FlightNo(nb) + " signed: stand " + (nb.stand + 1) + " at " + Hh(nb.hour) + ". Move it in the planner if you like" : "Signed: plan it in OPS");
                    CloseCharter(); GameRoot.Instance.Save();
                }, 40);
                ((RectTransform)take.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 18), new Vector2(400, 92));
            }
            var no = Ui.Button("No", box, "NEITHER FOR NOW", Ui.Off, () => { s.DeclineCharterChoice(); CloseCharter(); Sfx.Play("close", 0.5f); Toast("More offers are in OPS > CONTRACTS"); }, 32);
            ((RectTransform)no.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 30), new Vector2(420, 84));
        }
    }
}
