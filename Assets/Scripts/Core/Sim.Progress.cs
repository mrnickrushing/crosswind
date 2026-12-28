using System;
using System.Collections.Generic;
using System.Linq;

namespace Crosswind.Core
{
    /// <summary>What lasts: research, manager levels, the income boost, and selling up to open the next airport.</summary>
    public sealed partial class Sim
    {
        public MapDef Map { get { return Content.Maps.Find(m => m.Id == State.map) ?? Content.Maps[0]; } }

        /// <summary>The total of one effect from finished research, this map's twist and the team on duty.</summary>
        public float Fx(Effect e)
        {
            float v = 0;
            foreach (var id in State.researched) { var r = Content.ResearchById(id); if (r != null && r.Effect == e) v += r.Value; }
            switch (State.map)
            {
                case "coral": if (e == Effect.Retail) v += 1f; break;
                case "dune": if (e == Effect.FuelMargin) v += 0.5f; break;
                case "polar": if (e == Effect.LandingFee) v += 1f; break;
                case "metro": if (e == Effect.Demand) v += 1f; break;
            }
            return v + CrewFx(e);
        }

        public bool Boosted { get { return _boostAs != 0 ? _boostAs > 0 : RealNow() < State.boostUntil; } }
        /// <summary>For working out a payout over a time a boost only partly covered: 1 counts as boosted, -1 as not,
        /// 0 as the clock says.</summary>
        int _boostAs;
        public double BoostLeft { get { return Math.Max(0, State.boostUntil - RealNow()); } }

        /// <summary>Everything that multiplies what the airport earns: the map, research, Wings, and a running boost.</summary>
        public double IncomeScale
        {
            get { return Map.IncomeScale * (1 + Fx(Effect.Income)) * (1 + State.wings * Content.WingBonus) * (Boosted ? Content.BoostScale : 1) * (Owns("crosswind.double") ? 2 : 1); }
        }

        /// <summary>The car park and transit: money every second, flights or not.</summary>
        public double ParkingRate { get { return Level("parking") * 0.4 * Stars * IncomeScale; } }

        public double OfflineCapSeconds { get { return (Content.OfflineHours + Fx(Effect.OfflineHours)) * 3600; } }

        /// <summary>Adds money and keeps the books (the smoothed rate only follows what the airport itself earns).</summary>
        void Earn(double amount, bool operating)
        {
            if (amount <= 0) return;
            State.money += amount;
            State.today.earned += amount;
            State.lifetimeEarned += amount;
            State.sessionEarned += amount;
            Count("earn", amount);
            if (operating) State.incomeRate += amount * Math.Log(2) / 60.0;
        }

        // ------------------------------------------------------------------ manager levels

        public int ManagerLevel(string facility)
        {
            if (!State.managers.Contains(facility)) return 0;
            var e = State.managerLevels.Find(l => l.id == facility);
            return e != null ? e.level : 1;
        }

        public const int MaxManagerLevel = 10;
        public double TrainCost(string facility) { return Math.Floor(ManagerCost(facility) * Math.Pow(3, ManagerLevel(facility))); }

        public string TrainBlocked(string facility)
        {
            if (!State.managers.Contains(facility)) return "Hire them first";
            if (ManagerLevel(facility) >= MaxManagerLevel) return "Fully trained";
            if (State.money < TrainCost(facility)) return "Need " + Format.Money(TrainCost(facility) - State.money) + " more";
            return null;
        }

        /// <summary>Trains a manager: their department's crews work 10% faster per level.</summary>
        public bool Train(string facility)
        {
            if (TrainBlocked(facility) != null) return false;
            State.money -= TrainCost(facility);
            int next = ManagerLevel(facility) + 1;
            var e = State.managerLevels.Find(l => l.id == facility);
            if (e == null) State.managerLevels.Add(new LevelEntry { id = facility, level = next }); else e.level = next;
            AddRating(10);
            Changed?.Invoke();
            return true;
        }

        // ------------------------------------------------------------------ research

        public bool Researched(string id) { return State.researched.Contains(id); }
        public double ResearchLeft { get { return State.research == null ? 0 : Math.Max(0, State.research.doneAt - RealNow()); } }

        public string ResearchBlocked(string id)
        {
            var r = Content.ResearchById(id);
            if (r == null) return "Unknown";
            if (Researched(id)) return "Done";
            if (State.research != null) return State.research.id == id ? "Under way" : "The lab is busy";
            if (r.Requires != null && !Researched(r.Requires)) return "Needs " + Content.ResearchById(r.Requires).Name;
            if (Stars < r.Stars) return "Needs a " + r.Stars + "-star airport";
            if (State.money < ResearchCost(r)) return "Need " + Format.Money(ResearchCost(r) - State.money) + " more";
            return null;
        }

        public double ResearchCost(ResearchDef r) { return Math.Floor(r.Cost * Map.CostScale); }

