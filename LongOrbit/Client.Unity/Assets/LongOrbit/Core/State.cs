using System;
using System.Collections.Generic;

namespace LongOrbit.Core
{
    // Persistent state. Plain serializable classes with public fields only, so both Unity's
    // JsonUtility and System.Text.Json can round-trip them. No dictionaries, no properties.

    [Serializable]
    public class Inventory
    {
        public long Ore;
        public long Alloy;

        public long Get(Res r) { return r == Res.Ore ? Ore : Alloy; }
        public void Add(Res r, long v) { if (r == Res.Ore) Ore = checked(Ore + v); else Alloy = checked(Alloy + v); }
    }

    [Serializable]
    public class BodyState
    {
        public int Id;
        public bool Surveyed;
        // Revealed, economically relevant traits. Persisted at survey time together with the
        // generation version so a later generator change cannot alter a discovered world.
        public int GenVersion;
        public BodyType Type;
        public bool Colonizable;
        public int OreRichness;   // permille
        public int Solar;         // permille
        public int RefineBonus;   // permille
        public int LabBonus;      // permille
        public int PowerUpkeep;   // permille
        public int Slots;
    }

    [Serializable]
    public class SystemState
    {
        public int Index;
        public int GenVersion;
        public List<BodyState> Bodies = new List<BodyState>();
    }

    [Serializable]
    public class Facility
    {
        public int Slot;
        public FacilityType Type;
        public int Level;          // 0 while the first construction is still running
        public long UpgradeEndMs;  // 0 when no build/upgrade is in progress
        /// <summary>
        /// Levels already paid for that follow the one being built (v0.29.0, Game.Buy.cs): each
        /// starts the moment the one before it finishes. 0 in older saves. The level being built is
        /// still Level + 1 and still ends at UpgradeEndMs.
        /// </summary>
        public int QueuedLevels;
    }

    [Serializable]
    public class Colony
    {
        public int Id;
        public int BodyId;
        public int Tier = 1;
        public Focus Focus;
        public Inventory Inv = new Inventory();
        public List<Facility> Facilities = new List<Facility>();
    }

    [Serializable]
    public class Ship
    {
        public int Id;
        public ShipRole Role;
        public int Level = 1;
    }

    [Serializable]
    public class Route
    {
        public int Id;
        public int ShipId;
        public int FromLoc;   // 0 = home station, otherwise a colony id
        public int ToLoc;
        public Res Resource;
        public long StartedMs;
    }

    [Serializable]
    public class Mission
    {
        public int Id;
        public int ShipId;
        /// <summary>The body being surveyed; -1 for a jump.</summary>
        public int TargetBodyId;
        public long StartMs;
        public long EndMs;
        public MissionState State;
        /// <summary>Survey (the default, and every mission in a v0.1.x save) or Jump.</summary>
        public MissionKind Kind;
        /// <summary>For a jump: the star system being opened. Unused for a survey.</summary>
        public int TargetSystem;
    }

    [Serializable]
    public class ResearchState
    {
        public int Id;
        public ResearchStatus Status;
        public long EndMs;
    }

    /// <summary>
    /// One megaproject's progress (v0.16.0). An entry exists once its first stage was started.
    /// </summary>
    [Serializable]
    public class MegaprojectState
    {
        public int Id;
        /// <summary>Stages finished, 0 to the project's stage count.</summary>
        public int Stages;
        /// <summary>When the stage under way finishes; 0 when none is being built.</summary>
        public long EndMs;
    }

    /// <summary>
    /// One world's terraforming (v0.21.0, Terraforming.cs). An entry exists once its first stage
    /// was started; a world with no entry is untouched, as every world in an older save is.
    /// </summary>
    [Serializable]
    public class TerraformState
    {
        /// <summary>The world being terraformed (not the colony: the project belongs to the planet).</summary>
        public int BodyId;
        /// <summary>Stages finished, 0 to TerraformCatalog.StageCount.</summary>
        public int Stages;
        /// <summary>When the stage under way started; 0 when none is.</summary>
        public long StartMs;
        /// <summary>When the stage under way finishes; 0 when none is.</summary>
        public long EndMs;
    }

