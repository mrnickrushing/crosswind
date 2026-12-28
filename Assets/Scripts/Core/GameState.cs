using System;
using System.Collections.Generic;

namespace Crosswind.Core
{
    /// <summary>Where a flight is in its visit. The world shows each phase; the simulation only needs the order.</summary>
    public enum Phase { Approach, Landing, TaxiIn, Deplane, Service, Board, TaxiOut, Takeoff, Gone }

    [Serializable]
    public sealed class LevelEntry { public string id; public int level; }

    [Serializable]
    public sealed class ContractState
    {
        public string route;
        public int terms;               // 0 standard, 1 busy (more flights, less patience), 2 premium (fewer flights, pays more)
        public bool waitingForSlot;
        public double nextArrival;      // game time of the next flight on this route
        public int slot;                // the planner: 0 all day, 1 morning, 2 afternoon, 3 evening, 4 night
    }

    [Serializable]
    public sealed class FlightState
    {
        public int id;
        public string route;
        public Phase phase;
        public float timer;             // seconds left in the current timed phase
        public float total;             // how long that phase is in all (0: a save from before this was kept), so a view made mid-phase starts where the aircraft is
        public int stand = -1;
        public int termsAt;             // the route's terms + 1 when this flight was sent in (0: an older save, read the route's now)
        public int slot;                // the planner slot it was scheduled in (its pay follows it)
        public double arrivedAt;        // game time it joined the approach
        public double parkedAt;         // game time it reached the stand
        public bool boarded;            // everyone is aboard: what is left is de-icing, the tug, and the wait for its slot
        public float held;              // seconds not counted against it: waiting at the gate by choice, and de-icing
        public int contract;            // the contract this flight belongs to (0: a route's ordinary flight)
        public int kept;                // the stand kept for it when it was sent in, plus one (0: none, or an older save): moving the contract's plan afterwards is for its next flight
        public int number;              // its flight number (after the airline's two letters)
        public float waited;            // seconds a job of its stood waiting for a crew to be sent (the day report's "why late")
        public int orders;              // the dispatcher's standing orders for it, as bits of Service (Sim.Dispatcher)
        public bool shift;              // part of a shift's wave: its crews are the player's to send, never a manager's (Sim.Shifts)
        public bool slowBoard;          // the terminal could not move its passengers as fast as the aircraft could take them
        public List<ServiceJob> jobs = new List<ServiceJob>();
    }

    /// <summary>One service on one flight: waiting to be dispatched, under way, or done.</summary>
    [Serializable]
    public sealed class ServiceJob
    {
        public Service service;
        public bool dispatched;
        public float left;              // seconds of work left once a crew is on it
        public bool done;
    }

    /// <summary>An airline's running punctuality deal: flights counted so far, and how many of them left on time.</summary>
    [Serializable]
    public sealed class AirlineDeal { public string airline; public int flights, onTime; }

    [Serializable]
    public sealed class GoalProgress { public string id; public bool claimed; }

    /// <summary>A research project under way (real time, so it finishes while the app is closed).</summary>
    [Serializable]
    public sealed class ResearchJob { public string id; public double doneAt; }

    /// <summary>A build or an upgrade under way (real time).</summary>
    [Serializable]
    public sealed class BuildJob { public string facility; public double doneAt, total; }

    /// <summary>Something that turns up for a short while and pays if you take it: a rush, a charter, a lucky find.</summary>
    [Serializable]
    public sealed class Opportunity { public string kind; public double expiresAt; public double value; }

    /// <summary>One of today's tasks: count something, then claim the gems.</summary>
    [Serializable]
    public sealed class TaskState { public string kind; public double target, progress; public int gems; public bool claimed; }

    /// <summary>The save. Plain fields and lists only, so Unity's JsonUtility can write it.</summary>
    [Serializable]
    public sealed class GameState
    {
        public int version = 1;
        public double time;                 // game seconds played at this airport
        public double clockBackAt;          // since when the clock has been behind the days and weeks already counted (Sim.Clock)
        public double savedAt;              // real time (unix seconds) of the last save, for offline earnings
        public double money;
        public int gems;
        public double ratingXp;
        public double lifetimeEarned;
        public int flightsHandled, onTime, late;
        public int nextFlightId = 1;
        public List<LevelEntry> levels = new List<LevelEntry>();
        public List<ContractState> contracts = new List<ContractState>();
        public List<FlightState> flights = new List<FlightState>();
        public List<string> managers = new List<string>();      // facility ids whose department runs itself
        public List<GoalProgress> goals = new List<GoalProgress>();
        public int goalIndex;
        public bool goalsSet;               // goalIndex counts the steps added in 1.0.1
        public double incomeRate;           // smoothed income per game second, for the HUD and offline earnings
        public uint seed = 12345;

