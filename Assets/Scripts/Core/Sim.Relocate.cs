using System;
using System.Collections.Generic;
using System.Linq;

namespace Crosswind.Core
{
    /// <summary>One thing that can be taken along when an airport is sold.</summary>
    public sealed class PerkOption { public string Kind, Arg, Name, Text; }

    /// <summary>
    /// The relocation perk: one piece of the airport being sold comes along to the next. A manager (hired there from
    /// the first minute, at the level they had), a signature route (it can be signed at the new airport whatever its
    /// star rating, and pays a quarter more), or the terminal's blueprint (the first pieces of each kind cost half,
    /// up to as many as the old terminal had, and BUILD FROM BLUEPRINT sets them where they stood). The choice is
    /// made on the sale's card; the next sale replaces it.
    /// </summary>
    public sealed partial class Sim
    {
        public const string PerkManager = "manager", PerkRoute = "route", PerkBlueprint = "blueprint";
        public const double SignaturePay = 1.25;
        public const double BlueprintPrice = 0.5;

        public string Perk { get { return State.perk ?? ""; } }
        /// <summary>The route that came along as this airport's signature (null: none).</summary>
        public string Signature { get { return Perk == PerkRoute && !string.IsNullOrEmpty(State.perkArg) && Content.Routes.ContainsKey(State.perkArg) ? State.perkArg : null; } }
        public double SignatureBonus(RouteDef r) { return r.Id == Signature ? SignaturePay : 1; }

        /// <summary>What this airport has that could come along: each manager, its best routes, and its terminal.</summary>
        public List<PerkOption> PerkOptions() { return PerkOptions(null); }

        /// <summary>The same, for a move to <paramref name="toMap"/>: a route whose aircraft that airport's runway can
        /// never take (a Leviathan at Coral Cay) is not offered as the signature route.</summary>
        public List<PerkOption> PerkOptions(string toMap)
        {
            var list = new List<PerkOption>();
            var dest = toMap == null ? null : Content.Maps.Find(x => x.Id == toMap);
            int room = dest != null ? dest.MaxRunway : int.MaxValue;
            foreach (var m in State.managers.Where(x => Array.IndexOf(Content.Departments, x) >= 0).OrderByDescending(ManagerLevel).ThenBy(x => Array.IndexOf(Content.Departments, x)).Take(1))
                list.Add(new PerkOption { Kind = PerkManager, Arg = m, Name = "Your " + Content.Facilities[m].Name.ToLower() + " manager",
                    Text = "Level " + ManagerLevel(m) + ". Already hired at the new airport: that service runs itself from the day its depot is built." });
            var route = State.contracts.Select(c => Content.Routes[c.route]).Where(r => r.Airline != "own" && !Content.IsContractRoute(r.Id) && Content.Aircraft[r.Class].RunwayLevel <= room)
                .OrderByDescending(r => FlightValue(r) * r.FlightsPerHour).ThenBy(r => r.Id).FirstOrDefault();
            if (route != null)
                list.Add(new PerkOption { Kind = PerkRoute, Arg = route.Id, Name = route.Destination + " with " + Content.Airlines[route.Airline].Name,
                    Text = "Your signature route. It can be signed at the new airport whatever its star rating, as soon as the runway and crews can take it, and pays " + Math.Round((SignaturePay - 1) * 100) + "% more there." });
            if (State.terminal.Count > 0)
                list.Add(new PerkOption { Kind = PerkBlueprint, Arg = "", Name = "The terminal's blueprint",
                    Text = State.terminal.Count + " pieces. At the new airport each costs half, and one button sets them where they stand now." });
            return list;
        }

        /// <summary>Applied by <see cref="SellAndMove(string, string, string)"/> once the new airport's state is in place.</summary>
        void CarryPerk(string kind, string arg, int managerLevel, List<PlacedAmenity> terminal)
        {
            State.perk = ""; State.perkArg = ""; State.blueprint = new List<PlacedAmenity>();
            switch (kind)
            {
                case PerkManager:
                    if (managerLevel <= 0) return;
                    State.perk = kind; State.perkArg = arg;
                    State.managers.Add(arg);
                    if (managerLevel > 1) State.managerLevels.Add(new LevelEntry { id = arg, level = managerLevel });
                    return;
                case PerkRoute:
                    if (!Content.Routes.ContainsKey(arg)) return;
                    State.perk = kind; State.perkArg = arg;
                    return;
                case PerkBlueprint:
                    if (terminal.Count == 0) return;
                    State.perk = kind;
                    State.blueprint = terminal.Select(p => new PlacedAmenity { id = p.id, x = p.x, z = p.z, rot = p.rot, level = 1 }).ToList();
                    return;
            }
        }

        // ------------------------------------------------------------------ the blueprint

        /// <summary>Pieces of this kind still to come at the blueprint's price.</summary>
        public int BlueprintOwed(string id) { return Perk != PerkBlueprint ? 0 : Math.Max(0, State.blueprint.Count(p => p.id == id) - Placed(id)); }

        /// <summary>Blueprint pieces not standing yet (nothing of that kind on that spot).</summary>
        public List<PlacedAmenity> BlueprintLeft
        {
            get
            {
                if (Perk != PerkBlueprint) return NoPieces;
                return State.blueprint.Where(b => AmenityById(b.id) != null && BlueprintOwed(b.id) > 0 && !State.terminal.Exists(p => p.id == b.id && p.x == b.x && p.z == b.z)).ToList();
            }
        }
        static readonly List<PlacedAmenity> NoPieces = new List<PlacedAmenity>();

        /// <summary>What setting down everything the blueprint can place this moment would cost, and how many pieces that is.</summary>
        public double BlueprintCost(out int pieces)
        {
            pieces = 0; double cost = 0, money = State.money;
            var counted = new Dictionary<string, int>();
            foreach (var b in BlueprintLeft)
            {
                var d = AmenityById(b.id);
                if (Stars < d.Stars || !FloorFree(d, b.x, b.z, b.rot)) continue;
                int n; counted.TryGetValue(b.id, out n);
                double c = Math.Floor(d.Cost * Math.Pow(1.45, Placed(b.id) + n) * Map.CostScale * (1 - Math.Min(0.6, Fx(Effect.BuildDiscount))) * BlueprintPrice);
                if (cost + c > money) continue;
                cost += c; pieces++; counted[b.id] = n + 1;
            }
            return cost;
        }

        /// <summary>Sets down every blueprint piece there is room, rating and money for, where it stood. Returns how many.</summary>
        public int BuildBlueprint()
        {
            int built = 0;
            foreach (var b in BlueprintLeft)
                if (BlueprintOwed(b.id) > 0 && Place(b.id, b.x, b.z, b.rot)) built++;
            return built;
        }
    }
}
