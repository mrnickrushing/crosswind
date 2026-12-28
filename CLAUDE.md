# Crosswind: working notes for coding agents

Airport tycoon for iPhone and iPad (landscape), Unity **6000.0.85f1**, URP. Rushing Technologies. Working title.
Design: `docs/DESIGN.md` (pitch, systems, monetisation, milestones). Original names, airlines and aircraft only: no
real brands, nothing recreated from an existing game. Free models only (CC0 first; CC BY credited in `CREDITS.md`
and in the game); never paid AI art without asking.

- `Assets/Scripts/Core` (no Unity dependency, asmdef `Crosswind.Core` with `noEngineReferences`):
  - `Content` (aircraft classes A-E, facilities and their costs, airlines, routes, tuning constants),
  - `GameState` (the save: plain fields and lists so JsonUtility can write it; `Repair` fixes older saves),
  - `Sim` (the tick: arrivals per signed route, runway and stand allocation, the turnaround phases, service jobs
    dispatched by a tap or by a hired manager), `Sim.Economy` (what a flight pays, satisfaction, rating and stars,
    managers, `IdleRate` and offline earnings), `Goals` (the guided chain), `Format` (money and time for the screen).
  - Randomness is an xorshift seed kept in the save, so a run replays exactly.
- `Assets/Tests/EditMode`: `SimTests` (rules), `PacingTests` (a greedy player; prints the first hour's timeline:
  run it after any tuning change).
