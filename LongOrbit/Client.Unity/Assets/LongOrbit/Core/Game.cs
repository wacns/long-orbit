using System;
using System.Collections.Generic;

namespace LongOrbit.Core
{
    /// <summary>
    /// The rules engine: owns the state, settles the economy and validates every command.
    /// Every command settles first and then either applies completely or changes nothing, which
    /// is the same contract the authoritative server will expose in milestone M5.
    ///
    /// PROTOTYPE STUB: time comes from the caller. In this local slice that is the device clock,
    /// which a player can change. The M5 backend must pass trusted server time instead.
    /// </summary>
    public sealed partial class Game
    {
        public readonly GameConfig Config;
        public GameState State { get; private set; }
        public EconomyPlan Plan { get; private set; }

        private readonly Dictionary<int, GeneratedSystem> _systems = new Dictionary<int, GeneratedSystem>();
        private GalaxyMap _galaxy;

        private Game(GameConfig config, GameState state)
        {
            Config = config;
            State = state;
            RebuildPlan();
        }

        // ------------------------------------------------------------------ creation / loading

        public static Game NewGame(GameConfig config, long seed, long nowMs)
        {
            var s = new GameState
            {
                SaveVersion = SaveMigration.CurrentVersion,
                RulesVersion = config.RulesVersion,
                UniverseSeed = seed,
                GalaxyVersion = GalaxyGenerator.CurrentVersion,
                CreatedMs = nowMs,
                LastSettledMs = nowMs,
                Credits = config.StartCredits * Units.Credits,
                StationLevel = 1,
                // The introduction and story beats apply to this game from its start (Story.cs).
                StoryVersion = Story.CurrentVersion,
                // The starting hauler waits for the player's launch, with the Autopilot as the fallback (Game.Opening.cs).
                LaunchPending = config.AutopilotDelaySeconds > 0,
                // The first era's moment needs no ceremony (v0.31.0, Game.Ladders.cs).
                EraShown = 1,
            };
            s.Ships.Add(new Ship { Id = s.NextId++, Role = ShipRole.Scout });
            s.Ships.Add(new Ship { Id = s.NextId++, Role = ShipRole.Hauler });
            foreach (var r in config.Research) s.Research.Add(new ResearchState { Id = r.Id });

            var game = new Game(config, s);
            game.UnlockSystem(0);
            s.AccrualBudgetTicks = game.AccrualCapTicks();
            // The weekly event of the week the game starts in, from this moment (v0.20.0).
            game.StartEvent(nowMs, WeeklyEvents.WeekOf(nowMs));
            return game;
        }

        /// <summary>Wraps a loaded state. Returns null when the save cannot be used.</summary>
        public static Game FromState(GameConfig config, GameState state)
        {
            // Older save versions are brought up to date first; unknown ones are refused (SaveMigration).
            if (!SaveMigration.Migrate(state) || state.Systems == null || state.Systems.Count == 0) return null;
            if (state.Station == null) state.Station = new Inventory();
            if (state.Stats == null) state.Stats = new Stats();
            // v0.31.0: an older save with progress is refitted once (Game.Refit.cs). Read before the
            // rules are recorded: it keeps its old RulesVersion until the client completes the Refit.
            bool refit = RefitWanted(config, state);
            // Saves keep loading across rules versions; record which rules now apply to this game.
            if (!refit) state.RulesVersion = config.RulesVersion;
            foreach (var r in config.Research)
            {
                bool found = false;
                foreach (var rs in state.Research) if (rs.Id == r.Id) found = true;
                if (!found) state.Research.Add(new ResearchState { Id = r.Id });
            }
            var game = new Game(config, state);
            if (refit)
            {
                // The old sale and sink prices until the switch: the plan is built again with the flag set.
                game.RefitDue = true;
                game.RebuildPlan();
            }
            game._loadedSettledMs = state.LastSettledMs;
            game.EnsureCommissionBase();
            game.LoadAnomalies();
            game.LoadTerraforming();
            game.LoadMilestones();
            game.LoadMegaprojects();
            game.LoadBuildQueue();
            game.LoadEvents();
            game.LoadStory();
            game.LoadVerbs();
            game.LoadCommissionBoard();   // v0.31.0: terms of the commissions after the current one
            return game;
        }

        // ------------------------------------------------------------------ lookups

        public GeneratedSystem GetSystem(int index)
        {
            GeneratedSystem g;
            if (!_systems.TryGetValue(index, out g))
            {
                int version = Config.GenVersion;
                foreach (var s in State.Systems) if (s.Index == index) version = s.GenVersion;
                g = WorldGenerator.Generate(State.UniverseSeed, index, version);
                _systems[index] = g;
            }
            return g;
        }

        /// <summary>
        /// The star systems of this universe and the jump lanes between them. Built on first use and
        /// extended in place: a sector is generated only once it is reachable, that is when the exit
        /// star of the sector before it is open. Nothing about sectors is saved; the open systems
        /// decide how many exist, so the map can never grow past the player's reach.
        /// </summary>
        public GalaxyMap Galaxy
        {
            get
            {
                if (_galaxy == null)
                {
                    int version = State.GalaxyVersion > 0 ? State.GalaxyVersion : 1;
                    _galaxy = GalaxyGenerator.Generate(State.UniverseSeed, version);
                    _galaxyCheckedSystems = -1;
                }
                ExtendGalaxy();
                return _galaxy;
            }
        }

        private int _galaxyCheckedSystems = -1;

        /// <summary>Generates every sector that has become reachable since the last check.</summary>
        private void ExtendGalaxy()
        {
            // Systems only open by being added to the list, so a changed count is the only moment a
            // new sector can become reachable. Each pass needs another open system, so this is bounded.
            if (_galaxy == null || _galaxyCheckedSystems == State.Systems.Count) return;
            _galaxyCheckedSystems = State.Systems.Count;
            while (IsSystemUnlocked(GalaxyGenerator.ExitStarOf(_galaxy.SectorCount - 1))) GalaxyGenerator.AddSector(_galaxy);
        }

        public bool IsSystemUnlocked(int index)
        {
            foreach (var s in State.Systems) if (s.Index == index) return true;
            return false;
        }

        /// <summary>Display name of a star system; unique within the generated map.</summary>
        public string SystemName(int index)
        {
            var stars = Galaxy.Stars;
            return index >= 0 && index < stars.Count ? stars[index].Name : GetSystem(index).Layout.Name;
        }

        public BodyLayout GetBodyLayout(int bodyId)
        {
            var sys = GetSystem(WorldGenerator.SystemOf(bodyId));
            foreach (var b in sys.Layout.Bodies) if (b.Id == bodyId) return b;
            return null;
        }

        public BodyState FindBody(int bodyId)
        {
            foreach (var s in State.Systems)
                foreach (var b in s.Bodies)
                    if (b.Id == bodyId) return b;
            return null;
        }

        public Colony FindColony(int id)
        {
            foreach (var c in State.Colonies) if (c.Id == id) return c;
            return null;
        }

        public Colony FindColonyOnBody(int bodyId)
        {
            foreach (var c in State.Colonies) if (c.BodyId == bodyId) return c;
            return null;
        }

        public Ship FindShip(int id)
        {
            foreach (var s in State.Ships) if (s.Id == id) return s;
            return null;
        }

        public Route FindRouteByShip(int shipId)
        {
            foreach (var r in State.Routes) if (r.ShipId == shipId) return r;
            return null;
        }

        public Mission FindMissionByShip(int shipId)
        {
            foreach (var m in State.Missions) if (m.ShipId == shipId) return m;
            return null;
        }

        /// <summary>The survey mission heading for or orbiting a body, if any.</summary>
        public Mission FindMissionForBody(int bodyId)
        {
            foreach (var m in State.Missions) if (m.Kind == MissionKind.Survey && m.TargetBodyId == bodyId) return m;
            return null;
        }

        /// <summary>The jump mission heading for a star system, if any.</summary>
        public Mission FindMissionForSystem(int systemIndex)
        {
            foreach (var m in State.Missions) if (m.Kind == MissionKind.Jump && m.TargetSystem == systemIndex) return m;
            return null;
        }

        public Facility FindFacility(Colony c, int slot)
        {
            foreach (var f in c.Facilities) if (f.Slot == slot) return f;
            return null;
        }

        public ResearchState FindResearch(int id)
        {
            foreach (var r in State.Research) if (r.Id == id) return r;
            return null;
        }

        public bool IsResearched(int id)
        {
            var r = FindResearch(id);
            return r != null && r.Status == ResearchStatus.Done;
        }

        public ResearchState ActiveResearch()
        {
            foreach (var r in State.Research) if (r.Status == ResearchStatus.InProgress) return r;
            return null;
        }

        public int CountHaulers()
        {
            int n = 0;
            foreach (var s in State.Ships) if (s.Role == ShipRole.Hauler) n++;
            return n;
        }

        public int CountScouts()
        {
            int n = 0;
            foreach (var s in State.Ships) if (s.Role == ShipRole.Scout) n++;
            return n;
        }

        /// <summary>Colonies on worlds outside the home system.</summary>
        public long CountColoniesAbroad()
        {
            long n = 0;
            foreach (var c in State.Colonies) if (WorldGenerator.SystemOf(c.BodyId) != 0) n++;
            return n;
        }

        public long CountBuiltKinds(params FacilityType[] kinds)
        {
            long n = 0;
            foreach (var kind in kinds)
            {
                bool any = false;
                foreach (var c in State.Colonies)
                    foreach (var f in c.Facilities)
                        if (f.Type == kind && f.Level > 0) any = true;
                if (any) n++;
            }
            return n;
        }

        public long CountResearchDone()
        {
            long n = 0;
            foreach (var r in State.Research) if (r.Status == ResearchStatus.Done) n++;
            return n;
        }

        public long CountFocusedColonies()
        {
            long n = 0;
            foreach (var c in State.Colonies) if (c.Focus != Focus.None) n++;
            return n;
        }