        // Progress beyond one airport.
        public string map = "meadow";
        public int wings;                                           // kept for good: each adds to all income
        public List<string> mapsRun = new List<string>();           // airports already sold on
        public List<string> researched = new List<string>();
        public ResearchJob research;                                // JsonUtility writes an empty one for null: see Repair
        public List<LevelEntry> managerLevels = new List<LevelEntry>();
        public double boostUntil;
        public int adDay = -1, adCount;                              // rewarded adverts watched on a day (Sim.Ads)
        public double freeBoostAt;                                  // no longer used: boosts are only for adverts (kept so old saves load)
        public List<string> achievements = new List<string>();     // claimed
        public List<string> owned = new List<string>();            // one-time purchases
        public List<PurchaseNote> paidPurchases = new List<PurchaseNote>();
        public List<string> transactions = new List<string>();     // store transactions already granted
        public List<PendingPurchase> pending = new List<PendingPurchase>();   // purchases started and not yet paid out
        public List<string> oncePaid = new List<string>();          // one-time packs whose gems have been paid (apart from owning them)
        public bool oncePaidSet;                                     // an older save's packs have been counted as paid (once)
        public bool tutorialDone;
        public int tutorialStep;                                     // how far the first-run tutorial has got (Hud.Tutorial)

        public List<LevelEntry> relations = new List<LevelEntry>();   // each airline's satisfaction with you, 0..100 (starts at 50)

        public List<LevelEntry> fleet = new List<LevelEntry>();      // your own aircraft: id = class letter ("a".."e"), level = how many
        public int livery;                                           // your airline's colour (an index into Sim.Liveries)