    /// <summary>
    /// A stage waiting in the build queue (v0.24.0, BuildQueue.cs): the next stage of a megaproject
    /// or of a world's terraforming, paid in full when it was queued. It starts by itself the moment
    /// the stage ahead of it in its line finishes. Which stage it builds is not stored: it is the
    /// next one of its project or world when it starts, and the price was worked out for exactly that.
    /// </summary>
    [Serializable]
    public class QueuedBuild
    {
        /// <summary>From GameState.NextId, so a Cancel names this item even if the one ahead of it started meanwhile.</summary>
        public int Id;
        public BuildKind Kind;
        /// <summary>The megaproject id, or the colony whose world is terraformed.</summary>
        public int Target;
        /// <summary>What was paid (whole credits, alloy and research data); a cancel gives exactly this back.</summary>
        public long Credits;
        public long Alloy;
        public long Data;
    }

    /// <summary>
    /// An anomaly a research vessel has been sent to (v0.19.0). Anomalies themselves come from the
    /// universe seed (AnomalyGenerator) and show once a scout has surveyed the world they are near;
    /// an entry exists from the moment an analysis starts. What the generator said is copied here,
    /// so a later generator can never change an anomaly the player has worked on.
    /// </summary>
    [Serializable]
    public class AnomalyState
    {
        /// <summary>The generated id: star system * AnomalyGenerator.IdStride + 1 + its index there.</summary>
        public int Id;
        public int GenVersion;
        public AnomalyKind Kind;
        /// <summary>The world the anomaly is near.</summary>
        public int BodyId;
        /// <summary>Its lump rewards in permille of the sector's base (900 to 1100).</summary>
        public int Roll;
        public AnomalyStatus Status;
        /// <summary>The research vessel that analysed it.</summary>
        public int ShipId;
        public long StartMs;
        /// <summary>When the analysis finishes (or finished).</summary>
        public long EndMs;
        /// <summary>The result chosen; None until then.</summary>
        public AnomalyOutcome Outcome;
        /// <summary>For saved coordinates: true once a jump has used them.</summary>
        public bool CoordinatesUsed;
    }

    [Serializable]
    public class Stats
    {
        public long OreExtracted;
        public long AlloyProduced;
        public long OreDelivered;
        public long AlloyDelivered;
        public long CreditsIncome;
        public long DataProduced;
        public long Surveys;
        public long FarSurveys;
        public long Jumps;

        // Added in v0.13.0 for the empire overview and milestones. Saves written before then start
        // these at 0; the milestone checks also read what the state itself shows (facility levels,
        // finished research, ContractIndex), so earlier progress still counts.
        /// <summary>Facilities whose first construction finished (level 0 to 1).</summary>
        public long FacilitiesBuilt;
        /// <summary>Facility upgrades that finished (level 2 and above).</summary>
        public long UpgradesCompleted;
        /// <summary>Highest level any facility has reached.</summary>
        public long HighestFacilityLevel;
        public long ResearchCompleted;
        public long ColoniesFounded;
        /// <summary>Contracts claimed, commissions included.</summary>
        public long ContractsCompleted;
        public long CommissionsCompleted;
        /// <summary>Credits paid out by contract, commission and milestone rewards (internal units). Sales are CreditsIncome.</summary>
        public long CreditsRewarded;

        // Added in v0.19.0. Older saves start at 0; loading counts the anomalies they already show.
        /// <summary>Anomalies revealed by scout surveys.</summary>
        public long AnomaliesFound;
        /// <summary>Anomaly analyses that finished.</summary>
        public long AnomaliesAnalysed;

        // Added in v0.20.0 for the weekly events (Events.cs). Older saves start at 0.
        /// <summary>
        /// Research data a finished research project or anomaly analysis cost (internal units),
        /// counted when it finishes. Scientific Breakthrough weeks score it with laboratory output.
        /// </summary>
        public long BreakthroughData;
        /// <summary>
        /// Credits paid for colonies, facilities, colony tiers, ships, station levels, megaproject
        /// stages, terraforming stages (v0.21.0) and jumps (internal units). Colony Development weeks score it.
        /// </summary>
        public long CreditsInvested;
        /// <summary>Weekly events in which at least the first tier was reached.</summary>
        public long EventsEntered;
        /// <summary>Weekly event tiers reached in total.</summary>
        public long EventTiers;
        /// <summary>Commendations: one for each weekly event whose third tier reward was received.</summary>
        public long Commendations;

