using System;
using System.Collections.Generic;

namespace LongOrbit.Core
{
    public enum Res { Credits = 0, Ore = 1, Alloy = 2, Data = 3 }

    public enum BodyType { Unknown = 0, Rocky = 1, Desert = 2, Frozen = 3, Ocean = 4, Volcanic = 5, GasGiant = 6 }

    /// <summary>Stored in saves by value: append new types, never reorder. Harvester was added in v0.12.0.</summary>
    public enum FacilityType { None = 0, Generator = 1, Extractor = 2, Refinery = 3, Laboratory = 4, Depot = 5, Harvester = 6 }

    public enum Focus { None = 0, Mining = 1, Industry = 2, Science = 3 }

    /// <summary>Stored in saves by value: append new roles, never reorder. Research was added in v0.19.0.</summary>
    public enum ShipRole { Scout = 1, Hauler = 2, Research = 3 }

    public enum MissionState { Traveling = 1, Arrived = 2 }

    /// <summary>What a scout is doing. Saves from v0.1.x have no kind, which reads as Survey.</summary>
    public enum MissionKind { Survey = 0, Jump = 1 }

    public enum ResearchStatus { NotStarted = 0, InProgress = 1, Done = 2 }

    public enum EffectKind
    {
        ExtractPermille = 1,
        HaulPermille = 2,
        PowerPermille = 3,
        RefinePermille = 4,
        StoragePermille = 5,
        /// <summary>Enables jump expeditions to neighbouring star systems (was UnlockSystem in v0.1.x).</summary>
        JumpDrive = 6,
        AccrualHours = 7,
        LabPermille = 8,

        // Added in rules version 3 (v0.5.0). Values never change meaning: saves store research ids,
        // not effects, but keep the numbering stable for readability of old data and tools.
        // "...TimePermille" and "...CostPermille" are reductions (see Game.Reduce): additive within
        // the group, capped by both the bonus and the reduction ceilings, never below a floor.

        /// <summary>Scout survey flights take this much less time.</summary>
        SurveyTimePermille = 9,
        /// <summary>Hauler round trips take this much less time, so every route moves more per minute.</summary>
        RouteTimePermille = 10,
        /// <summary>Jump expeditions take this much less time.</summary>
        JumpTimePermille = 11,
        /// <summary>Jump expeditions cost this much less in credits.</summary>
        JumpCostPermille = 12,
        /// <summary>Raises the scout limit by Value ships.</summary>
        ScoutSlots = 13,
        /// <summary>Facility construction and upgrades take this much less time.</summary>
        BuildTimePermille = 14,
        /// <summary>Facility construction and upgrades cost this much less in credits.</summary>
        FacilityCostPermille = 15,
        /// <summary>Ore and alloy sell for this much more at the station market.</summary>
        MarketPermille = 16,
        /// <summary>Raises the colony limit by Value colonies.</summary>
        ColonySlots = 17,

        // Added in rules version 4 (v0.7.0).

        /// <summary>Lets scouts jump through a sector gate into the next sector.</summary>
        SectorGates = 18,

        // Added in rules version 6 (v0.12.0).

        /// <summary>Lets gas giants be settled with orbital platforms (see Game.CanSettle).</summary>
        OrbitalPlatforms = 19,

        // Added in rules version 9 (v0.16.0), for megaproject stages.

        /// <summary>Raises the hauler limit by Value ships.</summary>
        HaulerSlots = 20,

        // Added in rules version 10 (v0.19.0).

        /// <summary>Lets research vessels be bought to analyse anomalies (Anomalies.cs).</summary>
        ResearchVessels = 21,

        // Added in rules version 12 (v0.21.0).

        /// <summary>Lets colony worlds be terraformed (Terraforming.cs).</summary>
        Terraforming = 22,
    }

    /// <summary>The three branches of the research tree (spec: propulsion, industry, development).</summary>
    public enum ResearchBranch { Propulsion = 0, Industry = 1, Development = 2 }

    /// <summary>Result of a command. Anything other than Ok means nothing was changed.</summary>
    public enum Err
    {
        Ok = 0,
        InsufficientCredits,
        InsufficientAlloy,
        InsufficientData,
        UnknownTarget,
        Busy,
        NotAllowed,
        PrerequisiteMissing,
        AlreadyDone,
        SlotOccupied,
        MaxLevel,
        LimitReached,
        InvalidArgument,
        NothingToDo,
    }

    /// <summary>
    /// Fixed-point scales. Every balance is a whole number of internal units; no floats are used
    /// for balances. Alloy, credits and data are 1000x finer than ore so that the refinery recipe
    /// and market prices are exact integer multiplications (no rounding inside a tick).
    /// </summary>
    public static class Units
    {
        public const long Ore = 1_000;
        public const long Alloy = 1_000_000;
        public const long Credits = 1_000_000;
        public const long Data = 1_000_000;

        /// <summary>Length of one economy step. The economy only ever advances in whole ticks.</summary>
        public const long TickMs = 1000;

        public static long Scale(Res r)
        {
            switch (r)
            {
                case Res.Ore: return Ore;
                case Res.Alloy: return Alloy;
                case Res.Credits: return Credits;
                default: return Data;
            }
        }
    }

    public sealed class FacilityDef
    {
        public FacilityType Type;
        /// <summary>English name (the source of the English table). Show Strings.FacilityName instead.</summary>
        public string Name;
        /// <summary>English description (the source of the English table). Show Strings.FacilityBlurb instead.</summary>
        public string Blurb;
        public long BaseCostCredits;
        public int CostGrowthPermille;
        public long BaseAlloyCost;
        public int AlloyFromLevel;
        public int BuildSeconds;
        /// <summary>Power draw in milli-power at level 1.</summary>
        public long PowerUse;
        /// <summary>Output at level 1. Meaning depends on the type (see GameConfig).</summary>
        public long BaseRate;
        public int OutputGrowthPermille;
        public int MaxLevel;
    }

    public sealed class ResearchDef
    {
        public int Id;
        public ResearchBranch Branch;
        /// <summary>English name (the source of the English table). Show Strings.ResearchName instead.</summary>
        public string Name;
        /// <summary>English description (the source of the English table). Show Strings.ResearchBlurb instead.</summary>
        public string Blurb;
        public long CostData;
        public long CostAlloy;
        public int Seconds;
        public int[] Prereqs;
        public EffectKind Effect;
        public int Value;
    }

    public sealed class ContractDef
    {
        public int Index;
        /// <summary>English title (the source of the English table). Show Strings.ContractTitle instead.</summary>
        public string Title;
        /// <summary>English goal (the source of the English table). Show Strings.ContractGoal instead.</summary>
        public string Goal;
        public long RewardCredits;
        public long RewardData;
        /// <summary>True for the endless, generated goals that follow the last authored contract.</summary>
        public bool IsCommission;
        /// <summary>String table key of a commission ("commission.alloy"); null for an authored contract ("contract.N").</summary>
        public string TextKey;
        /// <summary>A commission's round (0 for the first of its kind); its title gets a numeral after round 0.</summary>
        public int Round;
        /// <summary>A commission's target in display units, shown in its goal.</summary>
        public long Target;
        /// <summary>Returns current progress and the target, both in display units.</summary>
        public Func<Game, long[]> Progress;
    }

    /// <summary>
    /// All balance numbers and content for one rules version. Values are prototype tuning, not
    /// production balance (spec section 2). Nothing here depends on UnityEngine.
    /// </summary>
    public sealed class GameConfig
    {
        // 3: the research tree grew to three branches (v0.5.0).
        // 4: sector gates lead to further sectors (v0.7.0).
        // 5: the command station can be upgraded (v0.8.0).
        // 6: orbital platforms on gas giants and the Gas Harvester (v0.12.0).
        // 7: milestones (v0.13.0).
        // 8: balance pass (v0.14.0): facility levels 6-10, station levels 7-10 and commissions (docs/BALANCE.md).
        // 9: megaprojects, auto-sell above a reserve, Autonomous Operations deeper in the tree (v0.16.0).
        // 10: anomalies and research vessels (v0.19.0).
        // 11: weekly events (v0.20.0).
        // 12: terraforming (v0.21.0).
        // 13: the build queue for megaproject and terraforming stages (v0.24.0).
        // 14: the opening that grabs (v0.29.0): a quick first survey, the first hauler's launch with an
        //     Autopilot fallback, breakpoints at facility levels 5 and 10 and hauler levels 4 and 8,
        //     and several levels bought at once (docs/BALANCE.md).
        // 15: Transients and Overdrive (v0.30.0): things drifting through the home system to catch,
        //     Drift Caches, Overdrive and the Trade Window, and the catch milestones (docs/BALANCE.md).
        // 16: climb past 10 (v0.31.0): facility levels to 25 (+10% a level, x1.5 at 15/20/25), power past 10,
        //     haulers to 12, the station to 15 with its sale steps, eras, Expansions, the commission board,
        //     milestone rewards fixed at unlock, deep-space trade, quick levels past 10, and the Refit for
        //     older saves (docs/BALANCE.md).
        public int RulesVersion = 16;
        /// <summary>
        /// The rules version of "Climb past 10" (v0.31.0). A save with progress whose RulesVersion is
        /// below it, read before FromState records the current rules, is refitted once (Game.Refit.cs).
        /// It equals RulesVersion (16); a config with an older RulesVersion never refits.
        /// </summary>
        public const int LadderRulesVersion = 16;
        public int GenVersion = 1;

        public long StartCredits = 400;

        // Safety net against dead ends (spec section 7: no permanent traps for new players).
        // Until this many contracts are claimed only the two starter facilities can be built, so
        // the opening credits cannot be spent on buildings that produce nothing by themselves.
        public int StarterOnlyUntilContract = 3;
        // While credits are below the floor the station pays a small relief grant, so a player
        // who is broke with no income can always afford to start again. It never pays above the
        // floor, so it does not act as idle income.
        public long ReliefFloorCredits = 250;
        public long ReliefPerTick = Units.Credits / 2;
        public int MaxColonies = 6;
        public int MaxHaulers = 4;
        public int BodySlotBits = 16;