        // The live layer.
        public int weather;                                         // Weather, as a number
        public double weatherUntil;                                 // game time it changes
        public Opportunity opportunity;
        public double nextOpportunityAt = 210;                      // game time
        public double rushUntil;                                    // game time a rush (double pay) ends
        public IncidentState incident;                              // the decision waiting on the manager's desk (see Repair)
        public double nextIncidentAt = 600;                         // game time the next one may come up
        public uint incidentSeed;                                   // incidents roll their own dice
        public string lastIncident = "";                            // so the same one never comes twice running
        public int incidentsDecided;
        public List<IncidentRecord> incidentLog = new List<IncidentRecord>();
        public float moodShift; public double moodUntil;            // a passing lift or dent in the passengers' mood, and the game time it ends
        public int taskDay;                                         // the day today's tasks belong to
        public List<TaskState> tasks = new List<TaskState>();
        public int upgradesBought;
        public List<BuildJob> builds = new List<BuildJob>();
        public int signInDay = -1, signInStreak;
        public int eventWeek = -1, eventClaimed;                    // the week the progress belongs to, and milestones claimed
        public string eventId = "";                                 // the event that week started with (Sim.Events)
        public double eventProgress;                    // the last day claimed, and days in a row
        public double sessionEarned;
        public bool firstJet;                                        // a jet has parked at this airport (Sim.Moments)
        public bool momentsKept;                                     // moments are kept from here on (false: a save from before them)
        public string photoNote = "";                                // what this airport's photo shows ("": nothing special)
        public string photo = "";                                    // the last photo taken at this airport (a file name in the device's Photos folder)
        public double awaySettledTo;                                 // real time up to which time away is already in awayOwed (each span is paid once)
        public double awayOwed, awayFor;                             // the welcome-back payout worked out on return, and the time away it covers (Sim.SettleAway)
        public List<LevelEntry> crew = new List<LevelEntry>();       // the team: id and copies held
        public List<string> duty = new List<string>();               // who is on duty, in order
        public int crates = 1, cratesOpened, sinceEpic;               // unopened crates (one to start), and the count toward a sure Epic
        public List<PlacedAmenity> terminal = new List<PlacedAmenity>();   // what stands on the concourse floor
        public List<int> bays = new List<int>();                     // the floor bays that are open (see Sim.EnsureBays)
        public int baysBought; public bool baysSet;                  // bays paid for (each makes the next dearer), and whether the starting floor has been opened
        public bool baysV2;                                         // bays are blocks (Sim.BayAt), not strips across the whole floor
        public string playerName = "";                             // what friends see (empty: "Airport Manager")
        public int playerIcon;                                     // the picture beside it: a number into FriendRules.Faces
        public List<ResearchJob> gifts = new List<ResearchJob>();    // friend code and when their gift was last collected (real time)
        public int feeLevel = 2;                                     // fee policy, 0 bargain .. 4 premium
        public double loanOwed, loanTotal;                           // what the bank is still owed, and what was owed at the start
        public double[] incomeBy = new double[5];                    // lifetime income here by source: landing, passengers, fuel, shops, cargo
        public double fuelStock = -1, fuelSaved;                     // fuel in the tanks at par (-1: never filled), and what buying below par has saved
        public float runwayWear;                                     // 0 fresh .. 1 worn out
        public double runwayClosedUntil;                             // game time the resurfacing crews leave
        public int resurfaced;
        public int dayIndex = -1, dayFlights, dayOnTime, dayDry;     // the airport day being counted, and its tallies
        public double dayIncome;
        public double[] dayWait = new double[6];                     // today: seconds jobs waited for a crew, by Service
        public int dayLateCrew, dayLateQueue;                        // today: late flights that waited for a crew, or boarded slowly
        public List<string> dayBuilt = new List<string>();           // today: what was built or upgraded (facility ids, "terminal")
        public bool reachSet;                                        // the save knows that placement has reach (Sim.Coverage)
        public double reachGraceUntil;                               // an older layout's grace: real time it ends (-1: from the first tick, 0: none)
        public List<string> ambitionsDone = new List<string>(), ambitionsClaimed = new List<string>();   // "map:id" (Sim.Ambitions)
        public string pinnedAmbition = "";                           // the ambition pinned to the HUD ("": none)
        public List<string> classesHere = new List<string>();        // aircraft classes ("a".."e") that have landed at this airport
        public bool ambitionsSet;                                    // what an older airport had already done has been counted
        public DayReport report;                                     // the last day closed (null before the first: see Repair)
        public int gradeStreak, daysAtA;
        public int cheapFills;                                       // tankers bought well below par
        public List<LevelEntry> fleetHours = new List<LevelEntry>();  // flights since the last check, by aircraft type ("a".."e")
        public int checksDone;
        public bool fuelWarned;                                      // the low-fuel warning has been given for this tankful
        public List<AirlineDeal> deals = new List<AirlineDeal>();    // each airline's punctuality deal in progress
        public List<LevelEntry> partner = new List<LevelEntry>();    // partner level with each airline, 0..3 (kept at this airport)
        public int plansMade;                                        // times the day was planned (by AUTO PLAN or by hand)
        public int ordersGiven;                                      // standing orders given to the dispatcher, ever
        public int firstCharter, firstCharterId;                     // the first charter's stage (Sim.CharterNone..CharterOver) and its contract
        public CharterDebrief charterDebrief = new CharterDebrief(); // what happened on it, until its card is closed (no airline: none; Unity's JSON keeps no nulls)
        public List<Booking> charterChoice = new List<Booking>();    // the two follow-ups on the table
        public ShiftState shift = new ShiftState();                  // the shift on offer, under way or just ended (empty id: none; Sim.Shifts)
        public double shiftNextAt;                                   // real time the next one may be offered
        public int shiftTurn, shiftsWon, shiftGemDay = -1;           // whose turn it is among the kinds, shifts won ever, and the day the daily gems were last paid
        public bool openingShift;                                    // this airport's opening shift has been won
        public string perk = "", perkArg = "";                       // what came along from the airport sold last (Sim.Relocate): its kind, and the manager or route
        public List<PlacedAmenity> blueprint = new List<PlacedAmenity>();   // the old terminal's layout, when that is what came along
        public double freeCrateAt;                                   // real time the next free crate is ready