        public int UnlockedSlots(Colony c)
        {
            var body = FindBody(c.BodyId);
            int bySlots = body != null ? SiteCount(body) : 0;
            int open = Math.Min(Config.TierSlots[c.Tier], bySlots);
            // A fully terraformed world (v0.21.0) opens one more site, after every site of its own;
            // terraforming needs a tier that opens all of those (TerraformTierNeeded).
            if (open >= bySlots && TerraformSiteOpen(c)) open = bySlots + 1;
            return open;
        }

        // ------------------------------------------------------------------ orbital platforms

        /// <summary>True once a research with the Orbital Platforms effect is complete.</summary>
        public bool HasOrbitalPlatforms()
        {
            foreach (var def in Config.Research)
                if (def.Effect == EffectKind.OrbitalPlatforms && IsResearched(def.Id)) return true;
            return false;
        }

        /// <summary>
        /// True for a surveyed gas giant: a colony there lives on platforms in orbit rather than on
        /// the surface. Decided by the body type, never by the stored traits, which stay as generated.
        /// </summary>
        public static bool IsOrbital(BodyState body) { return body != null && body.Surveyed && body.Type == BodyType.GasGiant; }

        /// <summary>True if the colony on this body (if any) is an orbital one.</summary>
        public bool IsOrbitalColony(Colony c) { return c != null && IsOrbital(FindBody(c.BodyId)); }

        /// <summary>
        /// True when an outpost may be founded on the body as far as its kind goes (cost, the colony
        /// limit and an existing colony are checked by EstablishOutpost): a surveyed colonizable
        /// world, or a surveyed gas giant once Orbital Platforms is researched.
        /// </summary>
        public bool CanSettle(BodyState body)
        {
            if (body == null || !body.Surveyed) return false;
            return body.Colonizable || (IsOrbital(body) && HasOrbitalPlatforms());
        }

        /// <summary>Building sites a colony on this body can grow to: the surveyed slots, or GasGiantSlots orbital sites.</summary>
        public int SiteCount(BodyState body)
        {
            if (body == null) return 0;
            return IsOrbital(body) ? Config.GasGiantSlots : body.Slots;
        }

        /// <summary>Generator output on this body in permille of the base: sunlight, or atmospheric fusion around a gas giant.</summary>
        public int GeneratorPermille(BodyState body)
        {
            if (body == null) return 0;
            return IsOrbital(body) ? Config.GasGiantGeneratorPermille : body.Solar;
        }

        /// <summary>
        /// Whether this kind of facility suits the colony's world, ignoring cost, sites and the
        /// opening guard: no Extractor around a gas giant (there is no surface ore), and Gas
        /// Harvesters only there. Returns Ok or NotAllowed.
        /// </summary>
        public Err FacilityAllowed(Colony c, FacilityType type)
        {
            bool orbital = IsOrbitalColony(c);
            if (orbital && type == FacilityType.Extractor) return Err.NotAllowed;
            if (!orbital && type == FacilityType.Harvester) return Err.NotAllowed;
            return Err.Ok;
        }

        /// <summary>
        /// Credits per tick from one Gas Harvester at a level, at full power, after the current market
        /// bonus, Expansions and deep-space trade (v0.31.0; not the station's sale: gas is sold from orbit).
        /// </summary>
        public long HarvestRate(FacilityDef def, int level)
        {
            return checked(Config.Output(def, level) * (1000 + MarketBonusPermille(StationLevel())) / 1000 * HarvestGrowthPermille() / 1000);
        }

        /// <summary>
        /// What Expansions and deep-space trade add to gas, in permille (v0.31.0): ExpansionPermilleNow
        /// times SectorDepthPermilleNow; 1000 while a Refit is due.
        /// </summary>
        public long HarvestGrowthPermille()
        {
            if (RefitDue) return 1000;
            return checked(ExpansionPermilleNow() * SectorDepthPermilleNow() / 1000);
        }

        public string BodyName(int bodyId)
        {
            var b = GetBodyLayout(bodyId);
            return b != null ? b.Name : Strings.T("loc.unknown");
        }

        public string LocName(int loc)
        {
            if (loc == 0) return Strings.T("loc.station");
            var c = FindColony(loc);
            return c != null ? BodyName(c.BodyId) : Strings.T("loc.unknown");
        }

        public bool LocExists(int loc) { return loc == 0 || FindColony(loc) != null; }

        public Inventory LocInventory(int loc) { return loc == 0 ? State.Station : FindColony(loc).Inv; }

        public long LocCap(int loc, Res r)
        {
            if (loc == 0) return r == Res.Ore ? Plan.StationOreCap : Plan.StationAlloyCap;
            var cp = Plan.FindColony(loc);
            if (cp == null) return 0;
            return r == Res.Ore ? cp.OreCap : cp.AlloyCap;
        }

        /// <summary>
        /// Additive total of one bonus group, capped at the configured ceiling: finished research
        /// plus finished megaproject stages (v0.16.0).
        /// </summary>
        public int Bonus(EffectKind kind)
        {
            int sum = 0;
            foreach (var def in Config.Research)
                if (def.Effect == kind && IsResearched(def.Id)) sum += def.Value;
            sum += MegaBonus(kind);
            return Math.Min(sum, Config.BonusCeilingPermille);
        }

        /// <summary>
        /// Applies a reduction group (an EffectKind whose value means "this much less") to an amount.
        /// The group is additive and capped like any bonus, and in addition by ReductionCeilingPermille.
        /// A positive amount never drops below <paramref name="floor"/>; zero stays zero.
        /// </summary>
        public long Reduce(long amount, EffectKind kind, long floor) { return Reduce(amount, kind, floor, 0); }

        /// <summary>
        /// As Reduce(amount, kind, floor), with <paramref name="extraPermille"/> (from the command
        /// station) added to the research group before the bonus and reduction ceilings apply.
        /// </summary>
        public long Reduce(long amount, EffectKind kind, long floor, int extraPermille)
        {
            if (amount <= 0) return amount;
            int group = Math.Min(Bonus(kind) + Math.Max(0, extraPermille), Config.BonusCeilingPermille);
            int cut = Math.Min(group, Config.ReductionCeilingPermille);
            long reduced = checked(amount * (1000 - cut)) / 1000;
            return Math.Max(reduced, Math.Min(floor, amount));
        }

        /// <summary>Most colonies that can run at once: the base limit plus research.</summary>
        public int MaxColonies() { return Config.MaxColonies + Bonus(EffectKind.ColonySlots); }

        /// <summary>Most scouts that can be owned: the base limit plus research.</summary>
        public int MaxScouts() { return Config.MaxScouts + Bonus(EffectKind.ScoutSlots); }

        /// <summary>Most haulers that can be owned: the base limit plus the command station's hauler bays and megaproject bays.</summary>
        public int MaxHaulers() { return Config.MaxHaulers + StationHaulerSlots(StationLevel()) + Bonus(EffectKind.HaulerSlots); }

        // ------------------------------------------------------------------ command station

        /// <summary>The command station's level, 1 to StationMaxLevel. Saves from before v0.8.0 store 0, which is level 1.</summary>
        public int StationLevel() { return Math.Max(1, State.StationLevel); }

        public bool StationUpgrading() { return State.StationUpgradeEndMs > 0; }

        /// <summary>Upgrade time to <paramref name="targetLevel"/> in milliseconds, after research (Modular Construction).</summary>
        public long StationUpgradeMs(int targetLevel)
        {
            return Reduce(Config.StationUpgradeMs(targetLevel), EffectKind.BuildTimePermille, Config.MinJobSeconds * 1000L);
        }

        /// <summary>Station storage at a level, before research, as a permille of the level 1 storage.</summary>
        public int StationStoragePermille(int level) { return 1000 + Config.StationStoragePermillePerLevel * (Math.Max(1, level) - 1); }

        /// <summary>Station storage for ore or alloy at a level, in internal units, after research.</summary>
        public long StationCap(Res resource, int level)
        {
            int storage = 1000 + Bonus(EffectKind.StoragePermille);
            long baseCap = resource == Res.Ore ? Config.StationOreCap : Config.StationAlloyCap;
            long scale = resource == Res.Ore ? Units.Ore : Units.Alloy;
            // The station's own expansion applies first, then the research storage bonus.
            return checked(baseCap * StationStoragePermille(level) / 1000 * storage / 1000 * scale);
        }

        /// <summary>Extra haulers the station's bays allow at a level: one each at levels 3, 6 and 9.</summary>
        public int StationHaulerSlots(int level)
        {
            int every = Math.Max(1, Config.StationHaulerEveryLevels);
            return Math.Max(1, level) / every;
        }

        /// <summary>How much shorter round trips to or from the station are at a level, in permille (before the ceiling).</summary>
        public int StationRouteCutPermille(int level) { return Config.StationRouteTimePermillePerLevel * (Math.Max(1, level) - 1); }

        /// <summary>How much more the station market pays at a level, in permille (before the ceiling).</summary>
        public int StationMarketPermille(int level) { return Config.StationMarketPermillePerLevel * (Math.Max(1, level) - 1); }

        /// <summary>
        /// The market bonus group: research (Trade Exchange) plus the station, additive and capped
        /// by the bonus ceiling, at the given station level.
        /// </summary>
        public int MarketBonusPermille(int stationLevel)
        {
            return Math.Min(Bonus(EffectKind.MarketPermille) + StationMarketPermille(stationLevel), Config.BonusCeilingPermille);
        }

        /// <summary>
        /// Market price per internal unit at a station level, after research and (v0.31.0) the sale:
        /// the station's sale step times Expansions times deep-space trade (SalePermilleNow), which
        /// applies outside the bonus ceiling. Multiplied before dividing, so nothing is lost to
        /// rounding (alloy at station 15: 10 x 1,280 x 4,000 / 10^6 = 51). See MarketPrice.
        /// </summary>
        public long MarketPriceAt(Res resource, int stationLevel)
        {
            long basePrice = resource == Res.Ore ? Config.OrePrice : Config.AlloyPrice;
            return checked(basePrice * (1000 + MarketBonusPermille(stationLevel)) * SalePermilleNow(stationLevel) / 1000) / 1000;
        }

