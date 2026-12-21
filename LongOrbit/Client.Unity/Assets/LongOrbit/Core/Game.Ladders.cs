using System;

namespace LongOrbit.Core
{
    /// <summary>
    /// Climb past 10 (v0.31.0): the station's sale steps and eras, the ladder breakpoints already
    /// celebrated, the facility and hauler ladders as the HUD draws them, the power warning, Climb
    /// all, the reward ramp and scaled rewards, the commission board count, deep-space trade and the
    /// multiplier budget's live rows.
    ///
    /// Until the v0.31.0 rules are switched on (GameConfig.RulesVersion = LadderRulesVersion) every
    /// rule here keeps the v0.30.0 behaviour: sales and sink prices stay x1, nothing is pending,
    /// Climb all has nothing to buy and rewards pay their table values. The state reads (eras,
    /// ladder marks, the ramp, the deepest sector) are already the real ones.
    /// </summary>
    public sealed partial class Game
    {
        // ------------------------------------------------------------------ the station's sale and eras

        /// <summary>Ore and alloy sale at a station level, in permille: 1000, then 2000 to 2800, then 4000 at the top.</summary>
        public int StationSalePermille(int stationLevel) { return 1000; }

        /// <summary>The sale price factor now, in permille: the station's sale times Expansions times deep-space trade; 1000 while RefitDue.</summary>
        public long SalePermilleNow(int stationLevel) { return 1000; }

        /// <summary>Megaproject and terraform stage credits, in permille: SinkPricePermille from SinkScaleFromStation, else 1000.</summary>
        public int SinkPricePermille() { return 1000; }

        /// <summary>The era of a station level: 1 plus the number of StationEraLevels at or below it (1 to 4 by default).</summary>
        public static int StationEra(GameConfig c, int stationLevel)
        {
            int era = 1;
            if (c != null && c.StationEraLevels != null)
                foreach (int level in c.StationEraLevels) if (level > 0 && level <= stationLevel) era++;
            return era;
        }

        /// <summary>The era of the station now.</summary>
        public int StationEra() { return StationEra(Config, StationLevel()); }

        /// <summary>The era whose moment is still to be shown (the station's era when it is above GameState.EraShown), else 0.</summary>
        public int EraPending() { return 0; }

        /// <summary>
        /// Records that an era's moment was shown (presentation): GameState.EraShown never goes down.
        /// A change bumps the revision, so the next autosave keeps it.
        /// </summary>
        public void MarkEraShown(int era)
        {
            if (era <= State.EraShown) return;
            State.EraShown = era;
            State.Revision++;
        }

        /// <summary>The next station level whose sale differs from the one now, or 0 when none is ahead.</summary>
        public int NextStationSaleLevel() { return 0; }

        // ------------------------------------------------------------------ ladder breakpoints seen

        /// <summary>
        /// The GameState.LadderSeenMask bit of a ladder breakpoint name: type index (Generator 0,
        /// Extractor 1, Refinery 2, Gas Harvester 3) times 3 plus the step (15: 0, 20: 1, 25: 2), and
        /// bit 12 for a hauler's level 12 (FacilityType.None). -1 for anything else.
        /// </summary>
        private static int LadderSeenBit(FacilityType type, int level)
        {
            if (type == FacilityType.None) return level == 12 ? 12 : -1;
            int index;
            switch (type)
            {
                case FacilityType.Generator: index = 0; break;
                case FacilityType.Extractor: index = 1; break;
                case FacilityType.Refinery: index = 2; break;
                case FacilityType.Harvester: index = 3; break;
                default: return -1;
            }
            int step = level == 15 ? 0 : level == 20 ? 1 : level == 25 ? 2 : -1;
            return step < 0 ? -1 : index * 3 + step;
        }

        /// <summary>True when this breakpoint name (a facility type at 15, 20 or 25, or the hauler's level 12 with FacilityType.None) was already celebrated in this save.</summary>
        public bool LadderSeen(FacilityType type, int level)
        {
            int bit = LadderSeenBit(type, level);
            return bit >= 0 && (State.LadderSeenMask & (1 << bit)) != 0;
        }