        // Offline accrual: production stops after this much absence; job timers keep running.
        public int AccrualCapHours = 12;

        // Market prices in internal credits per internal unit (exact integers by construction).
        public long OrePrice = 2 * Units.Credits / Units.Ore;
        public long AlloyPrice = 10 * Units.Credits / Units.Alloy;

        // Refinery recipe: 2 ore -> 1 alloy, as internal alloy units per internal ore unit.
        public long RefineRatio = Units.Alloy / (2 * Units.Ore);

        public long StationOreCap = 3000;
        public long StationAlloyCap = 1500;

        // Auto-sell above a reserve (v0.16.0): deliveries to the station are kept until it holds the
        // reserve and sold beyond it. The HUD cycles through these amounts (whole units), then
        // "keep everything" (auto-sell off). A reserve works as the station's storage at most, so
        // the largest option fills the station and sells only what no longer fits: unlike "keep
        // everything", the routes never stall at a full station.
        public long[] OreReserveSteps = { 0, 1000, 5000, 20000, 100000 };
        public long[] AlloyReserveSteps = { 0, 100, 500, 2000, 5000, 10000, 50000 };
        public long ColonyOreCapPerTier = 600;
        public long ColonyAlloyCapPerTier = 300;
        public long DepotOrePerLevel = 1500;
        public long DepotAlloyPerLevel = 600;

        public int SurveySecondsHome = 20;
        /// <summary>
        /// The very first survey of a game, of a home world (v0.29.0): this many seconds before
        /// research, so the first discovery comes within seconds. 0 turns it off (SurveySecondsHome
        /// applies, the v0.27 rules, for the pacing report).
        /// </summary>
        public int FirstSurveySeconds = 5;
        public int SurveySecondsFar = 60;
        public long SurveyDataHome = 15;
        public long SurveyDataFar = 40;

        public long OutpostBaseCost = 150;
        public long OutpostAlloyFromThird = 30;

        public long[] TierCostCredits = { 0, 0, 500, 1500 };
        public long[] TierCostAlloy = { 0, 0, 20, 80 };
        public int[] TierSlots = { 0, 3, 4, 5 };
        public int MaxTier = 3;

        // Orbital platforms (v0.12.0). A gas giant's generated traits stay as they always were
        // (not colonizable, no slots, no sunlight); these rules apply on top of them, so worlds
        // surveyed in older versions behave exactly like new ones.
        /// <summary>Orbital sites around a gas giant; tiers open them like surface sites.</summary>
        public int GasGiantSlots = 4;
        /// <summary>Generator output on a gas giant, in permille of the base output (atmospheric fusion, +50%). Replaces sunlight there.</summary>
        public int GasGiantGeneratorPermille = 1500;

        public long FocusChangeCost = 100;
        // A colony focus raises one kind of work and lowers the other two (spec section 7: a
        // specialisation is a choice with a cost, not a free bonus).
        public int FocusBonusPermille = 300;
        public int FocusPenaltyPermille = 150;

        // Commissions: endless goals after the authored contracts. Each kind's target and reward
        // grow by these factors every time that kind comes round again, for CommissionMaxSteps
        // rounds; after that they stay the same. Income levels off once the colonies are built up,
        // so targets that kept growing (60 rounds, as before v0.14.0) made each commission take
        // 35% longer than the last: two to three days each a month in. Capped at round 18 (about
        // 220 times the first target) they settle at roughly 1-6 hours at a full economy.
        public int CommissionGrowthPermille = 1350;
        public int CommissionRewardGrowthPermille = 1300;
        public int CommissionMaxSteps = 18;

        // The first launch (v0.29.0, Game.Opening.cs). A new game waits for the player to launch the
        // starting hauler (hold to launch); if they do not, Autopilot launches it this many seconds
        // after the first Extractor finishes, so a player who leaves early still earns while away.
        /// <summary>Seconds from the first finished Extractor to the Autopilot launch. 0 turns the wait and the Autopilot off (the v0.27 rules).</summary>
        public int AutopilotDelaySeconds = 30;

        // Breakpoints (v0.29.0, Game.Opening.cs): levels at which a facility's output, or a hauler's
        // capacity, is multiplied by BreakpointPermille on top of its normal growth. A finished
        // Extractor (ore) or Refinery (alloy) at a breakpoint also multiplies the cargo of every
        // hauler on a route from its colony, so both links of the supply line grow together.
        // Depots have none. An empty list turns them off (the v0.27 rules, for the pacing report).
        public int[] FacilityBreakpoints = { 5, 10, 15, 20, 25 };   // v0.31.0: 15, 20 and 25 (the ladder past 10)
        public int[] HaulerBreakpoints = { 4, 8, 12 };              // v0.31.0: 12 (Titan Hull)
        public int BreakpointPermille = 2000;
        /// <summary>
        /// The share (permille) of a facility's or hauler's growth per level that is kept after its
        /// first breakpoint: from there on the breakpoints carry the growth, so the last one does not
        /// multiply a fully grown output. 1000 keeps all of it (the v0.27 shape); with no breakpoints
        /// it does nothing.
        /// </summary>
        public int GrowthAfterFirstBreakpointPermille = 170;

        // v0.29.0: the breakpoints at levels 4 and 8 carry most of the growth (300 -> 250 per level, and
        // only GrowthAfterFirstBreakpointPermille of it past level 4) and levels cost less (base 200 ->
        // 120), so Twin Holds comes in the first minutes.
        public long HaulerBaseCapacity = 60;
        public int HaulerCapacityGrowthPermille = 250;
        public int HaulerMaxLevel = 12;   // v0.31.0 (was 8)
        public long HaulerUpgradeBaseCost = 120;
        public long HaulerBuyBaseCost = 400;
        public long HaulerBuyAlloyPerExtra = 40;

        public int RouteBaseSeconds = 60;
        public int RouteSecondsPerOrbit = 15;
        /// <summary>Extra round-trip time per jump lane between the two ends of a route.</summary>
        public int RouteSecondsPerJump = 180;

        // Jump expeditions (galaxy sector). Each jump costs more as more systems are open.
        public long JumpBaseCredits = 1200;
        public long JumpAlloyPerSystem = 20;
        public int JumpBaseSeconds = 90;
        public int JumpSecondsPerUnit = 30;
        public long JumpData = 30;
        // Sector gates: a jump through the gate lane into the next sector costs this many times a
        // normal jump (credits and alloy, before research) and takes this much longer (before research).
        public int GateCostMultiplier = 3;
        public int GateExtraSeconds = 300;

        // Command station upgrades (v0.8.0). The cost of reaching level L (2..StationMaxLevel) grows
        // from the level 2 price by the growth factor for every level after 2; so does the time,
        // from 60 seconds at level 2 to about two hours at level 10 (before research).
        // From level 7 the credits grow by StationSteepGrowthPermille as well (v0.14.0): levels 2-6
        // keep their first-session prices, level 10 costs about 21M instead of 165K (under ten
        // minutes of a built-up economy), a goal for the second week rather than the first evening.
        public int StationMaxLevel = 15;   // v0.31.0 (was 10): levels 11-15 on the station ladder
        public long StationBaseCredits = 1500;
        public int StationCreditGrowthPermille = 1800;
        public int StationSteepFromLevel = 6;
        public int StationSteepGrowthPermille = 3400;
        public long StationBaseAlloy = 40;
        public int StationAlloyGrowthPermille = 1600;
        public int StationBaseSeconds = 60;
        public int StationTimeGrowthPermille = 1820;
        /// <summary>Station ore and alloy storage per level above 1, as a share of the level 1 storage.</summary>
        public int StationStoragePermillePerLevel = 500;
        /// <summary>One more hauler can be owned at every multiple of this level (3, 6 and 9).</summary>
        public int StationHaulerEveryLevels = 3;
        /// <summary>Round trips to or from the station take this much less time per level above 1 (docking).</summary>
        public int StationRouteTimePermillePerLevel = 30;
        /// <summary>Ore and alloy sell for this much more per level above 1 (adds to the Trade Exchange group).</summary>
        public int StationMarketPermillePerLevel = 20;

        // Facility upgrades past this level cost this much more again per level, on top of the
        // facility's own growth (v0.14.0 balance pass). Output grows linearly, so without it the
        // top levels repaid themselves in an hour or two and every colony was maxed on day one.
        // v0.29.0: 3000 -> 5000. Levels 2-5 cost less (cost growth 1300), so levels 6-10 cost more
        // again per level: the last breakpoint (level 10) stays a goal for the first days, not hours.
        public int UpgradeSteepFromLevel = 5;
        public int UpgradeSteepGrowthPermille = 5000;

        public int MaxScouts = 3;
        /// <summary>Price of the next scout, indexed by the number already owned.</summary>
        public long[] ScoutPriceCredits = { 0, 800, 2400, 6000 };
        public long[] ScoutPriceAlloy = { 0, 0, 40, 120 };

        /// <summary>Ceiling for any single research bonus group (spec: no unlimited stacking).</summary>
        public int BonusCeilingPermille = 3000;
        /// <summary>Ceiling for any time or cost reduction group: nothing gets more than 75% cheaper or faster.</summary>
        public int ReductionCeilingPermille = 750;
        /// <summary>Shortest a timed job (survey, jump, construction, hauler round trip) can become.</summary>
        public int MinJobSeconds = 1;