        /// <summary>
        /// Upgrades the command station by one level. Like a facility upgrade it is paid at once and
        /// finishes after a while, through the settlement job loop; only one runs at a time.
        /// </summary>
        public Err UpgradeStation(long nowMs)
        {
            Begin(nowMs);
            if (StationUpgrading()) return Err.Busy;
            int level = StationLevel();
            if (level >= Config.StationMaxLevel) return Err.MaxLevel;

            int target = level + 1;
            long credits = Config.StationUpgradeCredits(target);
            long alloy = Config.StationUpgradeAlloy(target);
            var funds = CheckFunds(credits, alloy, 0);
            if (funds != Err.Ok) return funds;

            Spend(credits, alloy, 0);
            NoteInvested(credits);
            State.StationUpgradeEndMs = nowMs + StationUpgradeMs(target);
            return Done();
        }

        /// <summary>Price of the next scout, or 0 when none can be bought.</summary>
        public long ScoutBuyCredits() { int n = CountScouts(); return n < MaxScouts() ? Config.ScoutBuyCredits(n) : 0; }

        public long ScoutBuyAlloy() { int n = CountScouts(); return n < MaxScouts() ? Config.ScoutBuyAlloy(n) : 0; }

        /// <summary>
        /// Market price in internal credits per internal unit of ore or alloy, after research and the
        /// command station. Whole internal units only: alloy's base price is 10 per internal unit,
        /// so its price moves in steps of 10% of the base.
        /// </summary>
        public long MarketPrice(Res resource) { return MarketPriceAt(resource, StationLevel()); }

        /// <summary>Credits to build (level 1) or upgrade a facility to <paramref name="targetLevel"/>, after research.</summary>
        public long FacilityCostCredits(FacilityDef def, int targetLevel)
        {
            return Reduce(Config.CostCredits(def, targetLevel), EffectKind.FacilityCostPermille, 1);
        }

        /// <summary>Construction time in milliseconds for <paramref name="targetLevel"/>, after research.</summary>
        public long BuildMs(FacilityDef def, int targetLevel)
        {
            // While a Refit is due an older save's queued levels (10 at most) start at their old times.
            long ms = RefitDue && targetLevel <= Config.LadderFromLevel ? Config.BuildMsBeforeLadder(def, targetLevel) : Config.BuildMs(def, targetLevel);
            return Reduce(ms, EffectKind.BuildTimePermille, Config.MinJobSeconds * 1000L);
        }

        public long AccrualCapTicks()
        {
            int hours = Config.AccrualCapHours;
            foreach (var def in Config.Research)
                if (def.Effect == EffectKind.AccrualHours && IsResearched(def.Id)) hours = Math.Max(hours, def.Value);
            return hours * 3600L * 1000L / Units.TickMs;
        }

        /// <summary>
        /// Hauler round trip between two locations in seconds, after research and, for a trip to or
        /// from the station, the station's docking speed (added to the research group). Never below 1.
        /// </summary>
        public int TravelSeconds(int fromLoc, int toLoc) { return TravelSecondsAt(fromLoc, toLoc, StationLevel()); }

        /// <summary>As TravelSeconds, at a given station level.</summary>
        public int TravelSecondsAt(int fromLoc, int toLoc, int stationLevel)
        {
            int docking = fromLoc == 0 || toLoc == 0 ? StationRouteCutPermille(stationLevel) : 0;
            return (int)Reduce(BaseTravelSeconds(fromLoc, toLoc), EffectKind.RouteTimePermille, Math.Max(1, Config.MinJobSeconds), docking);
        }

        private int BaseTravelSeconds(int fromLoc, int toLoc)
        {
            int sysA, slotA, sysB, slotB;
            Coordinates(fromLoc, out sysA, out slotA);
            Coordinates(toLoc, out sysB, out slotB);
            if (sysA == sysB) return Config.RouteBaseSeconds + Config.RouteSecondsPerOrbit * Math.Abs(slotA - slotB);
            // Between systems the hauler follows the jump lanes. Systems 0 and 1 are always one lane
            // apart, so routes from v0.1.x saves keep their rate.
            int hops = Galaxy.Hops(sysA, sysB);
            if (hops < 1) hops = Math.Abs(sysA - sysB);
            return Config.RouteBaseSeconds + Config.RouteSecondsPerOrbit * (slotA + slotB) + Config.RouteSecondsPerJump * hops;
        }

        private void Coordinates(int loc, out int system, out int slot)
        {
            system = 0; slot = 0;
            if (loc == 0) return;
            var c = FindColony(loc);
            if (c == null) return;
            system = WorldGenerator.SystemOf(c.BodyId);
            slot = WorldGenerator.SlotOf(c.BodyId);
        }

        /// <summary>
        /// Internal units a hauler of this level moves per tick on a route: its capacity (with the
        /// research bonus) times the source's route cargo (v0.29.0: breakpoints of the Extractor or
        /// Refinery there), over the round trip.
        /// </summary>
        public long RouteRate(int shipLevel, Res res, int fromLoc, int toLoc)
        {
            long capacity = Config.HaulerCapacity(shipLevel) * (1000 + Bonus(EffectKind.HaulPermille)) / 1000;
            capacity = checked(capacity * RouteCargoPermille(fromLoc, res) / 1000);
            return checked(capacity * Units.Scale(res) / TravelSeconds(fromLoc, toLoc));
        }

        /// <summary>
        /// The goal on offer: an authored contract, or after the last one an endless commission.
        /// Never null once the game has started.
        /// </summary>
        public ContractDef CurrentContract()
        {
            if (State.ContractIndex < Config.Contracts.Count) return Config.Contracts[State.ContractIndex];
            if (_commission == null || _commission.Index != State.ContractIndex) _commission = MakeCommission(State.ContractIndex);
            return _commission;
        }

        public bool InCommissions { get { return State.ContractIndex >= Config.Contracts.Count; } }

        private ContractDef _commission;

        private enum CommissionKind { Alloy = 0, Ore = 1, Credits = 2, Data = 3 }

        private CommissionKind KindOf(int contractIndex)
        {
            return (CommissionKind)((contractIndex - Config.Contracts.Count) % 4);
        }

        /// <summary>The lifetime counter a commission measures, in display units.</summary>
        private long CommissionStat(CommissionKind kind)
        {
            switch (kind)
            {
                case CommissionKind.Alloy: return State.Stats.AlloyDelivered / Units.Alloy;
                case CommissionKind.Ore: return State.Stats.OreExtracted / Units.Ore;
                case CommissionKind.Credits: return State.Stats.CreditsIncome / Units.Credits;
                default: return State.Stats.DataProduced / Units.Data;
            }
        }

        /// <summary>
        /// The table terms of a commission (v0.14.0): its kind, round, target and rewards. The round
        /// keeps counting (it numbers the title); targets and rewards grow only for the first
        /// CommissionMaxSteps rounds.
        /// </summary>
        private void TableTerms(int contractIndex, out CommissionKind kind, out int round, out long target, out long credits, out long data)
        {
            int n = contractIndex - Config.Contracts.Count;
            round = n / 4;
            int steps = Math.Min(round, Config.CommissionMaxSteps);
            kind = KindOf(contractIndex);
            switch (kind)
            {
                case CommissionKind.Alloy: target = GameConfig.GrowCeil(150, Config.CommissionGrowthPermille, steps); credits = 1200; data = 40; break;
                case CommissionKind.Ore: target = GameConfig.GrowCeil(2500, Config.CommissionGrowthPermille, steps); credits = 1000; data = 30; break;
                case CommissionKind.Credits: target = GameConfig.GrowCeil(6000, Config.CommissionGrowthPermille, steps); credits = 0; data = 80; break;
                default: target = GameConfig.GrowCeil(150, Config.CommissionGrowthPermille, steps); credits = 1500; data = 0; break;
            }
            credits = credits == 0 ? 0 : GameConfig.GrowCeil(credits, Config.CommissionRewardGrowthPermille, steps);
            data = data == 0 ? 0 : GameConfig.GrowCeil(data, Config.CommissionRewardGrowthPermille, steps);
        }

        /// <summary>
        /// A commission: its terms from the board (v0.31.0, fixed by the command that opened it), or
        /// the table's for an index without board terms (a commission in flight from an older save,
        /// or the board off).
        /// </summary>
        private ContractDef MakeCommission(int contractIndex)
        {
            CommissionKind kind;
            int round;
            long target, credits, data;
            TableTerms(contractIndex, out kind, out round, out target, out credits, out data);
            var terms = BoardTerms(contractIndex);
            if (terms != null) { target = terms.Target; credits = terms.Reward; data = terms.Data; }
            string textKey;
            switch (kind)
            {
                case CommissionKind.Alloy: textKey = "commission.alloy"; break;
                case CommissionKind.Ore: textKey = "commission.ore"; break;
                case CommissionKind.Credits: textKey = "commission.credits"; break;
                default: textKey = "commission.data"; break;
            }
            var def = new ContractDef
            {
                Index = contractIndex,
                RewardCredits = credits,
                RewardData = data,
                IsCommission = true,
                TextKey = textKey,
                Round = round,
                Target = target,
                Progress = g => new[] { g.CommissionProgress(kind), target },
            };
            // Title and Goal in the language current now, for tools and tests; the HUD asks Strings
            // at display time, so a language change shows at once.
            def.Title = Strings.ContractTitle(def);
            def.Goal = Strings.ContractGoal(def);
            return def;
        }

        private long CommissionProgress(CommissionKind kind)
        {
            // Before the snapshot exists (only possible for a moment while loading) nothing counts yet.
            if (State.CommissionFor != State.ContractIndex + 1) return 0;
            return Math.Max(0, CommissionStat(kind) - State.CommissionBase);
        }

        /// <summary>Takes the starting snapshot for the current commission if it has none yet (never its terms: SetBoardTerms).</summary>
        private void EnsureCommissionBase()
        {
            if (!InCommissions || State.CommissionFor == State.ContractIndex + 1) return;
            State.CommissionFor = State.ContractIndex + 1;
            State.CommissionBase = CommissionStat(KindOf(State.ContractIndex));
        }