        /// <summary>Records that a breakpoint name was celebrated (presentation). A change bumps the revision; anything without a bit is ignored.</summary>
        public void MarkLadderSeen(FacilityType type, int level)
        {
            int bit = LadderSeenBit(type, level);
            if (bit < 0 || (State.LadderSeenMask & (1 << bit)) != 0) return;
            State.LadderSeenMask |= 1 << bit;
            State.Revision++;
        }

        // ------------------------------------------------------------------ ladders as the HUD draws them

        /// <summary>A facility's or hauler's ladder: where it stands, what is paid ahead and the next breakpoint.</summary>
        public struct Ladder
        {
            /// <summary>The level finished.</summary>
            public int Level;
            /// <summary>The highest level paid for: Level plus the one being built and those queued.</summary>
            public int Paid;
            public int MaxLevel;
            /// <summary>The first breakpoint above Paid; 0 when none is left.</summary>
            public int NextBreakpoint;
            /// <summary>Breakpoints at or below Level, and how many there are up to MaxLevel.</summary>
            public int BreakpointsReached, BreakpointsTotal;
            /// <summary>Output gain in whole percent from Paid to NextBreakpoint.</summary>
            public int SegmentGainPercent;
            /// <summary>The next breakpoint's name; null when none is left.</summary>
            public string NextName;
        }

        /// <summary>A facility's ladder; a default Ladder when there is no facility there.</summary>
        public Ladder FacilityLadder(int colonyId, int slot)
        {
            var c = FindColony(colonyId);
            var f = c != null ? FindFacility(c, slot) : null;
            FacilityDef def;
            if (f == null || !Config.Facilities.TryGetValue(f.Type, out def)) return new Ladder();
            int paid = FacilityLevelPaid(f);
            int next = NextFacilityBreakpoint(f.Type, paid);
            var ladder = new Ladder { Level = f.Level, Paid = paid, MaxLevel = def.MaxLevel, NextBreakpoint = next };
            if (GameConfig.HasBreakpoints(f.Type))
            {
                ladder.BreakpointsReached = CountUpTo(Config.FacilityBreakpoints, f.Level, def.MaxLevel);
                ladder.BreakpointsTotal = CountUpTo(Config.FacilityBreakpoints, def.MaxLevel, def.MaxLevel);
            }
            if (next > 0) ladder.NextName = Strings.BreakpointName(f.Type, next);
            return ladder;
        }

        /// <summary>A hauler's ladder; a default Ladder for a ship that is not a hauler.</summary>
        public Ladder HaulerLadder(int shipId)
        {
            var ship = FindShip(shipId);
            if (ship == null || ship.Role != ShipRole.Hauler) return new Ladder();
            int max = Config.HaulerMaxLevel;
            int next = NextHaulerBreakpoint(ship.Level);
            var ladder = new Ladder
            {
                Level = ship.Level, Paid = ship.Level, MaxLevel = max, NextBreakpoint = next,
                BreakpointsReached = CountUpTo(Config.HaulerBreakpoints, ship.Level, max),
                BreakpointsTotal = CountUpTo(Config.HaulerBreakpoints, max, max),
            };
            if (next > 0) ladder.NextName = Strings.HaulerBreakpointName(next);
            return ladder;
        }

        /// <summary>How many positive breakpoints are at or below <paramref name="level"/>, counting none above <paramref name="maxLevel"/>.</summary>
        private static int CountUpTo(int[] breakpoints, int level, int maxLevel)
        {
            if (breakpoints == null) return 0;
            int n = 0;
            foreach (int b in breakpoints) if (b > 0 && b <= level && b <= maxLevel) n++;
            return n;
        }

        // ------------------------------------------------------------------ power past 10

        /// <summary>
        /// The colony's power throttle in permille (1000: enough power) with this facility at
        /// <paramref name="targetLevel"/> and every other at its paid level. Changes nothing.
        /// </summary>
        public int PowerAfterPermille(int colonyId, int slot, int targetLevel)
        {
            var cp = Plan != null ? Plan.FindColony(colonyId) : null;
            return cp != null ? cp.PowerPermille : 1000;
        }