        // Megaprojects (v0.16.0, Megaprojects.cs): the late-game credit sink. Every project prices
        // its stages from the same table, so the order is the player's choice. Stage s (1 to 5)
        // costs the base grown by the growth factor s - 1 times: 4M, 6.4M, 10.2M, 16.4M and 26.2M
        // credits (63M a project, two to five days of a built-up economy), 1,000 to 6,554 alloy
        // and 20K to 131K data, and takes 2 to 10 hours. Every megaproject already complete adds
        // MegaCompletedPermille to the credits and data of later stages (the sixth costs 2.25x
        // the first); alloy stays as it is, so every stage still fits the station.
        /// <summary>Command station level needed before the first megaproject stage can start.</summary>
        public int MegaMinStationLevel = 6;
        public int MegaCompletedPermille = 250;
        // v0.29.0: 4M -> 8M. The breakpoints roughly double a built-up economy's income (2.7-4.4M an
        // hour on day 29, against 1.5-1.7M), so the stages cost twice as much and last the month again.
        public long MegaBaseCredits = 8_000_000;
        public int MegaCreditGrowthPermille = 1600;
        public long MegaBaseAlloy = 1000;
        public int MegaAlloyGrowthPermille = 1600;
        public long MegaBaseData = 20_000;
        public int MegaDataGrowthPermille = 1600;
        public int MegaBaseSeconds = 2 * 3600;
        public int MegaTimeGrowthPermille = 1500;

        // Anomalies (v0.19.0, Anomalies.cs): 0-2 per star system beyond home, found by scout surveys
        // and analysed by research vessels for research data. The data cost grows by
        // AnomalyGrowthPermille for every sector out from home, the lump rewards by the gentler
        // AnomalyRewardGrowthPermille (income levels off while the sectors go on), both for
        // AnomalyMaxSteps sectors; after that they stay the same, like commissions. Sector 1 (the
        // home sector): 800 data, 2 hours, 20K credits; sector 7: 13K data, 8 hours, 186K credits;
        // sector 13 and beyond: 225K data, 12 hours, 1.7M credits (about an hour of a built-up
        // economy's income). See docs/BALANCE.md.
        /// <summary>Most anomalies in one star system. 0 turns anomalies off (the v0.16.0 rules, for the pacing report).</summary>
        public int AnomaliesPerSystem = 2;
        public long AnomalyBaseData = 800;
        public int AnomalyGrowthPermille = 1600;
        public int AnomalyRewardGrowthPermille = 1450;
        public int AnomalyMaxSteps = 12;
        public int AnomalyBaseHours = 2;
        public int AnomalyHoursPerSector = 1;
        public int AnomalyMaxHours = 12;
        /// <summary>Lump rewards at sector 1, before the anomaly's own roll (90-110%) and the result's factor.</summary>
        public long AnomalyBaseCredits = 20_000;
        public long AnomalyBaseAlloy = 40;
        /// <summary>A data result returns this share of the analysis cost (1.5x): worth it while research needs data.</summary>
        public int AnomalyDataReturnPermille = 1500;
        /// <summary>Permanent bonuses to the anomaly's world: ore extraction, generator output and laboratory output.</summary>
        public int AnomalyOreBonusPermille = 200;
        public int AnomalyPowerBonusPermille = 250;
        public int AnomalyLabBonusPermille = 250;
        /// <summary>Saved coordinates take this much off the credits of one jump in or out of their sector.</summary>
        public int AnomalyCoordinatesPermille = 250;
        /// <summary>Most research vessels that can be owned, and the price of each by the number already owned.</summary>
        public int MaxResearchVessels = 2;
        public long[] ResearchVesselPriceCredits = { 3000, 40000 };
        public long[] ResearchVesselPriceAlloy = { 60, 300 };

        // Weekly events (v0.20.0, Events.cs). One event a week (Monday 00:00 UTC to Monday), the
        // four kinds in turn. Goals and rewards are set when the event starts for the player, from
        // the economy's output at that moment (Game.MeasureRates: an EventMeasureHours run of the
        // economy on a copy), with floors for a new empire (a few hours of its first day, so the
        // onboarding plays as before). A player joining mid-week gets goals shortened to the share
        // of the week left (at least EventMinWindowPermille; floors are not shortened), full rewards.
        // A week's rewards can be claimed until the end of the following week; then the rules grant
        // whatever is left. See docs/BALANCE.md.
        /// <summary>False turns weekly events off (the v0.19.0 rules, for the pacing report).</summary>
        public bool EventsEnabled = true;
        public int EventMeasureHours = 4;
        public int EventMinWindowPermille = 143;
        /// <summary>Star Survey points: per world surveyed, per star system opened, per anomaly analysed.</summary>
        public long EventPointsSurvey = 1, EventPointsSystem = 3, EventPointsAnomaly = 2;
        /// <summary>Star Survey goals of tiers 1-3 in points, and at least this many however late a player joins.</summary>
        public long[] EventSurveyGoals = { 15, 40, 80 };
        public long[] EventSurveyGoalFloor = { 8, 20, 40 };
        /// <summary>Industrial Initiative and Scientific Breakthrough goals: hours of alloy deliveries or laboratory output.</summary>
        public int[] EventGoalHours = { 24, 60, 120 };
        /// <summary>Colony Development goals: hours of income invested.</summary>
        public int[] EventInvestGoalHours = { 6, 30, 90 };
        /// <summary>
        /// Goals at least this much (whole units), for an empire that produces little yet: about the
        /// first hours of a new game, after its opening contracts, which a reward (above all research
        /// data) in the first minutes would hurry along.
        /// </summary>
        public long[] EventAlloyGoalFloor = { 1000, 4000, 15000 };
        public long[] EventDataGoalFloor = { 2000, 8000, 30000 };
        public long[] EventInvestGoalFloor = { 50_000, 200_000, 800_000 };
        /// <summary>Rewards: credits worth these hours of income for tiers 1-3, alloy worth an hour of deliveries for tier 2, data worth hours of laboratory output for tier 3.</summary>
        public int[] EventRewardIncomeHours = { 1, 2, 3 };
        public long[] EventRewardCreditsFloor = { 100, 200, 300 };
        public int EventRewardAlloyHours = 1;
        public long EventRewardAlloyFloor = 10;
        public int EventRewardDataHours = 4;
        public long EventRewardDataFloor = 20;

        // Terraforming (v0.21.0, Terraforming.cs): a long project on one colony world at a time,
        // in TerraformCatalog.StageCount stages (which attribute each changes depends on the world
        // type). Stage s (1 to 4) costs the base grown by the growth factor s - 1 times: 500K,
        // 1.15M, 2.6M and 6.1M credits (10.4M a world, 6-10 hours of a built-up economy), 200 to
        // 1,600 alloy and 4K to 32K data, and takes 4 to 16.4 hours (37 hours a world). Every world
        // already complete adds TerraformCompletedPermille to the credits and data of later stages (the
        // fifth world costs 52M), so the first world is a mid-game option and the last a late-game goal.
        // See docs/BALANCE.md.
        public long TerraformBaseCredits = 500_000;
        public int TerraformCreditGrowthPermille = 2300;
        public long TerraformBaseAlloy = 200;
        public int TerraformAlloyGrowthPermille = 2000;
        public long TerraformBaseData = 4_000;
        public int TerraformDataGrowthPermille = 2000;
        public int TerraformBaseSeconds = 4 * 3600;
        public int TerraformTimeGrowthPermille = 1600;
        public int TerraformCompletedPermille = 1000;
        /// <summary>
        /// Environment bonus of each finished stage, in permille: it adds to the ore extraction,
        /// refining and laboratory groups on that world only, under the same ceiling as research.
        /// </summary>
        public int TerraformStageBonusPermille = 100;

        // The build queue (v0.24.0, BuildQueue.cs): stages queued behind the megaproject stage and
        // the terraforming stage under way, paid when queued and started by the rules the moment the
        // stage ahead finishes, so a player who looks in once a day keeps both building. See
        // docs/BALANCE.md.
        /// <summary>Most stages waiting behind each of the two lines (megaprojects, terraforming). 0 turns the queue off (the v0.23.0 rules, for the pacing report).</summary>
        public int BuildQueueLimit = 3;

        // Transients and Overdrive (v0.30.0, Game.Transients.cs, Game.Verbs.cs). See docs/BALANCE.md.
        // Overdrive
        public bool OverdriveEnabled = true;          // false: never unlocks (the v0.29 rules, for PacingReport)
        public int OverdriveNotches = 12;
        public int OverdriveNotchSeconds = 50;        // 12 x 50 = 600 productive ticks per charge
        public int OverdriveMaxCharges = 3;           // the gauge stops at 3 x 600 = 1800
        public int OverdriveFirstFillNotches = 6;     // the gauge appears half full at unlock (300)
        public int OverdriveSeconds = 30;             // per charge; a running burn can hold at most MaxCharges x this
        public int OverdriveSalePermille = 5000;      // x5
        // Trade Window (from a Trade convoy catch or a convoy cache)
        public int TradeWindowMaxSeconds = 360;       // remaining time never exceeds this
        public int TradeWindowSalePermille = 2000;    // x2; multiplies with Overdrive: x10
        /// <summary>The first retune lever of the design (5.2): true adds the two boosts (x5 + x2 = x6) instead of multiplying them (x10).</summary>
        public bool TradeWindowStacksAdditive = false;
        // Transients
        public bool TransientsEnabled = true;         // false: never unlocks
        public int TransientHaulersToUnlock = 2;
        public int TransientFirstDelaySeconds = 30;   // slot 0 appears exactly this long after the unlock
        public int TransientSlotSeconds = 240;        // one Transient per slot
        public int TransientJitterSeconds = 40;       // slot k >= 1 appears 0..40 s into its slot
        public int TransientStaySeconds = 20;         // 25 with milestone 42
        public int CatchFlightSeconds = 6;            // from the catch to the payout
        /// <summary>Random kinds in TransientKind order (comet, pulsar, convoy, derelict), permille. Sums to 1000.</summary>
        public int[] TransientTablePermille = { 420, 250, 200, 130 };
        /// <summary>Size tiers 1-3 (ordinary, Rich find, Motherlode), permille. Sums to 1000.</summary>
        public int[] TransientTierPermille = { 700, 250, 50 };
        /// <summary>Reward multiplier per tier for credits, data and alloy.</summary>
        public int[] TransientTierMultiplier = { 1, 3, 10 };
        /// <summary>Trade Window seconds per tier.</summary>
        public int[] TradeWindowTierSeconds = { 60, 120, 240 };
        public int TutorialCometTier = 2;             // the first catch ever: a Rich find
        public int CometIncomeSeconds = 60;    public long CometFloorCredits = 30;    // per tier-1 comet
        public int PulsarLabSeconds = 150;     public long PulsarFloorData = 15;
        public int DerelictAlloySeconds = 90;  public long DerelictFloorAlloy = 10;
        public int GoldenFirstCatch = 8;              // the 8th catch is a Golden Derelict
        public int GoldenEveryCatches = 40;           // then every 40th catch
        public int GoldenIncomeSeconds = 600;  public long GoldenFloorCredits = 500;
        public int WelcomeCatchPermille = 2000;       // x2 on the first catch after a gap
        public int WelcomeGapSeconds = 1800;          // 30 min since the last catch (or never caught)
        public int CatchMasteryPermille = 1500;       // x1.5 on catches and caches with milestone 43
        public int StayBonusSeconds = 5;              // milestone 42
        public int OverdriveBonusSeconds = 10;        // milestone 44
        // Drift Caches
        public int DriftCacheMax = 3;
        public int DriftCachePermille = 300;          // a cache holds 30% of its slot's reward