        // ------------------------------------------------------------------ plan

        private void RebuildPlan()
        {
            var old = Plan;
            var plan = new EconomyPlan
            {
                RefineRatio = Config.RefineRatio,
                ReliefRate = Config.ReliefPerTick,
                ReliefFloor = Config.ReliefFloorCredits * Units.Credits,
            };

            int storage = 1000 + Bonus(EffectKind.StoragePermille);
            plan.StationOreCap = StationCap(Res.Ore, StationLevel());
            plan.StationAlloyCap = StationCap(Res.Alloy, StationLevel());

            var colonies = new List<Colony>(State.Colonies);
            colonies.Sort((a, b) => a.Id.CompareTo(b.Id));
            plan.Colonies = new ColonyPlan[colonies.Count];
            var index = new Dictionary<int, ColonyPlan>();

            int extractGroup = Bonus(EffectKind.ExtractPermille);
            int refineGroup = Bonus(EffectKind.RefinePermille);
            int labGroup = Bonus(EffectKind.LabPermille);
            int ceiling = Config.BonusCeilingPermille;
            int marketBonus = MarketBonusPermille(StationLevel());
            long harvestGrowth = HarvestGrowthPermille();   // v0.31.0: Expansions and deep-space trade
            // Overdrive and the Trade Window (v0.30.0) multiply what every sale pays; the base price
            // and harvest stay beside the boosted ones for every measurement (Game.Verbs.cs).
            int boost = SaleBoostPermille();

            checked
            {
                for (int i = 0; i < colonies.Count; i++)
                {
                    var c = colonies[i];
                    var body = FindBody(c.BodyId);
                    var cp = new ColonyPlan
                    {
                        ColonyId = c.Id,
                        OreIdx = EconomyPlan.VColonyBase + 2 * i,
                        AlloyIdx = EconomyPlan.VColonyBase + 2 * i + 1,
                    };

                    long extract = 0, refine = 0, lab = 0, harvest = 0, depotLevels = 0;
                    // Anomaly results (v0.19.0) improve one world for good; with none these are the plain traits.
                    long oreRichness = (long)body.OreRichness * (1000 + WorldBonusPermille(c.BodyId, AnomalyOutcome.OreBonus)) / 1000;
                    long labBonusHere = (long)body.LabBonus * (1000 + WorldBonusPermille(c.BodyId, AnomalyOutcome.LabBonus)) / 1000;
                    // Terraforming (v0.21.0) adds this world's environment bonus to the research
                    // groups, under their ceiling. With no terraforming these are the groups as they were.
                    int environment = TerraformBonusPermille(c.BodyId);
                    int extractBonus = 1000 + Math.Min(extractGroup + environment, ceiling);
                    int refineBonus = 1000 + Math.Min(refineGroup + environment, ceiling);
                    int labBonus = 1000 + Math.Min(labGroup + environment, ceiling);
                    foreach (var f in c.Facilities)
                    {
                        if (f.Level <= 0) continue;
                        var def = Config.Facilities[f.Type];
                        long output = Config.Output(def, f.Level);
                        switch (f.Type)
                        {
                            case FacilityType.Extractor: extract += output; break;
                            case FacilityType.Refinery: refine += output; break;
                            case FacilityType.Laboratory: lab += output; break;
                            case FacilityType.Depot: depotLevels += f.Level; break;
                            case FacilityType.Harvester: harvest += output; break;
                        }
                    }

                    // Power from the finished levels (Game.Ladders.cs ColonyPower, shared with
                    // PowerAfterPermille). One shared throttle: when power is short every machine
                    // slows by the same share.
                    long supply, demand;
                    ColonyPower(c, -1, 0, false, out supply, out demand);
                    cp.PowerSupply = supply;
                    cp.PowerDemand = demand;
                    cp.PowerPermille = ThrottlePermille(supply, demand);

                    int mining = FocusFactor(c.Focus, Focus.Mining);
                    int industry = FocusFactor(c.Focus, Focus.Industry);
                    int science = FocusFactor(c.Focus, Focus.Science);

                    // Stacking: planet, focus and research are separate multiplicative groups.
                    cp.ExtractRate = extract * oreRichness / 1000 * mining / 1000 * extractBonus / 1000 * cp.PowerPermille / 1000;
                    cp.RefineOreRate = refine * body.RefineBonus / 1000 * industry / 1000 * refineBonus / 1000 * cp.PowerPermille / 1000;
                    cp.RefineOutRate = cp.RefineOreRate * plan.RefineRatio;
                    cp.LabRate = lab * labBonusHere / 1000 * science / 1000 * labBonus / 1000 * cp.PowerPermille / 1000;
                    // Gas is sold where it is skimmed, so the market bonus (research and station) applies; focus does not.
                    // v0.31.0: Expansions and deep-space trade raise gas too (the station's sale does not).
                    cp.HarvestBase = harvest * (1000 + marketBonus) / 1000 * harvestGrowth / 1000 * cp.PowerPermille / 1000;
                    cp.HarvestRate = cp.HarvestBase * boost / 1000;

                    cp.OreCap = (Config.ColonyOreCapPerTier * c.Tier + Config.DepotOrePerLevel * depotLevels) * storage / 1000 * Units.Ore;
                    cp.AlloyCap = (Config.ColonyAlloyCapPerTier * c.Tier + Config.DepotAlloyPerLevel * depotLevels) * storage / 1000 * Units.Alloy;

                    var prev = old != null ? old.FindColony(c.Id) : null;
                    if (prev != null)
                    {
                        cp.LastExtract = prev.LastExtract; cp.LastRefineOut = prev.LastRefineOut;
                        cp.ExtractLimit = prev.ExtractLimit; cp.RefineLimit = prev.RefineLimit;
                    }
                    plan.Colonies[i] = cp;
                    index[c.Id] = cp;
                }

                var routes = new List<Route>(State.Routes);
                routes.Sort((a, b) => a.Id.CompareTo(b.Id));
                var list = new List<RoutePlan>();
                foreach (var r in routes)
                {
                    var ship = FindShip(r.ShipId);
                    if (ship == null || !LocExists(r.FromLoc) || !LocExists(r.ToLoc)) continue;
                    var rp = new RoutePlan
                    {
                        RouteId = r.Id,
                        ShipId = r.ShipId,
                        Resource = r.Resource,
                        RoundTripSeconds = TravelSeconds(r.FromLoc, r.ToLoc),
                        Rate = RouteRate(ship.Level, r.Resource, r.FromLoc, r.ToLoc),
                    };
                    bool ore = r.Resource == Res.Ore;
                    rp.SrcIdx = r.FromLoc == 0 ? (ore ? EconomyPlan.VStationOre : EconomyPlan.VStationAlloy)
                                               : (ore ? index[r.FromLoc].OreIdx : index[r.FromLoc].AlloyIdx);
                    if (r.ToLoc == 0)
                    {
                        rp.DeliveredStatIdx = ore ? EconomyPlan.VStatOreDelivered : EconomyPlan.VStatAlloyDelivered;
                        rp.Sold = ore ? State.AutoSellOre : State.AutoSellAlloy;
                        rp.BasePrice = MarketPrice(r.Resource);
                        rp.Price = rp.BasePrice * boost / 1000;
                        rp.DstIdx = ore ? EconomyPlan.VStationOre : EconomyPlan.VStationAlloy;
                        rp.DstCap = ore ? plan.StationOreCap : plan.StationAlloyCap;
                        // Sold above a reserve: kept up to the reserve, never above the station's storage.
                        if (rp.Sold) rp.Reserve = Math.Min(Math.Max(0, ore ? State.OreReserve : State.AlloyReserve) * Units.Scale(r.Resource), rp.DstCap);
                    }
                    else
                    {
                        rp.DstIdx = ore ? index[r.ToLoc].OreIdx : index[r.ToLoc].AlloyIdx;
                        rp.DstCap = ore ? index[r.ToLoc].OreCap : index[r.ToLoc].AlloyCap;
                    }
                    var prev = old != null ? old.FindRouteByShip(r.ShipId) : null;
                    if (prev != null && prev.RouteId == r.Id) { rp.LastMoved = prev.LastMoved; rp.Limit = prev.Limit; }
                    list.Add(rp);
                }
                plan.Routes = list.ToArray();
            }

            plan.VectorSize = EconomyPlan.VColonyBase + 2 * colonies.Count;
            Plan = plan;
        }

        /// <summary>Permille factor a colony's focus applies to one kind of work.</summary>
        public int FocusFactor(Focus colonyFocus, Focus work)
        {
            if (colonyFocus == Focus.None) return 1000;
            return colonyFocus == work ? 1000 + Config.FocusBonusPermille : 1000 - Config.FocusPenaltyPermille;
        }

        private long[] ToVector()
        {
            var v = new long[Plan.VectorSize];
            v[EconomyPlan.VCredits] = State.Credits;
            v[EconomyPlan.VData] = State.ResearchData;
            v[EconomyPlan.VStationOre] = State.Station.Ore;
            v[EconomyPlan.VStationAlloy] = State.Station.Alloy;
            v[EconomyPlan.VStatOreExtracted] = State.Stats.OreExtracted;
            v[EconomyPlan.VStatAlloyProduced] = State.Stats.AlloyProduced;
            v[EconomyPlan.VStatOreDelivered] = State.Stats.OreDelivered;
            v[EconomyPlan.VStatAlloyDelivered] = State.Stats.AlloyDelivered;
            v[EconomyPlan.VStatCreditsIncome] = State.Stats.CreditsIncome;
            v[EconomyPlan.VStatDataProduced] = State.Stats.DataProduced;
            v[EconomyPlan.VStatCreditsBoost] = State.Stats.CreditsBoostExtra;
            foreach (var cp in Plan.Colonies)
            {
                var c = FindColony(cp.ColonyId);
                v[cp.OreIdx] = c.Inv.Ore;
                v[cp.AlloyIdx] = c.Inv.Alloy;
            }
            return v;
        }