- `Assets/Scripts/Game` (everything is built from code at runtime; `GameRoot` boots in any scene):
  - `App/GameRoot` (creates the `Sim` from the save, light, camera, airport, HUD; ticks and saves), `App/SaveSystem`
    (JSON in persistentDataPath), `App/CameraRig` (three-quarter view; `Pan`, `Zoom`).
  - `World/Layout` (where the runway, taxiway, stands and terminal are, and the taxi paths), `World/AirportView`
    (rebuilds the static airport when a level changes; one `PlaneView` per flight), `World/PlaneView` (turns a
    flight's phase and timer into a position: holding pattern, landing, taxi, parked with service trucks, take-off),
    `World/Models` (aircraft by class in airline colours, trucks, blocks: placeholders until free models replace
    them), `World/MeshBuilder` + `Resources/Shaders/VertexLit` (vertex-coloured meshes, from Last Tide).
  - `UI/Ui` (canvas 1080x1920 expanding, rounded panels, labels, buttons; `DragPad` pans and pinches the camera
    through UI events: the project uses the new Input System only), `UI/Hud` (money, income, stars, guide card,
    service buttons over waiting aircraft, pay pop-ups, toasts), `UI/Hud.Sheets` (BUILD, AIRLINES, STAFF, the
    welcome-back card).
- Depth (Core): `Sim.Progress` (research effects via `Fx`, manager training, boosts, selling up for Wings and the six
  maps), `Sim.Live` (weather, opportunities, daily tasks, sign-in calendar, achievements), `Sim.Schedule` (the day planner from 3 stars: six-hour slots that pay more and fly 3x the pace, `HourlyLoad` against `HourlyCapacity`, `AutoPlan`; UI in `Hud.Plan`), `Sim.Crew` (16 collectible team members in four rarities from crates with printed odds and a sure Epic by the tenth; copies level them, only those on duty count through `Fx`; UI in `Hud.Crew`), `Sim.Airlines` (airline
  mood, contract terms, an airline walking), timed builds with two crews (`Sim.Upgrade`, `BuildSeconds`; tests set
  `BuildTimeScale = 0`), passenger `Needs` behind `Satisfaction`. Real time comes from `Sim.RealNow` (tests replace it).
- Art: free models only. `Tools/art/kenney.py <kit>` downloads Kenney kits (CC0) to `art-src/free`;
  `Tools/art/models.py` converts the ones listed in it through `Tools/blender/model_import.py` into
  `Resources/Models/<id>.fbx`: vertex-coloured, one unit on the longest side (aircraft: one unit long, nose +Z via
  `--nose`; people: one unit tall, frozen in a clip frame via `--pose walk:4`). Kit cars and people face -Z. Draw
  them with `Models.Kit(id, parent, at, yaw, size)`. Keep `CREDITS.md` and the in-game credits (EMPIRE) current with what is actually shipped.
  `App/Look` is the post-processing and weather grading; `World/Life` the passengers and traffic; `World/WeatherFx`
  rain and snow; `App/Sfx` sound (interface clips + synthesised aircraft).
- Look: isometric `CameraRig` (pitch 40, yaw -42, FOV 22); `Ground` lays textured quads with world-space UVs
  (`Materials.Surface(name, tint)`: Asphalt, Tarmac, Concrete, Grass from `Tools/art/surfaces.py`; tints are separate
  materials because URP Lit ignores vertex colours); HDRI sky in `Resources/Sky`; SSAO added to the renderers by
  `Crosswind.EditorTools.UrpSetup.Run()`. `World/Aircraft` builds every aircraft in code with a livery per airline
  (the imported Sketchfab planes and the Kenney works buildings were removed). `World/Interior` is the terminal cutaway at
  `Interior.Origin` (INSIDE button, `CameraRig.SetInside`): furniture by level, a crowd drawn with
  `Graphics.DrawMeshInstanced`. `UI/Hud.Guide` is the tap-an-aircraft card. `UI/Hud.Tutorial` is the first-run tutorial voiced by Priya Nand (a coach bubble through first flight, money, goal, 3 flights, second stand): it dims the screen with `Shaders/Spotlight.shader` (a rounded hole over the target, gold rim), points with `Resources/UI/Fx/hand.png` (`Tools/art/coach_art.py`, Font Awesome), lets taps through only inside the hole on blocking steps (`TutHole`), keeps its step in `GameState.tutorialStep`, hides behind other modals and can be skipped; saves past goal 3 never see it. `UI/Hud.Rate` asks iOS once for Apple's own rating sheet after a star-up banner (3 stars and up, nothing else on screen; `Device.RequestStoreReview`, PlayerPrefs `cw_rate_asked`). The game never shows a rating question of its own (guideline 5.6.1); Android has no automatic ask; Settings has a Rate row to the store page.
  `App/Store` buys through RevenueCat on device and a test store in the Editor only (`Sim.Grant`
  is the real grant, once per transaction); Game Center is `Platform/GameCenter`. Purchases, Game Center, the App
  Store Connect setup scripts (`Tools/appstore`), the Codemagic jobs and the listing: see `docs/STORE.md`.
- `Game/Debug/PlayBot` (Editor): `PlayBot.Begin(30)` plays the real game greedily at 30x; `PlayBot.Report()`.
- In the Editor: `Crosswind.Game.GameRoot.Speed` fast-forwards the simulation; delete
  `~/.config/unity3d/Rushing Technologies/Crosswind/crosswind_save.json` for a new game.

## Verify every change

```bash
Tools/core-test.sh                           # Core tests without Unity (finds a .NET 8 SDK)
Tools/core-test.sh --logger "console;verbosity=detailed" --filter "Name~FirstHour"   # the pacing timeline
unity pipeline install --project-path .     # once per clone (local dev tool, never commit it)
unity open . --until-ready
Tools/unity-recompile.sh
Tools/unity-test.sh                          # EditMode tests in the Editor, or batch mode if none is open
```

## Before committing

- Every class the save holds must be `[Serializable]`: JsonUtility silently drops the field otherwise (the terminal's
  furniture was lost at every launch until 2026-11-12). `SaveTests` walks `GameState` and fails on one that isn't.

- Keep `com.unity.pipeline` out of `Packages/manifest.json`; don't commit `Packages/packages-lock.json` or
  `ProjectSettings/Packages/com.unity.pipeline/`.
- Core tests passing; once there is a Game layer: recompile with 0 errors and Play mode with 0 Console errors.
- Commit `.meta` files.
- Accounts (`Game/Platform`): the save also lives in the player's iCloud key-value store (`CloudSave` + `Plugins/iOS/CrosswindCloud.mm`, rules in `Core/CloudRules`: a new phone adopts it, a newer save from another device is offered by `Hud.OfferCloud`, never overwritten); local reminders (`Reminders`, `Sim.ReminderPlan`; permission asked after the first build over a minute; Settings switch). `Editor/IosCapabilities.cs` writes `Crosswind.entitlements`; the bundle id needs iCloud enabled before a signed build. Committing `Packages/manifest.json`: stage it from HEAD plus your line so `com.unity.pipeline` stays out.
- Never add a URP shader to Always Included Shaders (`BuildScript.Shaders`): every variant gets built (URP/Lit: 590,000, about a day). Materials made at runtime from URP shaders copy an asset in `Resources/Materials` (`BuildScript.EnsureMaterials`: `Surface.mat`, `Weather.mat`). A healthy iOS export takes about 80 seconds; the build rewrites `Assets/Settings/*` and a few ProjectSettings files, `git checkout` those afterwards.
- Interface art is our own, painted by `Tools/art/ui_art.py` into `Resources/UI/Fx` (glossy bubble, button, plate, rim, coin, gem, star, crate, service icons, rays): `Ui.Art`/`Ui.ArtImg` nine-slice it; every solid `Ui.Button` uses the glossy button. Feedback lives in `UI/Hud.Feedback.cs` (chips for pay, rating and goal rewards, toast, the star banner). `UI/LoadingScreen.cs` covers launch (`GameRoot.Launch` builds the airport a step a frame behind it; `_ready` holds `Update`): key picture `Resources/UI/Loading/hero.jpg` (a golden-hour capture of the game), the name, a bar with an aircraft, a tip and the Rushing Technologies logo (`Resources/UI/Brand/rushingtech.png`, on every game's loading screen).
- Since 2026-11-10 the game is LANDSCAPE (iPhone and iPad; canvas 1920x1080, `Ui.SafeArea`). HUD (`UI/Hud.cs`): a navigation rail on the left (`TabNames`, plus TERMINAL/AIRFIELD), a compact status block and the guide card top-left, clock top-centre, the flight board top-right (`Hud.Board.cs`), drawers down the right side. Scratch captures use 1920x1080.
- The camera looks from the airfield toward the terminal (`CameraRig.Yaw = 128`): stands are one row of at most six, nose in, with jet bridges (`Sim.MaxStands`, `Layout.PerColumn`); stand levels past six speed every turnaround instead (`Sim.StandBoost`).
- The terminal is furnished by the player (`Core/Sim.Terminal.cs`): 23 `Amenities` placed on the concourse grid (`FloorCols` x `FloorRows`, 2 m cells; `Place`, `MoveAmenity`, `UpgradeAmenity` to level 3, `SellAmenity`, `PlaceAnywhere` for bots), eight `Needs` (queues + `Want`s) behind `Satisfaction`; `RetailPull`/`LoungeLevel` replace the old shops/lounge facility levels (the shops, seating, info and lounge facilities are gone). `World/Interior.cs` draws them (`Amenity`, `FloorPoint`, `CellAt`, `ItemAt`, `AgentNear`); `UI/Hud.Terminal.cs` is the SHOP, placing (tap floor, ROTATE, PLACE), the item card (upgrade/move/sell), the ratings strip and the passenger card (a tap on a passenger: their own star ratings and a remark).
- Accounts and friends: `Platform/AppleAccount.cs` (Sign in with Apple via `com.lupidan.apple-signin-unity`; a stand-in account in the Editor), `Platform/FriendsClient.cs` -> the Worker `crosswind-friends` (`Tools/friends-worker`, D1 `crosswind-friends`, https://crosswind-friends.mrnickrushing.workers.dev), rules in `Core/Friends.cs`, `Core/Sim.Social.cs` (name, a gift of gems from each friend every 20 h), UI `Hud.Friends.cs` (code, add/remove, ranking, sign out, delete account; `Prompt` is the text-entry box). Names are screened on both sides (`FriendRules.Rude`, `rude` in worker.js: keep the word lists in step); MANAGE > REMOVE on a friend offers REMOVE, BLOCK (`/v1/friends/block`: they can't add you again) and REPORT (`/v1/friends/report`: a row in `reports` with the name, plus a block). Delete account registers again first when the token is missing or stale, so it never says "deleted" without the server erasing it. Delete account sends a fresh Apple authorization code (`AppleAccount.AuthorizationCode`); the worker exchanges and revokes it when the secrets `APPLE_TEAM_ID`, `APPLE_KEY_ID`, `APPLE_PRIVATE_KEY` are set (`revokeApple`), and answers `appleRevoked`; without them the account is still erased and the game tells the player where to remove the app in iPhone Settings.
- Finance (`Core/Sim.Finance.cs`, EMPIRE): fee policy (`SetFees`, five levels from 3 stars), one bank loan at a time repaid from a fifth of every payment (`TakeLoan`, `RepayLoan`), income by source (`State.incomeBy`).
- People are Quaternius characters (CC0; `Tools/art/people.py` downloads, `Tools/art/models.py` poses and slims them to `person_N_*`, `worker_*`); The staff's faces are painted portraits, not these models: `Tools/art/portraits.py` (Higgsfield GPT Image 2.5, one sheet of busts on a clear background per `gen`, 1 credit at medium/2k: ask first) cuts `art-src/portraits/<sheet>.png` into `Resources/UI/Faces/<id>.png` (team ids, `mgr_<facility>`), and `Hud.FaceTile` sets one in its frame (`UI/Fx/face_bg`, `face_frame`, tinted by rarity or department; `Badge` for the level; a dark shape for someone not met). Row buttons are laid out by `Hud.ButtonFace` (action, price, and the reason on a strip when blocked, each line its own best-fit label): don't put `<size>` tags in a button label, best fit ignores them and the text spills out.
- If the Editor stops answering the pipeline after a restart, look for a modal dialog (`wmctrl -l`), e.g. "URP Material upgrade"; keep `ProjectSettings/URPProjectSettings.asset` committed as the Editor writes it.
- Ground operations (`Core/Sim.cs`, `GroundTests`): after boarding (`FlightState.boarded`) a flight still needs, in
  order, de-icing (only in snow, only with a `deice` pad; that time is not counted against it) and a pushback tug
  (`Service.Pushback` is in the `Needs` of every class C+ route, so the `pushback` department must exist to sign
  one). Then it keeps its gate up to `HoldLimit` seconds (`FlightState.held`, also not counted as late) while a
  stand is spare, so the apron stays full without costing throughput. `Content.Departments` lists the six crewed
  departments (managers, depots, `IdleRate` crew loads). View: `PlaneView.Trucks` (tug on the nose, also through
  the push back; `Spray` for de-icing), bubbles and board statuses in `Hud.cs` / `Hud.Board.cs`.
- Ground support vehicles are built from code in `World/Gse.cs` (bowser, baggage train, catering high-loader, cabin
  van, pushback tug, de-icer; all face -Z, about 4 m long). `PlaneView.Trucks` parks the first crew on the service
  side (-Z, away from the bridges), the next under the other wing aft of the bridges.
- Airside buildings are code too: `World/Works.cs` (`Depot` per department with its yard, `Hangar`, `Cargo`) and
  `AirportView.Bridge` (boarding bridges; `HasBridge(stand)` stops `Life` walking passengers over the apron). The
  camera sees north (+Z) and west (-X) faces, so fronts point that way (hangar and cargo are turned with RotateY(90)).
- Fuel market (`Core/Sim.Fuel.cs`, `FuelTests`): `FuelPriceOn(day)` (0.65..1.4, par 1, one price per 12-minute
  day), tanks measured in money at par (`FuelCapacity` grows with the fuel depot and the biggest aircraft class),
  `BuyFuel(to)` pays stock x price, each fuelled departure draws `FuelDraw` and is paid it back (`DrawFuel` in `Pay`);
  dry tanks leave `DryMargin` of the fuel margin. A fuel manager reorders to 60% under 25% when the price is <= 1.08.
  `FlightValue` and the idle rate are unchanged (neutral at par). UI: FUEL MARKET at the top of BUILD.
- Runway wear (`Core/Sim.Runway.cs`, `RunwayTests`): each movement adds `WearOf(class)` to `State.runwayWear`;
  under half condition `SurfaceFactor` scales `RunwaySpeed` down to 0.8. `Resurface()` costs money and shuts the
  runway for `ResurfaceSeconds` (`RunwayClosed` holds arrivals and departures; `AirportView._closed` shows the gang).
  UI: OPERATIONS at the top of BUILD, with the tank farm.
- Day report (`Core/Sim.Report.cs`, `ReportTests`): `TurnDay` (from `Live`) closes each 12-minute day into
  `State.report` (`ScoreOf`: 50% on time, 30% satisfaction, 10% never dry, 10% runway sound; grades A-E; bonus 5/3/1%
  of the day's takings; `gradeStreak` of B-or-better days pays `StreakGems` every `StreakEvery`). Uncollected bonuses
  roll over. UI: top of EMPIRE, toast and the EMPIRE dot.
- Fleet maintenance (`Core/Sim.Maintenance.cs`, `MaintenanceTests`): each own-airline flight adds one to
  `State.fleetHours` for its type; at `CheckInterval` (40 x aircraft owned, +10% per hangar level) the type is
  overdue and its flights pay `OverduePay` until `DoCheck` (half price with a hangar). UI: a row under each owned
  type in AIRLINES.
- Wide-body stands (facility `heavy`, 5 stars, max 6): class D and E (`Sim.Heavy`) park only on the first
  `HeavyStands` stands of the row; smaller aircraft fill the ordinary ones first and leave a wide-body stand at once
  when one is circling (`WideBodyWaiting`). `Sim.Missing(route)` lists the facilities a route still waits for (the
  bot and the pacing test buy from it). Old saves with a D/E route get two. `AirportView` draws the pad, the second
  stop bar and the second jet bridge.
- The country round each airfield is `World/Scenery.cs` (farmland, alpine forest and peaks, a city grid, palms and
  islets, dunes and mesas, drifts and ice), filled into the rectangles `AirportView` passes it; town buildings
  are `Scenery.Building` / `House` (window ribbons, some lit at night via `mb.Glow`). Keep ground layers at least
  5 cm apart (they flicker at distance otherwise) and check `UnityEditor.UnityStats.triangles` per map (about
  1.0-1.5M including shadow passes). `MeshBuilder.Sphere` gives squashed balls correct normals.
- Menu rows (`Hud.Sheets.cs`): `Ico("name", tint).Bar(0..1).Entry(...)` adds an icon tile and a progress bar.
  Glyphs are cut from Font Awesome Free (CC BY 4.0, credited) by `Tools/art/icons.py` into `Resources/UI/Ic`.
  In-game credits are rows under EMPIRE; anything CC BY must be listed there and in `CREDITS.md`.
- Music is synthesized by `Tools/art/music.py` (numpy; nothing licensed) into `Resources/Audio/Music/day|night.ogg`
  (streamed, see `ArtImport`); `Sfx.TickMusic` cross-fades them with `Sim.Night`; Settings has a Music switch.
- Road cars are Quaternius (CC0, `Tools/art/cars.py`); the bus, lorries and cones are code (`Gse.Bus`, `Lorry`, `Cone`). No Kenney models are left in the build.
- Contracts (`Core/Sim.Contracts.cs`, `ContractTests`; open at 2 stars): beside the routes, airlines put charters and
  series on a market (`State.market`, a new set every `MarketSeconds` (45 minutes) of real time or for gems, from its own dice
  `marketSeed` so it never shifts the flights). Signed ones go in the book (`State.bookings`, `BookingCap` = 2 + tower
  level), are planned onto a stand and an hour of their day-part (`Plan`, `PlanBlocked`, `AutoPlace` picks the quietest
  hour by `HourlyTraffic`; a visit keeps the stand `BlockHours`), and fly one flight a day (`ContractArrivals`; the
  flight carries `FlightState.contract` and flies a `Content.ContractRoute`, a `bk_...` route made on demand that is
  never offered: skip those with `Content.IsContractRoute` when listing routes). Other traffic leaves a stand a
  contract is about to need (`Reserved`). The last flight closes it with three marks (punctual, serviced, standards:
  `Marks`, `Finish`), which scale the reward (in minutes of the airport's income) and the reputation; finished ones
  are kept in `State.record`. Reputation per airline (`Rep`, `RepTier`, `RepPay`) raises what all its flights pay.
  Airlines can be paused (`SetActive`). Flights have numbers (`FlightNo`, two-letter `AirlineDef.Code`); the week has
  days (`Weekday`, `WeekFactor`: holiday airlines busy at weekends, business airlines in the week, evening out).
- The books (`Core/Sim.Ledger.cs`): every day closes into `State.ledger` (the last seven; `State.today` is running):
  income by source, wages (`Wages`: departments, managers, terminal staff) and upkeep (`Upkeep`: airside) charged at
  the day's close as a share of what each was last built up for (`WageRate`, `UpkeepRate`; never below zero cash),
  fuel bought and sold, loans, and what went on building (the residual). `PacingTests.SixHoursOfBooks` prints the
  share of income they take (2-14%).
- The operations centre (`UI/Hud.Ops.cs`, OPS on the rail = tab `OpsTab`, full screen beside the rail): CONTRACTS
  (market and book), PLANNER (stands by the day's 24 hours from 06:00; pick a contract up, set it down on a green
  hour; the day's traffic under it), RECORD (marks), AIRLINES (reputation, mood, the grade it asks for, the day-parts
  it likes, pause), FLIGHTS (the pattern and what is still due), FINANCES (today, the last week, income and costs).
  Tables are rows with cells by share of the width (`Span`, `CellText`, `Plate`, `PartChip`, `NeedTiles`, `GradeBox`,
  `Mark`, `Meter`); `Row`/`Header`/`Entry` write into `_list` when it is set. Day-part colours: `Hud.PartColor`.
  The clock panel shows the weekday and, under it, today's on-time share, passenger satisfaction and total reputation.
- Icons: the rail and every menu row show a picture icon where there is one (`World/IconArt.Of(name)` loads
  `Resources/UI/Icons/<name>.png`; same names as the flat glyphs in `UI/Ic`, which remain the fallback). They are
  Blender renders of free models: `Tools/art/icon_models.py fetch|render|credits` (the `ICONS` table maps a name to a
  poly.pizza id, `a+b` for two side by side, or a Sketchfab folder `sf_*`; it refuses anything that is not CC0 / CC BY
  and keeps title/author/licence in `art-src/free/icons/manifest.json`), `Tools/blender/icon_render.py` (Cycles, soft
  studio light, shadow catcher, trimmed to a 256 square). Add an icon: put it in `ICONS`, fetch, `render <name>`, and
  update the credits (`CREDITS.md` and the "Picture icons" row under EMPIRE). `World/Studio.cs` still photographs the
  game's own terminal items for the catalogue (`Interior.Picture`).
- The terminal is a compact hall, not a strip (the user, 2026-11-11: "The airport should be like this. Not a long
  and skinny rectangle."): `Sim.TerminalLength` is its width across (60 to 120 m: what `CheckinDesks`,
  `SecurityLanes` and `GateLounges` need), `Sim.TerminalDepth` its depth (`TerminalFront` 25 m of doors, check-in and
  security + `FloorCols` x 2 m of floor + `TerminalBack` 16 m of gate lounges); `FloorCols` (8 to 16, one more per
  star) run from security toward the gates, `FloorRows` across. In `Interior`, x is depth (doors at -x, glass at +x)
  and z is across; `Interior.Width` is the depth. Inside, `CameraRig` faces the hall square on (yaw 90, pitch 55) and
  `FitInside` fills the screen wall to wall. `Sim.RefitTerminal` (on load) moves furniture from older saves onto the
  floor. Keep the hall under two to one (`TerminalTests`).
- Floor bays (`Sim.Terminal.cs`): the floor is cut across the hall into bays of `BayRows` (6) rows; `State.bays` are
  the open ones (`EnsureBays`: the three in the middle of a new airport, plus any bay an older save had built on,
  free). The rest are fenced (`Interior.DrawFloor`: site fencing, cones, boxes, a "TAP TO OPEN" price) until bought
  with `BuyBay(bay)` (`BuyBayBlocked`: it must adjoin an open one; `BayCost` = 2.5K x 2.6^bought x map scale).
  `FloorFree`, `FindSpot` and `PlaceBlocked` ("That floor is not open yet") only use open bays; `NextBay`, `FloorUse`
  serve the bots, which buy a bay when the open floor is 70% used. UI: a tap on fenced floor opens the bay card
  (`Hud.Terminal`). Bays are indexed from the hall's -z end and new ones appear at the +z end as it widens.
- Passengers keep to the aisles (`Interior.Walk`): between the places they have business (`Agent.Stop` marks those;
  they pause only there) the way is found over the floor's cells plus one ring of aisle cells (`BuildGrid`: `_solid`
  where an item of two cells or more stands or a bay is fenced), breadth-first from where they are, then straightened
  wherever the view is clear (`Clear`). A destination that is walled in is reached from the nearest free cell.
  When one stops at a placed item, `Interior.Thought(agent, amenityId)` lets the HUD float a bubble over them
  (`Hud.OnThought`: the need's picture icon and a green smile, amber "~" or red "!" from that passenger's own rating).
- Phone performance: `App/FrameBudget.cs` (Last Tide's, device only) renders the 3D view at no more than about
  2000 px across and steps the render scale down to 0.6 while frames run long; Battery saver (EMPIRE settings) runs
  at 30 fps. The terminal's crowd (`Interior.Update`) is drawn only where it is in view, with the `personfar_*`
  models (420 triangles, `Tools/art/models.py`) once the camera is beyond `FarCrowd`, and never casts its own
  shadow: one plain column per person does (`_shadow`, shadows only). The hall is rebuilt only while it is being
  looked at. Measured in the Editor 2026-11-12, a furnished hall with 340 passengers: about 0.9M triangles a frame
  where it had been 2.8M.
- Arrivals have their own way through the hall: the end of the security wall (`Sim.ArrivalsGap`) is a one-way
  ARRIVALS passage, the landside corner beside it (`Sim.ReclaimWidth`) holds `Sim.Carousels` baggage carousels
  (1 to 3 with the gates), and arriving passengers walk gate, passage, a carousel (`_reclaim`), the doors. Check-in
  islands and security lanes are laid out over the rest of the width; `TerminalLength` allows for both.
- Beyond the hall's glass is the apron (`Interior.SyncApron`, every half second while inside): a stand every
  `ApronPitch` metres with a lead-in line and a jet bridge, and the flights that are at the terminal (Deplane, Service,
  Board) parked nose in, in their airline's colours, drawn `ApronScale` (2.5) times the airfield's size because
  people indoors are life size. They go when the flight pushes back; `Rebuild` clears them.
- Incidents (`Core/Sim.Incidents.cs`, `IncidentTests`; from 2 stars and 15 flights): every 4 to 8 game minutes
  `IncidentTick` puts one of twelve `Incidents` on the desk (`State.incident`: id, `expiresAt`, `value` = what a minute
  of the airport is worth, an `airline`); `IncidentStory`, `IncidentDoes(choice)`, `IncidentBlocked(choice)`,
  `DecideIncident(choice)`. Each has two `IncidentChoice`s whose `Take` moves money (`Pay`, `Earn`), the passengers'
  mood for a while (`ShiftMood` -> `MoodShift`, added to `Satisfaction`), an airline's mood and reputation (`Please`),
  the runway (`HoldRunway`, wear), gems or rating; after `IncidentSeconds` (75) it settles as `Default` (always an
  answer that needs no money). Incidents roll their own dice (`incidentSeed`) so they never shift the rest of a run.
  The last eight are in `State.incidentLog`; achievements `incidents_10/50`. UI: `UI/Hud.Incidents.cs` (the red
  DECISION button, the card, the result, OPS page 6 INCIDENTS). Both bots answer them. A new incident: add it in
  `BuildIncidents` with an icon from `Resources/UI/Icons`; `IncidentTests` then checks both answers and the default.
- Terminal furniture is free models, never code shapes (the user: "get free models for them. they look crappy"):
  `Tools/art/props.py fetch|build|credits` (`PROPS`: Kenney furniture/market/arcade/food/nature kits and poly.pizza
  ids; `SET` for turn/faces/leaf/double) writes `Resources/Models/Props/<id>.fbx` (one unit on the longest side, front
  to +Z, imported readable by `Editor/ArtImport.cs`). `World/Props.cs` merges them into a `MeshBuilder`
  (`mb.Tall/Wide/Long/Fit/Place/Painted`; yaw 0 faces the item's -x, 90 +z, 180 +x, 270 -z) and `World/Furnish.cs`
  sets out each amenity by level (only walls, carpets, signs and lit panels are drawn in code); `Interior.Rebuild`
  uses the same props for check-in desks, gate desks and seats, and bags on the belts. A new prop: add it to `PROPS`,
  `build <id>`, check it with a `Studio.Shot`, then update `CREDITS.md` and the "Terminal furniture" row under EMPIRE.
  Props the code doesn't name are not shipped (prune the table and the folder together).
  Budget (measured 2026-11-11 in the Editor): one of each item at level 3 is 75k triangles; a terminal with every cell
  used (201 items, all level 3) is about 600k, each item its own object with a mesh cached per kind, level and one of
  six looks (`Interior.ItemMesh`), so `Rebuild` takes 50 ms and off-screen items are culled. Keep `CAPS` in
  `props.py` when adding props: before them the same terminal was 1.1M triangles in one mesh and 840 ms to rebuild.
- Contract kinds (`Booking.kind`: `Sim.Charter`, `Series`, `Freight`, `Vip`): freight (the freight and mail airlines,
  2-4 flights, by night where the runway is lit) needs the cargo terminal; a VIP flight (airlines that ask for grade A
  or B; one flight, standard A) needs a Premium Lounge placed; both pay and earn more (`KindNeeds` is the reason shown).
- Contracts are in the guide (`first_contract`, `contract_done`, `rep_first`, `rep_known`, `contracts_10`,
  `rep_trusted`: any bot that plays the chain must sign contracts, as `PacingTests.Greedy` and `PlayBot` do), the
  achievements (`contracts_*`, `full_marks_10`, `rep_trusted`, `rep_flagship`; counters `State.contractsSigned`,
  `contractsDone`, `fullMarks`), the daily tasks (kind `contract`), the reminders (new offers) and the loading tips.
  `PacingTests.SixHoursOfBooks` prints where six hours of play gets to (goal, contracts done, reputation). New
  achievements must also go in `docs/appstore/gamecenter.json` (a test checks it) with a badge
  (`Tools/art/gc_badges.py` draws the missing ones), and App Store Connect only learns of them when the
  `crosswind-setup` job runs with `CROSSWIND_STEPS=gamecenter` (ask first).
- Advice names the constraint (`Core/Sim.Advice.cs`, `AdviceTests`): `FlowLimiters` (the lowest of check-in, security,
  gates; several when level), `LimiterSentence` (which part, its level against the others, what one more level does to
  the queues), `QueueAdvice` (the queue `Need.Advice`, cached), `FlowFix` (the cheapest limiter not being built; also
  `Need.Fix`). UI: a tap on a rating in the terminal strip opens the need card (`UI/Hud.Needs.cs`: INSPECT swings the
  camera to `Interior.PartPoint`, UPGRADE; for wants SHOW ON THE FLOOR and SHOP), BUILD's need rows have the same buttons.
- Day report coaching (`Sim.Report.cs`): flights count the seconds a job waited for a crew (`FlightState.waited`, by
  service in `State.dayWait`) and whether the terminal slowed boarding (`slowBoard`); late ones go to `dayLateCrew` /
  `dayLateQueue`; `Built` notes what was bought during the day. `Coaching(report)` turns a `DayReport` into
  `ReportLine`s (each part's lost points, the cause, a facility to fix it) and a comparison with the day before
  (`prev*` fields). EMPIRE shows them under the report, with an UPGRADE button where there is a fix.
- HUD room: the goal card folds to one line (tap it; PlayerPrefs `cw_goal_folded`, always open during the tutorial) and
  the flight board folds to its two most urgent rows (tap its heading; `cw_board_compact`).
- Photo mode (`UI/Hud.Photo.cs`, the camera on the clock): hides the HUD, ANGLE sets `CameraRig.Angle` (pitch, yaw;
  eased), TAKE PHOTO captures at full resolution (`FrameBudget.Sharp`) with a plate (airport, stars), saves to
  `persistentDataPath/Photos` (`Hud.LastPhoto`), SHARE opens the share sheet (`Plugins/iOS/CrosswindShare.mm`;
  `NSPhotoLibraryAddUsageDescription` from `IosCapabilities`).
- Shop rows say what is spent and what is kept and open a card first (`UI/Hud.Offer.cs`, `Sim.ProductContents`); the
  Time Warp card shows `Sim.PreviewWarp` (money after the bank's share, what it would finish).
- Telemetry events (`Telemetry.Track/Feature/LayoutEdit/OfferViewed`; list in `Tools/stats-worker/README.md` with the
  retention queries): purchases only as product id + outcome (`Purchase.*`, since 2026-12-15), never prices, receipts or
  transaction ids (`docs/privacy.html` says so; the App Store privacy label must list Purchases > Analytics, not linked). Glyphs added to
  `Tools/art/icons.py` (render only new names: `icons.py camera eye`).
- Placement has reach (`Core/Sim.Coverage.cs`, `CoverageTests`): an item serves the floor cells within `Reach(want)`
  of its footprint (+1 a level; food and shops 7, fun and info 6, toilets 5, seating and cleanliness 4; the lounge has
  none). `Coverage(want)` is the share of open floor in reach; `ReachedSupply = Supply x CoverFactor` (from
  `CoverFloor` 0.5 at none to 1 at all) feeds the needs and `RetailLevel`. Cached by a fingerprint of the floor.
  Saves from before the rule (`reachSet` false with items placed) get `ReachGraceHours` (48 h real time, fading).
  `BestSpot` (summed-area table of uncovered open cells) is where `PlaceAnywhere` and the SHOP put things;
  `CoverageGain` is the placing bar's hint. View: `World/FloorMap.cs` (green in reach, red missing, gold what the
  ghost adds), shown while placing and by a rating's SHOW ON THE FLOOR (`UI/Hud.Coverage.cs`).
- UNDO on the floor (`Core/Sim.Undo.cs`, `UndoTests`): the last `UndoDepth` placements, moves, upgrades and sales,
  for `UndoSeconds` of real time, exactly reversed (money, rating never below the current star, the event's and
  tasks' counts); not saved. Button bottom-left in the terminal (`Hud.Coverage.BuildUndo`).
- Specialisations (`Core/Sim.Specialism.cs`, `SpecialismTests`; from 4 stars, `SpecStars`): Cargo Hub (needs the cargo
  terminal), Premium Terminal, Low-cost Base, Regional Connector in `State.specialism` ("" none). The first choice is
  free, then `SpecialismCost` (max of 50K x `Map.CostScale` and 30 minutes of income) and a 24 h real-time cooldown;
  selling up clears it. Effects are small multipliers (`SpecLanding`, `SpecPax`, `SpecLounge`, `SpecRetail`,
  `SpecCargoPay`, `SpecClassPay`, `SpecFlights`, `SpecMood`, `SpecOnTime`, `SpecialOdds`, `SpecContractPay`), each read
  on one line in `FlightValue`, `OnTimeTarget`, `Pay`, `IdleRate`, `ListedRate`, `RollMarket`, and exactly neutral when
  unset (keep it so: the pacing timeline must not move). Low-fare airlines: `Sim.LowFare`. UI: BUILD (`Hud.Specialism.cs`).
- Recruit board (`Core/Sim.Recruit.cs`, `RecruitTests`, UI `Hud.Recruit.cs` under the crates): each crate gives a token
  (`State.recruitTokens`), a spare copy at the top level gives `SpareTokens` by rarity besides its gems; odds, the Epic
  guarantee and the dice are untouched (`OpenCrate` and `Recruit` share `Join`). `RecruitBoard`: three people a week from
  `Week` alone (own dice; at most one Legendary; someone not met while any are left), `Recruit(id)` at `RecruitPrice`
  (5/12/30/80) once per person a week. A `wanted` pick costs a quarter less and is on the board at least one week in
  `WantedEvery` (4). Tokens only come from crates: no money buys a person.
- Journal and hall of fame (`Core/Sim.Journal.cs`, `JournalTests`, UI `Hud.Journal.cs` in EMPIRE before SETTINGS):
  firsts kept across airports in `State.journal` (`JournalFlight` in `Pay`, `JournalGradeA` in `TurnDay`); full pages
  (visiting airlines, classes A-E, contract kinds) pay `PageGems` once (`ClaimPage`). Old saves are back-filled with what
  is certain, on day 0 (`BackfillJournal`, end of `Repair`). `SellAndMove(toMap, photo)` keeps a `LegacyRecord` first
  (stars, flights, earned, grade-A days, items, best contract, `Hud.LastPhoto`) and a trophy (a record, no bonus).
- Weekly events (`Core/Sim.Events.cs`, `EventTests`): six in rotation; Storm Season (`EventDef.Storm/Fog/SnowScale`
  roughen `NextWeather`; counts `rough`: flights away on time in bad weather) and Cargo Surge (`CargoLevel` + `CargoPay`
  in `FlightValue`'s cargo part, `FreightOdds` in `RollMarket`; counts `cargoMinutes`) change the week. `EventPrep` is the
  "be ready" list on the EMPIRE card. The week's event is kept in `State.eventId` (older saves mid-week keep their
  `LegacyRotation` event), so lengthening the rotation never swaps an event mid-week.
- Your airline's look (`Core/Sim.Livery.cs`, `LiveryTests`): `liveryPattern` (Classic, Plain, Cheatline, Two-Tone,
  Swoosh, Full Colour), `liveryTrim` (0 = Matched), `emblem` (none, star, chevron, ring, wing, leaf), `airlineName`
  (screened by `FriendRules`). They open by stars (`LiveryStars`, a sale counts as 5) or the most aircraft owned at once
  (`State.fleetBest`); nothing is sold. Zeros are the Classic look old saves had. Only `"own"` takes the livery path in
  `World/Aircraft.cs` (`OwnSkin`, `OwnBands`, `Emblem`; at most about 210 extra triangles). UI: `UI/Hud.Livery.cs` in AIRLINES.
- Co-op week (`Core/Sim.Coop.cs`, `CoopTests`, UI `UI/Hud.Coop.cs` in FRIENDS): `Pay` adds seats x 2 to
  `State.coopPassengers` for the `Week`; `FriendsClient.ReportCoop` -> `POST /v1/coop/report` (every 3 min signed in, 1 min
  with FRIENDS open) keeps the higher count per player and week and returns the total over you and your mutual friends
  and `members`. Tiers `CoopBase` (2.5K/10K/30K/80K) x (5 + 4 x (members - 1)) / 5 pay `CoopGems` once each a week, in
  order; `COOP_BASE` in worker.js must match. Worker tests: `node --test` in `Tools/friends-worker`; the table is
  `migrations/0001_coop.sql` (run it with wrangler before deploying the worker; ask the owner first).
- Ambitions (`Core/Sim.Ambitions.cs`, `AmbitionTests`; not the journal's "milestones"): first jet, full apron, first
  wide-body, whole terminal open, first jumbo, per airport (kept as "map:id" in `ambitionsDone/Claimed`), each with
  `AmbitionSteps` (what it needs, ticked; a facility to build) and gems. Class ones complete at the first landing here
  (`NoteLanding` in `Advance`, `State.classesHere`, reset by `SellAndMove`); `AmbitionReached` fires once. One can be
  pinned (`State.pinnedAmbition`). UI `UI/Hud.Ambition.cs`: the card under the goal card (the pinned one, or the next once
  the guide is done), EMPIRE's AMBITIONS, the moment (the camera follows the first of a class in, the banner's kicker
  `_bannerKicker`, the fanfare), and the star before/after (`ShootAirfield`: an offscreen camera from a fixed spot,
  pictures in `persistentDataPath/Stars/<map>_<stars>.png`; a baseline is kept for the current rating).
- Express Lane (`Sim.AdPass` = `crosswind.adpass`, non-consumable, `Sim.AdFree`): the rewarded adverts' rewards (boost,
  doubled time away) without the advert, within the same `AdsPerDay`. The shop hides it on device until the App Store
  offers it (`iap.py` creates it; ask before running the setup job).

## Audit fixes (after 1.0)

- **Selling an airport** (`Sim.SellAndMove`, `SellTests`): every `GameState` field is either an airport's or the career's
  (`Sim.AirportFields` / `Sim.CareerFields`; a test fails when a new field is in neither). `StartAirport` copies every
  airport field from a fresh state, so nothing of the old airport (a runway closure, wear, fuel, loans, the day's
  tallies, bookings) arrives at the new one. A new field: add its name to one of the two lists.
- **Saves** (`Core/SaveFiles.cs`, `SaveFileTests`): written to `.tmp`, flushed, then swapped in with the old save kept as
  `.bak`; loading takes the newest complete copy of the three. Never delete the save before the new one is in place.
- **Purchases** (`Sim.Store.cs`, `App/Store.cs`, `StoreTests`): each attempt has an id; cancelling or failing one ends
  only that one. What a one-time pack paid is `State.oncePaid`, apart from owning it, so a restore before the receipt
  settles still pays its gems once. The shop's wait ends after `AnswerWait` seconds if the store never answers.
- **Friends sign-in** (`Tools/friends-worker`): `/v1/register` takes the Sign in with Apple identity token and the
  server verifies it (signature, issuer, audience, expiry); each device has its own row in `sessions`
  (`migrations/0002_sessions.sql`), `/v1/signout` ends one. `AppleAccount.IdentityToken` fetches a fresh token.
- **Away earnings** (`Sim.SettleAway`, `CollectAway`): worked out once on return, kept in the save (`awayOwed`,
  `awayFor`) until collected; a boost only counts for the part of the time away it covered.
- **Co-op**: `coopEarned` keeps tiers reached when the goal grows; the server's higher count of yours wins; tiers left
  unclaimed at the week's end wait in `coopCarryGems` (`ClaimCoopCarry`).
- **Planner and OPS** both judge crowding on `HourlyTraffic` (`WorstHour`, `AutoPlan`, the planner chart).
  `IdleRate` counts a route's terms (`TermsFlights`, `TermsPay`).
- **Terminal walks** (`Interior.Walk`): returns false for a place walled off; nobody walks through what stands between
  (a step of at most `StepIn` into the thing they use is fine). `CoverageGain` is signed (moving to a worse spot shows
  the loss). The hall of fame photo is `State.photo`, the last one taken at that airport (a file name in `Photos`).
- **iOS export** (`Tools/ios-export.sh`, `Tools/check-export.py`): publishes only a committed state on main, with
  `ios-export.json` (commit, version, run, zip SHA-256). The Codemagic job (train repo, branch `codemagic/crosswind`)
  runs `check-export.py` before signing; start it with `EXPECT_COMMIT=<sha>`.

- **Second audit** (2026-12-10): Settings > Erase everything also drops a cloud save waiting on the offer card
  (`GameRoot.Restart`). `SaveSystem.Save` returns false on a failed write and leaves `savedAt` at the last good save;
  `GameRoot.Save` then skips iCloud and toasts (every 5 min at most). `MeshBuilder.ToObject` adds `OwnedMesh`, which
  frees the object's mesh with it: never point a `ToObject` object at a shared or cached mesh. The co-op run and an
  airline's goodwill count a departure only when it was actually on time; a late shift flight still costs no goodwill
  and no day grade.

- **Third audit** (2026-12-10): a save copy is trusted only if `GameState.SaveProblem` finds nothing (every field
  in `SaveKeys`, a version up to `SaveVersion`, a sane `savedAt`); otherwise an older whole copy wins. `Store.Buy`
  refuses to open the store when the attempt can't be saved (`GameRoot.Save` returns bool). `SettleAway` pays from
  `awaySettledTo`, so a span away is paid once. A flight keeps the terms it was sent in under (`termsAt`,
  `FlightTerms`). Route AUTO PLAN restarts a moved route's arrivals; contract AUTO PLAN keeps the player's plan if a
  fresh one would unplace anything. A contract hour that passes with no flight is `missed` (toast, BOOK column).
  `PassengerDemand` leaves paused airlines out. `PlacedAmenity.paid` caps a sale at half the price paid. COLLECT and
  the contract toast give what reaches the airport after the loan's share (`BankShare`). Ground meshes and the rain
  material are freed with their objects. A running shift keeps a clock chip in OPS and while placing, and photo mode
  holds the game during a shift (`Hud.HoldsTime`).
- **Builds after the third audit**: `Tools/ios-export.sh` also publishes `ios-<commit 12>`; the EAS recipe fetches the
  export of `EAS_BUILD_GIT_COMMIT_HASH` and `check-export.py` requires `EXPECT_COMMIT`. Android bundles are test
  builds (test adverts, test statistics, define `CW_TEST_DISTRIBUTION`) unless `ANDROID_DISTRIBUTION=production`.
  Version codes must keep rising: pass `ANDROID_VERSION_CODE` above the last uploaded (169 after this audit).
  Android SHARE sends a read-only content link (`CrosswindShare$Provider`), SAVE writes to Pictures/Crosswind; the
  app opts out of auto-backup.
- **Parallel runway** (tower level 8, `RunwayLanes` = 2): arrivals land on a second runway `Layout.ParallelGap` west of
  the first (`Layout.ArrivalX`), departures leave from the first; one of each at a time (`Sim.RunwayFree`). The view
  draws both (`AirportView` `Strip`), a lit link between them at the exit, and moves the west fence and scenery edge
  to `Layout.WestX`.
- **Co-op week rollover**: `/v1/coop/report` also returns `last` (the week before, final: totals, head count, runs).
  `RollCoop` keeps what the old week was credited with (`coopPrev*`); `Sim.SettleCoopWeek` adds any tier a friend's
  late report reached to `coopCarryGems`, once.

- **Fourth audit** (2026-12-10, `fix/audit-4`): a purchase attempt remembers the transactions the store already
  listed when it began (`PendingPurchase.known`; `Store.Buy` reads the receipts first) and recovery only takes a
  receipt dated from the attempt on (`ClockTight`); an earlier-dated one is paid after `AmbiguousWait` with the
  attempt left watching. A charter in the day's last hour is noted missed first thing next day. Contract AUTO PLAN
  keeps `plannedAt` (and so a miss) for a booking it did not move; a flight on its way in keeps the stand it was
  sent to (`FlightState.kept`). `HourlyCapacity` counts charters. Selling resets `coopStreak`. A landing keeps the
  runway it began on (`PlaneView._landX`). The coach bubble is sized to its wrapped line with the dots' row below.
  Android tries OpenGL ES 3 before Vulkan (the API 37 emulator ran out of memory under Vulkan; check real Adreno
  and Mali phones before changing it back). `Tools/android-build.sh` refuses uncommitted changes, deletes the old
  bundle first and writes `android/crosswind.aab.json` (commit, version code, SHA-256).
- **Launch audit** (2026-12-10, `fix/launch-audit`): purchases are one payout per attempt. A receipt settles an
  attempt at once only when stamped at or after it began (`ClockTight` is gone); one stamped up to `ClockSlack`
  earlier settles it only after `AmbiguousWait`, and then closes it. A new receipt no attempt is left to take is
  never paid: it goes in `State.purchaseLog` (`Sim.PurchaseLog`, `PurchaseUnmatched`, `PurchaseRef` = the "CW-" code
  the shop shows under YOUR PURCHASES ON THIS DEVICE). A store answer with no transaction id is never given a
  made-up or guessed id: it goes through `Store.Deliver`. Accepting a cloud save carries open attempts across
  (`Sim.CarryPurchases`). Adverts wait for Google's consent flow (`Ads.Start` -> UMP update, form if required,
  `CanRequestAds` before the SDK starts or loads; Settings row when `Ads.PrivacyOptionsRequired`): the consent
  message itself is made in the AdMob account (Privacy & messaging). CHALLENGE A FRIEND shows only when the
  worker's `/shift/<id>` page answered this session (`Hud.GuestLinkLive`).
- **Release recheck** (2026-12-10, `fix/billing-race`): an attempt's payout is kept in the save
  (`State.settled`, `Sim.Settle`, `AttemptSettled`): `Grant` with an attempt that is already settled pays nothing and
  writes the late transaction in the purchase record as not added, and such a transaction is never a `Candidate`
  for a later attempt. The app reads receipts while `Sim.WatchingReceipts` (an attempt open, or one begun within
  `PendingFor`), so a late receipt is recorded even with nothing pending. A challenge link opens the briefing card
  (`Hud.OfferGuestFromLink`: READY, and the friend's score to beat from `?s=`, `Sim.GuestTargetFromLink`), never
  the shift itself; the share link and the worker page carry `?s=<score>`.
- **Co-op settlement** (worker `migrations/0004_coop_settle.sql`: `former`, `coop_final`): last week is counted over
  the friends each player had when it ended, takes late reports for `COOP_LATE` (48 h; the game sends last week's
  count as `prev` until acknowledged, `Sim.CoopOwed` / `AckCoopPrev`), then is written once and answered from
  `coop_final` (`last.final`). Run the migration before deploying the worker.

- **Final audit** (2026-12-11, `fix/final-audit`, `FinalAuditTests`): a save whose every copy is dated ahead of the
  device clock (a wrong date, or moved on and back) is kept and dated now, never replaced by a new game
  (`SaveSystem.Load`'s second pass); `Sim.SettleClock` (called where a save becomes the game) pulls back timers left
  ahead. A cloud save with a `SaveProblem` is never adopted or offered. `SellAndMove` fills the tanks, clears UNDO and
  is refused with a loan outstanding (`SellBlocked`). The guide and ambitions skip what the map's runway can never
  take (`GoalPossible`, `SkipImpossibleGoals`, `AmbitionPossible`; `PerkOptions(toMap)` for the signature route).
  `research_26` asks for every project (25; the id stays, Game Center ids can't change). Furniture sold within
  `SellCountsBack` of being bought or upgraded gives back the rating and counts it earned (`PlacedAmenity.at`).
  Streak gems roll over with the bonus (`DayReport.gemsCarried`). A receipt stamped before an attempt whose store
  list was read is recorded as unplaced rather than dropped (`knewAtAttempt`, `SkewAllowed`). Starting a shift clears
  `FlightState.shift` on stragglers. Time Warp also moves the next shift and the specialism cooldown. Photos are
  pruned to the hall of fame's plus the newest `PhotosKept`; Erase everything deletes `Photos` and `Stars`. A watched
  advert waits up to 1.5 s for its reward after closing (`Ads.AfterClose`); a failed consent update is retried.
  View: `AirportView.DropStrays` removes aircraft whose flight is gone (a sale drops every flight with no
  `FlightChanged`); `FlightState.total` is a phase's whole length, so a view made mid-phase starts where the aircraft
  is. The shift panel sits under the ambition card. `Hud.OnDestroy` frees what the HUD made outside its canvas (the
  placing ghost, passenger ring, photo and before/after textures); `GameRoot.Show` clears `CameraRig.Angle`. Android
  back (`Hud.Back`) closes prompts, crate, incident, before/after and terminal cards, and leaves must-answer cards
  alone. `AirportView` checks its rebuild key five times a second (a full rebuild measured 51 ms in the Editor).

- **Challenge shift** (`Core/Sim.Guest.cs`, `GuestTests`, `UI/Hud.Guest.cs`): ninety seconds at a fixed airport that
  is the same for everyone (`Sim.Guests`: `bowser`, `whiteout`, `stands`; the week's is `GuestOfWeek`). It is the
  ordinary shift machinery with id `"guest"` on a state built by `Sim.GuestState(id)` (`State.guest` set: no arrivals,
  weather turns, incidents or day's end). `GameRoot.BeginGuest` saves the player's airport, holds it in
  `GameRoot.Home` (a simulation nobody listens to) and puts the challenge's on screen as `GameRoot.Sim`;
  `EndGuest` brings it back. **Anything that saves, buys, reminds or reports uses `GameRoot.Home`** (Store,
  Reminders, Telemetry, GameCenter, `Save`); HUD features that talk to a server check `GameRoot.Guesting`. Score
  (`GuestOutcome`): 1000 a departure on time, 250 late, up to 240 for not keeping aircraft waiting, 10 a spare second
  with all away; `GuestWhy` names the longest wait (`ShiftState.worstWait/Stand/Service`). The best is kept in the
  player's save (`guestBest`, `NoteGuest`). The result card has RETRY (straight back in), CHALLENGE A FRIEND
  (`GuestPicture`: a 1080 x 1350 card drawn by its own camera, shared with `GuestBrag` and `Hud.GuestWeb` + id) and
  DONE. Links: `crosswind://shift/<id>` (iOS URL scheme, Android intent filter, `GameRoot.OnLink`) opens one
  directly; the worker serves `/shift/<id>` (a page with that link and both stores). Changing a scenario changes
  everyone's scores: tune with `GuestTests` (a quick hand clears all six with a few seconds spare, a slow one does
  not) and keep `SHIFTS` in worker.js in step.

## Running the airport (after 1.0)

- **Dispatcher** (`Core/Sim.Dispatcher.cs`): after the first flight handled by hand (`DispatcherFlights`), a job whose
  crew is busy, or that isn't wanted yet, can be queued (`Order`, `FlightState.orders`, `DispatcherSlots` = 2 + tower / 2);
  the crew goes the moment it is free and the aircraft is ready (`Sends`). Managed services are never queued (their
  manager sends them). `Dispatch` on a busy crew queues instead of refusing.
- **Flight board** (`Hud.Board.cs`): a dispatch queue. Urgent rows (`QueueRank`) carry the stand, the next job as a
  button (`JobFor`: SEND / QUEUE / QUEUED / BUSY) and the time left (`Sim.TimeLeft`); a tap anywhere else on the row
  centres the aircraft and opens its card with the same button (`OpenFlight`, `Hud.Guide.cs`). The compact view stays.
  Service bubbles show the same clock and a QUEUED state.
- **First charter** (`Core/Sim.FirstCharter.cs`, `Hud.Charter.cs`; `State.firstCharter` is its stage): when contracts
  open, one charter from an airline already flying here stays at the top of the market until signed. It is **not**
  auto-placed: the player picks its stand and hour in the planner. When it has left, a card gives the three marks and
  the decision behind each (`DebriefWhy`), then the airline offers two follow-ups (`CharterChoice`: the busiest part of
  the day at `PeakPay`, or the quietest). Airports that already flew contracts skip it. Tests about the ordinary market
  set `firstCharter = CharterOver`.
- **Forecasts**: `RoutePay(route, terms, slot)` is the one multiplier both a landed flight (`Pay`) and the away
  estimate (`IdleRate`) use. `HourlyCapacity(out limit)` counts service crews and names what limits the hour;
  `PlanNote` says why AUTO PLAN left a route where it was. The AIRLINES sheet says on each route whether it flies
  while away (`AwayNote`).
- **Shifts** (`Core/Sim.Shifts.cs`, `Hud.Shift.cs`; `State.shift`): a wave of aircraft against a clock, offered one at
  a time once the airport runs (`ShiftsOpen`) and waiting until started. Kinds come round in turn (`backlog` in rain,
  `vip` with `Crews(Pushback)` held at 1, `freight` with the cargo terminal); an airport after the first opens with
  its own (`opening`: the map's weather held, or twice the wave on Coral Cay and Meridian City). A shift's aircraft
  (`FlightState.shift`) are never sent by managers while it runs (`Managed`), land ahead of the pattern, lead the
  board, and their lateness is not held against the airline or the day. The clock is `ShiftSeconds` (what a wave
  takes with every crew sent at once, half as much again; waves are trimmed to `ShiftLongest`). The panel under the
  guide card is the offer, the running objective and the result. A standing order outranks a manager (`Sends`).
- **Relocation perk** (`Core/Sim.Relocate.cs`; `State.perk`, `perkArg`, `blueprint`): `SellAndMove(map, perk, arg)`
  takes one thing along, chosen on the sale card (`PerkOptions`): a manager (hired from the start at their level), a
  signature route (`Signature`: signable whatever the stars, `SignaturePay`), or the terminal's blueprint (half
  price per piece up to the old count, `BuildBlueprint` from the terminal catalogue). The next sale replaces it.
- **Co-op's second half** (`Sim.Coop.cs`): each flight on time lengthens `coopStreak`; a joint tier needs its
  passenger tier and a run of `CoopStreaks[i]` at any one airport of the group (`CoopPairGems`). The worker stores
  `streak` and names the friend with the longest run and the one with the most passengers (`CoopHelpers`). Needs
  worker migration `0003_coop_streak.sql`; against an older worker the run is your own.
- **Planner** (`Hud.Ops.cs` `PlannerPage`, `Sim.PlanPreview`): a tap on an hour holds the picked contract there
  (`_opsAimStand/_opsAimHour`): a ghost of the whole block, `+1`/`-1` on the bars, the stand's hours before and
  after, then SET DOWN (or a second tap). Free hours are coloured by what the hour would become (fits, tight,
  over). A tap on a day-part's band zooms the grid to its six hours (`_opsZoom`). `Glow` makes a graphic breathe.
- **Terminal overlays** (`FloorMap`, `Hud.Needs.cs`): a tap on a rating lights the floor at once (no second tap);
  QUEUES lights the parts of the hall and looks at the one holding the flow back; a want's map adds a bar across
  each gate lounge (`Sim.GateState`: covered, uncovered, shut) and the card names the gates with none in reach
  (`UncoveredGates`).
- **Apron signals** (`World/StandSignals.cs`): unlit sprites, so they carry through night and weather. A bar and a
  symbol at the head of each stand show its next job (`StateOf`: waiting for a crew, in hand, ready to go); guard
  lights flash at the two holding points (painted in `AirportView`, on a black panel with red stop lights); `Halo`
  is the pool of light under a working vehicle. Vehicles wear their department's colour on the roof (`Gse`) and are
  drawn a fifth over scale.
- **Approach view and moments** (`Scenery.Landmark`, tower caps in `AirportView`, `Sim.Moments.cs`, `Hud.Moments.cs`):
  each map has a landmark beyond the north end of the runway and its own tower roof; photo mode's APPROACH angle
  looks up the centre line at it. The first jet to park raises a card (`Sim.Moment`, `State.firstJet`), and the sale
  card has LAST PHOTO; either picture's note (`State.photoNote`) goes into the hall of fame with the photo.
- **Android / Google Play** (`docs/ANDROID.md`): `Tools/android-build.sh` builds `android/crosswind.aab` in batch
  mode from the `../crosswind-android` checkout (`Editor/AndroidBuild.cs`). Android branches: `Ads`, `Reminders`,
  `Store` (`GoogleKey`), `Hud.Back`, `Hud.Photo` share (`Plugins/Android/CrosswindShare.java`), `Device.Android` for
  wording. Google Play Games (2026-12-15) stands in for Game Center and iCloud: `Platform/PlayHangar.cs` +
  `Plugins/Android/CrosswindPlayGames.java` (project 331293896956 in `CrosswindPlayGames.androidlib`), boards and
  achievements through `GameCenter` (ids `Core/PlayGamesIds.cs` = `docs/play/games.json`), the save through
  `CloudSave` (a saved game read after launch: `CloudSave.Unseen`, `Core/CloudFiling`). Details in `docs/ANDROID.md`.
- **TestFlight builds go through Expo** (`.eas/build/ios-unity.yml`, `eas.json`, `app.json`; `docs/STORE.md`):
  `Tools/ios-export.sh`, then `eas build -p ios --profile production --non-interactive --no-wait`. `app.json`'s
  version must equal the game's. Ask before starting a build. Codemagic is the fallback.

- **Accounts on both platforms** (2026-12-12): `Platform/GoogleAccount.cs` holds `GoogleAccount` (Android: Credential
  Manager through `Plugins/Android/CrosswindGoogle.java`, libraries in `Editor/CrosswindAccountDependencies.xml`) and
  `Account`, the facade the HUD and `Store` use (`Provider`, `With`, `SignIn`, `IdentityToken`, `SignOut`). Sign in
  with Google is offered only when `GoogleAccount.WebClientId` (the OAuth **web** client id) is filled in; the worker
  needs the same value as the variable `GOOGLE_CLIENT_ID` and hashes Google accounts as `account:google:<sub>`.
  The player's picture is `State.playerIcon`, a number into `FriendRules.Faces` (sixteen crew portraits, order fixed
  for good; `ICONS` in worker.js; `migrations/0005_icon.sql` before deploying). UI: `Hud.Friends.ProfileRows`
  (name, picture) and `AskPicture`. Live since 2026-12-12: Google Cloud project `rushingtech-crosswind` (consent screen in production; one web client = `WebClientId` / the worker's `GOOGLE_CLIENT_ID` in wrangler.toml; two Android clients for `com.rushingtech.crosswind`, one per signing certificate: Play app signing and the upload key), migration 0005 run, worker deployed. Not yet run on an Android device.


- **Account, coach and toast** (2026-12-12): the player's picture at the left of the status block opens ACCOUNT
  (`UI/Hud.Account.cs`, `AccountTab` = 7, not on the rail): name, picture, Sign in with Apple/Google, sign out,
  delete account, HELP (HOW TO PLAY, a guided challenge shift). FRIENDS only links to it. `UI/Hud.Coach.cs`: the guided
  challenge shift (the first challenge ever, PlayerPrefs `cw_guest_coached`; SHOW ME HOW on the offer card sets
  `GuestCoachWanted`) drives Priya's spotlight (`Hud.Tutorial.Spotlight`) through intro, first aircraft, send a crew,
  the board, the last jobs and the twist, the clock; `Time.timeScale` is 0 while she explains. HOW TO PLAY is five
  cards (`ShowHowTo`). The toast measures its text and grows to two lines (`Hud.Feedback.Toast`). App Review notes
  that say where the account is must name the picture at the top left.
- **Finding your way** (2026-12-12, `UI/Hud.Help.cs`): a tap on the goal card goes where the goal is done (`GoToGoal`:
  a sheet opened and the row lit by `PointAt(tab, title)`, a gold frame for five seconds; the NEXT ^ corner folds it).
  A button that can't be used opens a card, not a toast (`ShowBlocked` -> `FixFor(reason)`: what fixes it and a button
  there; new block reasons should match one of its patterns). Money and gems in the status block open the STORE
  (`StoreTab` = 8, `OpenStore("money"|"gems")`). `Ui.Clear` hides children at once, so a same-frame search of a list
  skips the old rows. In the terminal a finger on the item being placed drags it (`DragPad` -> `GrabPlacing`). Hall signs
  are `Interior.Board`: the board leans like its lettering (`LeanBox`), and the words are fitted to it (`FitLetters`).
- **The team's calls** (`Core/Sim.Calls.cs`, tests `CallsTests`, UI `UI/Hud.Calls.cs`): everyone on duty has one call (`CrewDef.Call/Says/Kind/Surge`),
  made from their face on the bar at the bottom right. Most are a surge (their effect counts `1 + Surge` times for `CallSeconds`
  of game time, in `CrewFx`); Sam clears the weather, Hal and Zara pay minutes of `IdleRate`. They rest in real time (`CallRest`
  by rarity; `State.calls`). `Quips` are the lines someone on duty says when something of theirs happens (`Quip(about)`, the
  bubble over the bar, at most one every `QuipEvery` seconds). **Forecast**: the next weather is rolled ahead
  (`State.weatherNext/weatherNextFor`, `RollWeatherAhead`) and shown by the clock from tower level `ForecastTower` or with Sam on
  duty. **Today's dispatch**: a challenge shift made from the date (`GuestById("day<Today>")`, `DispatchToday`, five kinds of
  day), `DispatchGems` the first finish each day (`NoteDispatch`), its own pill above CHALLENGE SHIFT; look challenges up with
  `Sim.GuestById`, not `Sim.Guests[...]`.

## 1.0.1: first minutes, low camera, money and clocks

- **First minutes**: no welcome or finish card. `Hud.Tutorial.FirstView` starts on the first aircraft and goes home when it leaves; `Sim.FirstEver` lets it
  taxi and empty in a third of the time (FUEL within ten seconds) and the first three flights come at most 25 s apart. A tap anywhere near counts. No step
  needs a NEXT; goals before `two_stars` pay themselves (`Hud.ClaimNow`). `UpdateCalm` shows the rail's buttons, the clock and the board one at a time, by
  the guide (`Past(step, goalId)`): a new button needs a line there. All are shown from three stars or at a later airport, and AIRFIELD always inside the hall.
- **Guide**: name goals by id (`Goals.At("two_stars")`), never by number. A save from 1.0 is moved by `Goals.FromOldPlace` (`goalsSet`): when adding a step, that
  table needs a second set. The flight-count goals were cut (30, 200, 1,500): a long one is a stretch with nothing to do.
- **Camera**: `CameraRig` comes down as it closes in (`Near`: pitch 40 to 14, lens 22 to 44 degrees), so the town and sky stand behind the aircraft;
  `HomeFocus`/`HomeDistance` depend on the stands. Photo mode and the hall keep the long lens. `StartAt` cuts, `Follow` glides.
- **Payments**: the store's answer and RevenueCat's list name one payment by two ids. `ReconcilePurchases` first matches what was paid to its line in the list and
  renames it in every record; an attempt whose list was read (`knew`) takes any line it did not have, whatever the clock says; the oldest attempt takes the oldest line.
- **iCloud** (iPhone): only a copy this device wrote, took or was kept over may be replaced (`CloudSave.Know`, whole meta line); anything else is offered. Android keeps `Unseen`.
- **Clock**: `SettleClock` runs on every return. Days and weeks counted ahead come back after the clock has stayed back 20 hours (`clockBackAt`). What was
  finished and not collected is paid when the day, the event or the airport turns over.
- **Costs**: managers cost with the map's `CostScale`, fuel with its `IncomeScale` (with the cost scale the last airport would lose money on every flight).
- **Meshes**: aircraft and trucks share one mesh each (`MeshBuilder.Shared`): never destroy a `sharedMesh`; what is built for one object has `OwnedMesh`.
- **Lists** rebuild only with no finger down. A press that changes what lies under the finger asks `TooSoon()` first.
- **Store pictures**: `Tools/art/shop_pics.py` (free) from the rendered icons; a new product needs `shop_<id>.png`.