        // v0.31.0 "Climb past 10" (Game.Ladders.cs, Game.Expansions.cs, Game.Refit.cs; docs/BALANCE.md).
        // Facility ladders to level 25, power past 10, haulers to 12, the station to 15 with its sale
        // steps and eras, Expansions, the commission board, milestone rewards fixed at unlock, the
        // deep-space trade of far sectors and quick levels past 10. Each field notes its "off" value:
        // the test project's PacingReport.UndoV031Tuning uses them for the v0.29 rules, and an off
        // value never makes a growth 0 (so no level past 10 can be priced at 0).
        // Facility ladder (levels 8-10 cheaper, levels 11-25)
        public int UpgradeEaseFromLevel = 8;          // 99: off (levels 8-10 cost the v0.29 price)
        public int UpgradeEaseGrowthPermille = 3500;  // per level from UpgradeEaseFromLevel, in place of UpgradeSteepGrowthPermille
        public int LadderFromLevel = 10;              // 99: off (no output, power, cost, alloy or build path past it)
        public int LadderGrowthPermille = 1400;       // credits per level past LadderFromLevel
        public int LadderLevelPermille = 1100;        // output per level past LadderFromLevel (+10%)
        public int LadderBreakpointPermille = 1500;   // output at a ladder breakpoint (15, 20, 25), in place of LadderLevelPermille
        public int PowerLevelPermille = 1100;         // a consumer's power draw per level past LadderFromLevel
        public int PowerBreakpointPermille = 2000;    // a consumer's power draw at a ladder breakpoint
        public int LadderAlloyGrowthPermille = 1250;  // alloy per level past LadderFromLevel
        public int HarvesterLadderAlloyGrowthPermille = 1060;   // the Gas Harvester's (its alloy starts at level 1)
        public int LadderBuildGrowthPermille = 1150;  // build time per level past LadderFromLevel
        // Quick levels (audit 8): a level past LadderFromLevel that is not a breakpoint builds in
        // LadderQuickBuildSeconds; a ladder breakpoint keeps its curve up to the cap; levels up to
        // LadderFromLevel keep theirs up to EarlyBuildCapSeconds.
        public int LadderQuickBuildSeconds = 2;       // 0: off (every level past 10 follows the curve)
        public int LadderBreakpointBuildCapSeconds = 3600;   // 0: no cap
        public int EarlyBuildCapSeconds = 600;        // 0: no cap
        // The command station to level 15, its sale steps and eras
        public int StationLadderFromLevel = 10;       // 99: off
        public int StationLadderGrowthPermille = 2000;        // credits per station level past StationLadderFromLevel
        public int StationLadderTimeGrowthPermille = 1300;    // time per station level past StationLadderFromLevel
        public int[] StationSaleBreakpoints = { 10, 15 };     // empty: off (sales stay x1)
        public int StationSalePermille = 2000;        // ore and alloy sale at the first sale breakpoint (x2)
        public int StationSaleStepPermille = 200;     // added per station level after the first sale breakpoint, up to the next
        public int StationSaleTopPermille = 4000;     // at the last sale breakpoint (x4)
        public int[] StationEraLevels = { 6, 10, 15 };        // presentation (eras 2, 3 and 4); kept as it is by the undo
        public int SinkScaleFromStation = 10;         // 0: off (megaproject and terraform prices stay x1)
        public int SinkPricePermille = 3000;          // megaproject and terraform stage credits from SinkScaleFromStation
        // Expansions: the endless sink after every megaproject
        public long ExpansionBaseCredits = 2_000_000_000;   // whole credits; 0: off (never open)
        public int ExpansionGrowthPermille = 1300;
        public int ExpansionSeconds = 21_600;         // 6 hours each, one at a time
        public int ExpansionPermille = 40;            // added to every sale and to gas per Expansion finished
        public int ExpansionMax = 25;
        // The commission board and rewards that grow with income
        public int CommissionTargetMinutes = 180;     // 0: off (the table terms and no board)
        public int CommissionBoardSize = 4;
        public int CommissionRewardMinutesBase = 25;
        public int CommissionRewardMinutesPerRound = 5;
        public int CommissionRewardMinutesMax = 35;
        public long CommissionRewardCeilingCredits = 250_000_000;   // whole credits
        public int CommissionRateFloorPermille = 750;
        public int CommissionDataPermille = 500;      // commission data rewards are half the table
        public long MilestoneRewardCeilingCredits = 500_000_000;    // whole credits
        public bool MilestoneRewardsScale = true;     // false: off (milestones pay their table reward)
        public int RewardRampStartHours = 2;          // scaled rewards are 0 of their scaled part before this age of the game
        public int RewardRampFullHours = 6;           // and in full from this age
        // Deep-space trade (audit 7): every sector opened past the free ones sells for this much more.
        // Sectors are 0-based (home is sector 0); the guard is an overflow limit far beyond reach.
        // v0.31.0 ships it off: engaged players open sector 31-35 by day 29, so even the bottom of the
        // tuning range (1040, with 3 or 5 free sectors) puts day 7 at 1,470-2,723x the first second
        // (band 1,100-2,300) and day 29 at 424-809M an hour (band 40-300M); docs/BALANCE.md.
        public int SectorDepthPermille = 1000;        // 1000: off (designed 1080)
        public int SectorDepthFreeSectors = 3;
        public int SectorDepthGuardSectors = 120;

        public readonly Dictionary<FacilityType, FacilityDef> Facilities = new Dictionary<FacilityType, FacilityDef>();
        public readonly List<ResearchDef> Research = new List<ResearchDef>();
        public readonly List<ContractDef> Contracts = new List<ContractDef>();
        /// <summary>The megaprojects, in display order. Ids are stored in saves.</summary>
        public readonly List<MegaprojectDef> Megaprojects = new List<MegaprojectDef>();
        /// <summary>The kinds of anomaly and the results each offers (v0.19.0). Kinds and results are stored in saves.</summary>
        public readonly List<AnomalyDef> Anomalies = new List<AnomalyDef>();

        public const int ResearchJumpDrive = 6;
        public const int ResearchSectorGate = 21;
        public const int ResearchOrbitalPlatforms = 22;
        public const int ResearchAnomalyScience = 23;
        public const int ResearchTerraforming = 24;