        // Added in v0.21.0 for terraforming. Older saves start at 0.
        /// <summary>Terraforming stages finished, on every world.</summary>
        public long TerraformStages;
        /// <summary>Worlds whose terraforming is complete.</summary>
        public long WorldsTerraformed;

        // Added in v0.30.0 for Transients and Overdrive (Game.Transients.cs, Game.Verbs.cs). Older saves start at 0.
        /// <summary>Transients caught, live ones and Drift Caches caught from the chip alike.</summary>
        public long TransientsCaught;
        public long CometsCaught;
        public long PulsarsCaught;
        public long ConvoysCaught;
        public long DerelictsCaught;
        public long GoldenDerelicts;
        /// <summary>Drift Caches caught one at a time from the catch chip.</summary>
        public long CachesCaught;
        /// <summary>Drift Caches opened together with Open.</summary>
        public long DriftCachesOpened;
        public long OverdrivesFired;
        /// <summary>Credits paid by catches and caches (internal units), also counted in CreditsRewarded.</summary>
        public long CreditsCaught;
        /// <summary>The extra sales from Overdrive and Trade Windows (internal units), also counted in CreditsIncome.</summary>
        public long CreditsBoostExtra;
    }

    /// <summary>
    /// One player's weekly event (v0.20.0, Events.cs). Two of these live in the state: the event
    /// running now and the one before it while its rewards can still be claimed. Everything the
    /// event needs is copied in when it starts (kind, goals, rewards), so a later rules change can
    /// never alter an event in flight. Week 0 means the slot is empty.
    /// </summary>
    [Serializable]
    public class WeeklyEventState
    {
        /// <summary>The UTC week (WeeklyEvents.WeekOf) plus one; 0 for an empty slot.</summary>
        public int WeekPlus1;
        public WeeklyEventKind Kind;
        /// <summary>Scoring rules the event was set up with (WeeklyEvents.ScoringVersion).</summary>
        public int Version;
        /// <summary>When it started for this player (the week's start, or later when the player joined mid-week).</summary>
        public long StartMs;
        /// <summary>When it ends: the next Monday 00:00 UTC.</summary>
        public long EndMs;
        /// <summary>The scored counter (WeeklyEvents.Score) when it started.</summary>
        public long Base;
        /// <summary>Progress when it ended (internal units of the counter); 0 while it runs.</summary>
        public long Final;
        public bool Ended;
        /// <summary>Goal of tier 1, 2 and 3 in internal units of the counter.</summary>
        public long Goal1, Goal2, Goal3;
        /// <summary>Rewards of tier 1, 2 and 3 in whole credits, alloy and research data.</summary>
        public long Credits1, Credits2, Credits3;
        public long Alloy1, Alloy2, Alloy3;
        public long Data1, Data2, Data3;
        /// <summary>Tiers reached (bit 0 = tier 1) and tiers whose reward was received.</summary>
        public int Reached;
        public int Claimed;
    }

    [Serializable]
    public class GameState
    {
        public int SaveVersion = 1;
        public int RulesVersion = 1;
        public long UniverseSeed;
        /// <summary>Galaxy sector generation version. 0 (saves from v0.1.x) means version 1.</summary>
        public int GalaxyVersion;

        /// <summary>
        /// Commissions (the endless goals after the last contract) measure progress from a snapshot
        /// taken when each one starts. CommissionFor holds ContractIndex + 1 for the commission the
        /// snapshot belongs to; 0 (the default in older saves) means no snapshot yet.
        /// </summary>
        public int CommissionFor;
        public long CommissionBase;
        public long CreatedMs;

        /// <summary>Economy checkpoint. Only ever moves forward, in whole ticks.</summary>
        public long LastSettledMs;
        /// <summary>Production ticks still allowed in the current absence.</summary>
        public long AccrualBudgetTicks;
        public long Revision;
        public int NextId = 1;

        public long Credits;
        public long ResearchData;
        public Inventory Station = new Inventory();
        /// <summary>
        /// Command station level, 1 to GameConfig.StationMaxLevel. 0 (saves from before v0.8.0)
        /// means level 1; read it through Game.StationLevel().
        /// </summary>
        public int StationLevel;
        /// <summary>When the station upgrade under way finishes; 0 when none is running.</summary>
        public long StationUpgradeEndMs;
        /// <summary>False: every delivery of ore to the station is kept ("keep everything").</summary>
        public bool AutoSellOre = true;
        /// <summary>False: every delivery of alloy to the station is kept ("keep everything").</summary>
        public bool AutoSellAlloy;
        /// <summary>
        /// While auto-sell is on, deliveries are kept until the station holds this much (whole
        /// units) and sold beyond it (v0.16.0). 0, the value in older saves, sells everything, as
        /// auto-sell always did. Read it through Game.SellReserve.
        /// </summary>
        public long OreReserve;
        public long AlloyReserve;