        private void FromVector(long[] v)
        {
            State.Credits = v[EconomyPlan.VCredits];
            State.ResearchData = v[EconomyPlan.VData];
            State.Station.Ore = v[EconomyPlan.VStationOre];
            State.Station.Alloy = v[EconomyPlan.VStationAlloy];
            State.Stats.OreExtracted = v[EconomyPlan.VStatOreExtracted];
            State.Stats.AlloyProduced = v[EconomyPlan.VStatAlloyProduced];
            State.Stats.OreDelivered = v[EconomyPlan.VStatOreDelivered];
            State.Stats.AlloyDelivered = v[EconomyPlan.VStatAlloyDelivered];
            // A lifetime statistic: saturates (v0.31.0, Game.SatAdd) instead of overflowing later.
            State.Stats.CreditsIncome = StatClamp(v[EconomyPlan.VStatCreditsIncome]);
            State.Stats.DataProduced = v[EconomyPlan.VStatDataProduced];
            State.Stats.CreditsBoostExtra = StatClamp(v[EconomyPlan.VStatCreditsBoost]);
            foreach (var cp in Plan.Colonies)
            {
                var c = FindColony(cp.ColonyId);
                c.Inv.Ore = v[cp.OreIdx];
                c.Inv.Alloy = v[cp.AlloyIdx];
            }
        }

        // ------------------------------------------------------------------ settlement

        /// <summary>
        /// Advances the economy from the last checkpoint to <paramref name="nowMs"/>.
        /// Time only moves forward and only in whole ticks on a fixed grid, so settling once over a
        /// long interval gives exactly the same result as settling many times over its pieces.
        /// A job takes effect at the first tick boundary at or after its end time. Production is
        /// limited by the accrual budget; job timers are not.
        /// Pass present = true while the player is actually in the app: it refills the budget.
        /// </summary>
        public SettleReport Settle(long nowMs, bool present)
        {
            var report = new SettleReport();
            long ticks = nowMs > State.LastSettledMs ? (nowMs - State.LastSettledMs) / Units.TickMs : 0;
            if (ticks > 0)
            {
                long[] v = ToVector();
                long[] start = (long[])v.Clone();
                report.ElapsedMs = ticks * Units.TickMs;

                while (ticks > 0)
                {
                    // Also ends an Overdrive or a Trade Window, and unlocks the verbs a finished job earned (v0.30.0).
                    if (ApplyDueJobs(State.LastSettledMs, report)) RebuildPlan();
                    if (CatchDue(State.LastSettledMs))
                    {
                        // v0.30.0: a catch's hauler docks. Its payout changes balances, so the state
                        // must be current first, and the balances are read back after.
                        FromVector(v);
                        if (ApplyDueCatch(State.LastSettledMs)) RebuildPlan();   // a Trade Window started
                        v = ToVector();
                    }
                    if (EventDue(State.LastSettledMs))
                    {
                        // A week ended: its event reads the counters and may grant rewards, so the
                        // state must be current first, and the balances are read back after.
                        FromVector(v);
                        EndEvents(State.LastSettledMs);
                        v = ToVector();
                    }

                    long step = ticks;
                    long nextJob = NextJobEndMs();
                    if (nextJob != long.MaxValue)
                    {
                        long untilJob = (nextJob - State.LastSettledMs + Units.TickMs - 1) / Units.TickMs;
                        if (untilJob < 1) untilJob = 1;
                        if (untilJob < step) step = untilJob;
                    }

                    long productive = Math.Min(step, State.AccrualBudgetTicks);
                    if (productive > 0)
                    {
                        Economy.Simulate(v, Plan, productive);
                        State.AccrualBudgetTicks -= productive;
                        report.ProductionTicks += productive;
                        AccrueOverdrive(productive);   // v0.30.0: the gauge charges over productive ticks only
                    }
                    if (productive < step)
                    {
                        report.IdleTicks += step - productive;
                        report.CapReached = true;
                    }

                    State.LastSettledMs = checked(State.LastSettledMs + step * Units.TickMs);
                    ticks -= step;
                }

                FromVector(v);
                report.OreExtracted = v[EconomyPlan.VStatOreExtracted] - start[EconomyPlan.VStatOreExtracted];
                report.AlloyProduced = v[EconomyPlan.VStatAlloyProduced] - start[EconomyPlan.VStatAlloyProduced];
                report.OreDelivered = v[EconomyPlan.VStatOreDelivered] - start[EconomyPlan.VStatOreDelivered];
                report.AlloyDelivered = v[EconomyPlan.VStatAlloyDelivered] - start[EconomyPlan.VStatAlloyDelivered];
                report.CreditsEarned = v[EconomyPlan.VStatCreditsIncome] - start[EconomyPlan.VStatCreditsIncome];
                report.DataProduced = v[EconomyPlan.VStatDataProduced] - start[EconomyPlan.VStatDataProduced];
            }

            if (ApplyDueJobs(State.LastSettledMs, report)) RebuildPlan();
            if (CatchDue(State.LastSettledMs) && ApplyDueCatch(State.LastSettledMs)) RebuildPlan();   // v0.30.0
            EndEvents(State.LastSettledMs);
            SettleTransients(State.LastSettledMs);   // v0.30.0: bank the Transients missed as Drift Caches
            if (present) State.AccrualBudgetTicks = AccrualCapTicks();
            EnsureCommissionBase();
            ReportEvents(report);
            ReportLadderBreakpoints(report);   // v0.31.0: ladder breakpoints, ahead of the milestones (one banner slot)
            ReportMilestones(report);
            return report;
        }

        private long NextJobEndMs()
        {
            long next = long.MaxValue;
            foreach (var c in State.Colonies)
                foreach (var f in c.Facilities)
                    if (f.UpgradeEndMs > 0 && f.UpgradeEndMs < next) next = f.UpgradeEndMs;
            foreach (var r in State.Research)
                if (r.Status == ResearchStatus.InProgress && r.EndMs < next) next = r.EndMs;
            foreach (var m in State.Missions)
                if (m.State == MissionState.Traveling && m.EndMs < next) next = m.EndMs;
            if (State.StationUpgradeEndMs > 0 && State.StationUpgradeEndMs < next) next = State.StationUpgradeEndMs;
            long mega = NextMegaEndMs();
            if (mega < next) next = mega;
            long terraform = NextTerraformEndMs();
            if (terraform < next) next = terraform;
            long anomaly = NextAnomalyEndMs();
            if (anomaly < next) next = anomaly;
            // A week's end is handled like a job: the settlement stops on its first tick.
            long week = NextEventEndMs();
            if (week < next) next = week;
            // The Autopilot launch of the first hauler (v0.29.0) is a job too.
            if (State.AutopilotAtMs > 0 && State.AutopilotAtMs < next) next = State.AutopilotAtMs;
            // v0.30.0: the end of an Overdrive or a Trade Window, and a catch's hauler docking. The
            // Transient schedule is not a job: missed slots are banked at the end of the settlement.
            if (State.OverdriveEndMs > 0 && State.OverdriveEndMs < next) next = State.OverdriveEndMs;
            if (State.TradeEndMs > 0 && State.TradeEndMs < next) next = State.TradeEndMs;
            if (State.Catch != null && State.Catch.ReturnMs > 0 && State.Catch.ReturnMs < next) next = State.Catch.ReturnMs;
            // v0.31.0: the Expansion under way.
            if (State.ExpansionEndMs > 0 && State.ExpansionEndMs < next) next = State.ExpansionEndMs;
            return next;
        }

        /// <summary>
        /// A cheap fingerprint of every timed job (facilities, research, missions, the station,
        /// megaproject and terraforming stages, the build queue, analyses, the week): it changes when
        /// a settlement finishes or starts a job. The HUD compares it around a command that does not
        /// rebuild its sheet, since a command's own settlement reports nothing. Changes nothing.
        /// </summary>
        public long JobSignature()
        {
            long h = 17;
            foreach (var c in State.Colonies)
                foreach (var f in c.Facilities) h = Mix(Mix(Mix(h, f.Level), f.UpgradeEndMs), f.QueuedLevels);
            foreach (var r in State.Research) h = Mix(h, (long)r.Status);
            h = Mix(h, State.Missions.Count);
            foreach (var m in State.Missions) h = Mix(h, (long)m.State);
            h = Mix(Mix(h, StationLevel()), State.StationUpgradeEndMs);
            foreach (var ms in State.Megaprojects) h = Mix(Mix(Mix(h, ms.Id), ms.Stages), ms.EndMs);
            foreach (var ts in State.Terraforms) h = Mix(Mix(Mix(h, ts.BodyId), ts.Stages), ts.EndMs);
            h = Mix(h, State.BuildQueue != null ? State.BuildQueue.Count : 0);
            foreach (var a in State.Anomalies) h = Mix(h, (long)a.Status);
            h = Mix(h, State.EventNow != null ? State.EventNow.WeekPlus1 : 0);
            h = Mix(Mix(h, State.LaunchPending ? 1 : 0), State.AutopilotAtMs);
            // v0.30.0: Overdrive, the Trade Window, a catch in flight, the caches and the golden countdown.
            h = Mix(Mix(Mix(h, State.OverdriveEndMs), State.TradeEndMs), State.Catch != null ? State.Catch.ReturnMs : 0);
            h = Mix(Mix(Mix(h, State.DriftCaches != null ? State.DriftCaches.Count : 0), State.TransientCaughtPlus1), State.OverdriveFromMs);
            h = Mix(h, State.CatchesToGolden);
            h = Mix(Mix(h, State.ExpansionEndMs), State.ExpansionsDone);   // v0.31.0
            return Mix(h, State.MilestonesUnlocked.Count);
        }

        private static long Mix(long h, long v) { return unchecked(h * 1_000_003 + v); }