        public static GameConfig CreateDefault()
        {
            var c = new GameConfig();

            // v0.30.0 (rules version 15, docs/BALANCE.md "Transients and Overdrive"): the rules of both
            // verbs are complete, but they ship switched off, because three bands fail with them on.
            // The per-seed Active/Idle edge of the first hour (band 2) fails at every value tried of the
            // listed retune levers that keeps the other bands; DerelictAlloySeconds 36 passes it, but it
            // is not a listed lever (owner decision). The opening's longest gap without catches (band 4)
            // goes above 6 minutes for players who have the verbs (Idle 11.5 on one seed). "The month
            // moves little" (band 8) fails on seeds where a 1% or 5% change in the starting credits moves
            // nothing, so those are verb effects, not noise. The design's rule for that case is to ship
            // the verbs off. Turning both to true is the whole switch.
            c.OverdriveEnabled = false;
            c.TransientsEnabled = false;

            // v0.29.0 (rules version 14, docs/BALANCE.md): the breakpoints at levels 5 and 10 carry
            // most of the growth (output growth per level halved, 350-500 -> 160-250 permille, and
            // only GrowthAfterFirstBreakpointPermille of it past level 5, so levels 6-9 are steps
            // towards the last doubling), levels 2-5 cost less (cost growth 1550-1600
            // -> 1300, no alloy before level 6; the Generator keeps 1500, so a generator level 2
            // costs what it did and the v0.1.0 save plays exactly as before, OrbitalTests) and
            // levels 6-10 more (UpgradeSteepGrowthPermille), so
            // the first breakpoints come in the first minutes and the last ones still take days.
            // PacingReport.UndoV029Tuning lists the v0.27.1 values.
            c.AddFacility(new FacilityDef
            {
                Type = FacilityType.Generator, Name = "Generator", Blurb = "Powers every other facility. Stronger under a bright sun.",
                BaseCostCredits = 60, CostGrowthPermille = 1500, BaseAlloyCost = 6, AlloyFromLevel = 6, BuildSeconds = 5,
                PowerUse = 0, BaseRate = 10_000, OutputGrowthPermille = 250, MaxLevel = 25,   // v0.31.0 (was 10)
            });
            c.AddFacility(new FacilityDef
            {
                Type = FacilityType.Extractor, Name = "Extractor", Blurb = "Digs ore out of the crust. Richer worlds yield more.",
                BaseCostCredits = 90, CostGrowthPermille = 1300, BaseAlloyCost = 8, AlloyFromLevel = 6, BuildSeconds = 8,
                PowerUse = 4_000, BaseRate = 1_000, OutputGrowthPermille = 160, MaxLevel = 25,   // v0.31.0 (was 10)
            });
            c.AddFacility(new FacilityDef
            {
                Type = FacilityType.Refinery, Name = "Refinery", Blurb = "Smelts 2 ore into 1 alloy.",
                BaseCostCredits = 280, CostGrowthPermille = 1300, BaseAlloyCost = 10, AlloyFromLevel = 6, BuildSeconds = 15,
                PowerUse = 6_000, BaseRate = 800, OutputGrowthPermille = 160, MaxLevel = 25,   // v0.31.0 (was 10)
            });
            c.AddFacility(new FacilityDef
            {
                Type = FacilityType.Laboratory, Name = "Laboratory", Blurb = "Turns power into research data.",
                BaseCostCredits = 220, CostGrowthPermille = 1300, BaseAlloyCost = 10, AlloyFromLevel = 6, BuildSeconds = 15,
                PowerUse = 5_000, BaseRate = 100_000, OutputGrowthPermille = 200, MaxLevel = 10,
            });
            c.AddFacility(new FacilityDef
            {
                Type = FacilityType.Depot, Name = "Depot", Blurb = "Adds storage so production keeps running between pickups.",
                BaseCostCredits = 120, CostGrowthPermille = 1300, BaseAlloyCost = 6, AlloyFromLevel = 6, BuildSeconds = 8,
                PowerUse = 0, BaseRate = 0, OutputGrowthPermille = 0, MaxLevel = 10,
            });
            // Added in v0.12.0. Output is credits per tick (internal units): 3 cr/s at level 1, sold
            // straight from orbit, before the market bonus and the power throttle.
            c.AddFacility(new FacilityDef
            {
                Type = FacilityType.Harvester, Name = "Gas Harvester", Blurb = "Skims gases from a gas giant's atmosphere and sells them for credits. Gas giants only.",
                BaseCostCredits = 450, CostGrowthPermille = 1300, BaseAlloyCost = 20, AlloyFromLevel = 1, BuildSeconds = 30,
                PowerUse = 8_000, BaseRate = 3 * Units.Credits, OutputGrowthPermille = 225, MaxLevel = 25,   // v0.31.0 (was 10)
            });

            // Research ids are stored in saves: never renumber or remove one, and keep its meaning.
            // Ids 1-8 are the original projects (v0.1.0); 9-20 were added in v0.5.0.
            var P = ResearchBranch.Propulsion;
            var I = ResearchBranch.Industry;
            var D = ResearchBranch.Development;
            c.Research.Add(new ResearchDef { Id = 1, Branch = I, Name = "Efficient Drills", Blurb = "+25% ore extraction on every world.", CostData = 20, Seconds = 45, Prereqs = new int[0], Effect = EffectKind.ExtractPermille, Value = 250 });
            c.Research.Add(new ResearchDef { Id = 2, Branch = P, Name = "Cargo Pods", Blurb = "+50% hauler capacity on every route.", CostData = 25, Seconds = 60, Prereqs = new int[0], Effect = EffectKind.HaulPermille, Value = 500 });
            c.Research.Add(new ResearchDef { Id = 3, Branch = I, Name = "Fusion Cells", Blurb = "+30% generator output.", CostData = 30, Seconds = 60, Prereqs = new int[0], Effect = EffectKind.PowerPermille, Value = 300 });
            c.Research.Add(new ResearchDef { Id = 4, Branch = I, Name = "Smelting Arrays", Blurb = "+30% refinery throughput.", CostData = 45, CostAlloy = 10, Seconds = 120, Prereqs = new[] { 1 }, Effect = EffectKind.RefinePermille, Value = 300 });
            c.Research.Add(new ResearchDef { Id = 5, Branch = D, Name = "Deep Storage", Blurb = "Doubles storage at colonies and the station.", CostData = 40, Seconds = 90, Prereqs = new[] { 2 }, Effect = EffectKind.StoragePermille, Value = 1000 });
            c.Research.Add(new ResearchDef { Id = ResearchJumpDrive, Branch = P, Name = "Jump Drive", Blurb = "Lets your scouts jump to neighbouring star systems.", CostData = 90, CostAlloy = 30, Seconds = 240, Prereqs = new[] { 2, 3 }, Effect = EffectKind.JumpDrive, Value = 0 });
            // Rules version 9 (v0.16.0): Autonomous Operations follows the Colonial Charter and the
            // Sector Gate at a mid-game price (was 80 data, 20 alloy, 5 minutes after Deep Storage),
            // so the 12-hour away limit lasts into the second day instead of the first hour
            // (docs/BALANCE.md). Long Watch, which needs it, moved up with it.
            c.Research.Add(new ResearchDef { Id = 7, Branch = D, Name = "Autonomous Operations", Blurb = "Colonies keep producing for 24 hours while you are away (was 12).", CostData = 1200, CostAlloy = 400, Seconds = 5400, Prereqs = new[] { 20, ResearchSectorGate }, Effect = EffectKind.AccrualHours, Value = 24 });
            c.Research.Add(new ResearchDef { Id = 8, Branch = D, Name = "Data Lattice", Blurb = "+40% laboratory output.", CostData = 60, Seconds = 120, Prereqs = new[] { 3 }, Effect = EffectKind.LabPermille, Value = 400 });

            // v0.29.0: Lane Plotting, Standard Parts, Deep-Core Drills and Trade Exchange take half as
            // long (5-7.5 minutes, was 10-15) and Orbital Platforms 15 minutes (was 30): they finish in
            // the first hour, where they were the longest stretches without news (docs/BALANCE.md).

            // Propulsion: scouts and haulers.
            c.Research.Add(new ResearchDef { Id = 9, Branch = P, Name = "Survey Optics", Blurb = "Scout surveys take 40% less time.", CostData = 35, Seconds = 180, Prereqs = new[] { 2 }, Effect = EffectKind.SurveyTimePermille, Value = 400 });
            c.Research.Add(new ResearchDef { Id = 10, Branch = P, Name = "Ion Thrusters", Blurb = "Hauler round trips take 20% less time, so every route carries 25% more.", CostData = 60, CostAlloy = 15, Seconds = 300, Prereqs = new[] { 2 }, Effect = EffectKind.RouteTimePermille, Value = 200 });
            c.Research.Add(new ResearchDef { Id = 11, Branch = P, Name = "Lane Plotting", Blurb = "Jump expeditions take 35% less time.", CostData = 140, CostAlloy = 40, Seconds = 300, Prereqs = new[] { ResearchJumpDrive, 9 }, Effect = EffectKind.JumpTimePermille, Value = 350 });
            c.Research.Add(new ResearchDef { Id = 12, Branch = P, Name = "Scout Wing", Blurb = "Lets you commission a fourth scout.", CostData = 260, CostAlloy = 80, Seconds = 1500, Prereqs = new[] { 11 }, Effect = EffectKind.ScoutSlots, Value = 1 });
            c.Research.Add(new ResearchDef { Id = 13, Branch = P, Name = "Folded Space", Blurb = "Jump expeditions cost 30% fewer credits.", CostData = 450, CostAlloy = 150, Seconds = 3600, Prereqs = new[] { 10, 11 }, Effect = EffectKind.JumpCostPermille, Value = 300 });
            // Added in v0.7.0: the way out of the home sector.
            c.Research.Add(new ResearchDef { Id = ResearchSectorGate, Branch = P, Name = "Sector Gate", Blurb = "Lets your scouts cross a sector gate into the next sector. Gate jumps cost three times as much and take 5 minutes longer.", CostData = 800, CostAlloy = 300, Seconds = 5400, Prereqs = new[] { 11, 13 }, Effect = EffectKind.SectorGates, Value = 0 });

            // Industry: building and producing.
            c.Research.Add(new ResearchDef { Id = 14, Branch = I, Name = "Modular Construction", Blurb = "Facility construction and upgrades take 25% less time.", CostData = 50, Seconds = 240, Prereqs = new[] { 3 }, Effect = EffectKind.BuildTimePermille, Value = 250 });
            c.Research.Add(new ResearchDef { Id = 15, Branch = I, Name = "Standard Parts", Blurb = "Facilities cost 20% fewer credits to build and upgrade.", CostData = 110, CostAlloy = 25, Seconds = 300, Prereqs = new[] { 14 }, Effect = EffectKind.FacilityCostPermille, Value = 200 });
            c.Research.Add(new ResearchDef { Id = 16, Branch = I, Name = "Deep-Core Drills", Blurb = "A further +35% ore extraction on every world.", CostData = 160, CostAlloy = 50, Seconds = 450, Prereqs = new[] { 1, 14 }, Effect = EffectKind.ExtractPermille, Value = 350 });
            c.Research.Add(new ResearchDef { Id = 17, Branch = I, Name = "Arc Furnaces", Blurb = "A further +40% refinery throughput.", CostData = 400, CostAlloy = 140, Seconds = 3000, Prereqs = new[] { 4, 16 }, Effect = EffectKind.RefinePermille, Value = 400 });
            // Added in v0.21.0: the last project of the tree, after Arc Furnaces and Autonomous Operations.
            c.Research.Add(new ResearchDef { Id = ResearchTerraforming, Branch = I, Name = "Planetary Engineering", Blurb = "Lets you terraform your colony worlds: a long project in four stages that makes a world more productive, changes its look and finally opens one more building site.", CostData = 1800, CostAlloy = 700, Seconds = 5400, Prereqs = new[] { 17, 7 }, Effect = EffectKind.Terraforming, Value = 0 });

            // Development: colonies, the station and time away.
            c.Research.Add(new ResearchDef { Id = 18, Branch = D, Name = "Trade Exchange", Blurb = "Ore and alloy sell for 20% more at the station.", CostData = 120, CostAlloy = 30, Seconds = 300, Prereqs = new[] { 5 }, Effect = EffectKind.MarketPermille, Value = 200 });
            c.Research.Add(new ResearchDef { Id = 19, Branch = D, Name = "Long Watch", Blurb = "Colonies keep producing for 36 hours while you are away.", CostData = 1500, CostAlloy = 600, Seconds = 5400, Prereqs = new[] { 7 }, Effect = EffectKind.AccrualHours, Value = 36 });
            c.Research.Add(new ResearchDef { Id = 20, Branch = D, Name = "Colonial Charter", Blurb = "Lets you run a seventh colony.", CostData = 500, CostAlloy = 180, Seconds = 3600, Prereqs = new[] { 8, 18 }, Effect = EffectKind.ColonySlots, Value = 1 });
            // Added in v0.12.0: gas giants become settleable.
            c.Research.Add(new ResearchDef { Id = ResearchOrbitalPlatforms, Branch = D, Name = "Orbital Platforms", Blurb = "Lets you settle gas giants with platforms in orbit. Gas Harvesters there sell atmospheric gases for credits, and generators run 50% stronger.", CostData = 300, CostAlloy = 120, Seconds = 900, Prereqs = new[] { 5, 14 }, Effect = EffectKind.OrbitalPlatforms, Value = 0 });
            // Added in v0.19.0: research vessels study the anomalies scouts find beyond the home system.
            c.Research.Add(new ResearchDef { Id = ResearchAnomalyScience, Branch = D, Name = "Anomaly Science", Blurb = "Lets you commission research vessels to analyse the anomalies your scouts find in other star systems.", CostData = 150, CostAlloy = 40, Seconds = 900, Prereqs = new[] { ResearchJumpDrive, 8 }, Effect = EffectKind.ResearchVessels, Value = 0 });

            int i = 0;
            c.Contracts.Add(new ContractDef { Index = i++, Title = "First Light", Goal = "Send your scout to survey an unknown world.", RewardCredits = 100, Progress = g => new[] { g.State.Stats.Surveys, 1L } });
            c.Contracts.Add(new ContractDef { Index = i++, Title = "Foothold", Goal = "Establish an outpost on a surveyed world.", RewardCredits = 150, Progress = g => new[] { (long)g.State.Colonies.Count, 1L } });
            c.Contracts.Add(new ContractDef { Index = i++, Title = "Power Up", Goal = "Build a Generator and an Extractor at your outpost.", RewardCredits = 150, Progress = g => new[] { g.CountBuiltKinds(FacilityType.Generator, FacilityType.Extractor), 2L } });
            c.Contracts.Add(new ContractDef { Index = i++, Title = "Supply Line", Goal = "Send your hauler out and deliver 100 ore to the station.", RewardCredits = 250, RewardData = 10, Progress = g => new[] { g.State.Stats.OreDelivered / Units.Ore, 100L } });
            c.Contracts.Add(new ContractDef { Index = i++, Title = "Heavy Industry", Goal = "Build a Refinery and produce 25 alloy.", RewardCredits = 300, RewardData = 20, Progress = g => new[] { g.State.Stats.AlloyProduced / Units.Alloy, 25L } });
            c.Contracts.Add(new ContractDef { Index = i++, Title = "Bring It Home", Goal = "Haul 25 alloy to the station.", RewardCredits = 300, Progress = g => new[] { g.State.Stats.AlloyDelivered / Units.Alloy, 25L } });
            c.Contracts.Add(new ContractDef { Index = i++, Title = "Curiosity", Goal = "Complete any research project.", RewardCredits = 400, Progress = g => new[] { g.CountResearchDone(), 1L } });
            c.Contracts.Add(new ContractDef { Index = i++, Title = "Second Home", Goal = "Run two colonies at once and give each a focus.", RewardCredits = 500, RewardData = 30, Progress = g => new[] { g.CountFocusedColonies(), 2L } });
            c.Contracts.Add(new ContractDef { Index = i++, Title = "Beyond the Edge", Goal = "Research the Jump Drive.", RewardCredits = 800, Progress = g => new[] { g.IsResearched(ResearchJumpDrive) ? 1L : 0L, 1L } });
            // From here on the contracts follow the galaxy sector (rules version 2). The first nine
            // above are unchanged because saves store ContractIndex.
            c.Contracts.Add(new ContractDef { Index = i++, Title = "First Jump", Goal = "Send a scout through a jump lane to open a neighbouring star system.", RewardCredits = 1500, RewardData = 100, Progress = g => new[] { g.State.Stats.Jumps, 1L } });
            c.Contracts.Add(new ContractDef { Index = i++, Title = "New Horizon", Goal = "Survey a world in another star system.", RewardCredits = 1000, Progress = g => new[] { g.State.Stats.FarSurveys, 1L } });
            c.Contracts.Add(new ContractDef { Index = i++, Title = "Outpost Abroad", Goal = "Run a colony outside your home system.", RewardCredits = 2000, RewardData = 50, Progress = g => new[] { g.CountColoniesAbroad(), 1L } });
            c.Contracts.Add(new ContractDef { Index = i++, Title = "Second Scout", Goal = "Commission a second scout.", RewardCredits = 600, Progress = g => new[] { (long)g.CountScouts(), 2L } });
            c.Contracts.Add(new ContractDef { Index = i++, Title = "Trade Network", Goal = "Deliver 300 alloy to the station in total.", RewardCredits = 2500, Progress = g => new[] { g.State.Stats.AlloyDelivered / Units.Alloy, 300L } });
            c.Contracts.Add(new ContractDef { Index = i++, Title = "Charted Space", Goal = "Have four star systems open.", RewardCredits = 4000, RewardData = 150, Progress = g => new[] { (long)g.State.Systems.Count, 4L } });
            c.Contracts.Add(new ContractDef { Index = i++, Title = "Five Worlds", Goal = "Run five colonies at once.", RewardCredits = 6000, RewardData = 200, Progress = g => new[] { (long)g.State.Colonies.Count, 5L } });

            MegaprojectCatalog.AddDefaults(c);
            AnomalyCatalog.AddDefaults(c);
            return c;
        }