        public bool StartResearch(string id)
        {
            if (ResearchBlocked(id) != null) return false;
            var r = Content.ResearchById(id);
            State.money -= ResearchCost(r);
            State.research = new ResearchJob { id = id, doneAt = RealNow() + r.Seconds };
            Changed?.Invoke();
            return true;
        }

        /// <summary>Gems to finish the running project now: one a minute left, at least one.</summary>
        public int ResearchSkipGems { get { return State.research == null ? 0 : Math.Max(1, (int)Math.Ceiling(ResearchLeft / 60)); } }

        public bool SkipResearch()
        {
            if (State.research == null || State.gems < ResearchSkipGems) return false;
            State.gems -= ResearchSkipGems;
            State.research.doneAt = RealNow();
            FinishResearch();
            return true;
        }

        void FinishResearch()
        {
            if (State.research == null || RealNow() < State.research.doneAt) return;
            string id = State.research.id;
            State.research = null;
            if (!State.researched.Contains(id)) State.researched.Add(id);
            Count("research", 1);
            AddRating(20);
            Toast?.Invoke("Research finished: " + Content.ResearchById(id).Name);
            Changed?.Invoke();
        }

        // ------------------------------------------------------------------ the boost

        /// <summary>Adds half an hour of double income (only ever for a watched advert). Stacks up to four hours.</summary>
        public void AddBoost()
        {
            double from = Math.Max(RealNow(), State.boostUntil);
            State.boostUntil = Math.Min(RealNow() + 4 * 3600, from + Content.BoostMinutes * 60);
            Changed?.Invoke();
        }

        // ------------------------------------------------------------------ selling up

        /// <summary>Wings this airport is worth now: they grow with the square root of everything it earned.</summary>
        public int WingsOnSale
        {
            get { return Stars < Content.SellStars ? 0 : (int)Math.Floor(Math.Sqrt(State.lifetimeEarned / (2e6 * Map.IncomeScale)) + (Stars - Content.SellStars) * 2); }
        }

        public IEnumerable<MapDef> MapsOpen { get { return Content.Maps.Where(m => State.wings + WingsOnSale >= m.WingsToOpen); } }

        public string SellBlocked(string toMap)
        {
            var m = Content.Maps.Find(x => x.Id == toMap);
            if (m == null) return "Unknown";
            if (Stars < Content.SellStars) return "Reach " + Content.SellStars + " stars to sell your stake";
            if (State.wings + WingsOnSale < m.WingsToOpen) return "Needs " + m.WingsToOpen + " Wings";
            // The sale would wipe the loan while what it bought (research, crew) is kept for good.
            if (InDebt) return "Repay the bank loan first (EMPIRE)";
            return null;
        }

        /// <summary>
        /// Sells the stake in this airport for Wings and opens another: buildings, routes, money and rating start
        /// again there; Wings, gems, research, achievements, the journal and the hall of fame stay (its line keeps <c>State.photo</c>, the last photo taken at this airport).
        /// </summary>
        /// <summary>The save's fields that belong to one airport: a sale starts every one of them again from a new
        /// airport's values. Every other field (<see cref="CareerFields"/>) is the player's and moves with them. A field
        /// added to <see cref="GameState"/> must be put in one list or the other (SellTests checks).</summary>
        public static readonly string[] AirportFields =
        {
            "time", "money", "ratingXp", "lifetimeEarned", "flightsHandled", "onTime", "late", "levels", "contracts", "flights",
            "managers", "goalIndex", "incomeRate", "managerLevels", "relations", "fleet", "weather", "weatherUntil", "weatherNext", "weatherNextFor", "opportunity",
            "nextOpportunityAt", "rushUntil", "incident", "nextIncidentAt", "moodShift", "moodUntil", "builds", "terminal",
            "bays", "baysBought", "baysSet", "baysV2", "feeLevel", "loanOwed", "loanTotal", "incomeBy", "fuelStock", "fuelSaved",
            "runwayWear", "runwayClosedUntil", "dayIndex", "dayFlights", "dayOnTime", "dayDry", "dayIncome", "dayWait",
            "dayLateCrew", "dayLateQueue", "dayBuilt", "reachSet", "reachGraceUntil", "pinnedAmbition", "classesHere", "report",
            "gradeStreak", "fleetHours", "fuelWarned", "deals", "partner", "market", "marketAt", "bookings", "record",
            "rep", "paused", "ledger", "today", "dayOpenMoney", "awayOwed", "awayFor", "awaySettledTo", "photo", "photoNote", "firstJet", "charterDebrief", "charterChoice", "shift", "openingShift", "guest", "specialism", "specialismAt", "specialismChanges",
        };