        public int ContractIndex;
        public Stats Stats = new Stats();

        public List<SystemState> Systems = new List<SystemState>();
        public List<Colony> Colonies = new List<Colony>();
        public List<Ship> Ships = new List<Ship>();
        public List<Route> Routes = new List<Route>();
        public List<Mission> Missions = new List<Mission>();
        public List<ResearchState> Research = new List<ResearchState>();

        /// <summary>
        /// Milestone ids reached (v0.13.0), kept sorted ascending so the state does not depend on
        /// the order they were reached in. Empty in older saves; see Milestones.cs.
        /// </summary>
        public List<int> MilestonesUnlocked = new List<int>();
        /// <summary>Milestone ids whose reward was claimed, sorted ascending. Always a subset of MilestonesUnlocked.</summary>
        public List<int> MilestonesClaimed = new List<int>();

        /// <summary>
        /// Megaproject progress (v0.16.0), sorted by id; a project appears once its first stage is
        /// started. Empty in older saves. At most one entry has a stage under way.
        /// </summary>
        public List<MegaprojectState> Megaprojects = new List<MegaprojectState>();

        /// <summary>
        /// Anomalies analysed or being analysed (v0.19.0), sorted by id. Empty in older saves;
        /// anomalies only found are not stored (they follow from the seed and the surveys).
        /// </summary>
        public List<AnomalyState> Anomalies = new List<AnomalyState>();

        /// <summary>
        /// The weekly event running now (v0.20.0). Older saves have an empty slot and join the
        /// event of the week they were last settled in when they load.
        /// </summary>
        public WeeklyEventState EventNow = new WeeklyEventState();
        /// <summary>Last week's event while its rewards wait to be claimed (a 7-day grace); otherwise empty.</summary>
        public WeeklyEventState EventLast = new WeeklyEventState();

        /// <summary>
        /// Terraforming (v0.21.0), sorted by body id; a world appears once its first stage was
        /// started. Empty in older saves. At most one entry has a stage under way.
        /// </summary>
        public List<TerraformState> Terraforms = new List<TerraformState>();

        /// <summary>
        /// Stages queued behind the megaproject stage and the terraforming stage under way (v0.24.0),
        /// in the player's order. Megaprojects and terraforming are separate lines: an item waits only
        /// for the stage ahead of it of its own kind. Empty in older saves.
        /// </summary>
        public List<QueuedBuild> BuildQueue = new List<QueuedBuild>();

        /// <summary>
        /// Story and briefing rules this state was set up with (v0.26.0, Story.cs). Deliberately no
        /// initializer: JsonUtility keeps an initializer's value for a key the file does not have, so
        /// one would make an older save look new. 0 means an older save; loading it records what it
        /// has already done (Game.LoadStory). Game.NewGame sets 1.
        /// </summary>
        public int StoryVersion;
        /// <summary>Story beats already shown (Story ids, append-only), sorted ascending, no duplicates.</summary>
        public List<int> StoryShown = new List<int>();
        /// <summary>Briefing notes already read or no longer needed: bit (1 &lt;&lt; note id).</summary>
        public int TipsSeen;

        /// <summary>
        /// True from the start of a game begun on the v0.29.0 rules until any hauler is given a
        /// route: the starting hauler waits for the player to launch it (Game.Opening.cs). False
        /// in older saves (SaveMigration sets it so), which never wait and never get an Autopilot.
        /// </summary>
        public bool LaunchPending;
        /// <summary>When the Autopilot launches the waiting hauler (epoch ms); 0 when nothing is pending.</summary>
        public long AutopilotAtMs;
        /// <summary>
        /// True in a save brought up from version 1 that had built something, until the player has
        /// seen the one note on the v0.29.0 levels (breakpoints at 5 and 10; levels 2 to 4 give less).
        /// Deliberately no initializer, like StoryVersion. Set only by SaveMigration; a new game never has it.
        /// </summary>
        public bool RulesNoteDue;