        private void AddFacility(FacilityDef d) { Facilities[d.Type] = d; }

        public ResearchDef FindResearch(int id)
        {
            for (int i = 0; i < Research.Count; i++) if (Research[i].Id == id) return Research[i];
            return null;
        }

        /// <summary>
        /// The projects of one branch in prerequisite order: every project comes after the ones it
        /// needs (prerequisites in other branches count as already met), otherwise in list order.
        /// Projects caught in a cycle are left out; ValidateResearch reports them.
        /// </summary>
        public List<ResearchDef> ResearchInBranch(ResearchBranch branch)
        {
            var result = new List<ResearchDef>();
            var placed = new HashSet<int>();
            bool progress = true;
            while (progress)
            {
                progress = false;
                foreach (var def in Research)
                {
                    if (def.Branch != branch || placed.Contains(def.Id)) continue;
                    bool ready = true;
                    foreach (int p in def.Prereqs)
                    {
                        var pre = FindResearch(p);
                        if (pre != null && pre.Branch == branch && !placed.Contains(p)) ready = false;
                    }
                    if (!ready) continue;
                    result.Add(def);
                    placed.Add(def.Id);
                    progress = true;
                    break;   // restart from the top so list order wins among ready projects
                }
            }
            return result;
        }

        /// <summary>
        /// Checks the research tree: unique positive ids, existing prerequisites, no cycles, sane
        /// costs and durations. Returns null when the tree is valid, otherwise the first problem.
        /// </summary>
        public string ValidateResearch()
        {
            var ids = new HashSet<int>();
            foreach (var def in Research)
            {
                if (def.Id <= 0) return "research id " + def.Id + " is not positive";
                if (!ids.Add(def.Id)) return "research id " + def.Id + " is used twice";
            }
            foreach (var def in Research)
            {
                if (def.Prereqs == null) return def.Name + " has no prerequisite list";
                foreach (int p in def.Prereqs)
                {
                    if (p == def.Id) return def.Name + " needs itself";
                    if (FindResearch(p) == null) return def.Name + " needs unknown research " + p;
                }
                if (def.CostData < 0 || def.CostAlloy < 0) return def.Name + " has a negative cost";
                if (def.Seconds < 1) return def.Name + " takes no time";
            }
            // Depth-first search over the whole graph (prerequisites may cross branches).
            var state = new Dictionary<int, int>();   // 1 = on the current path, 2 = finished
            foreach (var def in Research)
            {
                string cycle = VisitResearch(def, state);
                if (cycle != null) return cycle;
            }
            return null;
        }