        /// <summary>True when the colony is short of power now or will be once the levels already paid for are built.</summary>
        public bool PowerShortAfterPaid(int colonyId) { return false; }

        // ------------------------------------------------------------------ Climb all

        /// <summary>What Climb all would buy now: tiers (Next segments), credits and alloy in whole units.</summary>
        public struct ClimbQuote
        {
            public int Tiers;
            public long Credits;
            public long Alloy;
        }

        /// <summary>Prices Climb all: every affordable Next segment of the empire, cheapest first. Changes nothing.</summary>
        public ClimbQuote QuoteClimbAll() { return new ClimbQuote(); }

        /// <summary>Buys every affordable Next segment, cheapest first (one command). NothingToDo when there is none.</summary>
        public Err ClimbAll(long nowMs) { return Err.NothingToDo; }

        // ------------------------------------------------------------------ rewards that grow with income

        /// <summary>
        /// How much of a scaled reward applies at <paramref name="atMs"/>, in permille of the game's
        /// age: 0 up to RewardRampStartHours, rising evenly to 1000 at RewardRampFullHours.
        /// </summary>
        public int RewardRampPermille(long atMs)
        {
            long age = atMs - State.CreatedMs - Config.RewardRampStartHours * 3_600_000L;
            if (age <= 0) return 0;
            long span = (Config.RewardRampFullHours - Config.RewardRampStartHours) * 3_600_000L;
            if (span <= 0) return 1000;
            return (int)Math.Min(1000L, age / span >= 1 ? 1000L : age * 1000 / span);
        }

        /// <summary>The income per hour scaled rewards are measured against, in whole credits (relief never counts).</summary>
        public long RewardBasisPerHour() { return 0; }

        /// <summary>A milestone's credit reward in whole credits: the value fixed at the first command after its unlock, else what a command now would fix.</summary>
        public long MilestoneRewardCredits(int id)
        {
            var def = Milestones.Find(id);
            return def != null ? def.RewardCredits : 0;
        }

        /// <summary>Minutes of income a milestone's reward is worth now; 0 when it pays its table value.</summary>
        public int MilestoneRewardMinutes(int id) { return 0; }

        /// <summary>Commissions ready to claim, 0 to CommissionBoardSize (progress carries into the next one).</summary>
        public int CommissionsReady() { return InCommissions && ContractReady() ? 1 : 0; }

        /// <summary>The most a lifetime statistic holds (long.MaxValue / 4): two of them still add without overflow.</summary>
        internal const long StatCap = long.MaxValue / 4;

        /// <summary>
        /// Adds to a lifetime statistic, saturating at StatCap (and -StatCap) instead of throwing, so a
        /// maximal save never stops a settlement. (The catch sums of v0.30.0 use SatSum, saturating at
        /// long.MaxValue.)
        /// </summary>
        internal static long SatAdd(long a, long b)
        {
            if (b > 0 && a > StatCap - b) return StatCap;
            if (b < 0 && a < -StatCap - b) return -StatCap;
            long sum = a + b;
            return sum > StatCap ? StatCap : sum < -StatCap ? -StatCap : sum;
        }

        // ------------------------------------------------------------------ deep-space trade

        /// <summary>The furthest sector with an open system, 0-based (the home sector is 0).</summary>
        public int DeepestSector()
        {
            int sector = 0;
            foreach (var s in State.Systems) sector = Math.Max(sector, s.Index / GalaxyGenerator.SectorSize);
            return sector;
        }

        /// <summary>Deep-space trade now, in permille: SectorDepthPermille per sector past the free ones; 1000 while RefitDue.</summary>
        public long SectorDepthPermilleNow() { return 1000; }

        // ------------------------------------------------------------------ the multiplier budget

        /// <summary>A Rate row of the multiplier budget (MultiplierBudget.cs) read from the state now, in permille; 1000 for the others.</summary>
        public int MultiplierNowPermille(MultiplierSource s) { return 1000; }
    }
}