        // Contracts, reputation and the books (Sim.Contracts, Sim.Ledger).
        public List<Booking> market = new List<Booking>();           // contracts on offer
        public double marketAt;                                      // real time the offers change
        public uint marketSeed = 8675309;                            // its own dice, so a new market never shifts the flights
        public List<Booking> bookings = new List<Booking>();         // contracts signed and under way
        public List<BookingRecord> record = new List<BookingRecord>();   // contracts finished, newest first
        public int nextBookingId = 1;
        public List<LevelEntry> rep = new List<LevelEntry>();        // reputation with each airline (points, kept at this airport)
        public List<string> paused = new List<string>();             // airlines told to stay away for now
        public List<DayLedger> ledger = new List<DayLedger>();       // the last days' books, newest first
        public DayLedger today = new DayLedger();                    // the day being counted
        public double dayOpenMoney = -1;                             // cash when the day opened (-1: not yet counted)
        public int contractsSigned, contractsDone, fullMarks;         // contracts signed, flown to the end, and of those with all three marks
        // Specialisation (Sim.Specialism): what the airport is known for ("": nothing yet), when it was last chosen (real time), how often.
        public string specialism = "";
        public double specialismAt;
        public int specialismChanges;

        // Recruit board (Sim.Recruit): tokens from crates, three people on offer each week, one wanted pick.
        public int recruitTokens;                                    // tokens held (one a crate, more for a spare at the top level)
        public string wanted = "";                                   // the one team member the player is working toward ("" for none)
        public int wantedMissed;                                     // boards since the wanted pick was last on one
        public int boardWeek;                                        // the week the board below was drawn for
        public List<string> board = new List<string>();              // this week's three on offer
        public List<string> boardHired = new List<string>();         // of those, the ones already hired this week

        // The journal and the hall of fame (Sim.Journal): kept for good, across airports.
        public List<JournalEntry> journal = new List<JournalEntry>();     // firsts, in the order they happened
        public List<string> journalPaid = new List<string>();        // pages whose gems have been collected
        public bool journalSet;                                      // an older save has been back-filled (once)
        public List<LegacyRecord> legacy = new List<LegacyRecord>(); // airports sold, oldest first
        public int trophies;                                         // one for every airport sold

        // Co-op week with friends (Sim.Coop): this week's passengers, what the friends service last said of the group.
        public int coopWeek = -1;                                    // the week these belong to
        public long coopPassengers;                                  // passengers handled this week, both ways, at any airport
        public long coopFriends;                                     // the friends' part of the group total, as last reported
        public int coopMembers = 1;                                  // players the group goal is set for (you and friends who flew)
        public int coopClaimed;                                      // tiers claimed this week
        public int coopEarned;                                       // tiers reached this week (never lowered when the goal grows)
        public int coopCarryGems;                                    // gems of earlier weeks' tiers reached and not claimed
        // The week's second half (Sim.Coop): a run of on-time departures at any one airport of the group.
        public int coopStreak, coopBestStreak;                       // your run of on-time departures now, and your longest this week
        public int coopFriendStreak;                                 // the longest among your friends this week, as last reported
        public string coopStreakBy = "", coopTopName = "";           // the friend who holds that run, and the friend who handled the most passengers
        public long coopTopPassengers;                               // that friend's passengers this week
        public int coopPairClaimed, coopPairEarned;                  // joint tiers claimed and reached this week
        // Last week as credited when it turned over (Sim.SettleCoopWeek): a friend's late report can still add a tier.
        public int coopPrevWeek = -1, coopPrevEarned, coopPrevPairs, coopPrevBest;
        public long coopPrevMine;
        public List<PurchaseNote> purchaseLog = new List<PurchaseNote>();   // the last purchases settled or left unplaced (Sim.Store)
        public List<SettledAttempt> settled = new List<SettledAttempt>();   // attempts that have had their one payout (Sim.Settle)
        public double lastAttemptAt;                                  // when this device last began a purchase
        public List<string> knownAtAttempt = new List<string>();     // the store's transactions for that product at that moment
        public bool knewAtAttempt;                                    // that list could be read then (so anything not in it is newer than the attempt)
        public string guest = "";                                    // a challenge shift's airport (Sim.Guest), never the player's own save
        public List<LevelEntry> guestBest = new List<LevelEntry>();  // the player's best score at each challenge
        public int guestPlays;
        public int dispatchDay = -1, dispatchBest, dispatches;        // today's dispatch (Sim.Calls): the day it was last finished, that day's best, how many days
        public List<CallState> calls = new List<CallState>();         // the team's calls in use or resting
        public int callsMade;
        public int weatherNext = -1;                                 // the weather after this one, rolled ahead (-1: not yet)
        public double weatherNextFor;                                // and how long it will last
        public bool coopPrevOwed;                                    // last week's count has not been acknowledged by the server yet (it is sent with each report until it is)