        // v0.30.0 (save version 3): Overdrive, Transients and Drift Caches. 0 or empty in older saves.
        // No initializers except Catch and DriftCaches: the empty values are correct for an older save
        // (the precedent is EventNow), and Game.LoadVerbs replaces a null with an empty one.
        /// <summary>When Overdrive unlocked (the first breakpoint); 0 while locked.</summary>
        public long OverdriveFromMs;
        /// <summary>Productive ticks charged, 0 to OverdriveMaxCharges * 600.</summary>
        public long OverdriveCharge;
        /// <summary>When the running Overdrive ends (tick grid); 0 when none runs.</summary>
        public long OverdriveEndMs;
        /// <summary>When the running Trade Window ends (tick grid); 0 when none runs.</summary>
        public long TradeEndMs;
        /// <summary>When Transients unlocked (two haulers); 0 while locked. Anchors the schedule.</summary>
        public long TransientsFromMs;
        /// <summary>Slots whose fate is settled (caught, banked or lost): the next slot to decide.</summary>
        public long TransientsDecided;
        /// <summary>The last caught slot + 1; 0 for none.</summary>
        public long TransientCaughtPlus1;
        /// <summary>Drift Caches banked, oldest first, at most DriftCacheMax.</summary>
        public List<DriftCacheState> DriftCaches = new List<DriftCacheState>();
        /// <summary>When the last catch was made; 0 for never. Decides the welcome catch.</summary>
        public long LastCatchMs;
        /// <summary>Catches until the next Golden Derelict; 1 means the next live Transient is golden. 0 while locked.</summary>
        public int CatchesToGolden;
        /// <summary>The catch in flight (ReturnMs 0: none).</summary>
        public TransientCatchState Catch = new TransientCatchState();

        // v0.31.0 (save version 4): climb past 10. Empty or 0 in older saves until they load.
        /// <summary>
        /// The commission board: terms of the current commission and the next ones, each fixed by the
        /// command that opened it (never inside a settlement). Empty in older saves until loaded.
        /// </summary>
        public List<CommissionTerms> CommissionBoard = new List<CommissionTerms>();
        /// <summary>The highest rate per hour measured for each commission kind (Alloy, Ore, Credits, Data), display units: the target floor is a share of it.</summary>
        public long[] CommissionKindRate = new long[4];
        /// <summary>Milestone credit rewards fixed at the first command after their unlock, until claimed.</summary>
        public List<MilestoneTerm> MilestoneTerms = new List<MilestoneTerm>();
        /// <summary>
        /// The highest station era whose moment was shown (1 to 4). Deliberately no initializer, like
        /// StoryVersion: JsonUtility keeps an initializer's value for a key the file does not have.
        /// 0 in an older save until SaveMigration sets it; Game.NewGame sets 1.
        /// </summary>
        public int EraShown;
        /// <summary>Expansions finished.</summary>
        public int ExpansionsDone;
        /// <summary>When the Expansion under way finishes (epoch ms); 0 when none is.</summary>
        public long ExpansionEndMs;
        /// <summary>
        /// One bit per ladder breakpoint name already celebrated in this save (presentation): bit
        /// type * 3 + step for the Generator (0), Extractor (1), Refinery (2) and Gas Harvester (3) at
        /// levels 15, 20 and 25 (steps 0-2), then bit 12 for the hauler's level 12 (Game.LadderSeen).
        /// </summary>
        public int LadderSeenMask;
    }

    /// <summary>One commission's terms on the board (v0.31.0), fixed when the command that opened it ran.</summary>
    [Serializable]
    public sealed class CommissionTerms
    {
        /// <summary>The ContractIndex of the commission these terms belong to.</summary>
        public int Index;
        /// <summary>The target in display units of its kind.</summary>
        public long Target;
        /// <summary>The reward in whole credits.</summary>
        public long Reward;
        /// <summary>The reward in whole research data.</summary>
        public long Data;
    }

    /// <summary>A milestone's credit reward fixed at the first command after its unlock (v0.31.0).</summary>
    [Serializable]
    public sealed class MilestoneTerm
    {
        public int Id;
        /// <summary>Whole credits.</summary>
        public long Credits;
        /// <summary>
        /// The reward ramp (permille) it was fixed at, so the HUD can say how many minutes of income it
        /// really is; 0 when unknown (the HUD then shows no minutes).
        /// </summary>
        public int RampPermille;
    }