        /// <summary>Completes every job whose end time has been reached. Returns true if rates may have changed.</summary>
        private bool ApplyDueJobs(long timeMs, SettleReport report)
        {
            bool changed = false;
            foreach (var c in State.Colonies)
            {
                foreach (var f in c.Facilities)
                {
                    // A loop: levels bought ahead (QueuedLevels, v0.29.0) start at the exact end of the
                    // one before, so after a long absence several can be due at once.
                    while (f.UpgradeEndMs > 0 && f.UpgradeEndMs <= timeMs)
                    {
                        long endMs = f.UpgradeEndMs;
                        f.Level++;
                        f.UpgradeEndMs = 0;
                        NoteFacilityReady(f);
                        changed = true;
                        // A breakpoint level gets its own line instead (NoteOpeningFacility). A quick ladder
                        // level (past 10, not a breakpoint; 2 s apart when queued) is only counted: the HUD
                        // says how many in one toast, and the open sheet's bar clicks in (v0.31.0 review).
                        if (Config.LadderQuickBuildSeconds > 0 && f.Level > Config.LadderFromLevel && !Config.IsLadderBreakpoint(f.Level))
                            report.QuickLevelSites.Add(new BreakpointNotice { ColonyId = c.Id, Slot = f.Slot, Type = f.Type, Level = f.Level });
                        else if (!IsFacilityBreakpoint(f.Type, f.Level))
                            report.Add(Strings.F("job.facility_ready", Strings.FacilityName(f.Type), f.Level, BodyName(c.BodyId)), CompletionKind.Facility);
                        NoteOpeningFacility(c, f, endMs, report);
                        StartQueuedLevel(f, endMs);
                    }
                }
            }
            foreach (var r in State.Research)
            {
                if (r.Status == ResearchStatus.InProgress && r.EndMs <= timeMs)
                {
                    r.Status = ResearchStatus.Done;
                    r.EndMs = 0;
                    State.Stats.ResearchCompleted++;
                    var def = Config.FindResearch(r.Id);
                    if (def != null) State.Stats.BreakthroughData = checked(State.Stats.BreakthroughData + def.CostData * Units.Data);
                    changed = true;
                    report.Add(Strings.F("job.research_complete", Strings.ResearchName(r.Id)), CompletionKind.Research);
                }
            }
            foreach (var m in State.Missions)
            {
                if (m.State == MissionState.Traveling && m.EndMs <= timeMs)
                {
                    m.State = MissionState.Arrived;
                    if (m.Kind == MissionKind.Jump) report.Add(Strings.F("job.scout_arrived", SystemName(m.TargetSystem)), CompletionKind.Jump);
                    else report.Add(Strings.F("job.scout_reached", BodyName(m.TargetBodyId)), CompletionKind.Other);
                }
            }
            if (State.StationUpgradeEndMs > 0 && State.StationUpgradeEndMs <= timeMs)
            {
                // Through the accessor: an old save stores 0 for level 1, and must land on level 2.
                State.StationLevel = StationLevel() + 1;
                State.StationUpgradeEndMs = 0;
                changed = true;
                report.Add(Strings.F("job.station_upgraded", State.StationLevel), CompletionKind.Station);
            }
            // Megaproject and terraforming stages, and the queued stages that follow them (BuildQueue.cs).
            if (ApplyDueLongBuilds(timeMs, report)) changed = true;
            ApplyDueAnomalies(timeMs, report);   // no rate changes: results are chosen by a command
            // The Autopilot launch of the first hauler (v0.29.0, Game.Opening.cs).
            if (ApplyDueAutopilot(timeMs, report)) changed = true;
            // v0.30.0: an Overdrive burn or a Trade Window ends like a job, so the plan is rebuilt at base.
            if (State.OverdriveEndMs > 0 && State.OverdriveEndMs <= timeMs) { State.OverdriveEndMs = 0; changed = true; }
            if (State.TradeEndMs > 0 && State.TradeEndMs <= timeMs) { State.TradeEndMs = 0; changed = true; }
            // v0.31.0: an Expansion finishing raises every sale from this tick.
            if (ApplyDueExpansion(timeMs, report)) changed = true;
            // A finished facility level can be the first breakpoint, which unlocks Overdrive.
            NoteVerbUnlocks(timeMs);
            return changed;
        }

        private void UnlockSystem(int index)
        {
            if (IsSystemUnlocked(index)) return;
            var sys = new SystemState { Index = index, GenVersion = Config.GenVersion };
            State.Systems.Add(sys);
            var gen = GetSystem(index);
            foreach (var b in gen.Layout.Bodies) sys.Bodies.Add(new BodyState { Id = b.Id });
            // Opening a sector's exit star brings the next sector onto a map that is already built.
            ExtendGalaxy();
        }

        // ------------------------------------------------------------------ commands

        private void Begin(long nowMs)
        {
            // A command has no report: milestones reached in its settlement wait for the next Settle report.
            _quietSettle = true;
            try { Settle(nowMs, true); }
            finally { _quietSettle = false; }
            // v0.31.0: milestone rewards are fixed at the first command after their unlock.
            FreezeMilestoneTerms();
        }

        private Err Done()
        {
            UpdateEventTiers();
            NoteVerbUnlocks(State.LastSettledMs);   // v0.30.0: a second hauler or a hauler breakpoint
            UnlockMilestones(true);
            State.Revision++;
            RebuildPlan();
            return Err.Ok;
        }

        private Err CheckFunds(long credits, long alloy, long data)
        {
            if (State.Credits < checked(credits * Units.Credits)) return Err.InsufficientCredits;
            if (State.Station.Alloy < checked(alloy * Units.Alloy)) return Err.InsufficientAlloy;
            if (State.ResearchData < checked(data * Units.Data)) return Err.InsufficientData;
            return Err.Ok;
        }

        private void Spend(long credits, long alloy, long data)
        {
            State.Credits -= credits * Units.Credits;
            State.Station.Alloy -= alloy * Units.Alloy;
            State.ResearchData -= data * Units.Data;
        }

        public Ship IdleScout()
        {
            foreach (var s in State.Ships)
                if (s.Role == ShipRole.Scout && FindMissionByShip(s.Id) == null) return s;
            return null;
        }

        /// <summary>Survey flight time in seconds, after research. Never below MinJobSeconds.</summary>
        /// <remarks>
        /// The very first survey of a game, of a home world, takes FirstSurveySeconds (v0.29.0) when
        /// that is set, so the first discovery comes within seconds of starting.
        /// </remarks>
        public int SurveySeconds(int bodyId)
        {
            bool home = WorldGenerator.SystemOf(bodyId) == 0;
            int seconds = home ? Config.SurveySecondsHome : Config.SurveySecondsFar;
            if (home && Config.FirstSurveySeconds > 0 && State.Stats.Surveys == 0) seconds = Config.FirstSurveySeconds;
            return (int)Reduce(seconds, EffectKind.SurveyTimePermille, Config.MinJobSeconds);
        }

        public Err StartSurvey(int bodyId, long nowMs)
        {
            Begin(nowMs);
            var body = FindBody(bodyId);
            if (body == null) return Err.UnknownTarget;
            if (body.Surveyed) return Err.AlreadyDone;
            if (FindMissionForBody(bodyId) != null) return Err.Busy;
            var scout = IdleScout();
            if (scout == null) return Err.Busy;

            State.Missions.Add(new Mission
            {
                Id = State.NextId++,
                ShipId = scout.Id,
                TargetBodyId = bodyId,
                StartMs = nowMs,
                EndMs = nowMs + SurveySeconds(bodyId) * 1000L,
                State = MissionState.Traveling,
            });
            return Done();
        }

        /// <summary>
        /// Collects an arrived mission. A survey reveals the world permanently and pays the data
        /// reward; a jump opens the target star system and pays a smaller data reward.
        /// The mission is removed, so claiming it twice fails with UnknownTarget.
        /// </summary>
        public Err ClaimMission(int missionId, long nowMs)
        {
            Begin(nowMs);
            Mission m = null;
            foreach (var x in State.Missions) if (x.Id == missionId) m = x;
            if (m == null) return Err.UnknownTarget;
            if (m.State != MissionState.Arrived) return Err.Busy;

            if (m.Kind == MissionKind.Jump)
            {
                if (!IsSystemUnlocked(m.TargetSystem))
                {
                    UnlockSystem(m.TargetSystem);
                    State.ResearchData = checked(State.ResearchData + Config.JumpData * Units.Data);
                    State.Stats.Jumps++;
                }
                State.Missions.Remove(m);
                return Done();
            }

            var body = FindBody(m.TargetBodyId);
            int system = WorldGenerator.SystemOf(body.Id);
            if (!body.Surveyed)
            {
                var gen = GetSystem(system);
                var traits = gen.Traits[WorldGenerator.SlotOf(body.Id) - 1];
                body.Surveyed = true;
                body.GenVersion = Config.GenVersion;
                body.Type = traits.Type;
                body.Colonizable = traits.Colonizable;
                body.OreRichness = traits.OreRichness;
                body.Solar = traits.Solar;
                body.RefineBonus = traits.RefineBonus;
                body.LabBonus = traits.LabBonus;
                body.PowerUpkeep = traits.PowerUpkeep;
                body.Slots = traits.Slots;

                State.ResearchData = checked(State.ResearchData + (system == 0 ? Config.SurveyDataHome : Config.SurveyDataFar) * Units.Data);
                State.Stats.Surveys++;
                if (system != 0) State.Stats.FarSurveys++;
                NoteSurveyedForAnomalies(body.Id);
            }
            State.Missions.Remove(m);
            return Done();
        }

        // ------------------------------------------------------------------ jumps and scouts

        /// <summary>True once a research with the Jump Drive effect is complete.</summary>
        public bool HasJumpDrive()
        {
            foreach (var def in Config.Research)
                if (def.Effect == EffectKind.JumpDrive && IsResearched(def.Id)) return true;
            return false;
        }

        /// <summary>True once a research with the Sector Gates effect is complete.</summary>
        public bool HasSectorGates()
        {
            foreach (var def in Config.Research)
                if (def.Effect == EffectKind.SectorGates && IsResearched(def.Id)) return true;
            return false;
        }

