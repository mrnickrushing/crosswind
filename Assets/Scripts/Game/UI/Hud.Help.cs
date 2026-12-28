using System.Linq;
using Crosswind.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Crosswind.Game
{
    /// <summary>
    /// Getting the player to the thing they need. Three ways in:
    /// the goal card (a tap takes you to where the goal is done, with the row lit), a button that can't be used yet
    /// (a card says why, what fixes it, and a button that goes there), and the money and gems in the status block
    /// (a tap opens the STORE with that section first).
    /// </summary>
    public sealed partial class Hud
    {
        const int BuildTab = 0, AirlinesTab = 1, StaffTab = 2, ResearchTab = 3, StoreTab = 8;

        // ------------------------------------------------------------------ pointing at a row

        string _pointTitle; int _pointTab = -1; float _pointT; bool _pointScrolled;

        /// <summary>Opens a sheet and lights the row whose title starts with <paramref name="title"/> for a few seconds,
        /// scrolled into view (null: just the sheet).</summary>
        void PointAt(int tab, string title)
        {
            if (CameraRig.Inside && tab != ShopTab) GoInside(false);
            if (_confirm != null) { Destroy(_confirm.gameObject); _confirm = null; }
            _pointTitle = title; _pointTab = tab; _pointT = title != null ? 5f : 0; _pointScrolled = false;
            if (_tab != tab) OpenTab(tab); else _dirty = true;
        }

        void UpdatePoint()
        {
            if (_pointT <= 0) return;
            _pointT -= Time.unscaledDeltaTime;
            if (_tab != _pointTab || _pointT <= 0) { _pointT = 0; return; }
            foreach (RectTransform row in _sheetList)
            {
                if (!row.gameObject.activeSelf) continue;      // a row of the list just cleared
                var t = row.Find("Title");
                if (t == null || !Tags.Replace(t.GetComponent<Text>().text, "").StartsWith(_pointTitle)) continue;
                if (!_pointScrolled)
                {
                    _pointScrolled = true;
                    var view = (RectTransform)_sheetList.parent;
                    float top = -row.anchoredPosition.y, bottom = top + row.rect.height, y = _sheetList.anchoredPosition.y;
                    if (top < y || bottom > y + view.rect.height) _sheetList.anchoredPosition = new Vector2(0, Mathf.Max(0, top - 40));
                }
                var point = row.Find("Point");
                if (point == null)
                {
                    // A gold frame round the row: four bars just outside its edge.
                    var frame = Ui.Rect("Point", row); frame.Fill(); frame.offsetMin = new Vector2(1, -5); frame.offsetMax = new Vector2(-1, 5);      // inside the list's edges, which clip
                    frame.gameObject.AddComponent<CanvasGroup>().blocksRaycasts = false;
                    const float T = 6;
                    foreach (var e in new[] { (new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -T), Vector2.zero), (new Vector2(0, 0), new Vector2(1, 0), Vector2.zero, new Vector2(0, T)),
                                              (new Vector2(0, 0), new Vector2(0, 1), Vector2.zero, new Vector2(T, 0)), (new Vector2(1, 0), new Vector2(1, 1), new Vector2(-T, 0), Vector2.zero) })
                    {
                        var bar = Ui.Img("Edge", frame, Ui.Gold); bar.raycastTarget = false;
                        bar.rectTransform.anchorMin = e.Item1; bar.rectTransform.anchorMax = e.Item2; bar.rectTransform.offsetMin = e.Item3; bar.rectTransform.offsetMax = e.Item4;
                    }
                    point = frame;
                }
                float pulse = 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 6);
                point.GetComponent<CanvasGroup>().alpha = pulse * Mathf.Clamp01(_pointT / 0.6f);
                return;
            }
        }

        // ------------------------------------------------------------------ the goal card

        string FacilityOfGoal(string id)
        {
            switch (id)
            {
                case "second_stand": case "stands_4": case "stands_8": return "stands";
                case "terminal_3": return _sim.Level("checkin") < 3 ? "checkin" : _sim.Level("security") < 3 ? "security" : "gates";
                case "fuel_2": return "fuel";
                case "baggage": return "baggage";
                case "runway_3": case "runway_6": case "runway_10": return "runway";
                case "catering": return "catering";
                case "ils": return "ils";
                case "parking": return "parking";
                case "hangar": return "hangar";
                case "cargo": return "cargo";
            }
            return null;
        }

        /// <summary>A tap on the goal card: go where it is done.</summary>
        void GoToGoal()
        {
            var g = _sim.CurrentGoal;
            if (g == null || GameRoot.Guesting || TooSoon()) return;
            Sfx.Play("click", 0.5f);
            Telemetry.Feature("goal_go", g.Id);
            string fac = FacilityOfGoal(g.Id);
            if (fac != null && Content.Facilities.ContainsKey(fac)) { PointAt(BuildTab, Content.Facilities[fac].Name); return; }
            switch (g.Id)
            {
                case "regional": PointAt(AirlinesTab, "Saffron Bay"); return;      // the Heron line with the time this hall needs
                case "second_route": case "third_route": case "routes_5": case "jet": case "widebody": case "jumbo": case "routes_8":
                case "plan_day": case "own_plane":
                    PointAt(AirlinesTab, null); return;
                case "first_crate":
                    PointAt(StaffTab, null); return;
                case "fuel_manager": PointAt(StaffTab, Content.Facilities["fuel"].Name + " manager"); return;
                case "baggage_manager": PointAt(StaffTab, Content.Facilities["baggage"].Name + " manager"); return;
                case "managers_3": case "train_3": PointAt(StaffTab, null); return;
                case "research_3": case "research_10": PointAt(ResearchTab, null); return;
                case "first_contract": case "contracts_10": OpenOps(0); return;
                case "contract_done": OpenOps(2); return;
                case "rep_first": case "rep_known": case "rep_trusted": OpenOps(3); return;
                case "sell": PointAt(EmpireTab, null); return;
                case "shops": case "comfort":
                    if (!CameraRig.Inside) GoInside(true);
                    OpenTab(ShopTab); return;
                case "two_stars": case "three_stars": case "four_stars": case "five_stars": case "six_stars": case "seven_stars":
                    ShowStarHelp(); return;
            }
            // Flights: out to the airfield, where the crews are sent.
            if (_tab >= 0) OpenTab(-1);
            if (CameraRig.Inside) GoInside(false);
            Toast("Tap the bubbles over parked aircraft, or the jobs on the FLIGHTS board, to send the crews");
        }

        // ------------------------------------------------------------------ why it can't be done yet

        sealed class Fix { public string How, Button; public System.Action Go; }

        /// <summary>What a reason a button gives means, and the way to the thing that fixes it.</summary>
        Fix FixFor(string reason)
        {
            var s = _sim; string r = Tags.Replace(reason ?? "", "");
            if (r == "Not enough gems" || r.StartsWith("Need ") && r.EndsWith(" more") && (r.Contains(" gem ") || r.Contains(" gems ")))
                return new Fix { How = "Gems come from goals, daily tasks, the daily gift, achievements, the co-op week and full journal pages, or from the STORE.", Button = "STORE", Go = () => OpenStore("gems") };
            if (r.StartsWith("Need ") && r.EndsWith(" more") && !r.Contains("token"))
                return new Fix { How = "Money comes in with every flight that leaves: keep the crews moving, sign more routes in AIRLINES and hire managers so it earns while you're away. A Time Warp in the STORE pays hours of income at once.", Button = "STORE", Go = () => OpenStore("money") };
            if (r.Contains("-star airport") || r.StartsWith("Opens at ") || r.StartsWith("Reach ") || System.Text.RegularExpressions.Regex.IsMatch(r, @"^Needs \d+ stars?$"))
                return s.CurrentGoal != null ? new Fix { How = StarHow(), Button = "NEXT GOAL", Go = GoToGoal } : new Fix { How = StarHow() };
            if (r.StartsWith("Contract book full") || r.StartsWith("The dispatcher's list is full"))
            {
                bool book = r.StartsWith("Contract");
                return new Fix
                {
                    How = book ? "You can hold " + s.BookingCap + " contracts at once: two, plus one for every level of the Control Tower. A contract leaves the book when its last flight has flown, or when you drop it (OPS > CONTRACTS). Upgrade the tower to hold more."
                               : "The dispatcher holds a few queued jobs: two, plus one for every two levels of the Control Tower. Each queued job goes the moment its crew is free. Upgrade the tower to queue more.",
                    Button = "UPGRADE TOWER", Go = () => PointAt(BuildTab, Content.Facilities["tower"].Name)
                };
            }
            if (r.StartsWith("Runway too short") || r.StartsWith("Night flights need runway lights") || r.StartsWith("No room for a longer runway"))
                return new Fix { How = r.StartsWith("No room") ? "This airfield has no room for a longer runway. Bigger aircraft fly from the larger airports you can move to (EMPIRE)." : "Bigger aircraft need a longer runway, and night flights need its lights. Lengthen the runway in BUILD.", Button = r.StartsWith("No room") ? "EMPIRE" : "RUNWAY", Go = () => PointAt(r.StartsWith("No room") ? EmpireTab : BuildTab, r.StartsWith("No room") ? null : Content.Facilities["runway"].Name) };
            if (r.StartsWith("Needs a Wide-body Stand"))
                return new Fix { How = "The Condor and Leviathan only park on a wide-body stand. Build one in BUILD (it opens at 5 stars).", Button = "BUILD", Go = () => PointAt(BuildTab, Content.Facilities["heavy"].Name) };
            if (r.StartsWith("Needs a Premium Lounge"))
                return new Fix { How = "VIP flights want a Premium Lounge in the terminal. Go inside, open SHOP and place one.", Button = "TERMINAL SHOP", Go = () => { if (_tab >= 0) OpenTab(-1); if (!CameraRig.Inside) GoInside(true); OpenTab(ShopTab); } };
            if (r.StartsWith("Repay the"))
                return new Fix { How = "One bank loan at a time. A fifth of every payment repays it, or repay it all at once under FINANCE in EMPIRE.", Button = "EMPIRE", Go = () => PointAt(EmpireTab, null) };
            if (r.Contains("token"))
                return new Fix { How = "Recruit tokens come from team crates: every star gives one, and spare copies give more. Crates are on the STAFF sheet.", Button = "STAFF", Go = () => PointAt(StaffTab, null) };
            if (r.StartsWith("Opens with ") && r.Contains("aircraft"))
                return new Fix { How = "Buy aircraft for your own airline in AIRLINES (Your Airline).", Button = "AIRLINES", Go = () => PointAt(AirlinesTab, null) };
            if (r.StartsWith("Open the bay beside it first"))
                return new Fix { How = "Floor is opened a bay at a time, next to a bay that is already open.", Button = null, Go = null };
            if (r.StartsWith("Needs ") && r.EndsWith(" Wings"))
                return new Fix { How = "Wings come from selling your stake in an airport (EMPIRE, at 5 stars and up): the better the airport, the more Wings.", Button = "EMPIRE", Go = () => PointAt(EmpireTab, null) };
            // "Needs <a facility>" or "Needs the <facility>"
            if (r.StartsWith("Needs "))
            {
                string what = r.Substring(6); if (what.StartsWith("the ")) what = what.Substring(4); if (what.StartsWith("a ")) what = what.Substring(2);
                foreach (var f in Content.Facilities.Values)
                    if (what.StartsWith(f.Name, System.StringComparison.OrdinalIgnoreCase))
                    {
                        string name = f.Name;
                        return new Fix { How = "Build the " + name + " first: it is in BUILD.", Button = "BUILD", Go = () => PointAt(BuildTab, name) };
                    }
                return new Fix { How = "Finish " + what + " first: it is on the RESEARCH sheet.", Button = "RESEARCH", Go = () => PointAt(ResearchTab, what) };
            }
            return new Fix { How = null };
        }

        string StarHow()
        {
            return "Stars come from your airport's rating, which grows with every flight that leaves (on time counts four times as much, and bigger aircraft count far more), with what you build and upgrade, new routes, contracts and goals. "
                + "You have " + _sim.Stars + (_sim.Stars == 1 ? " star" : " stars") + ", and the next is " + Mathf.RoundToInt(_sim.StarProgress * 100) + "% of the way (the bar under your stars).";
        }

        /// <summary>The card for a button that can't be used yet: the reason, what fixes it, and a way there.</summary>
        void ShowBlocked(string reason)
        {
            Sfx.Play("error", 0.5f);
            var fix = FixFor(reason);
            Telemetry.Feature("blocked_help", Tags.Replace(reason, "").Split(' ').FirstOrDefault() ?? "");
            HelpCard("NOT YET", Tags.Replace(reason, ""), fix.How, fix.Button, fix.Go);
        }

        void ShowStarHelp() { HelpCard("HOW STARS ARE EARNED", "Each star opens new buildings, routes and features, and brings a team crate.", StarHow(), null, null); }

        void HelpCard(string kicker, string head, string how, string button, System.Action go)
        {
            if (_confirm != null) Destroy(_confirm.gameObject);
            _confirm = Ui.Img("Confirm", _root, new Color(0.02f, 0.04f, 0.08f, 0.72f)).rectTransform;
            _confirm.Fill(); _confirm.GetComponent<Image>().raycastTarget = true;
            System.Action close = () => { if (_confirm != null) Destroy(_confirm.gameObject); _confirm = null; };
            // A tap outside the card closes it.
            var shade = _confirm.gameObject.AddComponent<Button>(); shade.transition = Selectable.Transition.None; shade.onClick.AddListener(() => close());
            const float W = 960;
            var box = Ui.ArtImg("Box", _confirm, "panel", Color.white).rectTransform;
            box.GetComponent<Image>().raycastTarget = true;
            var k = Ui.Label("Kicker", box, kicker, 24, new Color(1f, 0.75f, 0.35f), TextAnchor.UpperLeft);
            k.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(48, -40), new Vector2(W - 140, 30));
            var h = Ui.Label("Head", box, head, 40, Color.white, TextAnchor.UpperLeft, false);
            h.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(48, -76), new Vector2(W - 96, 10));
            h.horizontalOverflow = HorizontalWrapMode.Wrap; h.verticalOverflow = VerticalWrapMode.Overflow; h.resizeTextForBestFit = false;
            float hh = Mathf.Ceil(h.preferredHeight); h.rectTransform.sizeDelta = new Vector2(W - 96, hh);
            float y = 76 + hh + 18;
            if (!string.IsNullOrEmpty(how))
            {
                var cap = Ui.Label("Cap", box, "HOW TO GET THERE", 22, new Color(0.45f, 0.8f, 1f), TextAnchor.UpperLeft);
                cap.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(48, -y), new Vector2(W - 96, 28));
                y += 34;
                var b = Ui.Label("How", box, how, 28, Ui.Dim, TextAnchor.UpperLeft, false);
                b.rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(48, -y), new Vector2(W - 96, 10));
                b.horizontalOverflow = HorizontalWrapMode.Wrap; b.verticalOverflow = VerticalWrapMode.Overflow; b.resizeTextForBestFit = false; b.lineSpacing = 1.06f;
                float bh = Mathf.Ceil(b.preferredHeight); b.rectTransform.sizeDelta = new Vector2(W - 96, bh);
                y += bh + 24;
            }
            float H = y + 96 + 40;
            box.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(W, H));
            var ok = Ui.Button("Ok", box, button != null ? "NOT NOW" : "GOT IT", button != null ? Ui.Off : Ui.Green, () => { Sfx.Play("close", 0.5f); close(); }, 34);
            ((RectTransform)ok.transform).Place(new Vector2(0, 0), new Vector2(0, 0), new Vector2(40, 32), new Vector2(button != null ? 260 : W - 80, 92));
            if (button != null && go != null)
            {
                // Whatever it leads to must not open behind a card that covers the screen (the first charter's).
                var g = Ui.Button("Go", box, button, Ui.Blue, () => { Sfx.Play("confirm", 0.6f); close(); if (_charter != null) CloseCharter(); go(); }, 34);
                ((RectTransform)g.transform).Place(new Vector2(1, 0), new Vector2(1, 0), new Vector2(-40, 32), new Vector2(W - 380, 92));
                var gt = g.GetComponentInChildren<Text>(); gt.resizeTextForBestFit = true; gt.resizeTextMinSize = 22; gt.resizeTextMaxSize = 34;
            }
            box.localScale = Vector3.one * 0.94f;
            box.gameObject.AddComponent<PopScale>();
        }

        // ------------------------------------------------------------------ the store, from the money and the gems

        string _storeFocus = "money";

        void OpenStore(string focus)
        {
            if (GameRoot.Guesting) return;
            _storeFocus = focus;
            Telemetry.Feature("store_open", focus);
            if (CameraRig.Inside) GoInside(false);
            if (_confirm != null) { Destroy(_confirm.gameObject); _confirm = null; }
            if (_tab == StoreTab) { _dirty = true; _sheetList.anchoredPosition = Vector2.zero; } else OpenTab(StoreTab);
        }

        void StoreSheet()
        {
            var s = _sim;
            _sheetTitle.text = "STORE";
            System.Action<string> money = h =>
            {
                Header(h);
                foreach (var prod in Sim.Products.Where(p => p.WarpHours > 0)) StoreRow(prod);
            };
            System.Action<string> gems = h =>
            {
                Header(h);
                foreach (var prod in Sim.Products.Where(p => p.WarpHours <= 0 && !p.Once)) StoreRow(prod);
            };
            if (_storeFocus == "gems")
            {
                gems("GEMS  ·  YOU HAVE " + s.State.gems + "  ·  FOR CRATES, SPEED-UPS AND NEW CONTRACTS");
                money("MONEY NOW  ·  HOURS OF INCOME AT ONCE");
            }
            else
            {
                money("MONEY NOW  ·  HOURS OF INCOME AT ONCE");
                gems("GEMS  ·  YOU HAVE " + s.State.gems);
            }
            Header("KEPT FOR GOOD");
            foreach (var prod in Sim.Products.Where(p => p.Once)) StoreRow(prod);
            Header("FREE");
            Ico("money", TintGreen).Entry("Earn it at the airport", null, "Every flight that leaves pays. Gems also come from goals, daily tasks, the daily gift, achievements and full journal pages.", "GOALS", null, () => { OpenTab(-1); GoToGoal(); }, Ui.Card);
        }

        static string ShopPic(ProductDef p) { return p.Id == Sim.AdPass ? "shop_adpass" : "shop_" + p.Id.Replace("crosswind.", "").Replace(".", "_"); }

        void StoreRow(ProductDef prod)
        {
            var s = _sim;
            if (prod.Id == Sim.AdPass && !Store.Testing && !s.Owns(prod.Id) && Store.Price(prod) == "...") return;
            bool owned = prod.Once && s.Owns(prod.Id);
            var p = prod;
            string kind = owned ? "OWNED" : prod.Once ? "KEPT FOR GOOD" : prod.WarpHours > 0 ? "ONE USE" : "GEMS TO SPEND";
            string blurb = prod.Blurb;
            if (prod.WarpHours > 0) { var w = s.PreviewWarp(prod.WarpHours * 3600); blurb += " Right now: +" + Format.Money(w.Money) + "."; }
            Ico(ShopPic(prod), TintGold).Entry(prod.Name, kind, blurb, owned ? null : "SEE\n<size=34>" + Store.Price(prod) + "</size>", null,
                () => OpenOffer(p), Ui.Gold);
        }
    }

    /// <summary>Eases a card from its starting scale up to full size.</summary>
    public sealed class PopScale : MonoBehaviour
    {
        void Update()
        {
            transform.localScale = Vector3.Lerp(transform.localScale, Vector3.one, 1 - Mathf.Exp(-Time.unscaledDeltaTime * 18));
            if ((transform.localScale - Vector3.one).sqrMagnitude < 1e-5f) { transform.localScale = Vector3.one; Destroy(this); }
        }
    }
}