    /// <summary>
    /// A ladder breakpoint reached (v0.31.0), for the HUD's banner: a facility at level 15 or above
    /// (from the rules), or a hauler reaching level 12 (built by the HUD: ColonyId -1, Slot = the
    /// ship id, Type None, Level 12). Presentation only, never saved.
    /// </summary>
    [Serializable]
    public sealed class BreakpointNotice
    {
        public int ColonyId;
        public int Slot;
        public FacilityType Type;
        public int Level;
    }

    /// <summary>
    /// A catch on its way home (v0.30.0, Game.Transients.cs): what it will pay, fixed at the catch,
    /// and when the hauler docks with it. ReturnMs 0 means nothing is in flight.
    /// </summary>
    [Serializable]
    public class TransientCatchState
    {
        public long Slot;
        public TransientKind Kind;
        public int Tier;
        public int ShipId;
        /// <summary>Internal units, fixed at the catch.</summary>
        public long Credits, Data, Alloy;
        public int TradeSeconds;
        public bool Welcome;
        public bool FromCache;
        /// <summary>When the hauler docks with it (on the tick grid); 0 when nothing is in flight.</summary>
        public long ReturnMs;
    }

    /// <summary>A missed Transient banked as a Drift Cache (v0.30.0): part of its slot's reward waits here.</summary>
    [Serializable]
    public class DriftCacheState
    {
        public long Slot;
        public TransientKind Kind;
        public int Tier;
    }

    /// <summary>
    /// What kind of job finished, for each line of SettleReport.Completed (v0.30.0): the HUD picks
    /// one sound per report from it. Display only, never saved.
    /// </summary>
    public enum CompletionKind { Facility, Hauler, Research, Station, Tier, Megaproject, Jump, Other }

    /// <summary>What a settlement produced, for the return summary screen.</summary>
    public sealed class SettleReport
    {
        public long ElapsedMs;
        public long ProductionTicks;
        public long IdleTicks;
        public bool CapReached;
        public long OreExtracted;
        public long AlloyProduced;
        public long OreDelivered;
        public long AlloyDelivered;
        public long CreditsEarned;
        public long DataProduced;
        public List<string> Completed = new List<string>();
        /// <summary>Ids of the milestones announced in Completed ("Milestone reached: ..."), in the order announced.</summary>
        public List<int> Milestones = new List<int>();
        /// <summary>
        /// The lines in Completed that announce a facility reaching a breakpoint (v0.29.0), in order:
        /// the HUD plays the reward sound and a flare for them.
        /// </summary>
        public List<string> Breakpoints = new List<string>();
        /// <summary>
        /// The kind of each line in Completed (v0.30.0), same order; filled through <see cref="Add"/>.
        /// Display only: the HUD routes the report's one sound by it.
        /// </summary>
        public List<CompletionKind> CompletedKinds = new List<CompletionKind>();
        /// <summary>
        /// Facility breakpoints at level 15 or above reached since the last report (v0.31.0), in
        /// order: the HUD's ladder banner owns their lines in Completed and Breakpoints.
        /// </summary>
        public List<BreakpointNotice> LadderBreakpoints = new List<BreakpointNotice>();
        /// <summary>
        /// Quick ladder levels finished (v0.31.0: past level 10 and not a breakpoint, so 2 s each):
        /// counted, not given a line in Completed each. The HUD toasts the count once per report and
        /// plays the level sound for it. One entry per level (ColonyId, Slot, Type and the Level reached).
        /// </summary>
        public List<BreakpointNotice> QuickLevelSites = new List<BreakpointNotice>();

        /// <summary>How many quick ladder levels finished (QuickLevelSites).</summary>
        public int QuickLevels { get { return QuickLevelSites.Count; } }

        /// <summary>The kind of line i of Completed; Other when out of range (or never recorded).</summary>
        public CompletionKind KindAt(int i)
        {
            return i >= 0 && i < CompletedKinds.Count ? CompletedKinds[i] : CompletionKind.Other;
        }

        /// <summary>Adds a finished-job line and its kind, keeping Completed and CompletedKinds in step.</summary>
        public void Add(string line, CompletionKind kind)
        {
            Completed.Add(line);
            CompletedKinds.Add(kind);
        }
    }
}