        /// <summary>
        /// True when the system can only be reached from an open system through a sector gate: it is
        /// linked to at least one open system, and every such link is a gate lane.
        /// </summary>
        public bool IsGateJump(int systemIndex)
        {
            var map = Galaxy;
            if (systemIndex < 0 || systemIndex >= map.Stars.Count) return false;
            bool gate = false;
            foreach (int n in map.Neighbours(systemIndex))
            {
                if (!IsSystemUnlocked(n)) continue;
                if (!map.IsGateLane(n, systemIndex)) return false;
                gate = true;
            }
            return gate;
        }

        /// <summary>Credits for the next jump: 1200 with only the home system open, doubling with each open system, less research.</summary>
        public long JumpCostCredits() { return Reduce(Config.JumpCostCredits(SystemsOpenOrOpening()), EffectKind.JumpCostPermille, 1); }

        /// <summary>
        /// Credits for the next jump to this system: as JumpCostCredits(), times GateCostMultiplier
        /// through a sector gate, less saved coordinates from an anomaly in that sector (v0.19.0).
        /// </summary>
        public long JumpCostCredits(int systemIndex)
        {
            long credits = Config.JumpCostCredits(SystemsOpenOrOpening());
            if (IsGateJump(systemIndex)) credits = checked(credits * Config.GateCostMultiplier);
            return ApplyCoordinates(Reduce(credits, EffectKind.JumpCostPermille, 1), systemIndex);
        }

        /// <summary>Station alloy for the next jump to this system: as JumpCostAlloy(), times GateCostMultiplier through a sector gate.</summary>
        public long JumpCostAlloy(int systemIndex)
        {
            long alloy = JumpCostAlloy();
            return IsGateJump(systemIndex) ? checked(alloy * Config.GateCostMultiplier) : alloy;
        }

        /// <summary>Open systems plus jumps already under way, so parallel jumps each pay the next price.</summary>
        public int SystemsOpenOrOpening()
        {
            int n = State.Systems.Count;
            foreach (var m in State.Missions) if (m.Kind == MissionKind.Jump) n++;
            return n;
        }

        /// <summary>Station alloy for the next jump: 20 per open system.</summary>
        public long JumpCostAlloy() { return Config.JumpCostAlloy(SystemsOpenOrOpening()); }

        /// <summary>
        /// Flight time to a system along its quickest lane from an open system: 90 seconds plus 30 per
        /// whole map unit of lane, plus GateExtraSeconds through a sector gate, less research.
        /// Returns -1 when no open system is linked to it.
        /// </summary>
        public int JumpSeconds(int systemIndex)
        {
            var map = Galaxy;
            if (systemIndex < 0 || systemIndex >= map.Stars.Count) return -1;
            long best = -1;
            foreach (int n in map.Neighbours(systemIndex))
            {
                if (!IsSystemUnlocked(n)) continue;
                long len = map.LaneLengthMilli(n, systemIndex);
                long seconds = checked(Config.JumpBaseSeconds + Config.JumpSecondsPerUnit * (len / 1000));
                if (map.IsGateLane(n, systemIndex)) seconds = checked(seconds + Config.GateExtraSeconds);
                if (best < 0 || seconds < best) best = seconds;
            }
            if (best < 0) return -1;
            return (int)Reduce(best, EffectKind.JumpTimePermille, Config.MinJobSeconds);
        }

        /// <summary>True when a jump to the system could start now, ignoring cost. Changes nothing.</summary>
        public bool CanJumpTo(int systemIndex, out Err reason)
        {
            reason = CheckJump(systemIndex);
            return reason == Err.Ok;
        }

        private Err CheckJump(int systemIndex)
        {
            var map = Galaxy;
            if (systemIndex < 0 || systemIndex >= map.Stars.Count) return Err.UnknownTarget;
            if (!HasJumpDrive()) return Err.PrerequisiteMissing;
            if (IsSystemUnlocked(systemIndex)) return Err.AlreadyDone;
            bool linked = false, throughGate = false;
            foreach (int n in map.Neighbours(systemIndex))
            {
                if (!IsSystemUnlocked(n)) continue;
                if (map.IsGateLane(n, systemIndex)) throughGate = true;
                else linked = true;
            }
            if (!linked && !throughGate) return Err.NotAllowed;
            // A gate lane opens from the previous sector's exit star, and only with the Sector Gate research.
            if (!linked && !HasSectorGates()) return Err.PrerequisiteMissing;
            if (FindMissionForSystem(systemIndex) != null) return Err.Busy;
            if (IdleScout() == null) return Err.Busy;
            return Err.Ok;
        }

        /// <summary>
        /// Sends an idle scout through a jump lane, or through a sector gate at the gate price. The
        /// system opens when the arrived mission is claimed with ClaimMission; opening a sector's exit
        /// star brings the next sector onto the map.
        /// </summary>
        public Err StartJump(int systemIndex, long nowMs)
        {
            Begin(nowMs);
            var check = CheckJump(systemIndex);
            if (check != Err.Ok) return check;
            long credits = JumpCostCredits(systemIndex);
            long alloy = JumpCostAlloy(systemIndex);
            var funds = CheckFunds(credits, alloy, 0);
            if (funds != Err.Ok) return funds;

            Spend(credits, alloy, 0);
            NoteInvested(credits);
            // Saved coordinates the price used are spent with it.
            var coordinates = CoordinatesFor(systemIndex);
            if (coordinates != null) coordinates.CoordinatesUsed = true;
            var scout = IdleScout();
            State.Missions.Add(new Mission
            {
                Id = State.NextId++,
                ShipId = scout.Id,
                Kind = MissionKind.Jump,
                TargetSystem = systemIndex,
                TargetBodyId = -1,
                StartMs = nowMs,
                EndMs = nowMs + JumpSeconds(systemIndex) * 1000L,
                State = MissionState.Traveling,
            });
            return Done();
        }

        public Err BuyScout(long nowMs)
        {
            Begin(nowMs);
            int owned = CountScouts();
            if (owned >= MaxScouts()) return Err.LimitReached;
            long credits = Config.ScoutBuyCredits(owned);
            long alloy = Config.ScoutBuyAlloy(owned);
            var funds = CheckFunds(credits, alloy, 0);
            if (funds != Err.Ok) return funds;

            Spend(credits, alloy, 0);
            NoteInvested(credits);
            State.Ships.Add(new Ship { Id = State.NextId++, Role = ShipRole.Scout });
            return Done();
        }

        // ------------------------------------------------------------------ colonies

        public Err EstablishOutpost(int bodyId, long nowMs)
        {
            Begin(nowMs);
            var body = FindBody(bodyId);
            if (body == null) return Err.UnknownTarget;
            if (!body.Surveyed) return Err.PrerequisiteMissing;
            if (!CanSettle(body)) return IsOrbital(body) ? Err.PrerequisiteMissing : Err.NotAllowed;
            if (FindColonyOnBody(bodyId) != null) return Err.AlreadyDone;
            if (State.Colonies.Count >= MaxColonies()) return Err.LimitReached;

            long credits = Config.OutpostCostCredits(State.Colonies.Count);
            long alloy = Config.OutpostCostAlloy(State.Colonies.Count);
            var funds = CheckFunds(credits, alloy, 0);
            if (funds != Err.Ok) return funds;

            Spend(credits, alloy, 0);
            NoteInvested(credits);
            State.Colonies.Add(new Colony { Id = State.NextId++, BodyId = bodyId });
            State.Stats.ColoniesFounded++;
            return Done();
        }

        /// <summary>Only the Generator and Extractor can be built until the opening contracts are claimed.</summary>
        public bool IsFacilityUnlocked(FacilityType type)
        {
            if (type == FacilityType.Generator || type == FacilityType.Extractor) return true;
            return State.ContractIndex >= Config.StarterOnlyUntilContract;
        }

        public Err Build(int colonyId, int slot, FacilityType type, long nowMs)
        {
            Begin(nowMs);
            var c = FindColony(colonyId);
            if (c == null) return Err.UnknownTarget;
            if (type == FacilityType.None || !Config.Facilities.ContainsKey(type)) return Err.InvalidArgument;
            var allowed = FacilityAllowed(c, type);
            if (allowed != Err.Ok) return allowed;
            if (!IsFacilityUnlocked(type)) return Err.PrerequisiteMissing;
            if (slot < 0 || slot >= UnlockedSlots(c)) return Err.NotAllowed;
            if (FindFacility(c, slot) != null) return Err.SlotOccupied;

            var def = Config.Facilities[type];
            long credits = FacilityCostCredits(def, 1);
            long alloy = Config.CostAlloy(def, 1);
            var funds = CheckFunds(credits, alloy, 0);
            if (funds != Err.Ok) return funds;

            Spend(credits, alloy, 0);
            NoteInvested(credits);
            c.Facilities.Add(new Facility { Slot = slot, Type = type, Level = 0, UpgradeEndMs = nowMs + BuildMs(def, 1) });
            return Done();
        }

        public Err Upgrade(int colonyId, int slot, long nowMs)
        {
            Begin(nowMs);
            var c = FindColony(colonyId);
            if (c == null) return Err.UnknownTarget;
            var f = FindFacility(c, slot);
            if (f == null) return Err.UnknownTarget;
            if (f.UpgradeEndMs > 0) return Err.Busy;
            var def = Config.Facilities[f.Type];
            if (f.Level >= def.MaxLevel) return Err.MaxLevel;

            int target = f.Level + 1;
            long credits = FacilityCostCredits(def, target);
            long alloy = Config.CostAlloy(def, target);
            var funds = CheckFunds(credits, alloy, 0);
            if (funds != Err.Ok) return funds;

            Spend(credits, alloy, 0);
            NoteInvested(credits);
            f.UpgradeEndMs = nowMs + BuildMs(def, target);
            return Done();
        }

        /// <summary>Clears a slot with no refund, so a poor early choice is never a permanent trap.</summary>
        public Err Demolish(int colonyId, int slot, long nowMs)
        {
            Begin(nowMs);
            var c = FindColony(colonyId);
            if (c == null) return Err.UnknownTarget;
            var f = FindFacility(c, slot);
            if (f == null) return Err.UnknownTarget;
            c.Facilities.Remove(f);
            return Done();
        }