        /// <summary>The save's fields that are the player's, kept through a sale (see <see cref="AirportFields"/>).</summary>
        public static readonly string[] CareerFields =
        {
            "version", "savedAt", "clockBackAt", "goalsSet", "gems", "nextFlightId", "goals", "seed", "map", "wings", "mapsRun", "researched", "research",
            "boostUntil", "adDay", "adCount", "freeBoostAt", "achievements", "owned", "transactions", "paidPurchases", "pending", "settled", "purchaseLog", "lastAttemptAt", "knewAtAttempt", "knownAtAttempt", "oncePaid", "oncePaidSet", "tutorialDone",
            "tutorialStep", "livery", "incidentSeed", "lastIncident", "incidentsDecided", "incidentLog", "taskDay", "tasks",
            "upgradesBought", "signInDay", "signInStreak", "eventWeek", "eventClaimed", "eventId", "eventProgress", "sessionEarned",
            "crew", "duty", "calls", "callsMade", "dispatchDay", "dispatchBest", "dispatches", "crates", "cratesOpened", "sinceEpic", "playerName", "playerIcon", "gifts", "resurfaced", "ambitionsDone",
            "ambitionsClaimed", "ambitionsSet", "cheapFills", "checksDone", "plansMade", "ordersGiven", "firstCharter", "firstCharterId", "shiftNextAt", "shiftTurn", "shiftsWon", "guestBest", "guestPlays", "shiftGemDay", "perk", "perkArg", "blueprint", "freeCrateAt", "marketSeed",
            "nextBookingId", "contractsSigned", "contractsDone", "fullMarks", "recruitTokens", "wanted", "wantedMissed",
            "boardWeek", "board", "boardHired", "momentsKept", "journal", "journalPaid", "journalSet", "legacy", "trophies", "coopWeek",
            "coopPassengers", "coopFriends", "coopMembers", "coopClaimed", "coopEarned", "coopCarryGems", "coopStreak", "coopBestStreak", "coopFriendStreak", "coopStreakBy", "coopTopName", "coopTopPassengers", "coopPairClaimed", "coopPairEarned", "coopPrevWeek", "coopPrevEarned", "coopPrevPairs", "coopPrevBest", "coopPrevMine", "coopPrevOwed", "liveryPattern", "liveryTrim", "emblem", "fleetBest",
            "airlineName", "daysAtA",
        };

        /// <summary>Puts a new airport's value in every airport field of <paramref name="s"/>.</summary>
        static void StartAirport(GameState s, GameState fresh)
        {
            foreach (var name in AirportFields)
            {
                var f = typeof(GameState).GetField(name);
                f.SetValue(s, f.GetValue(fresh));
            }
        }

        public bool SellAndMove(string toMap) { return SellAndMove(toMap, "", ""); }

        /// <summary>Sells this airport and opens the next, taking one thing along (Sim.Relocate; "" for nothing).</summary>
        public bool SellAndMove(string toMap, string perk, string perkArg)
        {
            if (SellBlocked(toMap) != null) return false;
            int managerLevel = perk == PerkManager ? ManagerLevel(perkArg) : 0;
            var terminal = State.terminal.ToList();
            if (perk == PerkRoute && !Signed(perkArg)) perk = "";
            // What was earned here and not collected is paid: it went with the airport, and the sale's own goal never paid at all.
            if (GoalDone) ClaimGoal();
            else if (CurrentGoal != null && CurrentGoal.Id == "sell") { State.gems += CurrentGoal.Gems; State.goalIndex++; }
            ClaimReport();
            if (Shift != null && Shift.stage == ShiftWon) CollectShift();
            foreach (var a in Ambitions) if (AmbitionDone(a) && !AmbitionClaimed(a)) ClaimAmbition(a.Id);
            foreach (var a in Achievements) ClaimAchievement(a.Id);
            KeepLegacy(State.photo);
            int gained = WingsOnSale;
            var old = State;
            if (!old.mapsRun.Contains(old.map)) old.mapsRun.Add(old.map);
            var fresh = GameState.New();
            old.wings += gained;
            old.map = toMap;
            // Everything that belongs to the airport left behind starts again from a new airport's state: its runway and
            // any closure, its fuel, loan and books, its day being counted and its last report, the charters and
            // bookings under way (none can stay airborne with no aircraft), and the rest of AirportFields.
            StartAirport(old, fresh);
            old.money = Content.StartMoney * Content.Maps.Find(x => x.Id == toMap).CostScale;
            old.goalIndex = Goals.At("two_stars");    // the guide runs again at each airport, without the first-minute steps
            old.coopStreak = 0;                              // a run of on-time departures is one airport's: the week's best stays
            old.baysV2 = true;
            old.reachSet = true; old.reachGraceUntil = 0;    // an empty concourse: nothing placed before reach existed
            old.fuelStock = FuelCapacity;                    // full tanks, as any new airport opens (the fresh state's -1 means "not filled yet")
            _undo.Clear();                                   // an UNDO from the airport left behind has nothing to put back here
            EnsureBays();
            CarryPerk(perk, perkArg, managerLevel, terminal);
            SkipImpossibleGoals();
            Count("sell", 1);
            Changed?.Invoke();
            return true;
        }
    }
}