        /// <summary>
        /// Checks the Transient and Overdrive numbers (v0.30.0) the rules rely on: both odds tables
        /// sum to 1000 with the right number of entries, a Transient never overlaps the next slot, the
        /// Trade Window cap holds every tier's window, the boosts are whole multiples (so a boosted
        /// price stays a whole multiple of the base), and the tutorial comet comes before the first
        /// Golden Derelict. Returns null when valid, otherwise the first problem.
        /// </summary>
        public string ValidateVerbs()
        {
            if (TransientTablePermille == null || TransientTablePermille.Length != 4) return "the Transient kind table needs 4 entries";
            if (Sum(TransientTablePermille) != 1000) return "the Transient kind table does not sum to 1000";
            if (TransientTierPermille == null || TransientTierPermille.Length != 3) return "the Transient tier table needs 3 entries";
            if (Sum(TransientTierPermille) != 1000) return "the Transient tier table does not sum to 1000";
            if (TransientTierMultiplier == null || TransientTierMultiplier.Length != 3) return "the tier multipliers need 3 entries";
            if (TradeWindowTierSeconds == null || TradeWindowTierSeconds.Length != 3) return "the Trade Window tier seconds need 3 entries";
            foreach (int v in TransientTablePermille) if (v < 0) return "a Transient kind has negative odds";
            foreach (int v in TransientTierPermille) if (v < 0) return "a Transient tier has negative odds";
            foreach (int v in TransientTierMultiplier) if (v < 1) return "a tier multiplier is below 1";
            if (TransientSlotSeconds < 1 || TransientStaySeconds < 1 || TransientJitterSeconds < 0 || StayBonusSeconds < 0) return "a Transient time is out of range";
            if (TransientJitterSeconds + TransientStaySeconds + StayBonusSeconds >= TransientSlotSeconds) return "a Transient can overlap the next slot";
            int longest = 0;
            foreach (int s in TradeWindowTierSeconds) { if (s < 0) return "a Trade Window is negative"; longest = Math.Max(longest, s); }
            if (TradeWindowMaxSeconds < longest) return "the Trade Window cap is below a tier's window";
            if (OverdriveSalePermille < 1000 || OverdriveSalePermille % 1000 != 0) return "the Overdrive boost is not a whole multiple";
            if (TradeWindowSalePermille < 1000 || TradeWindowSalePermille % 1000 != 0) return "the Trade Window boost is not a whole multiple";
            if (GoldenFirstCatch < 2) return "the first Golden Derelict would come before the tutorial comet";
            if (GoldenEveryCatches < 2) return "Golden Derelicts would come every catch";
            if (OverdriveNotches < 1 || OverdriveNotchSeconds < 1 || OverdriveMaxCharges < 1 || OverdriveSeconds < 1) return "an Overdrive number is below 1";
            if (OverdriveFirstFillNotches < 0 || OverdriveFirstFillNotches > OverdriveNotches) return "the first fill is outside the gauge";
            if (TutorialCometTier < 1 || TutorialCometTier > 3) return "the tutorial comet tier is not 1 to 3";
            if (DriftCacheMax < 0 || DriftCachePermille < 0 || DriftCachePermille > 1000) return "the Drift Cache numbers are out of range";
            if (CatchFlightSeconds < 1) return "a catch flight takes no time";
            return null;
        }

        private static int Sum(int[] values)
        {
            int sum = 0;
            foreach (int v in values) sum += v;
            return sum;
        }

        private string VisitResearch(ResearchDef def, Dictionary<int, int> state)
        {
            int mark;
            if (state.TryGetValue(def.Id, out mark)) return mark == 1 ? "research " + def.Name + " is part of a prerequisite cycle" : null;
            state[def.Id] = 1;
            foreach (int p in def.Prereqs)
            {
                string cycle = VisitResearch(FindResearch(p), state);
                if (cycle != null) return cycle;
            }
            state[def.Id] = 2;
            return null;
        }

        /// <summary>upgrade_cost(level) = round_up(base * growth^(level-1)), in whole units.</summary>
        public static long GrowCeil(long baseValue, int growthPermille, int steps)
        {
            long c = baseValue;
            checked
            {
                for (int i = 0; i < steps; i++) c = (c * growthPermille + 999) / 1000;
            }
            return c;
        }

        /// <summary>
        /// Credits to build (level 1) or upgrade a facility to <paramref name="targetLevel"/>, before
        /// research: the base cost grown by the facility's own factor per level, and from
        /// UpgradeSteepFromLevel on by UpgradeSteepGrowthPermille as well, up to the level before
        /// UpgradeEaseFromLevel; from there by UpgradeEaseGrowthPermille instead (v0.31.0: levels 8-10
        /// cost 30-66% less). Past LadderFromLevel (the ladder, levels 11-25) the price at
        /// LadderFromLevel grows by LadderGrowthPermille per level.
        /// </summary>
        public long CostCredits(FacilityDef d, int targetLevel)
        {
            if (targetLevel > LadderFromLevel && targetLevel <= d.MaxLevel)
                return GrowCeil(CostCredits(d, LadderFromLevel), LadderGrowthPermille, targetLevel - LadderFromLevel);
            long cost = GrowCeil(d.BaseCostCredits, d.CostGrowthPermille, targetLevel - 1);
            if (targetLevel > UpgradeSteepFromLevel)
            {
                int hard = Math.Min(targetLevel, UpgradeEaseFromLevel - 1) - UpgradeSteepFromLevel;   // levels 6-7
                if (hard > 0) cost = GrowCeil(cost, UpgradeSteepGrowthPermille, hard);
                if (targetLevel >= UpgradeEaseFromLevel)                                              // levels 8-10
                    cost = GrowCeil(cost, UpgradeEaseGrowthPermille, targetLevel - (UpgradeEaseFromLevel - 1));
            }
            return cost;
        }

        // The v0.29 facility price past its gentle levels (rules version 14): x5000 per level from level 6.
        private const int V029SteepFromLevel = 5;
        private const int V029SteepGrowthPermille = 5000;

        /// <summary>
        /// The v0.29 price in whole credits of upgrading a facility to <paramref name="level"/>,
        /// before research: the base cost grown by the facility's own factor per level, then x5000
        /// per level past 5. The Refit card's "now cheaper" line compares against it (v0.31.0).
        /// </summary>
        public static long PreLadderCostCredits(FacilityDef d, int level)
        {
            long cost = GrowCeil(d.BaseCostCredits, d.CostGrowthPermille, Math.Max(0, level - 1));
            if (level > V029SteepFromLevel) cost = GrowCeil(cost, V029SteepGrowthPermille, level - V029SteepFromLevel);
            return cost;
        }

        /// <summary>
        /// True when <paramref name="level"/> is a facility breakpoint on the ladder past
        /// LadderFromLevel (15, 20 and 25 by default; v0.31.0): there output grows by
        /// LadderBreakpointPermille instead of LadderLevelPermille.
        /// </summary>
        public bool IsLadderBreakpoint(int level)
        {
            if (level <= LadderFromLevel || FacilityBreakpoints == null) return false;
            foreach (int b in FacilityBreakpoints) if (b == level) return true;
            return false;
        }

        /// <summary>
        /// Station alloy to build or upgrade a facility to <paramref name="targetLevel"/>: none below
        /// its AlloyFromLevel, then x1.6 a level; past LadderFromLevel the alloy at LadderFromLevel
        /// grows by LadderAlloyGrowthPermille a level (the Gas Harvester, whose alloy starts at level
        /// 1, by HarvesterLadderAlloyGrowthPermille), so every level fits a level 2 station with
        /// Deep Storage (v0.31.0).
        /// </summary>
        public long CostAlloy(FacilityDef d, int targetLevel)
        {
            if (targetLevel < d.AlloyFromLevel) return 0;
            if (targetLevel > LadderFromLevel && LadderFromLevel >= d.AlloyFromLevel)
            {
                int growth = d.Type == FacilityType.Harvester ? HarvesterLadderAlloyGrowthPermille : LadderAlloyGrowthPermille;
                return GrowCeil(CostAlloy(d, LadderFromLevel), growth, targetLevel - LadderFromLevel);
            }
            return GrowCeil(d.BaseAlloyCost, 1600, targetLevel - d.AlloyFromLevel);
        }

        /// <summary>
        /// Construction time in milliseconds for <paramref name="targetLevel"/>, before research
        /// (v0.31.0, quick levels): up to LadderFromLevel x1.4 a level from BuildSeconds, any one level
        /// capped at EarlyBuildCapSeconds; past it a level that is not a breakpoint builds in
        /// LadderQuickBuildSeconds, and a ladder breakpoint (15, 20, 25) grows from the uncapped time
        /// at LadderFromLevel by LadderBuildGrowthPermille a level, capped at
        /// LadderBreakpointBuildCapSeconds. A cap or the quick time of 0 is off.
        /// </summary>
        public long BuildMs(FacilityDef d, int targetLevel)
        {
            long seconds;
            if (targetLevel > LadderFromLevel)
            {
                if (LadderQuickBuildSeconds > 0 && !IsLadderBreakpoint(targetLevel)) return LadderQuickBuildSeconds * 1000L;
                seconds = GrowCeil(BuildSecondsCurve(d, LadderFromLevel), LadderBuildGrowthPermille, targetLevel - LadderFromLevel);
                if (LadderBreakpointBuildCapSeconds > 0) seconds = Math.Min(seconds, LadderBreakpointBuildCapSeconds);
                return seconds * 1000;
            }
            seconds = BuildSecondsCurve(d, targetLevel);
            if (EarlyBuildCapSeconds > 0) seconds = Math.Min(seconds, EarlyBuildCapSeconds);
            return seconds * 1000;
        }

        /// <summary>
        /// The build time of the v0.29 rules in milliseconds (no cap, no quick levels): what a level
        /// up to LadderFromLevel took before v0.31.0. Game.BuildMs uses it while a Refit is due.
        /// </summary>
        public long BuildMsBeforeLadder(FacilityDef d, int targetLevel) { return BuildSecondsCurve(d, targetLevel) * 1000; }

        private static long BuildSecondsCurve(FacilityDef d, int targetLevel) { return GrowCeil(d.BuildSeconds, 1400, targetLevel - 1); }