        public Err UpgradeTier(int colonyId, long nowMs)
        {
            Begin(nowMs);
            var c = FindColony(colonyId);
            if (c == null) return Err.UnknownTarget;
            if (c.Tier >= Config.MaxTier) return Err.MaxLevel;

            long credits = Config.TierCostCredits[c.Tier + 1];
            long alloy = Config.TierCostAlloy[c.Tier + 1];
            var funds = CheckFunds(credits, alloy, 0);
            if (funds != Err.Ok) return funds;

            Spend(credits, alloy, 0);
            NoteInvested(credits);
            c.Tier++;
            return Done();
        }

        public long FocusCost(Colony c) { return c.Focus == Focus.None ? 0 : Config.FocusChangeCost; }

        public Err SetFocus(int colonyId, Focus focus, long nowMs)
        {
            Begin(nowMs);
            var c = FindColony(colonyId);
            if (c == null) return Err.UnknownTarget;
            if (c.Focus == focus) return Err.NothingToDo;
            long credits = FocusCost(c);
            var funds = CheckFunds(credits, 0, 0);
            if (funds != Err.Ok) return funds;

            Spend(credits, 0, 0);
            c.Focus = focus;
            return Done();
        }

        public Err AssignRoute(int shipId, int fromLoc, int toLoc, Res resource, long nowMs)
        {
            Begin(nowMs);
            var ship = FindShip(shipId);
            if (ship == null) return Err.UnknownTarget;
            if (ship.Role != ShipRole.Hauler) return Err.NotAllowed;
            if (resource != Res.Ore && resource != Res.Alloy) return Err.InvalidArgument;
            if (fromLoc == toLoc) return Err.InvalidArgument;
            if (!LocExists(fromLoc) || !LocExists(toLoc)) return Err.UnknownTarget;

            SetRoute(shipId, fromLoc, toLoc, resource, nowMs);
            return Done();
        }

        /// <summary>
        /// Gives a hauler its route (replacing any it had), with no settlement and no checks: the
        /// caller validated. Any hauler's route ends the wait for the first launch (v0.29.0), so the
        /// route editor stays a valid way to launch and the Autopilot never fires after it.
        /// </summary>
        private void SetRoute(int shipId, int fromLoc, int toLoc, Res resource, long startedMs)
        {
            var existing = FindRouteByShip(shipId);
            if (existing != null) State.Routes.Remove(existing);
            State.Routes.Add(new Route { Id = State.NextId++, ShipId = shipId, FromLoc = fromLoc, ToLoc = toLoc, Resource = resource, StartedMs = startedMs });
            State.LaunchPending = false;
            State.AutopilotAtMs = 0;
        }

        public Err ClearRoute(int shipId, long nowMs)
        {
            Begin(nowMs);
            var existing = FindRouteByShip(shipId);
            if (existing == null) return Err.NothingToDo;
            State.Routes.Remove(existing);
            return Done();
        }

        public Err BuyHauler(long nowMs)
        {
            Begin(nowMs);
            int owned = CountHaulers();
            if (owned >= MaxHaulers()) return Err.LimitReached;
            long credits = Config.HaulerBuyCredits(owned);
            long alloy = Config.HaulerBuyAlloy(owned);
            var funds = CheckFunds(credits, alloy, 0);
            if (funds != Err.Ok) return funds;

            Spend(credits, alloy, 0);
            NoteInvested(credits);
            State.Ships.Add(new Ship { Id = State.NextId++, Role = ShipRole.Hauler });
            return Done();
        }

        public Err UpgradeHauler(int shipId, long nowMs)
        {
            Begin(nowMs);
            var ship = FindShip(shipId);
            if (ship == null) return Err.UnknownTarget;
            if (ship.Role != ShipRole.Hauler) return Err.NotAllowed;
            if (ship.Level >= Config.HaulerMaxLevel) return Err.MaxLevel;

            int target = ship.Level + 1;
            long credits = Config.HaulerUpgradeCredits(target);
            long alloy = Config.HaulerUpgradeAlloy(target);
            var funds = CheckFunds(credits, alloy, 0);
            if (funds != Err.Ok) return funds;

            Spend(credits, alloy, 0);
            NoteInvested(credits);
            ship.Level = target;
            return Done();
        }

        public bool ResearchAvailable(ResearchDef def)
        {
            foreach (int p in def.Prereqs) if (!IsResearched(p)) return false;
            return true;
        }

        public Err StartResearch(int id, long nowMs)
        {
            Begin(nowMs);
            var def = Config.FindResearch(id);
            var rs = FindResearch(id);
            if (def == null || rs == null) return Err.UnknownTarget;
            if (rs.Status == ResearchStatus.Done) return Err.AlreadyDone;
            if (rs.Status == ResearchStatus.InProgress) return Err.Busy;
            if (!ResearchAvailable(def)) return Err.PrerequisiteMissing;
            if (ActiveResearch() != null) return Err.Busy;
            var funds = CheckFunds(0, def.CostAlloy, def.CostData);
            if (funds != Err.Ok) return funds;

            Spend(0, def.CostAlloy, def.CostData);
            rs.Status = ResearchStatus.InProgress;
            rs.EndMs = nowMs + def.Seconds * 1000L;
            return Done();
        }

        /// <summary>Sells station stock at the market price. Pass a negative amount to sell everything.</summary>
        public Err Sell(Res resource, long units, long nowMs)
        {
            Begin(nowMs);
            if (resource != Res.Ore && resource != Res.Alloy) return Err.InvalidArgument;
            long stock = State.Station.Get(resource);
            long amount = units < 0 ? stock : Math.Min(stock, checked(units * Units.Scale(resource)));
            if (amount <= 0) return Err.NothingToDo;

            long income = checked(amount * MarketPrice(resource));
            State.Station.Add(resource, -amount);
            State.Credits = checked(State.Credits + income);
            State.Stats.CreditsIncome = SatAdd(State.Stats.CreditsIncome, income);
            return Done();
        }

        /// <summary>Turns selling on arrival on or off, keeping the reserve as it is.</summary>
        public Err SetAutoSell(Res resource, bool on, long nowMs)
        {
            Begin(nowMs);
            if (resource == Res.Ore) State.AutoSellOre = on;
            else if (resource == Res.Alloy) State.AutoSellAlloy = on;
            else return Err.InvalidArgument;
            return Done();
        }

        /// <summary>Largest reserve SetSellReserve accepts, in whole units (far above any station's storage).</summary>
        public const long MaxSellReserve = 1_000_000_000;

        /// <summary>
        /// How much ore or alloy (whole units) the station keeps before deliveries are sold: 0 sells
        /// everything, -1 keeps everything (auto-sell off). Older saves read as 0 or -1, exactly as
        /// their auto-sell switch worked.
        /// </summary>
        public long SellReserve(Res resource)
        {
            if (resource == Res.Ore) return State.AutoSellOre ? Math.Max(0, State.OreReserve) : -1;
            if (resource == Res.Alloy) return State.AutoSellAlloy ? Math.Max(0, State.AlloyReserve) : -1;
            return -1;
        }

        /// <summary>
        /// Sets the reserve for ore or alloy deliveries: a negative amount keeps everything (auto-sell
        /// off), 0 sells everything, anything else keeps that many whole units at the station and
        /// sells the rest. A reserve above the station's storage behaves as the storage.
        /// </summary>
        public Err SetSellReserve(Res resource, long units, long nowMs)
        {
            Begin(nowMs);
            if (resource != Res.Ore && resource != Res.Alloy) return Err.InvalidArgument;
            if (units > MaxSellReserve) return Err.InvalidArgument;
            bool on = units >= 0;
            long reserve = Math.Max(0, units);
            if (resource == Res.Ore) { State.AutoSellOre = on; if (on) State.OreReserve = reserve; }
            else { State.AutoSellAlloy = on; if (on) State.AlloyReserve = reserve; }
            return Done();
        }

        /// <summary>The reserve options the HUD cycles through, in whole units (Config.OreReserveSteps or AlloyReserveSteps).</summary>
        public long[] SellReserveSteps(Res resource) { return resource == Res.Ore ? Config.OreReserveSteps : Config.AlloyReserveSteps; }

        /// <summary>
        /// The option after the current one: each step in turn, then keep everything (-1), then sell
        /// everything (0) again. A reserve between steps moves to the next larger step.
        /// </summary>
        public long NextSellReserve(Res resource)
        {
            long current = SellReserve(resource);
            long[] steps = SellReserveSteps(resource);
            if (current < 0) return steps.Length > 0 ? steps[0] : 0;
            foreach (long s in steps) if (s > current) return s;
            return -1;
        }

        public bool ContractReady()
        {
            var c = CurrentContract();
            if (c == null) return false;
            var p = c.Progress(this);
            return p[0] >= p[1];
        }

        public Err ClaimContract(long nowMs)
        {
            Begin(nowMs);
            var c = CurrentContract();
            if (c == null) return Err.NothingToDo;
            if (!ContractReady()) return Err.PrerequisiteMissing;

            // v0.31.0: progress past the target carries into the next commission (the board on and
            // the reward ramp full), up to CommissionBoardSize - 1 targets.
            long carried = 0;
            if (c.IsCommission && BoardOn && c.Target > 0 && RewardRampPermille(State.LastSettledMs) >= 1000)
                carried = Math.Max(0, Math.Min(c.Progress(this)[0] - c.Target, MulDivSat(BoardSize - 1, c.Target, 1)));

            State.Credits = checked(State.Credits + c.RewardCredits * Units.Credits);
            State.ResearchData = checked(State.ResearchData + c.RewardData * Units.Data);
            NoteContractClaimed(c);
            State.ContractIndex++;
            SetBoardTerms(true);   // v0.31.0: the next commission's terms are on the board; one more is added now
            CarryCommissionProgress(carried, c.Target);
            EnsureCommissionBase();
            return Done();
        }
    }
}
