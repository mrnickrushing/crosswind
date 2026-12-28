using System.Linq;
using Crosswind.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Crosswind.Game
{
    /// <summary>The bottom sheets: BUILD (facilities and their upgrades), AIRLINES (routes signed and on offer),
    /// STAFF (a manager for each service department), and the welcome-back card.</summary>
    public sealed partial class Hud
    {
        void OpenTab(int tab)
        {
            CloseOffer();
            _tab = tab;
            if (tab >= 0 && tab < TabNames.Length) Telemetry.Feature("tab_" + TabNames[tab].ToLower());
            else if (tab == AccountTab) Telemetry.Feature("tab_account");
            else if (tab == StoreTab) Telemetry.Feature("tab_store");
            _sheet.gameObject.SetActive(tab >= 0 && tab != OpsTab);
            _ops.gameObject.SetActive(tab == OpsTab);
            if (tab != OpsTab) _opsPick = 0;
            for (int i = 0; i < _tabs.Count; i++) _tabs[i].GetComponent<Image>().color = i == tab ? Ui.Blue : Ui.Card;
            Sfx.Play(tab >= 0 ? "open" : "close", 0.5f);
            if (tab >= 0) { _sheetScroll.StopMovement(); if (_opsScroll != null) _opsScroll.GetComponent<ScrollRect>().StopMovement(); if (tab != OpsTab) _sheetList.anchoredPosition = Vector2.zero; RefreshSheet(); }
        }

        static string Gems(int n) { return n + (n == 1 ? " gem" : " gems"); }

        float _rowY;

        RectTransform Row(float height)
        {
            var row = Ui.ArtImg("Row", _list ?? _sheetList, "card", Color.white).rectTransform;
            row.anchorMin = new Vector2(0, 1); row.anchorMax = new Vector2(1, 1); row.pivot = new Vector2(0.5f, 1);
            row.offsetMin = Vector2.zero; row.offsetMax = Vector2.zero; row.anchoredPosition = new Vector2(0, -_rowY); row.sizeDelta = new Vector2(0, height);
            _rowY += height + 12;
            return row;
        }

        void Header(string text)
        {
            var t = Ui.Label("Header", _list ?? _sheetList, text, 28, new Color(0.45f, 0.8f, 1f), TextAnchor.LowerLeft);
            t.resizeTextForBestFit = true; t.resizeTextMinSize = 22; t.resizeTextMaxSize = 26; t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Truncate;
            var rt = t.rectTransform;
            rt.anchorMin = new Vector2(0, 1); rt.anchorMax = new Vector2(1, 1); rt.pivot = new Vector2(0.5f, 1);
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero; rt.anchoredPosition = new Vector2(12, -_rowY); rt.sizeDelta = new Vector2(0, 50);
            _rowY += 58;
        }

        // The icon for the next row (set by Ico, used once).
        string _ic; Color _icTint;
        static readonly Color TintAir = Palette.Hex(0x3F78C2), TintTerm = Palette.Hex(0x2A9D94), TintGold = Palette.Hex(0xD79A1E), TintSocial = Palette.Hex(0x8466D6),
            TintPlain = Palette.Hex(0x52647C), TintRed = Palette.Hex(0xC8483C), TintLab = Palette.Hex(0x2F9BD6), TintGreen = Palette.Hex(0x38A862);

        /// <summary>Gives the next row an icon tile: <c>Ico("bell").Entry(...)</c>.</summary>
        Hud Ico(string name, Color? tint = null) { _ic = name; _icTint = tint ?? TintPlain; return this; }
        string _pic, _picBadge; Color _picTint;
        /// <summary>Gives the next row a person's portrait in place of an icon: <c>Pic("mgr_fuel", tint).Entry(...)</c>.</summary>
        Hud Pic(string face, Color tint, string badge = null) { _pic = face; _picTint = tint; _picBadge = badge; return this; }
        float _bar = -1; Color _barTint;
        /// <summary>Gives the next row a progress bar along its foot (0..1).</summary>
        Hud Bar(double value, Color? tint = null) { _bar = Mathf.Clamp01((float)value); _barTint = tint ?? Ui.Green; return this; }

        static string FacilityIcon(string id) { return id; }
        static Color FacilityTint(string id)
        {
            switch (id)
            {
                case "fuel": return Palette.Fuel; case "baggage": return Palette.Baggage; case "catering": return Palette.Catering; case "cleaning": return Palette.Cleaning;
                case "pushback": return Palette.Hex(0xC79A12); case "deice": return Palette.Deice; case "hangar": return Palette.Hex(0x6E7F96); case "cargo": return Palette.Hex(0x9A6A3A);
            }
            return Content.Facilities[id].Group == "Terminal" ? TintTerm : TintAir;
        }
        static string WantIcon(Want w, bool queue = false)
        {
            if (queue) return "queue";
            switch (w) { case Want.Food: return "burger"; case Want.Shopping: return "shop"; case Want.Seating: return "couch"; case Want.Toilets: return "restroom"; case Want.Fun: return "gamepad"; case Want.Clean: return "broom"; case Want.Info: return "sign"; default: return "crown"; }
        }
        /// <summary>Red when passengers are unhappy with it, amber in between, green when they have no complaints.</summary>
        static Color ScoreTint(float v) { return v < 0.4f ? TintRed : v < 0.8f ? TintGold : TintGreen; }

        const int TitleSize = 36, BodySize = 27;

        /// <summary>A row: an icon tile, a title, a line under it, and a button on the right that is grey with the reason when it can't be used.</summary>
        void Entry(string title, string tag, string body, string button, string blocked, System.Action act, Color? accent = null)
        {
            var row = Row(150);
            float left = 24;
            if (_pic != null)
            {
                var tile = FaceTile(row, _pic, "", _picTint, new Vector2(0, 0.5f), new Vector2(78, 0), 126);
                if (_picBadge != null) Badge(tile, _picBadge, _picTint);
                left = 156; _pic = null; _ic = null;
            }
            else if (_ic != null)
            {
                var art = IconArt.Of(_ic);
                var tile = Ui.ArtImg("Tile", row, art != null ? "well" : "button", art != null ? Color.white : _icTint, 44, art != null ? 1f : 1.6f).rectTransform;
                tile.Place(new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(18, 0), new Vector2(108, 108));
                if (art != null)
                {
                    // A picture of the thing on a dark plate, lit in its department's colour.
                    var glow = Ui.ArtImg("Glow", tile, "glow", new Color(_icTint.r, _icTint.g, _icTint.b, 0.55f), 0);
                    glow.preserveAspect = false; glow.rectTransform.Fill(4);
                    var pic = Ui.Img("Picture", tile, Color.white); pic.sprite = art; pic.preserveAspect = true;
                    pic.rectTransform.Fill(7);
                }
                var sp = art != null ? null : Ui.Ic(_ic);
                if (sp != null)
                {
                    var shade = Ui.Img("Shade", tile, new Color(0, 0, 0, 0.35f)); shade.sprite = sp; shade.preserveAspect = true;
                    shade.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 0), new Vector2(64, 64));
                    var g = Ui.Img("Glyph", tile, Color.white); g.sprite = sp; g.preserveAspect = true;
                    g.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 4), new Vector2(64, 64));
                }
                left = 144; _ic = null;
            }
            float right = button == null ? -24 : -250;
            // Every row uses the same sizes: a 36-point title and 27-point lines under it. A longer text makes the row
            // taller instead of shrinking its letters, so the rows of a list read as one list.
            var t = Ui.Label("Title", row, title + (tag != null ? "  <size=24><color=#FFFFFF90>" + tag + "</color></size>" : ""), TitleSize, Color.white, TextAnchor.UpperLeft);
            var trt = t.rectTransform; trt.anchorMin = new Vector2(0, 1); trt.anchorMax = new Vector2(1, 1); trt.pivot = new Vector2(0, 1);
            trt.offsetMin = new Vector2(left, -58); trt.offsetMax = new Vector2(right, -12);
            t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Truncate; t.resizeTextForBestFit = true; t.resizeTextMinSize = TitleSize - 8; t.resizeTextMaxSize = TitleSize;
            float foot = _bar >= 0 ? 36 : 16;
            var b = Ui.Label("Body", row, body, BodySize, Ui.Dim, TextAnchor.UpperLeft, false);
            b.rectTransform.Fill(); b.rectTransform.offsetMin = new Vector2(left, foot); b.rectTransform.offsetMax = new Vector2(right, -62);
            b.resizeTextForBestFit = false; b.horizontalOverflow = HorizontalWrapMode.Wrap; b.verticalOverflow = VerticalWrapMode.Overflow; b.lineSpacing = 1.05f;
            float need = 62 + b.preferredHeight + foot;
            if (need > row.sizeDelta.y) { float grow = Mathf.Ceil(need - row.sizeDelta.y); row.sizeDelta = new Vector2(row.sizeDelta.x, row.sizeDelta.y + grow); _rowY += grow; }
            if (_bar >= 0)
            {
                var track = Ui.Img("Bar", row, new Color(0, 0, 0, 0.45f), true).rectTransform;
                track.anchorMin = new Vector2(0, 0); track.anchorMax = new Vector2(1, 0); track.pivot = new Vector2(0, 0); track.offsetMin = new Vector2(left, 16); track.offsetMax = new Vector2(right - 4, 28);
                var fill = Ui.Img("Fill", track, _barTint, true).rectTransform;
                fill.anchorMin = Vector2.zero; fill.anchorMax = new Vector2(Mathf.Max(0.02f, _bar), 1); fill.offsetMin = fill.offsetMax = Vector2.zero;
                _bar = -1;
            }
            if (button == null) return;
            bool ok = blocked == null;
            var btn = Ui.Button("Do", row, null, ok ? (accent ?? Ui.Green) : Locked, () => { if (ok) { act(); Sfx.Play("build", 0.7f); _dirty = true; } else ShowBlocked(blocked); }, 40);
            ((RectTransform)btn.transform).Place(new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-16, 0), new Vector2(220, 118));
            ButtonFace(btn.transform, button, blocked);
        }

        /// <summary>A button that can't be used yet: slate, lighter than the row it sits on so it still reads as a button.</summary>
        static readonly Color Locked = new Color(0.42f, 0.48f, 0.58f);
        static readonly System.Text.RegularExpressions.Regex Tags = new System.Text.RegularExpressions.Regex("<[^>]+>");

        /// <summary>
        /// What a row's button says, every line inside the button whatever its length: the action, the price under it
        /// (the part of <paramref name="text"/> after a line break), and when it can't be used the reason on a dark
        /// strip along its foot. Each line is its own label, sized to its own box.
        /// </summary>
        static void ButtonFace(Transform button, string text, string blocked)
        {
            int cut = text.IndexOf('\n');
            string head = Tags.Replace(cut < 0 ? text : text.Substring(0, cut), ""), value = cut < 0 ? null : Tags.Replace(text.Substring(cut + 1), "").Replace('\n', ' ');
            bool ok = blocked == null;
            // The glossy button art has a darker lip along its foot: the words sit in the face above it.
            // A long reason gets a taller strip and two lines, so it stays readable.
            float foot = ok ? 0.1f : blocked.Length > 22 ? 0.48f : 0.36f, top = 0.95f;
            if (!ok)
            {
                var strip = Ui.Img("Why", button, new Color(0, 0, 0, 0.42f), true).rectTransform;
                strip.anchorMin = new Vector2(0, 0); strip.anchorMax = new Vector2(1, foot); strip.offsetMin = new Vector2(7, 9); strip.offsetMax = new Vector2(-7, 0);
                var why = Line(strip, blocked, 20, 15, new Color(1f, 0.82f, 0.45f), 0, 1, 6);
                why.horizontalOverflow = HorizontalWrapMode.Wrap; why.lineSpacing = 0.85f;
            }
            var ink = ok ? Color.white : new Color(1, 1, 1, 0.72f);
            if (value == null) { Shade(Line(button, head, 32, 24, ink, foot, top, 10)); return; }
            float mid = foot + (top - foot) * (ok ? 0.5f : 0.48f);
            Shade(Line(button, head, 26, 20, ink, mid, top, 10));
            Shade(Line(button, value, ok ? 32 : 28, 22, ink, foot, mid, 10));
        }

        /// <summary>One line of a button, shrunk to fit the band between two heights (0 the foot, 1 the top).</summary>
        static Text Line(Transform parent, string text, int size, int min, Color color, float from, float to, float side)
        {
            var l = Ui.Label("L", parent, text, size, color);
            var rt = l.rectTransform;
            rt.anchorMin = new Vector2(0, from); rt.anchorMax = new Vector2(1, to); rt.offsetMin = new Vector2(side, 0); rt.offsetMax = new Vector2(-side, 0);
            l.resizeTextForBestFit = true; l.resizeTextMinSize = min; l.resizeTextMaxSize = size;
            l.horizontalOverflow = HorizontalWrapMode.Wrap; l.verticalOverflow = VerticalWrapMode.Truncate;
            return l;
        }

        static void Shade(Text l)
        {
            var sh = l.gameObject.AddComponent<Shadow>(); sh.effectColor = new Color(0, 0, 0, 0.4f); sh.effectDistance = new Vector2(0, -2);
        }

        /// <summary>Whether a route keeps flying with the app closed, and if not, the service that still needs a manager.</summary>
        string AwayNote(RouteDef r)
        {
            if (!_sim.Active(r.Airline)) return "";
            foreach (var n in r.Needs)
                if (!_sim.Automated(n)) return "\n<color=#FFC83D>Stops while you're away: " + Content.Facilities[Content.ServiceFacility(n)].Name.ToLower() + " has no manager</color>";
            return "\n<color=#7CE08A>Flies while you're away, at this pay</color>";
        }

        void RefreshSheet()
        {
            if (_tab < 0) return;
            if (_tab == OpsTab) { RefreshOps(); return; }
            Ui.Clear(_sheetList);
            _rowY = 0;
            if (_tab == ShopTab) { ShopSheet(); _sheetList.sizeDelta = new Vector2(0, _rowY); return; }
            if (_tab == AccountTab) { AccountSheet(); _sheetList.sizeDelta = new Vector2(0, _rowY); return; }
            if (_tab == StoreTab) { StoreSheet(); _sheetList.sizeDelta = new Vector2(0, _rowY); return; }
            _sheetTitle.text = TabNames[_tab];
            var s = _sim;
            if (_tab == 0)
            {
                if (s.State.builds.Count > 0)
                {
                    Header("BUILDING (" + s.State.builds.Count + " OF " + s.Builders + " CREWS)");
                    foreach (var job in s.State.builds.ToList())
                    {
                        var jd = Content.Facilities[job.facility];
                        Ico("hammer", TintGold).Bar(1 - (job.doneAt - s.RealNow()) / System.Math.Max(1, job.total), Ui.Gold).Entry(jd.Name, Format.Time(job.doneAt - s.RealNow()) + " LEFT", "Level " + (s.Level(job.facility) + 1) + " is going up. Finished even if you close the game.",
                            "FINISH\n<size=34>" + Gems(s.BuildSkipGems(job)) + "</size>", s.State.gems < s.BuildSkipGems(job) ? "Not enough gems" : null, () => { if (!TooSoon()) s.SkipBuild(job.facility); }, Ui.Blue);
                    }
                }
                Header("PASSENGERS: " + (s.Satisfaction > 1.005f ? "DELIGHTED, SPENDING " + Mathf.RoundToInt((s.Satisfaction - 1) * 100) + "% MORE" : Format.Satisfied(s.Satisfaction) + " SATISFIED (THEY SPEND MORE WHEN HAPPY)"));
                foreach (var need in s.Needs)
                {
                    // Something nobody asks for yet at this size is said so, not shown as a need met in full.
                    if (need.Unasked) { Ico(WantIcon(need.Want, need.Queue), Ui.Off).Bar(1f, Ui.Off).Entry(need.Name, "NOT NEEDED YET", "An airport this size gets by without. Passengers will look for it as their numbers grow.", null, null, null); continue; }
                    bool met = need.Value >= 0.999f;
                    string body = met ? "Passengers have no complaints here." : need.Advice + ".";
                    Ico(WantIcon(need.Want, need.Queue), ScoreTint(need.Value)).Bar(need.Value, ScoreTint(need.Value));
                    if (met) { Entry(need.Name, "100%", body, null, null, null); continue; }
                    if (need.Queue)
                    {
                        // The part holding the queues up, upgraded from here (the price of the cheapest of them, when several are level).
                        string fix = s.FlowFix;
                        if (fix == null) Entry(need.Name, Mathf.RoundToInt(need.Value * 100) + "%", body + " Being built.", null, null, null);
                        else
                        {
                            var fd = Content.Facilities[fix]; float fsecs = s.BuildSeconds(fix);
                            Entry(need.Name, Mathf.RoundToInt(need.Value * 100) + "%", body, "UPGRADE " + PartLabel(fix) + "\n<size=34>" + Format.Money(s.Cost(fix)) + "</size>", s.UpgradeBlocked(fix),
                                () => { if (s.Upgrade(fix)) { if (fsecs > 60) Reminders.AskOnce(); Toast(fsecs > 0 ? fd.Name + ": the crew has started" : fd.Name + " upgraded to level " + s.Level(fix)); } }, Ui.Green);
                        }
                        continue;
                    }
                    var want = need.Want;
                    Entry(need.Name, Mathf.RoundToInt(need.Value * 100) + "%", body + NeedCoverageLine(need).Replace("\n", " "), "PLACE\n<size=30>" + ShopGroupFor(want).ToUpper() + "</size>", null, () => OpenShopGroup(ShopGroupFor(want)), Ui.Blue);
                }
                if (s.Level("fuel") > 0)
                {
                    // The fuel market: today's price against par, where it is heading, and the tanks.
                    float price = s.FuelPrice, next = s.FuelForecast, fill = s.FuelFill;
                    string pct = (price < 1 ? Mathf.RoundToInt((1 - price) * 100) + "% BELOW PAR" : price > 1.005f ? Mathf.RoundToInt((price - 1) * 100) + "% ABOVE PAR" : "AT PAR");
                    string trend = next < price - 0.03f ? "cheaper tomorrow" : next > price + 0.03f ? "dearer tomorrow" : "steady tomorrow";
                    Header("OPERATIONS  ·  FUEL " + pct);
                    var tint = fill < Sim.LowFuel ? Ui.Red : price <= 0.95f ? Ui.Green : Palette.Fuel;
                    string fb = s.BuyFuelBlocked();
                    Ico("fuel", tint).Bar(fill, fill < Sim.LowFuel ? Ui.Red : Ui.Green).Entry("Tank farm", Mathf.RoundToInt(fill * 100) + "% FULL  ·  " + trend.ToUpper(),
                        (fill <= 0.001f ? "Dry: a supplier fuels your flights and keeps most of the margin." : "Flights refuel from your tanks. Fill up on a cheap day and keep the difference.")
                        + (s.State.fuelSaved > 1 ? " Saved so far: " + Format.Money(s.State.fuelSaved) + "." : ""),
                        fb == "Tanks full" ? "FULL" : "FILL\n<size=34>" + Format.Money(System.Math.Min(s.FuelCost(), s.State.money)) + "</size>", fb == "Tanks full" ? null : fb,
                        () => { if (s.BuyFuel()) { Sfx.Play("confirm"); Toast("Tanks filled at " + pct.ToLower()); } }, price <= 0.95f ? Ui.Green : (Color?)null);
                }
                {
                    // The runway's surface: how worn, what that costs in speed, and the closure to relay it.
                    float cond = s.RunwayCondition; bool shut = s.RunwayClosed;
                    string rb = s.ResurfaceBlocked();
                    string state = shut ? "CLOSED · " + Format.Time(s.RunwayClosedLeft) + " LEFT" : cond >= Sim.WornAt ? Mathf.RoundToInt(cond * 100) + "% · GOOD" : Mathf.RoundToInt(cond * 100) + "% · WORN, " + Mathf.RoundToInt((1 - s.SurfaceFactor) * 100) + "% SLOWER";
                    var rt = cond < Sim.WornAt ? Ui.Red : cond < 0.7f ? Ui.Gold : TintAir;
                    if (s.Level("fuel") <= 0) Header("OPERATIONS");
                    Ico("runway", rt).Bar(cond, cond < Sim.WornAt ? Ui.Red : cond < 0.7f ? Ui.Gold : Ui.Green).Entry("Runway surface", state,
                        shut ? "The crews are laying the new surface. Nothing lands or leaves until they are off." : "Every landing wears it, heavy aircraft most. Relaying shuts the runway for " + Format.Time(Sim.ResurfaceSeconds) + ": pick a quiet hour.",
                        shut ? "CLOSED" : rb == "The surface is good" ? "GOOD" : "RESURFACE\n<size=34>" + Format.Money(s.ResurfaceCost) + "</size>", shut || rb == "The surface is good" ? null : rb == "An aircraft is on the runway" ? null : rb,
                        () => { if (s.Resurface()) { Sfx.Play("build"); Toast("Runway closed for resurfacing"); } }, cond < Sim.WornAt ? Ui.Gold : (Color?)null);
                }
                SpecialismSection();
                foreach (var group in new[] { "Airside", "Services", "Terminal" })
                {
                    Header(group.ToUpper());
                    foreach (var id in Content.FacilityOrder)
                    {
                        var d = Content.Facilities[id];
                        if (d.Group != group) continue;
                        int level = s.Level(id);
                        if (s.Building(id) != null) continue;
                        float secs = s.BuildSeconds(id);
                        string blocked = s.UpgradeBlocked(id);
                        string why = blocked == null ? null : blocked.StartsWith("Need ") ? blocked : blocked;
                        Ico(FacilityIcon(id), FacilityTint(id)).Entry(d.Name, (level > 0 ? "LEVEL " + level : "NOT BUILT") + (secs > 0 ? " · " + Format.Time(secs) : ""), d.Blurb, level >= d.MaxLevel ? "MAX" : (level > 0 ? "UPGRADE\n" : "BUILD\n") + "<size=34>" + Format.Money(s.Cost(id)) + "</size>",
                            blocked != null && blocked.StartsWith("Need ") ? blocked : why, () => { if (!s.Upgrade(id)) return; if (secs > 60) Reminders.AskOnce(); Toast(secs > 0 ? d.Name + ": the crew has started" : d.Name + (level > 0 ? " upgraded to level " + (level + 1) : " built")); });
                    }
                }
            }
            else if (_tab == 1)
            {
                var offers = s.Offers.ToList();
                Header(offers.Count > 0 ? "ON OFFER" : "NO NEW OFFERS: RAISE YOUR STAR RATING");
                foreach (var r in offers)
                {
                    var plane = Content.Aircraft[r.Class];
                    string needs = string.Join(", ", r.Needs.Select(n => Content.Facilities[Content.ServiceFacility(n)].Name));
                    bool sig = r.Id == s.Signature;
                    string late = s.RunsLate(r) ? "  ·  <color=#FF8070>will run late here until check-in, security and gates are bigger</color>" : "";
                    Ico(sig ? "star" : "arrival", sig ? TintGold : Models.AirlineColor(r.Airline)).Entry(r.Destination, sig ? "YOUR SIGNATURE ROUTE  ·  +" + Mathf.RoundToInt((float)(Sim.SignaturePay - 1) * 100) + "% PAY" : Content.Airlines[r.Airline].Name, (sig ? Content.Airlines[r.Airline].Name + "  ·  " : "") + plane.Name + " (" + plane.Seats + " seats)  ·  " + r.FlightsPerHour + " an hour  ·  needs " + needs
                        + (r.SigningBonus > 0 ? "  ·  signing bonus " + Format.Money(r.SigningBonus) : "") + late,
                        "SIGN", s.SignBlocked(r.Id), () => { if (s.Sign(r.Id)) Toast(Content.Airlines[r.Airline].Name + " now flies to " + r.Destination); }, Ui.Blue);
                }
                Header("YOUR ROUTES");
                foreach (var c in s.State.contracts.ToList())
                {
                    var r = Content.Routes[c.route]; var plane = Content.Aircraft[r.Class];
                    if (r.Airline == "own") { Ico("stands", Palette.Hex(Sim.LiveryHex[Mathf.Clamp(s.State.livery, 0, Sim.LiveryHex.Length - 1)])).Entry(r.Destination, "YOUR AIRLINE", plane.Name + "  ·  " + s.Owned(r.Class) + " aircraft  ·  " + Format.Money(s.FlightValue(r) * s.RoutePay(r, c.terms, c.slot)) + " a flight on time" + AwayNote(r), null, null, null); continue; }
                    float mood = s.Relation(r.Airline);
                    int nextTerms = (c.terms + 1) % 3;
                    Ico("stands", Models.AirlineColor(r.Airline)).Entry(r.Destination, Content.Airlines[r.Airline].Name + " · " + Sim.Mood(mood).ToUpper(),
                        plane.Name + "  ·  " + Mathf.RoundToInt(r.FlightsPerHour * Sim.TermsFlights(c.terms)) + " flights an hour  ·  " + Format.Money(s.FlightValue(r) * s.RoutePay(r, c.terms, c.slot)) + " a flight on time  ·  terms: " + Sim.TermsName[c.terms] + AwayNote(r),
                        "SWITCH TO\n<size=30>" + Sim.TermsName[nextTerms] + "</size>", null, () => { s.SetTerms(r.Id, nextTerms); Toast(r.Destination + ": " + Sim.TermsBlurb[nextTerms]); }, Ui.Card);
                }
                PlanSection();
                Header("AIRLINES: MEET THEIR PUNCTUALITY DEAL TO BECOME A PARTNER");
                foreach (var line in s.State.contracts.Select(c => Content.Routes[c.route].Airline).Where(a => a != "own").Distinct())
                {
                    float mood = s.Relation(line);
                    var deal = s.Deal(line); int size = s.DealFlights(line), need = s.DealNeeds(line), partner = s.Partner(line);
                    bool alive = s.DealAlive(line);
                    // The punctuality deal in progress: how far along, and whether it can still be met.
                    string dealLine = "Deal: " + deal.onTime + " on time of " + deal.flights + " so far; " + need + " of " + size + " earns "
                        + (partner < Sim.MaxPartner ? "\"" + Sim.PartnerName[partner + 1] + "\" (+" + Mathf.RoundToInt((float)Sim.PartnerBonus * 100) + "% pay for good) and a bonus." : "another bonus.")
                        + (alive ? "" : "  <color=#FF8070>Out of reach this round.</color>");
                    Ico("handshake", Models.AirlineColor(line)).Bar(deal.flights / (float)size, alive ? Ui.Green : Ui.Red).Entry(Content.Airlines[line].Name,
                        Sim.PartnerName[partner].ToUpper() + "  ·  " + Sim.Mood(mood).ToUpper() + " " + Mathf.RoundToInt(mood),
                        "Pays " + Mathf.RoundToInt((float)(s.RelationPay(line) * s.PartnerPay(line)) * 100) + "% of its fees." + (mood < 20 ? "  One more bad day and they cancel a route." : "") + "  " + dealLine, null, null, null);
                }
                LiverySection();
                foreach (AircraftClass ac in System.Enum.GetValues(typeof(AircraftClass)))
                {
                    var pl = Content.Aircraft[ac]; var own = Content.Routes["own_" + ac.ToString().ToLower()];
                    Ico("stands", TintAir).Entry(pl.Name, s.Owned(ac) > 0 ? "OWN " + s.Owned(ac) : null, pl.Seats + " seats on your " + own.Destination + " route  ·  " + Format.Money(s.FlightValue(own) * Sim.OwnPay) + " a flight  ·  each one you own adds flights",
                        "BUY\n<size=34>" + Format.Money(s.AircraftCost(ac)) + "</size>", s.BuyAircraftBlocked(ac), () => { if (s.BuyAircraft(ac)) Toast(pl.Name + " joins your fleet"); }, Ui.Gold);
                    if (s.Owned(ac) > 0)
                    {
                        float cp = s.CheckProgress(ac); bool due = s.CheckOverdue(ac); string cb = s.CheckBlocked(ac);
                        Ico("hangar", due ? TintRed : cp > 0.75f ? TintGold : TintPlain).Bar(1 - cp, due ? Ui.Red : cp > 0.75f ? Ui.Gold : Ui.Green).Entry("Maintenance", due ? "OVERDUE · PAYS 75%" : Mathf.RoundToInt((1 - cp) * s.CheckInterval(ac)) + " FLIGHTS TO CHECK",
                            s.Level("hangar") > 0 ? "Checked in your own hangar. A bigger hangar means longer between checks." : "No hangar: a contractor does the check at twice the price.",
                            cb == "Not needed yet" ? "FINE" : "CHECK\n<size=34>" + Format.Money(s.CheckCost(ac)) + "</size>", cb == "Not needed yet" ? null : cb, () => { if (s.DoCheck(ac)) { Sfx.Play("build"); Toast(pl.Name + " fleet checked and released"); } }, due ? Ui.Gold : (Color?)null);
                    }
                }
                var next = Content.Routes.Values.Where(r => !s.Signed(r.Id) && r.Stars > s.Stars && r.Id != s.Signature).OrderBy(r => r.Stars).FirstOrDefault();
                if (next != null) Ico("lock").Entry(Content.Airlines[next.Airline].Name, "AT " + next.Stars + " STARS", "\"" + Content.Airlines[next.Airline].Motto + "\"  They are watching how you run the place.", null, null, null);
            }
            else if (_tab == 3) ResearchSheet();
            else if (_tab == 4) EmpireSheet();
            else if (_tab == FriendsTab) FriendsSheet();
            else
            {
                if (s.State.crates > 0 || s.FreeCrateReady) CrewSection();
                Header("MANAGERS RUN A DEPARTMENT FOR YOU, EVEN WHILE YOU'RE AWAY");
                foreach (var id in Content.FacilityOrder)
                {
                    var d = Content.Facilities[id];
                    if (d.Group != "Services") continue;
                    bool hired = s.State.managers.Contains(id);
                    if (d.Group != "Services" || id == "hangar" || id == "cargo") continue;
                    int ml = s.ManagerLevel(id);
                    if (hired)
                        Pic("mgr_" + id, FacilityTint(id), ml + "").Entry(d.Name + " manager", "LEVEL " + ml, "Crews start the moment an aircraft parks and work " + (ml * 10) + "% faster. Training adds 10%.",
                            ml >= Sim.MaxManagerLevel ? null : "TRAIN\n<size=34>" + Format.Money(s.TrainCost(id)) + "</size>", s.TrainBlocked(id), () => { if (s.Train(id)) Toast(d.Name + " manager trained to level " + (ml + 1)); }, Ui.Blue);
                    else
                        Pic("mgr_" + id, FacilityTint(id)).Entry(d.Name + " manager", null, "No more tapping for this service, and its flights earn while the app is closed.",
                            "HIRE\n<size=34>" + Format.Money(s.ManagerCost(id)) + "</size>", s.HireBlocked(id), () => { if (s.Hire(id)) Toast(d.Name + " now runs itself"); }, Ui.Gold);
                }
                if (!(s.State.crates > 0 || s.FreeCrateReady)) CrewSection();
                Ico("clock", TintGold).Entry("Earning while away", null, "With every service on a route managed, that route keeps flying for up to " + Format.Time(s.OfflineCapSeconds) + " with the app closed. Right now: " + Format.Money(s.IdleRate() * 60) + " a minute.\n<color=#FFFFFFB0>Counted while away: each route's terms and slot, your fees, the airline's relationship, partnership and reputation, your own aircraft's upkeep, and a running boost. Not counted: rush hours, weather and day-report bonuses.</color>", null, null, null);
            }
            _sheetList.sizeDelta = new Vector2(0, _rowY);
        }

        void ResearchSheet()
        {
            var s = _sim;
            if (s.State.research != null)
            {
                var r = Content.ResearchById(s.State.research.id);
                Header("UNDER WAY");
                Ico("flask", TintGold).Entry(r.Name, Format.Time(s.ResearchLeft) + " LEFT", r.Blurb, "FINISH\n<size=34>" + Gems(s.ResearchSkipGems) + "</size>", s.State.gems < s.ResearchSkipGems ? "Not enough gems" : null,
                    () => { if (!TooSoon()) s.SkipResearch(); }, Ui.Blue);
            }
            foreach (var branch in Content.Research.Select(r => r.Branch).Distinct())
            {
                Header(branch.ToUpper());
                foreach (var r in Content.Research.Where(x => x.Branch == branch))
                {
                    if (s.Researched(r.Id)) { Ico("medal", TintGreen).Entry(r.Name, "DONE", r.Blurb, null, null, null); continue; }
                    if (s.State.research != null && s.State.research.id == r.Id) continue;
                    // Only the next project of a branch and the one after it are shown: the rest is a surprise.
                    if (r.Requires != null && !s.Researched(r.Requires) && Content.ResearchById(r.Requires).Requires != null && !s.Researched(Content.ResearchById(r.Requires).Requires)) continue;
                    Ico("flask", TintLab).Entry(r.Name, Format.Time(r.Seconds), r.Blurb, "RESEARCH\n<size=34>" + Format.Money(s.ResearchCost(r)) + "</size>", s.ResearchBlocked(r.Id),
                        () => { if (s.StartResearch(r.Id)) Toast("Research started: " + r.Name); }, Ui.Blue);
                }
            }
        }

        void SellRows()
        {
            var s = _sim;
            Header(s.Map.Name.ToUpper() + "  ·  " + s.State.wings + " WINGS (+" + Mathf.RoundToInt(s.State.wings * Content.WingBonus * 100) + "% income)");
            Ico("wings", TintGold).Entry("Sell your stake", s.Stars >= Content.SellStars ? "WORTH " + s.WingsOnSale + " WINGS" : null,
                "Sell this airport for Wings, which raise all income for good, and start a new one somewhere harder and richer. Research, gems and achievements stay with you."
                + (s.Stars < Content.SellStars ? " Reach " + Content.SellStars + " stars first." : ""), null, null, null);
            foreach (var m in Content.Maps)
            {
                if (m.Id == s.State.map) continue;
                bool run = s.State.mapsRun.Contains(m.Id);
                Ico("globe", TintAir).Entry(m.Name, run ? "RUN BEFORE" : m.WingsToOpen > 0 ? m.WingsToOpen + " WINGS" : null, m.Blurb + " " + m.Twist + "  Income x" + Format.Money(m.IncomeScale) + ".",
                    "MOVE", s.SellBlocked(m.Id), () => ConfirmSell(m), Ui.Gold);
            }
        }

        void EmpireSheet()
        {
            var s = _sim;
            Header("DAILY GIFT");
            Ico("calendar", TintSocial).Entry("Day " + (s.SignInIndex + 1) + " of 7", s.SignInReady ? null : "COME BACK TOMORROW", "A gift every day you play: " + string.Join(", ", Sim.SignInGems) + " gems. Miss a day and it starts again.",
                s.SignInReady ? "CLAIM\n<size=34>" + Sim.SignInGems[s.SignInIndex] + " gems</size>" : null, null, () => { int g = s.ClaimSignIn(); if (g > 0) Toast("Daily gift: +" + g + " gems"); }, Ui.Gold);
            Header("TODAY");
            for (int i = 0; i < s.State.tasks.Count; i++)
            {
                var task = s.State.tasks[i]; int k = i;
                bool done = task.progress >= task.target;
                Ico("tasks", task.claimed ? TintPlain : TintGreen).Bar(task.progress / System.Math.Max(1, task.target)).Entry(Sim.TaskText(task), task.claimed ? "CLAIMED" : Format.Money(task.progress) + " / " + Format.Money(task.target), "Reward: " + task.gems + " gems. New tasks every day.",
                    task.claimed ? null : "CLAIM\n<size=34>" + task.gems + " gems</size>", done ? null : "Not done yet", () => { if (s.ClaimTask(k)) Toast("+" + task.gems + " gems"); }, Ui.Blue);
            }
            if (s.Stars >= Content.SellStars) SellRows();
            {
                // The day report: yesterday's grade and bonus, and how today is going.
                var rep = s.State.report;
                int nowGrade = Sim.GradeIndex(s.DayScore);
                Header("DAY " + (s.FuelDay + 1) + (s.State.dayFlights > 0 ? "  ·  ON COURSE FOR GRADE " + Sim.Grades[nowGrade] : "") + (s.State.gradeStreak > 0 ? "  ·  STREAK " + s.State.gradeStreak : ""));
                if (rep == null)
                    Ico("medal", TintGold).Bar(s.DayPhase).Entry("Day report", "FIRST ONE AT 06:00", "Each day is graded on flights away on time, happy passengers, tanks that never run dry and a sound runway. Good grades pay a bonus on the day's takings.", null, null, null);
                else
                {
                    int gi = System.Array.IndexOf(Sim.Grades, rep.grade); int rg = s.ReportGems(rep);
                    var gt = gi <= 0 ? TintGold : gi == 1 ? TintGreen : gi == 2 ? TintAir : TintRed;
                    string body = rep.flights + " flights, " + Mathf.RoundToInt(100f * rep.onTime / Mathf.Max(1, rep.flights)) + "% on time  ·  took " + Format.Money(rep.income) + "  ·  passengers " + Format.Satisfied(rep.satisfaction)
                        + (rep.dry > 0 ? "  ·  " + rep.dry + " fuelled by a supplier" : "") + (rep.runway < Sim.WornAt ? "  ·  runway worn" : "");
                    int short_ = Sim.PointsToNextGrade(rep.score);
                    Ico("medal", gt).Bar(rep.score, gi <= 1 ? Ui.Green : gi == 2 ? Ui.Gold : Ui.Red).Entry("Day " + rep.day + " report", "GRADE " + rep.grade + "  ·  " + Mathf.RoundToInt(rep.score * 100) + " POINTS" + (short_ > 0 ? ", " + short_ + " SHORT OF " + Sim.Grades[gi - 1] : "") + (rep.streak > 1 ? "  ·  " + rep.streak + " GOOD DAYS RUNNING" : ""), body,
                        rep.claimed ? null : rep.bonus > 0 || rg > 0 ? "COLLECT\n<size=34>" + (rep.bonus > 0 ? Format.Money(rep.bonus) : "") + (rg > 0 ? (rep.bonus > 0 ? " + " : "") + rg + " gems" : "") + "</size>" : "OK", null,
                        () => { double got = s.ClaimReport(); Sfx.Play("confirm"); if (got > 0 || rg > 0) Toast("Day bonus: " + (got > 0 ? "+" + Format.Money(got) : "") + (rg > 0 ? "  +" + rg + " gems" : "")); }, gi <= 1 ? Ui.Gold : Ui.Blue);
                    // What cost the marks, biggest first, with the fix beside it; then how it compares with the day before.
                    foreach (var line in s.Coaching(rep))
                    {
                        string icon = line.Part == "ontime" ? "clock" : line.Part == "passengers" ? "users" : line.Part == "fuel" ? "fuel" : line.Part == "runway" ? "runway" : "chartbar";
                        var tint = line.Part == "change" ? TintLab : line.Lost >= 0.05f ? TintRed : TintGold;
                        string tag = line.Part == "change" ? null : "-" + Mathf.Max(1, Mathf.RoundToInt(line.Lost * 100)) + " POINTS";
                        string fix = line.Fix;
                        if (fix != null && Content.Facilities.ContainsKey(fix) && s.Level(fix) < Content.Facilities[fix].MaxLevel && s.Building(fix) == null)
                        {
                            var fd = Content.Facilities[fix];
                            Ico(icon, tint).Entry(line.Title, tag, line.Text, (s.Level(fix) > 0 ? "UPGRADE\n" : "BUILD\n") + "<size=34>" + Format.Money(s.Cost(fix)) + "</size>", s.UpgradeBlocked(fix),
                                () => { if (s.Upgrade(fix)) Toast(fd.Name + (s.Building(fix) != null ? ": the crew has started" : " upgraded to level " + s.Level(fix))); }, Ui.Green);
                        }
                        else Ico(icon, tint).Entry(line.Title, tag, line.Text, null, null, null);
                    }
                }
            }
            AmbitionSection();
            FinanceSection();
            var ev = s.CurrentEvent;
            Header("THIS WEEK'S EVENT  ·  ENDS IN " + Format.Time(s.EventLeft).ToUpper());
            int evClaimed = s.State.eventClaimed;
            string marks = string.Join("   ", ev.Targets.Select((tg, i) => (i < evClaimed ? "<color=#7BD88F>" : s.State.eventProgress >= tg ? "<color=#FFC83D>" : "<color=#FFFFFF80>") + Format.Money(tg) + " → " + ev.Gems[i] + " gems</color>"));
            // A week that changes the airport says how, and what to have ready (ticked or not).
            string prep = string.Join("   ", s.EventPrep.Select(p => (p.ready ? "<color=#7BD88F>" : "<color=#FF8070>") + p.what + (p.ready ? " (ready)" : " (not yet)") + "</color>"));
            string evBody = ev.Blurb + (ev.Effect != null ? "\n<color=#FFD24A>" + ev.Effect + "</color>" : "") + (prep.Length > 0 ? "\nBe ready: " + prep : "") + "\n" + marks
                + "\n<color=#FFFFFF80>Next week: " + s.NextEvent.Name + "</color>";
            Ico(ev.Id == "storm" ? "storm" : ev.Id == "cargo" ? "cargo" : "star", TintGold).Entry(ev.Name, Format.Money(s.State.eventProgress) + (evClaimed < ev.Targets.Length ? " / " + Format.Money(ev.Targets[evClaimed]) : " · ALL DONE"), evBody,
                evClaimed < ev.Targets.Length ? "CLAIM\n<size=34>" + ev.Gems[evClaimed] + " gems</size>" : null, s.EventWaiting > 0 ? null : "Not reached yet", () => { int g = s.ClaimEvent(); if (g > 0) Toast(ev.Name + ": +" + g + " gems"); }, Ui.Gold);
            Header("BOOST");
            if (s.AdOffered(AdReward.Boost) && s.AdFree)
                Ico("bolt", TintGreen).Entry("Boost", s.AdsLeft + " LEFT TODAY", "Express Lane: " + Content.BoostMinutes + " minutes of double income, no advert.", "BOOST", null,
                    () => { if (s.BoostByAd()) { Toast("Income doubled for " + Content.BoostMinutes + " minutes"); Telemetry.Feature("adpass_reward", "boost"); GameRoot.Instance.Save(); } }, Ui.Green);
            else if (s.AdOffered(AdReward.Boost) && Ads.Ready && Ads.OfferingNow("boost"))
                Ico("bolt", TintGreen).Entry("Boost for an advert", s.AdsLeft + " LEFT TODAY", "Watch a short advert for " + Content.BoostMinutes + " minutes of double income. Only if you want to: nothing here needs it.",
                    "WATCH", null, () => Ads.Show(watched =>
                    {
                        if (watched && s.BoostByAd()) { Toast("Income doubled for " + Content.BoostMinutes + " minutes"); GameRoot.Instance.Save(); }
                        else if (!watched) Toast("The advert wasn't finished, so there's no boost.");
                    }, "boost"), Ui.Green);
            else
                Ico("bolt", TintGreen).Entry("Boost for an advert", s.Boosted ? Format.Time(s.BoostLeft) + " LEFT" : null,
                    s.AdsLeft <= 0 ? "That's all the adverts for today: boosts are back tomorrow." : !s.AdOffered(AdReward.Boost) ? "The boost is full: it stacks up to 4 hours." : "No advert is ready just now. Look in again in a moment.",
                    null, null, null);

            if (s.Stars < Content.SellStars) SellRows();

            Header("SHOP" + (Store.Testing ? Store.Available ? " (TEST PURCHASES)" : " (NOT OPEN YET)" : Store.Available ? "" : " (CONNECTING TO " + Device.StoreName.ToUpper() + ")"));
            foreach (var prod in Sim.Products)
            {
                // A product the App Store doesn't offer yet (the Express Lane until it is set up there) isn't shown.
                if (prod.Id == Sim.AdPass && !Store.Testing && !s.Owns(prod.Id) && Store.Price(prod) == "...") continue;
                bool owned = prod.Once && s.Owns(prod.Id);
                var p = prod;
                // Every row says whether it is spent or kept, and opens the card that shows exactly what comes with it.
                string kind = owned ? "OWNED" : prod.Once ? "KEPT FOR GOOD" : prod.WarpHours > 0 ? "ONE USE" : "GEMS TO SPEND";
                string blurb = prod.Blurb;
                if (prod.WarpHours > 0) { var w = s.PreviewWarp(prod.WarpHours * 3600); blurb += " Right now: +" + Format.Money(w.Money) + (w.Finishes.Count > 0 ? " and " + w.Finishes.Count + (w.Finishes.Count == 1 ? " thing" : " things") + " finished" : "") + "."; }
                Ico(ShopPic(prod), TintGold).Entry(prod.Name, kind, blurb, owned ? null : "SEE\n<size=34>" + Store.Price(prod) + "</size>", null,
                    () => OpenOffer(p), Ui.Gold);
            }
            Ico("cart").Entry("Restore purchases", null, Device.Android ? "Brings back the Founder's Pack and Golden Runway on a new phone or tablet, bought with the same Google account." : "Brings back the Founder's Pack and Golden Runway on a new iPhone or iPad. Gems you bought travel with your iCloud save.", "RESTORE", null,
                () => Store.Restore(msg => { Toast(msg); _dirty = true; }), Ui.Card);
            PurchaseRecordRows();
            JournalSection();
            HallOfFameSection();
            Header("SETTINGS");
            Ico("sound").Entry("Sound", Sfx.Muted ? "OFF" : "ON", "Interface sounds and the airfield.", Sfx.Muted ? "TURN ON" : "TURN OFF", null, () => { Sfx.Muted = !Sfx.Muted; Telemetry.Setting("sound", !Sfx.Muted); }, Ui.Card);
            Ico("sound", TintSocial).Entry("Music", Sfx.Music ? "ON" : "OFF", "A calm loop by day and a quieter one after dark.", Sfx.Music ? "TURN OFF" : "TURN ON", null, () => { Sfx.Music = !Sfx.Music; Telemetry.Setting("music", Sfx.Music); }, Ui.Blue);
            Ico("gamepad", TintSocial).Entry("Vibration", Taps.On ? "ON" : "OFF", "A light tap under your finger for buttons, a firmer one for building and dispatching, and a buzz for good news.", Taps.On ? "TURN OFF" : "TURN ON", null, () => { Taps.On = !Taps.On; Telemetry.Setting("vibration", Taps.On); }, Ui.Blue);
            Ico("bolt", TintSocial).Entry("Battery saver", FrameBudget.BatterySaver ? "ON" : "OFF", "30 frames a second instead of 60: a cooler phone and a longer charge.", FrameBudget.BatterySaver ? "TURN OFF" : "TURN ON", null, () => { FrameBudget.BatterySaver = !FrameBudget.BatterySaver; Telemetry.Setting("batterySaver", FrameBudget.BatterySaver); }, Ui.Blue);
            Ico("chartbar").Entry("Share anonymous play statistics", Telemetry.Sharing ? "ON" : "OFF", "Tells us where players get stuck and what they use: the tutorial, goals and stars reached, features tried, which product a purchase was for (never prices or payment details), errors, frame rate. Nothing about you, no tracking.", Telemetry.Sharing ? "TURN OFF" : "TURN ON", null, () => { Telemetry.Sharing = !Telemetry.Sharing; Telemetry.Setting("statistics", Telemetry.Sharing); }, Ui.Card);
            Ico("bell").Entry("Reminders", Reminders.On ? "ON" : "OFF", "A notification when the builders or research finish, a free crate is ready, or the airport has earned all it can.", Reminders.On ? "TURN OFF" : "TURN ON", null, () => { Reminders.On = !Reminders.On; Telemetry.Setting("reminders", Reminders.On); }, Ui.Card);
            if (Ads.PrivacyOptionsRequired) Ico("eye", TintSocial).Entry("Advert privacy choices", null, "Change what you agreed to for the adverts you choose to watch.", "OPEN", null, () => Ads.ShowPrivacyOptions(m => { if (m != null) Toast(m); }), Ui.Card);
            if (Device.Android) PlayGamesRows();
            else Ico("cloud", TintAir).Entry("iCloud save", CloudSave.Available ? "ON" : "OFF", CloudSave.Available ? "Your airport is kept in your own iCloud and follows you to a new phone." + (CloudSave.LastPushed > 0 ? " Last saved " + Format.Time(System.Math.Max(0, SaveSystem.Now - CloudSave.LastPushed)) + " ago." : "")
                : "Sign in to iCloud in the iPhone's Settings to keep your airport safe and move it to a new phone.", null, null, null);
            Ico("star", TintGold).Entry("Rate Crosswind", null, "Enjoying the game? A rating on " + Device.StoreName + " helps other players find it.", "RATE", null, () => { Telemetry.Track("Rate.settingsTapped"); OpenStoreReview(); }, Ui.Gold);
            Ico("lock", TintSocial).Entry("Privacy policy", null, "What the game keeps, what it sends and what it never does.", "READ", null, () => Application.OpenURL(PrivacyUrl), Ui.Card);
            Ico("book", TintSocial).Entry("Help and support", null, "Questions, a purchase that went wrong, or an idea for the airport.", "OPEN", null, () => Application.OpenURL(SupportUrl), Ui.Card);
            Ico("pen", TintSocial).Entry("Send feedback", null, "Report a problem or suggest something. Opens an email to " + FeedbackInbox + " with your version and phone filled in.", "WRITE", null, FileAReport, Ui.Card);
            Ico("trash", TintRed).Entry("Erase everything", null, "Deletes your airports, team and progress from this device" + (Device.Android ? (PlayHangar.SignedIn ? " and from your Google Play Games save" : "") : " and from your iCloud") + ", and gives the statistics a new anonymous id. This can't be undone.", "ERASE", null, ConfirmErase, Ui.Red);
            Header("CREDITS");
            Ico("users", TintSocial).Entry("People, vehicles and buildings", "CC0", "Characters and cars by Quaternius. Ground and floor textures and the sky from Poly Haven and ambientCG. Interface sounds and small icons by Kenney. Aircraft, airport vehicles and buildings are our own.", null, null, null);
            Ico("pen").Entry("Icons and lettering", null, "Flat glyphs from Font Awesome Free (CC BY 4.0, fontawesome.com). Lettering in Barlow by Jeremy Tribby (SIL Open Font License).", null, null, null);
            Ico("couch", TintGold).Entry("Terminal furniture", "CC BY / CC0", "Free 3D models, recoloured and slimmed for the game. CC0: Kenney (Furniture Kit, Mini Market, Mini Arcade, Food Kit, Nature Kit, City Kit Roads), Quaternius. CC BY 3.0, via poly.pizza: Poly by Google (the fountain, slide, swing, fish and corals, soft toys, luggage, model aircraft and more), J-Toastie (ATM), jeremy (piano), Josh (baggage belts), dook (security scanners).", null, null, null);
            Ico("star", TintGold).Entry("Picture icons", "CC BY / CC0", "Renders of free 3D models. CC BY 3.0, via poly.pizza: Poly by Google (most of them), Casey Tumbers (trophy), Tom\u00e1\u0161 Bayer (calendar), William Murphy (clipboard), jeremy (hammer). CC BY 4.0, via Sketchfab: abass20 (control tower), rikugo.studio (chart). CC0: Quaternius, Kenney, CreativeTrio.", null, null, null);
            Ico("sound").Entry("The terminal's murmur", "CC0", "Made from a recording inside Tocumen airport, Panama, by Wilfredor (Wikimedia Commons). The music and the airfield's sounds are made in code.", null, null, null);
            Ico("star", TintGold).Entry("Crosswind", "RUSHING TECHNOLOGIES", "Thank you for playing.", null, null, null);
            Header("ACHIEVEMENTS");
            foreach (var a in Sim.Achievements.OrderBy(a => s.AchievementClaimed(a) ? 2 : s.AchievementDone(a) ? 0 : 1))
            {
                bool claimed = s.AchievementClaimed(a), done = s.AchievementDone(a);
                Ico("trophy", TintGold).Bar(System.Math.Min(a.Target, a.Progress(s)) / a.Target, Ui.Gold).Entry(a.Name, claimed ? "CLAIMED" : Format.Money(System.Math.Min(a.Target, a.Progress(s))) + " / " + Format.Money(a.Target), a.Text,
                    claimed ? null : "CLAIM\n<size=34>" + a.Gems + " gems</size>", done ? null : "Not done yet", () => { if (s.ClaimAchievement(a.Id)) Toast(a.Name + ": +" + a.Gems + " gems"); }, Ui.Blue);
            }
        }

        RectTransform _confirm;

        /// <summary>Selling is for good: say what goes and what stays, and ask.</summary>
        void ConfirmSell(MapDef m)
        {
            if (_confirm != null) Destroy(_confirm.gameObject);
            _confirm = Ui.Img("Confirm", _root, new Color(0, 0, 0, 0.7f)).rectTransform;
            _confirm.Fill(); _confirm.GetComponent<Image>().raycastTarget = true;
            var options = _sim.PerkOptions(m.Id);
            if (_perkPick >= options.Count) _perkPick = 0;
            float optH = 104, listH = options.Count * (optH + 8);
            var box = Ui.Img("Box", _confirm, Ui.Panel, true).rectTransform;
            box.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1060, Mathf.Min(840, 470 + (options.Count > 0 ? 54 + listH : 0))));
            Ui.Label("T", box, "MOVE TO " + m.Name.ToUpper() + "?", 54, Color.white).rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -26), new Vector2(980, 70));
            var say = Ui.Label("B", box, "You sell " + _sim.Map.Name + " for <color=#FFC83D>" + _sim.WingsOnSale + " Wings</color> (+" + Mathf.RoundToInt(_sim.WingsOnSale * Content.WingBonus * 100) + "% income, for good).\n"
                + "Its buildings, routes, managers and money stay behind. Your Wings, gems, research and achievements come with you.\n<color=#FFFFFF>" + m.Twist + "</color>", 30, Ui.Dim, TextAnchor.UpperCenter, false);
            say.rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -104), new Vector2(980, 170));
            say.resizeTextForBestFit = true; say.resizeTextMinSize = 20; say.resizeTextMaxSize = 30;
            // One piece of this airport comes along: pick which.
            if (options.Count > 0)
            {
                Ui.Label("H", box, "TAKE ONE THING WITH YOU", 28, new Color(0.45f, 0.8f, 1f), TextAnchor.MiddleLeft).rectTransform.Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(44, -284), new Vector2(700, 40));
                for (int i = 0; i < options.Count; i++)
                {
                    int k = i; var o = options[i]; bool on = i == _perkPick;
                    var row = Ui.Button("Perk", box, null, on ? new Color(0.16f, 0.3f, 0.2f, 1f) : new Color(1, 1, 1, 0.06f), () => { _perkPick = k; Sfx.Play("click", 0.5f); ConfirmSell(m); }, 20);
                    var rt = (RectTransform)row.transform;
                    rt.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -330 - i * (optH + 8)), new Vector2(980, optH));
                    var edge = Ui.Img("Edge", rt, on ? Ui.Green : new Color(1, 1, 1, 0.15f), true).rectTransform; edge.anchorMin = new Vector2(0, 0); edge.anchorMax = new Vector2(0, 1); edge.offsetMin = Vector2.zero; edge.offsetMax = new Vector2(10, 0);
                    var dot = Ui.Img("Dot", rt, on ? Ui.Green : new Color(1, 1, 1, 0.14f), true).rectTransform; dot.Place(new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(28, 0), new Vector2(54, 54));
                    var ic = Ui.Img("Ic", dot, on ? Color.white : Ui.Dim); ic.sprite = Ui.Ic(o.Kind == Sim.PerkManager ? "manager" : o.Kind == Sim.PerkRoute ? "star" : "layers"); ic.preserveAspect = true; ic.rectTransform.Fill(9); ic.raycastTarget = false;
                    var name = Ui.Label("N", rt, o.Name, 32, on ? Color.white : new Color(1, 1, 1, 0.85f), TextAnchor.UpperLeft);
                    name.rectTransform.Fill(); name.rectTransform.offsetMin = new Vector2(100, 0); name.rectTransform.offsetMax = new Vector2(-16, -8); name.raycastTarget = false;
                    var text = Ui.Label("X", rt, o.Text, 24, Ui.Dim, TextAnchor.UpperLeft, false);
                    text.rectTransform.Fill(); text.rectTransform.offsetMin = new Vector2(100, 6); text.rectTransform.offsetMax = new Vector2(-16, -46); text.raycastTarget = false;
                    text.resizeTextForBestFit = true; text.resizeTextMinSize = 16; text.resizeTextMaxSize = 24; text.verticalOverflow = VerticalWrapMode.Truncate;
                }
            }
            var yes = Ui.Button("Yes", box, "SELL AND MOVE", Ui.Gold, () =>
            {
                KeepPhotoHere();
                var pick = _perkPick >= 0 && _perkPick < options.Count ? options[_perkPick] : null;
                if (_sim.SellAndMove(m.Id, pick != null ? pick.Kind : "", pick != null ? pick.Arg : ""))
                {
                    Toast("Welcome to " + m.Name + (pick != null ? ". " + pick.Name + " came with you" : "")); _toastT = 5f;
                    Telemetry.Feature("relocation_perk", pick != null ? pick.Kind : "none");
                    GameRoot.Instance.Save(); OpenTab(-1);
                    GoInside(false); CameraRig.Instance.StartAt(CameraRig.HomeFocus, CameraRig.HomeDistance);      // the new field, not wherever the old one was left
                }
                Destroy(_confirm.gameObject); _confirm = null;
            }, 44);
            ((RectTransform)yes.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(300, 28), new Vector2(400, 104));
            yes.GetComponentInChildren<Text>().color = Ui.Ink;
            var no = Ui.Button("No", box, "STAY", Ui.Off, () => { Destroy(_confirm.gameObject); _confirm = null; }, 44);
            ((RectTransform)no.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(-330, 28), new Vector2(340, 104));
            // One last picture for the hall of fame: the final departure, then back to this card.
            var last = Ui.Button("Last", box, null, Ui.Blue, () => { Destroy(_confirm.gameObject); _confirm = null; OpenTab(-1); FinalPhoto(m); }, 30);
            ((RectTransform)last.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(-40, 28), new Vector2(230, 104));
            var cam = Ui.Img("Ic", last.transform, Color.white); cam.sprite = Ui.Ic("camera"); cam.preserveAspect = true; cam.raycastTarget = false;
            cam.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(18, 4), new Vector2(46, 46));
            var lt = Ui.Label("T", last.transform, _sim.State.photoNote == "The final departure" ? "LAST PHOTO\nTAKEN" : "LAST\nPHOTO", 28, Color.white); lt.raycastTarget = false;
            lt.rectTransform.Fill(); lt.rectTransform.offsetMin = new Vector2(66, 12); lt.rectTransform.offsetMax = new Vector2(-8, -6); lt.resizeTextForBestFit = true; lt.resizeTextMinSize = 16; lt.resizeTextMaxSize = 28;
        }
        int _perkPick;

        void ConfirmErase()
        {
            if (_confirm != null) Destroy(_confirm.gameObject);
            _confirm = Ui.Img("Confirm", _root, new Color(0, 0, 0, 0.7f)).rectTransform;
            _confirm.Fill(); _confirm.GetComponent<Image>().raycastTarget = true;
            var box = Ui.Img("Box", _confirm, Ui.Panel, true).rectTransform;
            box.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(920, 620));
            Ui.Label("T", box, "ERASE EVERYTHING?", 58, Color.white).rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -40), new Vector2(840, 80));
            Ui.Label("B", box, "Every airport, your team, gems, Wings and research are deleted from this device" + (Device.Android ? (PlayHangar.SignedIn ? " and from your Google Play Games save" : "") : " and from your iCloud") + ".\n\nYou start again with a grass strip. This can't be undone.", 36, Ui.Dim, TextAnchor.UpperCenter, false)
                .rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -140), new Vector2(820, 280));
            var yes = Ui.Button("Yes", box, "ERASE", Ui.Red, () =>
            {
                Destroy(_confirm.gameObject); _confirm = null;
                Telemetry.Forget();
                GameCenter.Forget();
                GameRoot.Instance.Restart();
            }, 46);
            ((RectTransform)yes.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(210, 50), new Vector2(400, 120));
            var no = Ui.Button("No", box, "KEEP IT", Ui.Green, () => { Destroy(_confirm.gameObject); _confirm = null; }, 46);
            ((RectTransform)no.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(-210, 50), new Vector2(400, 120));
        }

        // ------------------------------------------------------------------ a newer save on another device

        /// <summary>Another device saved since this one last looked: ask which airport to continue, never overwrite either unasked.</summary>
        public void OfferCloud()
        {
            var cloud = GameRoot.Instance.PendingCloud; var meta = GameRoot.Instance.PendingMeta;
            if (cloud == null || _cloud != null || GameRoot.Guesting) return;
            _cloud = Ui.Img("Cloud", _root, new Color(0, 0, 0, 0.7f)).rectTransform;
            _cloud.Fill(); _cloud.GetComponent<Image>().raycastTarget = true;
            var box = Ui.Img("Box", _cloud, Ui.Panel, true).rectTransform;
            box.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(920, 700));
            Ui.Label("T", box, Device.Android ? "CONTINUE YOUR SAVED AIRPORT?" : "CONTINUE FROM YOUR OTHER DEVICE?", 52, Color.white).rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -40), new Vector2(840, 80));
            int theirs = meta != null ? meta.Stars : new Sim(cloud).Stars;
            Ui.Label("B", box, (Device.Android ? "Your Google Play Games account has a saved airport:" : "iCloud has a newer save from another device:") + "\n<color=#FFC83D>" + theirs + (theirs == 1 ? " star" : " stars") + "</color>, saved " + Format.Time(System.Math.Max(0, SaveSystem.Now - cloud.savedAt)) + " ago.\n\n"
                + "This device has a <color=#FFC83D>" + _sim.Stars + "-star</color> airport.\n\nThe one you don't pick is replaced.", 36, Ui.Dim, TextAnchor.UpperCenter, false)
                .rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -140), new Vector2(820, 360));
            Telemetry.Track("Cloud.offered", ("Cloud.stars", theirs.ToString(System.Globalization.CultureInfo.InvariantCulture)), ("Cloud.localStars", _sim.Stars.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            var yes = Ui.Button("Yes", box, Device.Android ? "USE SAVED" : "USE ICLOUD", Ui.Blue, () => { Telemetry.Track("Cloud.choice", ("Cloud.kept", "cloud")); GameRoot.Instance.ResolveCloud(cloud, true); }, 44);
            ((RectTransform)yes.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(210, 50), new Vector2(400, 120));
            var no = Ui.Button("No", box, "KEEP THIS ONE", Ui.Off, () => { Telemetry.Track("Cloud.choice", ("Cloud.kept", "local")); GameRoot.Instance.ResolveCloud(cloud, false); }, 44);
            ((RectTransform)no.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(-210, 50), new Vector2(400, 120));
        }

        public void CloseCloudOffer()
        {
            if (_cloud != null) Destroy(_cloud.gameObject);
            _cloud = null;
        }

        RectTransform _cloud;

        // ------------------------------------------------------------------ welcome back

        /// <summary>Shows what the airport earned while the app was closed, if it earned anything worth a card.</summary>
        public void OfferAway()
        {
            if (GameRoot.Guesting) return;
            double away = _sim.AwayFor;
            double earned = _sim.AwayOwed;      // settled on return and kept in the save: exactly what COLLECT pays
            // Nothing worth a card, or a few minutes away (not an occasion): pay it and say so quietly.
            if (away < 600 || earned < 1)
            {
                double got = _sim.CollectAway();
                GameRoot.Instance.Save();
                if (got >= 1 && away >= 60) Toast("While you were away: +" + Format.Money(got));
                if (_sim.State.tutorialDone && _sim.SignInReady && away >= 600) { int day = _sim.SignInIndex + 1, gift = _sim.ClaimSignIn(); if (gift > 0) { Toast("Day " + day + "'s gift: +" + gift + " gems"); GameRoot.Instance.Save(); } }
                return;
            }
            int giftDay = _sim.SignInIndex + 1, giftGems = _sim.SignInReady ? _sim.ClaimSignIn() : 0;
            if (_away != null) Destroy(_away.gameObject);
            _away = Ui.Img("Away", _root, new Color(0, 0, 0, 0.72f)).rectTransform;
            _away.Fill(); _away.GetComponent<Image>().raycastTarget = true;
            var box = Ui.ArtImg("Box", _away, "panel", Color.white).rectTransform;
            box.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(940, 660));
            var back = Ui.Img("Back", box, new Color(0.07f, 0.1f, 0.15f, 1f), true).rectTransform; back.Fill(10);      // the panel art is glass: this card must not be
            var plate = Ui.ArtImg("Plate", box, "plate", Color.white).rectTransform;
            plate.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 0.5f), new Vector2(0, -6), new Vector2(640, 104));
            Ui.Label("T", plate, "WELCOME BACK", 54, Color.white).rectTransform.Fill();
            Ui.Label("S", box, "Your managers kept the airport running for " + Format.Time(System.Math.Min(away, _sim.OfflineCapSeconds)) + (away > _sim.OfflineCapSeconds ? " (the most they can without you)" : ""), 34, Ui.Dim, TextAnchor.MiddleCenter, false)
                .rectTransform.Place(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -84), new Vector2(800, 100));
            var rays = Ui.ArtImg("Rays", box, "rays", new Color(1f, 0.82f, 0.3f, 0.22f), 0).rectTransform;
            rays.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 16), new Vector2(520, 520));
            rays.gameObject.AddComponent<Spin>().Speed = 14;
            var coin = Ui.ArtImg("Coin", box, "coin", Color.white, 0).rectTransform;
            coin.Place(new Vector2(0.5f, 0.5f), new Vector2(1, 0.5f), new Vector2(-150, 16), new Vector2(120, 120));
            // What COLLECT puts in the bank account: with a loan out, the bank's share is shown, not paid out as if it were the airport's.
            double bank = _sim.BankShare(earned);
            var m = Ui.Label("M", box, "+" + Format.Money(earned - bank), 120, Ui.Gold, TextAnchor.MiddleLeft);
            if (bank >= 1) Ui.Label("Bank", box, "after " + Format.Money(bank) + " to the bank toward your loan", 28, Ui.Dim)
                .rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, -100), new Vector2(800, 40));
            m.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0, 0.5f), new Vector2(-130, 16), new Vector2(560, 150));
            Outline(m);
            if (giftGems > 0) { var gl = Ui.Label("Gift", box, "Day " + giftDay + "'s gift: +" + giftGems + " gems", 34, new Color(0.56f, 0.82f, 1f)); gl.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, bank >= 1 ? 110 : -92), new Vector2(800, 48)); GameRoot.Instance.Save(); }
            var ok = Ui.Button("Collect", box, "COLLECT", Ui.Green, () =>
            {
                double got = _sim.CollectAway();
                GameRoot.Instance.Save();
                Destroy(_away.gameObject); _away = null;
                if (got > 0) { Reward(got, 0); Sfx.Play("claim"); }
            }, 56);
            ((RectTransform)ok.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 46), new Vector2(520, 124));
            // Twice over for a short advert, if the player wants one: the two buttons side by side.
            if (_sim.AdOffered(AdReward.Double) && _sim.AdFree)
            {
                // The Express Lane: the same doubling, no advert.
                ((RectTransform)ok.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(-218, 46), new Vector2(410, 124));
                var twice = Ui.Button("Double", box, "DOUBLE IT\n<size=30>EXPRESS LANE</size>", Ui.Gold, () =>
                {
                    double got = _sim.CollectAwayByAd();
                    if (got <= 0) return;
                    Telemetry.Feature("adpass_reward", "double_away");
                    GameRoot.Instance.Save();
                    Destroy(_away.gameObject); _away = null;
                    Reward(got, 0); Sfx.Play("claim");
                }, 44);
                ((RectTransform)twice.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(218, 46), new Vector2(410, 124));
            }
            else if (_sim.AdOffered(AdReward.Double) && Ads.Ready)
            {
                Ads.Offering("double_away");
                ((RectTransform)ok.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(-218, 46), new Vector2(410, 124));
                var twice = Ui.Button("Double", box, "DOUBLE IT\n<size=30>WATCH AN ADVERT</size>", Ui.Gold, () =>
                    Ads.Show(watched =>
                    {
                        if (!watched) { Toast("The advert wasn't finished: collect, or try again."); return; }
                        double got = _sim.CollectAwayByAd();
                        if (got <= 0) return;
                        GameRoot.Instance.Save();
                        Destroy(_away.gameObject); _away = null;
                        Reward(got, 0); Sfx.Play("claim");
                    }, "double_away"), 44);
                ((RectTransform)twice.transform).Place(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(218, 46), new Vector2(410, 124));
            }
        }

        // ------------------------------------------------------------------ finance

        static readonly string[] IncomeName = { "Landing fees", "Passenger fees", "Fuel", "Shops and food", "Cargo" };

        void FinanceSection()
        {
            var s = _sim;
            Header("FINANCE");
            int next = (s.FeeLevel + 1) % 5;
            Ico("tag", TintGold).Entry("Fee policy: " + Sim.FeeName[s.FeeLevel], null, Sim.FeeBlurb(s.FeeLevel), "SWITCH TO\n<size=24>" + Sim.FeeName[next] + "</size>", s.FeeBlocked(next),
                () => { if (s.SetFees(next)) Toast("Fees: " + Sim.FeeName[next].ToLower() + ". " + Sim.FeeBlurb(next)); }, Ui.Blue);
            if (s.InDebt)
                Ico("bank", TintRed).Entry("Loan", "OWED " + Format.Money(s.State.loanOwed), "The bank takes " + Mathf.RoundToInt((float)Sim.LoanShare * 100) + "% of every payment until it is repaid (" + Mathf.RoundToInt((float)(1 - s.State.loanOwed / System.Math.Max(1, s.State.loanTotal)) * 100) + "% done). Pay it off early from cash.",
                    "REPAY", s.State.money >= 1 ? null : "No cash", () => { if (!TooSoon() && s.RepayLoan()) Sfx.Play("coin", 0.6f); }, Ui.Gold);
            else
                foreach (var l in Sim.Loans)
                {
                    var loan = l;
                    Ico("bank", TintGreen).Entry(l.Name, "+" + Format.Money(s.LoanAmount(l)), "Cash now; " + Format.Money(System.Math.Floor(s.LoanAmount(l) * l.Interest)) + " back, taken as a fifth of every payment.", "BORROW", s.LoanBlocked(l),
                        () => { double a = s.LoanAmount(loan); if (!TooSoon() && s.TakeLoan(loan.Id)) { Reward(a, 0); Sfx.Play("coin", 0.7f); } }, Ui.Green);
                }
            double total = s.State.incomeBy.Sum();
            if (total > 0)
            {
                var parts = new System.Collections.Generic.List<string>();
                for (int i = 0; i < 5; i++) if (s.State.incomeBy[i] > 0) parts.Add(IncomeName[i] + " " + Mathf.RoundToInt((float)(s.State.incomeBy[i] / total * 100)) + "%");
                Ico("pie", TintLab).Entry("Where the money comes from", Format.Money(total), string.Join("  ·  ", parts), null, null, null);
            }
        }
    }
}