        /// <summary>
        /// base_output(level) = base_rate * [1 + growth * (level - 1)], times BreakpointPermille for
        /// every facility breakpoint reached (v0.29.0; never for a Depot).
        /// </summary>
        /// <remarks>
        /// v0.31.0: past LadderFromLevel (types with breakpoints) the output at LadderFromLevel grows
        /// by LadderLevelPermille a level and by LadderBreakpointPermille at a ladder breakpoint (x1.1
        /// a level, x1.5 at 15, 20 and 25: x2.196 a tier), each step rounded down.
        /// </remarks>
        public long Output(FacilityDef d, int level)
        {
            if (level <= 0) return 0;
            if (!HasBreakpoints(d.Type)) return checked(d.BaseRate * (1000 + (long)d.OutputGrowthPermille * (level - 1)) / 1000);
            if (level > LadderFromLevel)
            {
                long o = Output(d, LadderFromLevel);
                for (int l = LadderFromLevel + 1; l <= level; l++)
                    o = checked(o * (IsLadderBreakpoint(l) ? LadderBreakpointPermille : LadderLevelPermille) / 1000);
                return o;
            }
            return ApplyBreakpoints(Grown(d.BaseRate, d.OutputGrowthPermille, level, FacilityBreakpoints), FacilityBreakpoints, level);
        }

        /// <summary>
        /// base * [1 + growth * (level - 1)], with only GrowthAfterFirstBreakpointPermille of the
        /// growth for the levels past the first breakpoint. Up to that breakpoint (and with none) it
        /// is exactly the plain formula.
        /// </summary>
        private long Grown(long baseValue, int growthPermille, int level, int[] breakpoints)
        {
            int first = FirstBreakpoint(breakpoints);
            if (first <= 0 || level <= first) return checked(baseValue * (1000 + (long)growthPermille * (level - 1)) / 1000);
            long micro = checked(1_000_000L + (long)growthPermille * 1000 * (first - 1) + (long)growthPermille * GrowthAfterFirstBreakpointPermille * (level - first));
            return checked(baseValue * micro / 1_000_000L);
        }

        /// <summary>The lowest positive breakpoint level, or 0 when there is none.</summary>
        public static int FirstBreakpoint(int[] breakpoints)
        {
            int first = 0;
            if (breakpoints != null)
                foreach (int b in breakpoints) if (b > 0 && (first == 0 || b < first)) first = b;
            return first;
        }

        /// <summary>True for the facility types that have breakpoints: every producer, not the Depot.</summary>
        public static bool HasBreakpoints(FacilityType type)
        {
            switch (type)
            {
                case FacilityType.Generator:
                case FacilityType.Extractor:
                case FacilityType.Refinery:
                case FacilityType.Laboratory:
                case FacilityType.Harvester:
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>How many of <paramref name="breakpoints"/> are at or below <paramref name="level"/>.</summary>
        public static int BreakpointsReached(int[] breakpoints, int level)
        {
            if (breakpoints == null) return 0;
            int n = 0;
            foreach (int b in breakpoints) if (b > 0 && b <= level) n++;
            return n;
        }

        /// <summary>An amount times BreakpointPermille for every breakpoint reached at a level.</summary>
        public long ApplyBreakpoints(long amount, int[] breakpoints, int level)
        {
            int n = BreakpointsReached(breakpoints, level);
            checked
            {
                for (int i = 0; i < n; i++) amount = amount * BreakpointPermille / 1000;
            }
            return amount;
        }

        /// <summary>
        /// A facility's power draw at a level: PowerUse x (1 + 0.25 per level above 1) up to
        /// LadderFromLevel; past it (v0.31.0) the draw grows like the output, by PowerLevelPermille a
        /// level and PowerBreakpointPermille at a ladder breakpoint, so a producer's tiers need a
        /// Generator's. A Generator draws none.
        /// </summary>
        public long Power(FacilityDef d, int level)
        {
            if (level <= 0) return 0;
            if (level > LadderFromLevel)
            {
                long p = Power(d, LadderFromLevel);
                for (int l = LadderFromLevel + 1; l <= level; l++)
                    p = checked(p * (IsLadderBreakpoint(l) ? PowerBreakpointPermille : PowerLevelPermille) / 1000);
                return p;
            }
            return checked(d.PowerUse * (1000 + 250L * (level - 1)) / 1000);
        }

        /// <summary>Cargo per round trip in whole units, times BreakpointPermille for every hauler breakpoint reached (v0.29.0).</summary>
        public long HaulerCapacity(int level)
        {
            return ApplyBreakpoints(Grown(HaulerBaseCapacity, HaulerCapacityGrowthPermille, level, HaulerBreakpoints), HaulerBreakpoints, level);
        }

        public long HaulerUpgradeCredits(int targetLevel) { return GrowCeil(HaulerUpgradeBaseCost, 1700, targetLevel - 2); }

        public long HaulerUpgradeAlloy(int targetLevel) { return targetLevel < 3 ? 0 : GrowCeil(8, 1600, targetLevel - 3); }

        public long OutpostCostCredits(int existingColonies) { return OutpostBaseCost << existingColonies; }

        public long OutpostCostAlloy(int existingColonies) { return existingColonies < 2 ? 0 : OutpostAlloyFromThird << (existingColonies - 2); }

        public long HaulerBuyCredits(int ownedHaulers) { return HaulerBuyBaseCost << (ownedHaulers - 1); }

        public long HaulerBuyAlloy(int ownedHaulers) { return ownedHaulers < 2 ? 0 : HaulerBuyAlloyPerExtra << (ownedHaulers - 2); }

        /// <summary>Credits for the next scout when <paramref name="ownedScouts"/> are owned; 0 when none can be bought.</summary>
        /// <remarks>
        /// The limit itself can be raised by research, so it is checked by Game.MaxScouts, not here.
        /// Past the end of the price table each further scout costs twice the one before.
        /// </remarks>
        public long ScoutBuyCredits(int ownedScouts) { return PriceFromTable(ScoutPriceCredits, ownedScouts); }

        public long ScoutBuyAlloy(int ownedScouts) { return PriceFromTable(ScoutPriceAlloy, ownedScouts); }

        private static long PriceFromTable(long[] table, int owned)
        {
            if (owned < 1 || table.Length == 0) return 0;
            if (owned < table.Length) return table[owned];
            return checked(table[table.Length - 1] << Math.Min(30, owned - table.Length + 1));
        }

        /// <summary>Credits for a jump when <paramref name="systems"/> star systems are open.</summary>
        /// <remarks>
        /// The doubling stops after 30 steps (over a trillion credits), so the price of a gate jump
        /// in internal units never overflows however many systems an endless universe has open.
        /// </remarks>
        /// <summary>
        /// Credits for the next jump when <paramref name="systems"/> systems are open or opening.
        /// Grows quadratically (1200, 2400, 3600, 6000, 8400, ... about 34K at ten systems and 280K
        /// at thirty) so an endless chain of sectors stays affordable as income grows. It used to
        /// double with every system, which put the fourth sector out of reach.
        /// </summary>
        public long JumpCostCredits(int systems)
        {
            long n = Math.Max(1, systems);
            return JumpBaseCredits * (1 + (n - 1) * (n + 2) / 4);
        }

        public long JumpCostAlloy(int systems) { return JumpAlloyPerSystem * systems; }

        /// <summary>Credits to upgrade the command station to <paramref name="targetLevel"/> (2 or more).</summary>
        /// <remarks>v0.31.0: past StationLadderFromLevel the price at that level grows by StationLadderGrowthPermille a level.</remarks>
        public long StationUpgradeCredits(int targetLevel)
        {
            if (targetLevel > StationLadderFromLevel)
                return GrowCeil(StationUpgradeCredits(StationLadderFromLevel), StationLadderGrowthPermille, targetLevel - StationLadderFromLevel);
            long cost = GrowCeil(StationBaseCredits, StationCreditGrowthPermille, Math.Max(0, targetLevel - 2));
            if (targetLevel > StationSteepFromLevel) cost = GrowCeil(cost, StationSteepGrowthPermille, targetLevel - StationSteepFromLevel);
            return cost;
        }

        /// <summary>Station alloy to upgrade the command station to <paramref name="targetLevel"/> (2 or more).</summary>
        public long StationUpgradeAlloy(int targetLevel) { return GrowCeil(StationBaseAlloy, StationAlloyGrowthPermille, Math.Max(0, targetLevel - 2)); }

        /// <summary>Upgrade time in milliseconds to <paramref name="targetLevel"/>, before research.</summary>
        /// <remarks>v0.31.0: past StationLadderFromLevel the time at that level grows by StationLadderTimeGrowthPermille a level.</remarks>
        public long StationUpgradeMs(int targetLevel)
        {
            if (targetLevel > StationLadderFromLevel)
                return GrowCeil(StationUpgradeSeconds(StationLadderFromLevel), StationLadderTimeGrowthPermille, targetLevel - StationLadderFromLevel) * 1000;
            return StationUpgradeSeconds(targetLevel) * 1000;
        }

        private long StationUpgradeSeconds(int targetLevel) { return GrowCeil(StationBaseSeconds, StationTimeGrowthPermille, Math.Max(0, targetLevel - 2)); }

        /// <summary>Credits for megaproject stage <paramref name="stage"/> (1 for the first) of any project.</summary>
        public long MegaStageCredits(int stage) { return GrowCeil(MegaBaseCredits, MegaCreditGrowthPermille, Math.Max(0, stage - 1)); }

        /// <summary>Station alloy for megaproject stage <paramref name="stage"/> (1 for the first).</summary>
        public long MegaStageAlloy(int stage) { return GrowCeil(MegaBaseAlloy, MegaAlloyGrowthPermille, Math.Max(0, stage - 1)); }

        /// <summary>Research data for megaproject stage <paramref name="stage"/> (1 for the first).</summary>
        public long MegaStageData(int stage) { return GrowCeil(MegaBaseData, MegaDataGrowthPermille, Math.Max(0, stage - 1)); }

        /// <summary>Construction time in milliseconds of megaproject stage <paramref name="stage"/> (1 for the first).</summary>
        public long MegaStageMs(int stage) { return GrowCeil(MegaBaseSeconds, MegaTimeGrowthPermille, Math.Max(0, stage - 1)) * 1000; }

        public MegaprojectDef FindMegaproject(int id)
        {
            for (int i = 0; i < Megaprojects.Count; i++) if (Megaprojects[i].Id == id) return Megaprojects[i];
            return null;
        }
    }
}