        // Your airline's look and name (Sim.Livery): zero is the Classic look with matched trim and no emblem.
        public int liveryPattern, liveryTrim, emblem;                // indexes into Sim.LiveryPatterns, Sim.Trims, Sim.Emblems
        public int fleetBest;                                        // the most aircraft owned at once, at any airport (opens livery items)
        public string airlineName = "";                              // empty: "Your airline"

        /// <summary>The save format this build writes; a save from a newer build is never loaded over a backup it can read.</summary>
        public const int SaveVersion = 1;

        /// <summary>Fields every whole save writes: a copy missing any of them was not written by the game.</summary>
        public static readonly string[] SaveKeys = { "version", "time", "savedAt", "money", "levels", "flights" };

        public static bool IsNewerSave(string json, GameState state)
        {
            if (state == null || state.version <= SaveVersion || !(state.savedAt > 0) || double.IsInfinity(state.savedAt)) return false;
            foreach (var key in SaveKeys)
                if (json.IndexOf("\"" + key + "\":", StringComparison.Ordinal) < 0) return false;
            return true;
        }

        /// <summary>
        /// Why a copy of the save can't be trusted (null when it can): <paramref name="json"/> is the text,
        /// <paramref name="s"/> what it parsed to, <paramref name="now"/> real time. A parseable object with a fresh
        /// timestamp is not enough: a copy also needs every field the game writes, a version this build knows, a
        /// time it could have been saved and sane numbers, or it loses to an older copy that has them.
        /// </summary>
        public static string SaveProblem(string json, GameState s, double now)
        {
            if (s == null) return "not a save";
            foreach (var k in SaveKeys) if (json.IndexOf("\"" + k + "\":", StringComparison.Ordinal) < 0) return "no " + k;
            if (s.version < 1 || s.version > SaveVersion) return "version " + s.version;
            if (!(s.savedAt > 0) || double.IsInfinity(s.savedAt) || s.savedAt > now + 2 * 86400) return "saved at " + s.savedAt;
            if (double.IsNaN(s.money) || double.IsInfinity(s.money)) return "money " + s.money;
            if (!(s.time >= 0) || double.IsInfinity(s.time)) return "time " + s.time;
            if (s.levels == null || !s.levels.Exists(level => level != null && level.level > 0 &&
                !string.IsNullOrEmpty(level.id) && Content.Facilities.ContainsKey(level.id))) return "no facilities";
            return null;
        }

        public static GameState New()
        {
            var s = new GameState { money = Content.StartMoney, time = 60, oncePaidSet = true, momentsKept = true, goalsSet = true };      // a new airport opens at eight in the morning
            foreach (var id in Content.FacilityOrder)
                if (Content.Facilities[id].StartLevel > 0) s.levels.Add(new LevelEntry { id = id, level = Content.Facilities[id].StartLevel });
            s.contracts.Add(new ContractState { route = "puffin_isles", nextArrival = 60.5 });
            return s;
        }

