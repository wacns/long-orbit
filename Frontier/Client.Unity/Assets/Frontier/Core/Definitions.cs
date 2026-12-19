using System;
using System.Collections.Generic;

namespace Frontier.Core
{
    public enum Res { Credits = 0, Ore = 1, Alloy = 2, Data = 3 }

    public enum BodyType { Unknown = 0, Rocky = 1, Desert = 2, Frozen = 3, Ocean = 4, Volcanic = 5, GasGiant = 6 }

    public enum FacilityType { None = 0, Generator = 1, Extractor = 2, Refinery = 3, Laboratory = 4, Depot = 5 }

    public enum Focus { None = 0, Mining = 1, Industry = 2, Science = 3 }

    public enum ShipRole { Scout = 1, Hauler = 2 }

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
    }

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
        public string Name;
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
        public string Name;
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
        public string Title;
        public string Goal;
        public long RewardCredits;
        public long RewardData;
        /// <summary>True for the endless, generated goals that follow the last authored contract.</summary>
        public bool IsCommission;
        /// <summary>Returns current progress and the target, both in display units.</summary>
        public Func<Game, long[]> Progress;
    }

    /// <summary>
    /// All balance numbers and content for one rules version. Values are prototype tuning, not
    /// production balance (spec section 2). Nothing here depends on UnityEngine.
    /// </summary>
    public sealed class GameConfig
    {
        public int RulesVersion = 2;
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
        public long ColonyOreCapPerTier = 600;
        public long ColonyAlloyCapPerTier = 300;
        public long DepotOrePerLevel = 1500;
        public long DepotAlloyPerLevel = 600;

        public int SurveySecondsHome = 20;
        public int SurveySecondsFar = 60;
        public long SurveyDataHome = 15;
        public long SurveyDataFar = 40;

        public long OutpostBaseCost = 150;
        public long OutpostAlloyFromThird = 30;

        public long[] TierCostCredits = { 0, 0, 500, 1500 };
        public long[] TierCostAlloy = { 0, 0, 20, 80 };
        public int[] TierSlots = { 0, 3, 4, 5 };
        public int MaxTier = 3;

        public long FocusChangeCost = 100;
        // A colony focus raises one kind of work and lowers the other two (spec section 7: a
        // specialisation is a choice with a cost, not a free bonus).
        public int FocusBonusPermille = 300;
        public int FocusPenaltyPermille = 150;

        // Commissions: endless goals after the authored contracts. Each kind's target and reward
        // grow by these factors every time that kind comes round again.
        public int CommissionGrowthPermille = 1350;
        public int CommissionRewardGrowthPermille = 1300;
        public int CommissionMaxSteps = 60;

        public long HaulerBaseCapacity = 60;
        public int HaulerCapacityGrowthPermille = 300;
        public int HaulerMaxLevel = 8;
        public long HaulerUpgradeBaseCost = 200;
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

        public int MaxScouts = 3;
        /// <summary>Price of the next scout, indexed by the number already owned.</summary>
        public long[] ScoutPriceCredits = { 0, 800, 2400 };
        public long[] ScoutPriceAlloy = { 0, 0, 40 };

        /// <summary>Ceiling for any single research bonus group (spec: no unlimited stacking).</summary>
        public int BonusCeilingPermille = 3000;

        public readonly Dictionary<FacilityType, FacilityDef> Facilities = new Dictionary<FacilityType, FacilityDef>();
        public readonly List<ResearchDef> Research = new List<ResearchDef>();
        public readonly List<ContractDef> Contracts = new List<ContractDef>();

        public const int ResearchJumpDrive = 6;

        public static GameConfig CreateDefault()
        {
            var c = new GameConfig();

            c.AddFacility(new FacilityDef
            {
                Type = FacilityType.Generator, Name = "Generator", Blurb = "Powers every other facility. Stronger under a bright sun.",
                BaseCostCredits = 60, CostGrowthPermille = 1500, BaseAlloyCost = 6, AlloyFromLevel = 3, BuildSeconds = 5,
                PowerUse = 0, BaseRate = 10_000, OutputGrowthPermille = 500, MaxLevel = 10,
            });
            c.AddFacility(new FacilityDef
            {
                Type = FacilityType.Extractor, Name = "Extractor", Blurb = "Digs ore out of the crust. Richer worlds yield more.",
                BaseCostCredits = 90, CostGrowthPermille = 1550, BaseAlloyCost = 8, AlloyFromLevel = 3, BuildSeconds = 8,
                PowerUse = 4_000, BaseRate = 1_000, OutputGrowthPermille = 350, MaxLevel = 10,
            });
            c.AddFacility(new FacilityDef
            {
                Type = FacilityType.Refinery, Name = "Refinery", Blurb = "Smelts 2 ore into 1 alloy.",
                BaseCostCredits = 280, CostGrowthPermille = 1600, BaseAlloyCost = 10, AlloyFromLevel = 3, BuildSeconds = 15,
                PowerUse = 6_000, BaseRate = 800, OutputGrowthPermille = 350, MaxLevel = 10,
            });
            c.AddFacility(new FacilityDef
            {
                Type = FacilityType.Laboratory, Name = "Laboratory", Blurb = "Turns power into research data.",
                BaseCostCredits = 220, CostGrowthPermille = 1600, BaseAlloyCost = 10, AlloyFromLevel = 3, BuildSeconds = 15,
                PowerUse = 5_000, BaseRate = 100_000, OutputGrowthPermille = 400, MaxLevel = 10,
            });
            c.AddFacility(new FacilityDef
            {
                Type = FacilityType.Depot, Name = "Depot", Blurb = "Adds storage so production keeps running between pickups.",
                BaseCostCredits = 120, CostGrowthPermille = 1500, BaseAlloyCost = 6, AlloyFromLevel = 3, BuildSeconds = 8,
                PowerUse = 0, BaseRate = 0, OutputGrowthPermille = 0, MaxLevel = 10,
            });

            c.Research.Add(new ResearchDef { Id = 1, Name = "Efficient Drills", Blurb = "+25% ore extraction on every world.", CostData = 20, Seconds = 45, Prereqs = new int[0], Effect = EffectKind.ExtractPermille, Value = 250 });
            c.Research.Add(new ResearchDef { Id = 2, Name = "Cargo Pods", Blurb = "+50% hauler capacity on every route.", CostData = 25, Seconds = 60, Prereqs = new int[0], Effect = EffectKind.HaulPermille, Value = 500 });
            c.Research.Add(new ResearchDef { Id = 3, Name = "Fusion Cells", Blurb = "+30% generator output.", CostData = 30, Seconds = 60, Prereqs = new int[0], Effect = EffectKind.PowerPermille, Value = 300 });
            c.Research.Add(new ResearchDef { Id = 4, Name = "Smelting Arrays", Blurb = "+30% refinery throughput.", CostData = 45, CostAlloy = 10, Seconds = 120, Prereqs = new[] { 1 }, Effect = EffectKind.RefinePermille, Value = 300 });
            c.Research.Add(new ResearchDef { Id = 5, Name = "Deep Storage", Blurb = "Doubles storage at colonies and the station.", CostData = 40, Seconds = 90, Prereqs = new[] { 2 }, Effect = EffectKind.StoragePermille, Value = 1000 });
            c.Research.Add(new ResearchDef { Id = ResearchJumpDrive, Name = "Jump Drive", Blurb = "Lets your scouts jump to neighbouring star systems.", CostData = 90, CostAlloy = 30, Seconds = 240, Prereqs = new[] { 2, 3 }, Effect = EffectKind.JumpDrive, Value = 0 });
            c.Research.Add(new ResearchDef { Id = 7, Name = "Autonomous Operations", Blurb = "Colonies keep producing for 24 hours while you are away (was 12).", CostData = 80, CostAlloy = 20, Seconds = 300, Prereqs = new[] { 5 }, Effect = EffectKind.AccrualHours, Value = 24 });
            c.Research.Add(new ResearchDef { Id = 8, Name = "Data Lattice", Blurb = "+40% laboratory output.", CostData = 60, Seconds = 120, Prereqs = new[] { 3 }, Effect = EffectKind.LabPermille, Value = 400 });

            int i = 0;
            c.Contracts.Add(new ContractDef { Index = i++, Title = "First Light", Goal = "Send your scout to survey an unknown world.", RewardCredits = 100, Progress = g => new[] { g.State.Stats.Surveys, 1L } });
            c.Contracts.Add(new ContractDef { Index = i++, Title = "Foothold", Goal = "Establish an outpost on a surveyed world.", RewardCredits = 150, Progress = g => new[] { (long)g.State.Colonies.Count, 1L } });
            c.Contracts.Add(new ContractDef { Index = i++, Title = "Power Up", Goal = "Build a Generator and an Extractor at your outpost.", RewardCredits = 150, Progress = g => new[] { g.CountBuiltKinds(FacilityType.Generator, FacilityType.Extractor), 2L } });
            c.Contracts.Add(new ContractDef { Index = i++, Title = "Supply Line", Goal = "Assign your hauler to a route and deliver 100 ore to the station.", RewardCredits = 250, RewardData = 10, Progress = g => new[] { g.State.Stats.OreDelivered / Units.Ore, 100L } });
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
            return c;
        }

        private void AddFacility(FacilityDef d) { Facilities[d.Type] = d; }

        public ResearchDef FindResearch(int id)
        {
            for (int i = 0; i < Research.Count; i++) if (Research[i].Id == id) return Research[i];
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

        public long CostCredits(FacilityDef d, int targetLevel) { return GrowCeil(d.BaseCostCredits, d.CostGrowthPermille, targetLevel - 1); }

        public long CostAlloy(FacilityDef d, int targetLevel)
        {
            if (targetLevel < d.AlloyFromLevel) return 0;
            return GrowCeil(d.BaseAlloyCost, 1600, targetLevel - d.AlloyFromLevel);
        }

        public long BuildMs(FacilityDef d, int targetLevel) { return GrowCeil(d.BuildSeconds, 1400, targetLevel - 1) * 1000; }

        /// <summary>base_output(level) = base_rate * [1 + growth * (level - 1)].</summary>
        public long Output(FacilityDef d, int level)
        {
            if (level <= 0) return 0;
            return checked(d.BaseRate * (1000 + (long)d.OutputGrowthPermille * (level - 1)) / 1000);
        }

        public long Power(FacilityDef d, int level)
        {
            if (level <= 0) return 0;
            return checked(d.PowerUse * (1000 + 250L * (level - 1)) / 1000);
        }

        public long HaulerCapacity(int level) { return HaulerBaseCapacity * (1000 + (long)HaulerCapacityGrowthPermille * (level - 1)) / 1000; }

        public long HaulerUpgradeCredits(int targetLevel) { return GrowCeil(HaulerUpgradeBaseCost, 1700, targetLevel - 2); }

        public long HaulerUpgradeAlloy(int targetLevel) { return targetLevel < 3 ? 0 : GrowCeil(8, 1600, targetLevel - 3); }

        public long OutpostCostCredits(int existingColonies) { return OutpostBaseCost << existingColonies; }

        public long OutpostCostAlloy(int existingColonies) { return existingColonies < 2 ? 0 : OutpostAlloyFromThird << (existingColonies - 2); }

        public long HaulerBuyCredits(int ownedHaulers) { return HaulerBuyBaseCost << (ownedHaulers - 1); }

        public long HaulerBuyAlloy(int ownedHaulers) { return ownedHaulers < 2 ? 0 : HaulerBuyAlloyPerExtra << (ownedHaulers - 2); }

        /// <summary>Credits for the next scout when <paramref name="ownedScouts"/> are owned; 0 when none can be bought.</summary>
        public long ScoutBuyCredits(int ownedScouts) { return ownedScouts >= 1 && ownedScouts < MaxScouts && ownedScouts < ScoutPriceCredits.Length ? ScoutPriceCredits[ownedScouts] : 0; }

        public long ScoutBuyAlloy(int ownedScouts) { return ownedScouts >= 1 && ownedScouts < MaxScouts && ownedScouts < ScoutPriceAlloy.Length ? ScoutPriceAlloy[ownedScouts] : 0; }

        /// <summary>Credits for a jump when <paramref name="systems"/> star systems are open.</summary>
        public long JumpCostCredits(int systems) { return JumpBaseCredits << Math.Max(0, systems - 1); }

        public long JumpCostAlloy(int systems) { return JumpAlloyPerSystem * systems; }
    }
}