        /// <summary>Fills in what an older or hand-edited save lacks.</summary>
        public void Repair()
        {
            if (levels == null) levels = new List<LevelEntry>();
            if (fleetHours == null) fleetHours = new List<LevelEntry>();
            if (contracts == null) contracts = new List<ContractState>();
            if (flights == null) flights = new List<FlightState>();
            if (managers == null) managers = new List<string>();
            if (goals == null) goals = new List<GoalProgress>();
            contracts.RemoveAll(c => c == null || !Content.Routes.ContainsKey(c.route));
            foreach (var f in flights) if (f != null) Content.EnsureContractRoute(f.route);
            flights.RemoveAll(f => f == null || !Content.Routes.ContainsKey(f.route));
            foreach (var f in flights) if (f.jobs == null) f.jobs = new List<ServiceJob>();
            levels.RemoveAll(l => l == null || !Content.Facilities.ContainsKey(l.id));
            foreach (var id in Content.FacilityOrder)
            {
                var d = Content.Facilities[id];
                if (d.StartLevel > 0 && !levels.Exists(l => l.id == id)) levels.Add(new LevelEntry { id = id, level = d.StartLevel });
            }
            if (nextFlightId < 1) nextFlightId = 1;
            if (string.IsNullOrEmpty(map) || !Content.Maps.Exists(m => m.Id == map)) map = "meadow";
            if (mapsRun == null) mapsRun = new List<string>();
            if (researched == null) researched = new List<string>();
            researched.RemoveAll(r => Content.ResearchById(r) == null);
            if (research != null && (string.IsNullOrEmpty(research.id) || Content.ResearchById(research.id) == null)) research = null;
            if (managerLevels == null) managerLevels = new List<LevelEntry>();
            if (achievements == null) achievements = new List<string>();
            if (owned == null) owned = new List<string>();
            if (paidPurchases == null) paidPurchases = new List<PurchaseNote>();
            if (transactions == null) transactions = new List<string>();
            if (pending == null) pending = new List<PendingPurchase>();
            if (purchaseLog == null) purchaseLog = new List<PurchaseNote>();
            purchaseLog.RemoveAll(n => n == null);
            if (knownAtAttempt == null) knownAtAttempt = new List<string>();
            if (settled == null) settled = new List<SettledAttempt>();
            settled.RemoveAll(n => n == null);
            if (guestBest == null) guestBest = new List<LevelEntry>();
            guestBest.RemoveAll(g => g == null || string.IsNullOrEmpty(g.id));
            if (guest == null) guest = "";
            pending.RemoveAll(x => x == null);
            for (int i = 0; i < pending.Count; i++) if (string.IsNullOrEmpty(pending[i].attempt)) pending[i].attempt = "old" + i + "-" + (long)pending[i].since;
            foreach (var x in pending) { if (x.known == null) x.known = new List<string>(); if (x.loose == null) x.loose = ""; }
            if (!goalsSet) { goalIndex = Goals.FromOldPlace(goalIndex); goalsSet = true; }
            if (oncePaid == null) oncePaid = new List<string>();
            if (!oncePaidSet)
            {
                // Before oncePaid, a one-time pack's gems were paid with ownership: count every pack owned then as paid.
                foreach (var id in owned) if (!oncePaid.Contains(id)) oncePaid.Add(id);
                oncePaidSet = true;
            }
            pending.RemoveAll(x => x == null || string.IsNullOrEmpty(x.product));
            if (relations == null) relations = new List<LevelEntry>();
            if (fleet == null) fleet = new List<LevelEntry>();
            if (opportunity != null && string.IsNullOrEmpty(opportunity.kind)) opportunity = null;
            if (incident != null && string.IsNullOrEmpty(incident.id)) incident = null;
            if (report != null && report.day <= 0) report = null;      // the empty one a save writes before the first day has closed
            if (incidentLog == null) incidentLog = new List<IncidentRecord>();
            incidentLog.RemoveAll(x => x == null || string.IsNullOrEmpty(x.id));
            if (lastIncident == null) lastIncident = "";
            if (tasks == null) tasks = new List<TaskState>();
            if (builds == null) builds = new List<BuildJob>();
            builds.RemoveAll(b => b == null || b.facility == null || !Content.Facilities.ContainsKey(b.facility));
            tasks.RemoveAll(x => x == null || string.IsNullOrEmpty(x.kind));
            if (terminal == null) terminal = new List<PlacedAmenity>();
            if (bays == null) bays = new List<int>();
            terminal.RemoveAll(t => t == null || Sim.AmenityById(t.id) == null);
            foreach (var t in terminal) if (t.level < 1) t.level = 1;
            if (playerName == null) playerName = "";
            playerIcon = FriendRules.CleanIcon(playerIcon);
            if (gifts == null) gifts = new List<ResearchJob>();
            gifts.RemoveAll(g => g == null || string.IsNullOrEmpty(g.id));
            if (incomeBy == null || incomeBy.Length != 5) incomeBy = new double[5];
            if (crew == null) crew = new List<LevelEntry>();
            crew.RemoveAll(c => c == null || Sim.CrewById(c.id) == null);
            if (duty == null) duty = new List<string>();
            duty.RemoveAll(d => !crew.Exists(c => c.id == d));
            if (deals == null) deals = new List<AirlineDeal>();
            deals.RemoveAll(d => d == null || d.airline == null || !Content.Airlines.ContainsKey(d.airline));
            if (partner == null) partner = new List<LevelEntry>();
            partner.RemoveAll(d => d == null || d.id == null || !Content.Airlines.ContainsKey(d.id));
            if (seed == 0) seed = 12345;
            if (marketSeed == 0) marketSeed = 8675309;
            if (market == null) market = new List<Booking>();
            if (bookings == null) bookings = new List<Booking>();
            if (charterDebrief == null) charterDebrief = new CharterDebrief();
            if (shift == null) shift = new ShiftState();
            if (perk == null) perk = "";
            if (photoNote == null) photoNote = "";
            if (coopStreakBy == null) coopStreakBy = "";
            if (coopTopName == null) coopTopName = "";
            if (perkArg == null) perkArg = "";
            if (blueprint == null) blueprint = new List<PlacedAmenity>();
            blueprint.RemoveAll(p => p == null || p.id == null);
            if (shift.id == null) shift.id = "";
            if (charterChoice == null) charterChoice = new List<Booking>();
            charterChoice.RemoveAll(b => b == null || b.airline == null || !Content.Airlines.ContainsKey(b.airline) || b.plane < 0 || b.plane > 4 || b.flights < 1);
            market.RemoveAll(b => b == null || b.airline == null || !Content.Airlines.ContainsKey(b.airline) || b.plane < 0 || b.plane > 4 || b.flights < 1);
            bookings.RemoveAll(b => b == null || b.airline == null || !Content.Airlines.ContainsKey(b.airline) || b.plane < 0 || b.plane > 4 || b.flights < 1);
            foreach (var b in bookings) b.airborne = flights.Exists(f => f.contract == b.id);
            foreach (var f in flights) if (f.contract != 0 && !bookings.Exists(b => b.id == f.contract)) f.contract = 0;
            if (record == null) record = new List<BookingRecord>();
            record.RemoveAll(r => r == null || r.airline == null || !Content.Airlines.ContainsKey(r.airline));
            if (nextBookingId < 1) nextBookingId = 1;
            if (rep == null) rep = new List<LevelEntry>();
            rep.RemoveAll(r => r == null || r.id == null || !Content.Airlines.ContainsKey(r.id));
            if (paused == null) paused = new List<string>();
            paused.RemoveAll(a => a == null || !Content.Airlines.ContainsKey(a));
            if (ledger == null) ledger = new List<DayLedger>();
            ledger.RemoveAll(l => l == null);
            if (today == null) today = new DayLedger();
            if (dayWait == null || dayWait.Length != 6) dayWait = new double[6];
            if (dayBuilt == null) dayBuilt = new List<string>();
            if (report != null) report.Repair();
            if (eventId == null) eventId = "";
            if (ambitionsDone == null) ambitionsDone = new List<string>();
            if (ambitionsClaimed == null) ambitionsClaimed = new List<string>();
            if (classesHere == null) classesHere = new List<string>();
            if (pinnedAmbition == null || (pinnedAmbition != "" && Sim.AmbitionById(pinnedAmbition) == null)) pinnedAmbition = "";
            if (specialism == null || (specialism != "" && Sim.SpecialismById(specialism) == null)) specialism = "";
            if (recruitTokens < 0) recruitTokens = 0;
            if (wanted == null || (wanted != "" && Sim.CrewById(wanted) == null)) wanted = "";
            if (boardHired == null) boardHired = new List<string>();
            if (board == null || board.Exists(b => Sim.CrewById(b) == null)) { board = new List<string>(); boardHired.Clear(); }
            if (journal == null) journal = new List<JournalEntry>();
            journal.RemoveAll(e => e == null || string.IsNullOrEmpty(e.kind) || string.IsNullOrEmpty(e.id));
            if (journalPaid == null) journalPaid = new List<string>();
            if (legacy == null) legacy = new List<LegacyRecord>();
            legacy.RemoveAll(l => l == null || string.IsNullOrEmpty(l.map));
            foreach (var l in legacy) { if (l.photo == null) l.photo = ""; if (l.bestAirline == null) l.bestAirline = ""; }
            if (photo == null) photo = "";
            Sim.BackfillJournal(this);
            if (coopMembers < 1) coopMembers = 1;
            if (coopPassengers < 0 || coopFriends < 0 || coopClaimed < 0) { coopPassengers = 0; coopFriends = 0; coopClaimed = 0; }
            if (airlineName == null) airlineName = "";
            if (liveryPattern < 0 || liveryPattern >= Sim.LiveryPatterns.Length) liveryPattern = 0;
            if (liveryTrim < 0 || liveryTrim >= Sim.Trims.Length) liveryTrim = 0;
            if (emblem < 0 || emblem >= Sim.Emblems.Length) emblem = 0;
            int aircraft = 0; foreach (var f in fleet) if (f != null) aircraft += f.level;
            if (fleetBest < aircraft) fleetBest = aircraft;
        }
    }
}
