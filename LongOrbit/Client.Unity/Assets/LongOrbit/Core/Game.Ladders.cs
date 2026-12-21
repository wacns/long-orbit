using System;
using System.Collections.Generic;

namespace LongOrbit.Core
{
    /// <summary>
    /// Climb past 10 (v0.31.0, rules version 16): the station's sale steps and eras, the ladder
    /// breakpoints already celebrated, the facility and hauler ladders as the HUD draws them, the
    /// power warning, Climb all, the reward ramp, the commission board and milestone rewards fixed
    /// at unlock, deep-space trade and the multiplier budget's live rows.
    ///
    /// Determinism. Every rule here is a pure function of the state and the config, read when the
    /// plan is rebuilt (prices, gas) or inside a command (Climb all, commission and milestone terms).
    /// Nothing is priced inside a settlement, so offline settlement split into pieces equals one
    /// piece. While a Refit is due (Game.Refit.cs) the sale, the sink prices and deep-space trade
    /// read their v0.29 values, so an older save's absence is settled at the old prices.
    /// </summary>
    public sealed partial class Game
    {
        // ------------------------------------------------------------------ the station's sale and eras

        /// <summary>
        /// Ore and alloy sale at a station level, in permille: 1000 below the first of
        /// StationSaleBreakpoints, StationSalePermille there (x2 at 10) plus StationSaleStepPermille
        /// a level after it (x2.2 to x2.8 at 11-14), and StationSaleTopPermille at the last one (x4
        /// at 15). No breakpoints: 1000 everywhere.
        /// </summary>
        public int StationSalePermille(int stationLevel)
        {
            var bps = Config.StationSaleBreakpoints;
            if (bps == null || bps.Length == 0) return 1000;
            int first = 0, last = 0;
            foreach (int b in bps)
            {
                if (b <= 0) continue;
                if (first == 0 || b < first) first = b;
                if (b > last) last = b;
            }
            int level = Math.Max(1, stationLevel);
            if (first == 0 || level < first) return 1000;
            if (last > first && level >= last) return Config.StationSaleTopPermille;
            if (last == first) return Config.StationSalePermille;
            return Config.StationSalePermille + Config.StationSaleStepPermille * (level - first);
        }

        /// <summary>
        /// The sale price factor now, in permille: the station's sale times Expansions times
        /// deep-space trade (multiplied before dividing); 1000 while a Refit is due.
        /// </summary>
        public long SalePermilleNow(int stationLevel)
        {
            if (RefitDue) return 1000;
            return checked((long)StationSalePermille(stationLevel) * ExpansionPermilleNow() * SectorDepthPermilleNow() / 1_000_000);
        }

        /// <summary>
        /// Megaproject and terraform stage credits, in permille: SinkPricePermille (x3) from station
        /// level SinkScaleFromStation (10), where sales double; else 1000 (also while a Refit is due).
        /// </summary>
        public int SinkPricePermille()
        {
            if (RefitDue || Config.SinkScaleFromStation <= 0 || StationLevel() < Config.SinkScaleFromStation) return 1000;
            return Math.Max(1000, Config.SinkPricePermille);
        }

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

        /// <summary>
        /// The era whose moment is still to be shown: the station's era when it is above
        /// GameState.EraShown (the first era never needs one), else 0. With two eras pending only the
        /// highest is shown.
        /// </summary>
        public int EraPending()
        {
            int era = StationEra();
            return era > Math.Max(1, State.EraShown) ? era : 0;
        }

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
        public int NextStationSaleLevel()
        {
            int level = StationLevel();
            int now = StationSalePermille(level);
            for (int l = level + 1; l <= Config.StationMaxLevel; l++)
                if (StationSalePermille(l) != now) return l;
            return 0;
        }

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

        /// <summary>Ladder breakpoints (facility levels 15, 20 and 25) finished since the last report; flushed by Settle.</summary>
        private readonly List<BreakpointNotice> _ladderNotices = new List<BreakpointNotice>();

        /// <summary>
        /// Called for every finished facility level (Game.Opening.cs): a ladder breakpoint (a level
        /// past LadderFromLevel that is a breakpoint, so 15, 20 or 25) is noted for the next report.
        /// </summary>
        private void NoteLadderBreakpoint(Colony c, Facility f)
        {
            if (f.Level <= Config.LadderFromLevel || !Config.IsLadderBreakpoint(f.Level) || !IsFacilityBreakpoint(f.Type, f.Level)) return;
            _ladderNotices.Add(new BreakpointNotice { ColonyId = c.Id, Slot = f.Slot, Type = f.Type, Level = f.Level });
        }

        /// <summary>End of every settlement: the ladder breakpoints noted since the last report, unless a command is settling first.</summary>
        private void ReportLadderBreakpoints(SettleReport report)
        {
            if (_quietSettle) return;
            report.LadderBreakpoints.AddRange(_ladderNotices);
            _ladderNotices.Clear();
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
            /// <summary>Output (a hauler: cargo) gain in whole percent from Paid to NextBreakpoint; 0 when none is left.</summary>
            public int SegmentGainPercent;
            /// <summary>The next breakpoint's name; null when none is left.</summary>
            public string NextName;
            /// <summary>The first breakpoint above Level that is already paid for (being built or queued); 0 when none is.</summary>
            public int BuildingBreakpoint;
            /// <summary>Its name; null when none is under way.</summary>
            public string BuildingName;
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
            if (next > 0)
            {
                ladder.NextName = Strings.BreakpointName(f.Type, next);
                ladder.SegmentGainPercent = FacilityGainPercent(f.Type, paid, next);
            }
            int building = NextFacilityBreakpoint(f.Type, f.Level);
            if (building > 0 && building <= paid)
            {
                ladder.BuildingBreakpoint = building;
                ladder.BuildingName = Strings.BreakpointName(f.Type, building);
            }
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
            if (next > 0)
            {
                ladder.NextName = Strings.HaulerBreakpointName(next);
                ladder.SegmentGainPercent = HaulerGainPercent(ship.Level, next);
            }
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
        /// <paramref name="targetLevel"/> and every other at its paid level (finished, being built
        /// and queued). The same integer steps as the plan (ColonyPower), so a level once finished
        /// gives exactly this. Changes nothing; 1000 for an unknown colony.
        /// </summary>
        public int PowerAfterPermille(int colonyId, int slot, int targetLevel)
        {
            var c = FindColony(colonyId);
            if (c == null) return 1000;
            long supply, demand;
            ColonyPower(c, slot, targetLevel, true, out supply, out demand);
            return ThrottlePermille(supply, demand);
        }

        /// <summary>True when the colony is short of power now or will be once the levels already paid for are built.</summary>
        public bool PowerShortAfterPaid(int colonyId)
        {
            var c = FindColony(colonyId);
            if (c == null) return false;
            var cp = Plan != null ? Plan.FindColony(colonyId) : null;
            if (cp != null && cp.PowerPermille < 1000) return true;
            long supply, demand;
            ColonyPower(c, -1, 0, true, out supply, out demand);
            return ThrottlePermille(supply, demand) < 1000;
        }

        /// <summary>
        /// A colony's power supply and demand (internal units), as the plan builds them: every
        /// Generator's output on this world and every facility's draw times the world's upkeep. With
        /// <paramref name="paid"/> each facility counts at its paid level, else at its finished one;
        /// the facility in <paramref name="slot"/> (-1: none) counts at <paramref name="slotLevel"/>,
        /// and one in <paramref name="planned"/> (slot to level; Climb all's plan) at its level there.
        /// </summary>
        private void ColonyPower(Colony c, int slot, int slotLevel, bool paid, out long supply, out long demand, Dictionary<int, int> planned = null)
        {
            supply = 0;
            demand = 0;
            var body = FindBody(c.BodyId);
            if (body == null) return;
            int generator = GeneratorPermille(body) * (1000 + WorldBonusPermille(c.BodyId, AnomalyOutcome.PowerBonus)) / 1000;
            int powerBonus = 1000 + Bonus(EffectKind.PowerPermille);
            checked
            {
                foreach (var f in c.Facilities)
                {
                    FacilityDef def;
                    if (!Config.Facilities.TryGetValue(f.Type, out def)) continue;
                    int plannedLevel;
                    int level = f.Slot == slot ? Math.Min(slotLevel, def.MaxLevel)
                              : planned != null && planned.TryGetValue(f.Slot, out plannedLevel) ? Math.Min(plannedLevel, def.MaxLevel)
                              : paid ? Math.Min(FacilityLevelPaid(f), def.MaxLevel) : f.Level;
                    if (level <= 0) continue;
                    if (f.Type == FacilityType.Generator) supply += Config.Output(def, level) * generator / 1000 * powerBonus / 1000;
                    demand += Config.Power(def, level) * body.PowerUpkeep / 1000;
                }
            }
        }

        /// <summary>One shared throttle: when power is short every machine slows by the same share.</summary>
        private static int ThrottlePermille(long supply, long demand)
        {
            return demand == 0 ? 1000 : (int)Math.Min(1000, checked(supply * 1000) / demand);
        }

        // ------------------------------------------------------------------ Climb all

        /// <summary>What Climb all would buy now: tiers (Next segments), credits and alloy in whole units.</summary>
        public struct ClimbQuote
        {
            public int Tiers;
            public long Credits;
            public long Alloy;
            /// <summary>The cheapest segment Climb all considers (credits and alloy, whole units), bought or not; 0 when there is none.</summary>
            public long CheapestCredits, CheapestAlloy;
        }

        /// <summary>One Next segment Climb all can buy: a facility's (ShipId -1) or a hauler's.</summary>
        private struct ClimbSegment
        {
            public int ColonyId, Slot, ShipId;
            public BuyQuote Quote;
        }

        /// <summary>
        /// True once the climb past 10 has begun: some Extractor, Refinery or Gas Harvester is paid to
        /// GameConfig.LadderFromLevel (10) or more. Before that the opening is untouched: no Climb all
        /// button, no Climb all goal, and the command has nothing to climb.
        /// </summary>
        public bool ClimbAllOpen()
        {
            int from = Config.LadderFromLevel;
            foreach (var c in State.Colonies)
                foreach (var f in c.Facilities)
                    if ((f.Type == FacilityType.Extractor || f.Type == FacilityType.Refinery || f.Type == FacilityType.Harvester) && FacilityLevelPaid(f) >= from)
                        return true;
            return false;
        }

        /// <summary>
        /// Every Next segment Climb all considers in its first pass, cheapest first (ties: colony id,
        /// slot, ship id): each finished Extractor, Refinery and Gas Harvester, each Generator in a
        /// colony short of power now or once its paid levels are built (PowerShortAfterPaid, read
        /// before anything is bought), and each hauler except the one waiting for its first launch
        /// (its card shows no upgrade until it flies). Laboratories and Depots are not income and are
        /// left out. Empty until ClimbAllOpen.
        /// </summary>
        private List<ClimbSegment> ClimbSegments()
        {
            var list = new List<ClimbSegment>();
            if (!ClimbAllOpen()) return list;
            var colonies = new List<Colony>(State.Colonies);
            colonies.Sort((a, b) => a.Id.CompareTo(b.Id));
            foreach (var c in colonies)
            {
                bool powerShort = PowerShortAfterPaid(c.Id);
                foreach (var f in c.Facilities)
                {
                    if (f.Level < 1) continue;
                    bool producer = f.Type == FacilityType.Extractor || f.Type == FacilityType.Refinery || f.Type == FacilityType.Harvester;
                    if (!producer && !(f.Type == FacilityType.Generator && powerShort)) continue;
                    var q = QuoteFacilityBuy(c.Id, f.Slot, BuyAmount.Next);
                    if (q.Levels > 0) list.Add(new ClimbSegment { ColonyId = c.Id, Slot = f.Slot, ShipId = -1, Quote = q });
                }
            }
            var waiting = LaunchableHauler();
            foreach (var s in State.Ships)
            {
                if (s.Role != ShipRole.Hauler || (waiting != null && s.Id == waiting.Id)) continue;
                var q = QuoteHaulerBuy(s.Id, BuyAmount.Next);
                if (q.Levels > 0) list.Add(new ClimbSegment { ColonyId = int.MaxValue, Slot = int.MaxValue, ShipId = s.Id, Quote = q });
            }
            list.Sort(CompareSegments);
            return list;
        }

        private static int CompareSegments(ClimbSegment a, ClimbSegment b)
        {
            int k = a.Quote.Credits.CompareTo(b.Quote.Credits);
            if (k != 0) return k;
            k = a.ColonyId.CompareTo(b.ColonyId);
            if (k != 0) return k;
            k = a.Slot.CompareTo(b.Slot);
            return k != 0 ? k : a.ShipId.CompareTo(b.ShipId);
        }

        /// <summary>
        /// What Climb all buys now, in order; changes nothing. Both QuoteClimbAll and ClimbAll use it,
        /// so the quote is exactly what the command buys. First pass: every segment of ClimbSegments,
        /// cheapest first, skipping one it could not pay by then. Second pass: a colony that those
        /// buys would leave short of power (their draw doubles at a ladder breakpoint) gets its
        /// cheapest Generator Next segment not already bought, when it can still be paid, so one press
        /// never slows a world without a Generator tier to match. <paramref name="considered"/> is how
        /// many segments the first pass looked at, and the cheapest of them is returned in the quote.
        /// </summary>
        private List<ClimbSegment> PlanClimb(out ClimbQuote quote, out int considered)
        {
            quote = new ClimbQuote();
            var plan = new List<ClimbSegment>();
            var segments = ClimbSegments();
            considered = segments.Count;
            if (segments.Count == 0) return plan;
            quote.CheapestCredits = segments[0].Quote.Credits;
            quote.CheapestAlloy = segments[0].Quote.Alloy;
            long credits = State.Credits, alloy = State.Station.Alloy;
            // colony id -> (slot -> planned paid level), for the power pass.
            var planned = new Dictionary<int, Dictionary<int, int>>();
            foreach (var seg in segments)
                TakeSegment(seg, plan, planned, ref credits, ref alloy, ref quote);

            var colonies = new List<Colony>(State.Colonies);
            colonies.Sort((a, b) => a.Id.CompareTo(b.Id));
            foreach (var c in colonies)
            {
                Dictionary<int, int> levels;
                if (!planned.TryGetValue(c.Id, out levels)) continue;   // nothing bought here: the first pass already judged it
                long supply, demand;
                ColonyPower(c, -1, 0, true, out supply, out demand, levels);
                if (ThrottlePermille(supply, demand) >= 1000) continue;
                ClimbSegment best = default(ClimbSegment);
                bool found = false;
                foreach (var f in c.Facilities)
                {
                    if (f.Level < 1 || f.Type != FacilityType.Generator || levels.ContainsKey(f.Slot)) continue;
                    var q = QuoteFacilityBuy(c.Id, f.Slot, BuyAmount.Next);
                    if (q.Levels <= 0) continue;
                    var seg = new ClimbSegment { ColonyId = c.Id, Slot = f.Slot, ShipId = -1, Quote = q };
                    if (!found || CompareSegments(seg, best) < 0) { best = seg; found = true; }
                }
                if (found) TakeSegment(best, plan, planned, ref credits, ref alloy, ref quote);
            }
            return plan;
        }

        /// <summary>Adds a segment to the plan when what is left pays for it; true when it was taken.</summary>
        private static bool TakeSegment(ClimbSegment seg, List<ClimbSegment> plan, Dictionary<int, Dictionary<int, int>> planned,
                                        ref long credits, ref long alloy, ref ClimbQuote quote)
        {
            long c = checked(seg.Quote.Credits * Units.Credits), a = checked(seg.Quote.Alloy * Units.Alloy);
            if (c > credits || a > alloy) return false;
            credits -= c;
            alloy -= a;
            plan.Add(seg);
            quote.Tiers++;
            quote.Credits = checked(quote.Credits + seg.Quote.Credits);
            quote.Alloy = checked(quote.Alloy + seg.Quote.Alloy);
            if (seg.ShipId < 0)
            {
                Dictionary<int, int> levels;
                if (!planned.TryGetValue(seg.ColonyId, out levels)) planned[seg.ColonyId] = levels = new Dictionary<int, int>();
                levels[seg.Slot] = seg.Quote.TargetLevel;
            }
            return true;
        }

        /// <summary>Prices Climb all: what it would buy now (PlanClimb) and the cheapest segment it considers. Changes nothing.</summary>
        public ClimbQuote QuoteClimbAll()
        {
            ClimbQuote quote;
            int considered;
            PlanClimb(out quote, out considered);
            return quote;
        }

        /// <summary>As <see cref="ClimbAll(long, out int)"/>, without the count.</summary>
        public Err ClimbAll(long nowMs)
        {
            int bought;
            return ClimbAll(nowMs, out bought);
        }

        /// <summary>
        /// Buys what PlanClimb plans, in order (one command): facility levels start or queue as a Next
        /// buy does, hauler levels apply at once. <paramref name="bought"/> is how many segments were
        /// paid for (measured after the command's own settlement, so it is what was bought). Ok when
        /// at least one was bought; NothingToDo with nothing left to climb (or the climb not open);
        /// else the funds error of the cheapest segment.
        /// </summary>
        public Err ClimbAll(long nowMs, out int bought)
        {
            bought = 0;
            Begin(nowMs);
            ClimbQuote quote;
            int considered;
            var plan = PlanClimb(out quote, out considered);
            if (considered == 0) return Err.NothingToDo;
            if (plan.Count == 0)
            {
                var funds = CheckFunds(quote.CheapestCredits, quote.CheapestAlloy, 0);
                return funds == Err.Ok ? Err.InsufficientCredits : funds;
            }
            foreach (var seg in plan)
            {
                if (seg.ShipId >= 0) PayHauler(FindShip(seg.ShipId), seg.Quote);
                else
                {
                    var f = FindFacility(FindColony(seg.ColonyId), seg.Slot);
                    PayFacility(f, Config.Facilities[f.Type], seg.Quote, nowMs);
                }
                bought++;
            }
            return Done();
        }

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

        /// <summary>
        /// The income per hour scaled rewards are measured against, in whole credits: the economy's
        /// sales and gas at full speed (MeasureRewardBasis: relief grants never count, and the credits
        /// balance is not part of the measurement).
        /// </summary>
        public long RewardBasisPerHour()
        {
            long income, alloy, ore, lab;
            MeasureRewardBasis(out income, out alloy, out ore, out lab);
            return income / Units.Credits;
        }

        /// <summary>
        /// A milestone's credit reward in whole credits: the value fixed at the first command after
        /// its unlock, else (for display) what a command now would fix; the table value when rewards
        /// do not scale for it.
        /// </summary>
        public long MilestoneRewardCredits(int id)
        {
            var def = Milestones.Find(id);
            if (def == null) return 0;
            var term = FindMilestoneTerm(id);
            if (term != null) return term.Credits;
            if (!Config.MilestoneRewardsScale || def.RewardMinutes <= 0) return def.RewardCredits;
            return ScaledMilestoneCredits(def, RewardBasisForDisplay(), RewardRampPermille(State.LastSettledMs));
        }

        /// <summary>Minutes of income a milestone's reward is designed to be worth at the full ramp; 0 when it pays its table value.</summary>
        public int MilestoneRewardMinutes(int id)
        {
            var def = Milestones.Find(id);
            if (def == null || !Config.MilestoneRewardsScale) return 0;
            return Math.Max(0, def.RewardMinutes);
        }

        /// <summary>
        /// Minutes of income a milestone's reward really is (v0.31.0 review): its minutes times the ramp
        /// it was fixed at (or, not yet fixed, the ramp a command now would use), rounded down; 0 when
        /// the table value is what pays (the scaled value is under it) or the ramp is unknown or 0. The
        /// HUD's "30 min of income" chip shows this, so it never overstates a reward while the ramp rises.
        /// </summary>
        public int MilestoneRewardMinutesNow(int id)
        {
            int minutes = MilestoneRewardMinutes(id);
            var def = Milestones.Find(id);
            if (minutes <= 0 || def == null) return 0;
            var term = FindMilestoneTerm(id);
            int ramp = term != null ? term.RampPermille : RewardRampPermille(State.LastSettledMs);
            if (ramp <= 0 || MilestoneRewardCredits(id) <= def.RewardCredits) return 0;
            return (int)((long)minutes * Math.Min(1000, ramp) / 1000);
        }

        /// <summary>The term fixed for a milestone, or null.</summary>
        private MilestoneTerm FindMilestoneTerm(int id)
        {
            if (State.MilestoneTerms == null) return null;
            foreach (var t in State.MilestoneTerms) if (t.Id == id) return t;
            return null;
        }

        /// <summary>
        /// A scaled milestone reward in whole credits: its minutes of the reward basis, times the
        /// ramp, made a nice number; never below the table reward or above the ceiling.
        /// </summary>
        private long ScaledMilestoneCredits(MilestoneDef def, long basisPerHour, int ramp)
        {
            long scaled = WeeklyEvents.RoundUpNice(MinutesOf(basisPerHour, def.RewardMinutes, ramp));
            return Math.Min(Math.Max(Config.MilestoneRewardCeilingCredits, def.RewardCredits), Math.Max(def.RewardCredits, scaled));
        }

        /// <summary>perHour x minutes / 60 x ramp / 1000, saturating (whole units).</summary>
        private static long MinutesOf(long perHour, int minutes, int ramp)
        {
            if (perHour <= 0 || minutes <= 0 || ramp <= 0) return 0;
            decimal v = (decimal)perHour * minutes / 60m;
            v = decimal.Truncate(v) * ramp / 1000m;
            return v >= long.MaxValue / 4 ? long.MaxValue / 4 : (long)decimal.Truncate(v);
        }

        /// <summary>
        /// Fixes the credit reward of every unlocked, unclaimed milestone that scales with income
        /// (RewardMinutes above 0) and has no term yet: called by Begin, so at the first command after
        /// the unlock, never inside a settlement. The basis is measured once however many are fixed.
        /// A change bumps the revision, so the next autosave keeps the terms.
        /// </summary>
        private void FreezeMilestoneTerms()
        {
            if (!Config.MilestoneRewardsScale || State.MilestonesUnlocked == null) return;
            if (State.MilestoneTerms == null) State.MilestoneTerms = new List<MilestoneTerm>();
            long basis = -1;
            int ramp = 0;
            bool added = false;
            foreach (int id in State.MilestonesUnlocked)
            {
                if (IsMilestoneClaimed(id) || FindMilestoneTerm(id) != null) continue;
                var def = Milestones.Find(id);
                if (def == null || def.RewardMinutes <= 0) continue;
                if (basis < 0)
                {
                    basis = RewardBasisPerHour();
                    ramp = RewardRampPermille(State.LastSettledMs);
                }
                State.MilestoneTerms.Add(new MilestoneTerm { Id = id, Credits = ScaledMilestoneCredits(def, basis, ramp), RampPermille = ramp });
                added = true;
            }
            if (!added) return;
            State.MilestoneTerms.Sort((a, b) => a.Id.CompareTo(b.Id));
            State.Revision++;
        }

        /// <summary>Removes a claimed milestone's term and returns its credits; -1 when it has none.</summary>
        private long TakeMilestoneTerm(int id)
        {
            var term = FindMilestoneTerm(id);
            if (term == null) return -1;
            State.MilestoneTerms.Remove(term);
            return term.Credits;
        }

        // ------------------------------------------------------------------ the commission board

        /// <summary>True when commissions use the board (CommissionTargetMinutes above 0); off: the table terms.</summary>
        private bool BoardOn { get { return Config.CommissionTargetMinutes > 0; } }

        private int BoardSize { get { return Math.Max(1, Config.CommissionBoardSize); } }

        /// <summary>
        /// Commissions ready to claim, 0 to CommissionBoardSize: the current one's progress over its
        /// target (progress carries into the next commission once the reward ramp is full).
        /// </summary>
        public int CommissionsReady()
        {
            if (!InCommissions) return 0;
            var c = CurrentContract();
            var p = c.Progress(this);
            if (p[1] <= 0 || p[0] < p[1]) return 0;
            if (!BoardOn) return 1;
            return (int)Math.Min(BoardSize, p[0] / p[1]);
        }

        /// <summary>The board's terms for a commission index, or null (a commission in flight from an older save, or the board off).</summary>
        private CommissionTerms BoardTerms(int index)
        {
            if (State.CommissionBoard == null) return null;
            foreach (var t in State.CommissionBoard) if (t.Index == index) return t;
            return null;
        }

        /// <summary>
        /// Fills the board from the current commission (or the one after it) to
        /// CommissionBoardSize - 1 ahead, with terms computed now, and drops the claimed ones. Only
        /// ClaimContract (with the current one) and LoadCommissionBoard (without it) call this; a
        /// settlement never does.
        /// </summary>
        private void SetBoardTerms(bool withCurrent)
        {
            if (!BoardOn || !InCommissions) return;
            if (State.CommissionBoard == null) State.CommissionBoard = new List<CommissionTerms>();
            State.CommissionBoard.RemoveAll(t => t == null || t.Index < State.ContractIndex);
            int from = withCurrent ? State.ContractIndex : State.ContractIndex + 1;
            for (int j = from; j < State.ContractIndex + BoardSize; j++)
                if (BoardTerms(j) == null) State.CommissionBoard.Add(ComputeTerms(j));
            State.CommissionBoard.Sort((a, b) => a.Index.CompareTo(b.Index));
            _commission = null;
        }

        /// <summary>
        /// On load: the commissions after the current one get their terms (an older save's
        /// commission in flight keeps its table terms). A save that has them changes nothing, so
        /// loading twice gives the same state.
        /// </summary>
        private void LoadCommissionBoard()
        {
            if (State.CommissionKindRate == null || State.CommissionKindRate.Length != 4)
            {
                var rates = new long[4];
                if (State.CommissionKindRate != null) Array.Copy(State.CommissionKindRate, rates, Math.Min(4, State.CommissionKindRate.Length));
                State.CommissionKindRate = rates;
            }
            if (State.CommissionBoard == null) State.CommissionBoard = new List<CommissionTerms>();
            SetBoardTerms(false);
        }

        /// <summary>
        /// The terms of commission <paramref name="index"/>, computed now: a target of
        /// CommissionTargetMinutes of its kind's output (never below the table's or, through the rate
        /// floor, below CommissionRateFloorPermille of the highest rate measured for that kind), a
        /// reward of 25-35 minutes of income (never below the table's, at most the ceiling) and half
        /// the table's data. The scaled parts follow the reward ramp. Records the kind's highest rate.
        /// </summary>
        private CommissionTerms ComputeTerms(int index)
        {
            CommissionKind kind;
            int round;
            long tableTarget, tableCredits, tableData;
            TableTerms(index, out kind, out round, out tableTarget, out tableCredits, out tableData);
            int ramp = RewardRampPermille(State.LastSettledMs);
            long income, alloy, ore, lab;
            MeasureRewardBasis(out income, out alloy, out ore, out lab);
            long rate;
            switch (kind)
            {
                case CommissionKind.Alloy: rate = alloy / Units.Alloy; break;
                case CommissionKind.Ore: rate = ore / Units.Ore; break;
                case CommissionKind.Credits: rate = income / Units.Credits; break;
                default: rate = lab / Units.Data; break;
            }
            // The floor is a share of the highest rate measured for the kind, and that high-water mark
            // is what is kept: a rate pushed down for one measurement (alloy routes cleared around a
            // claim, so nothing is delivered) gets the floor once and never compounds below it.
            int k = (int)kind;
            long highest = Math.Max(0, State.CommissionKindRate[k]);
            long floor = MulDivSat(highest, Config.CommissionRateFloorPermille, 1000);
            State.CommissionKindRate[k] = Math.Max(highest, rate);
            rate = Math.Max(rate, floor);

            long target = Math.Max(tableTarget, WeeklyEvents.RoundUpNice(MinutesOf(rate, Config.CommissionTargetMinutes, ramp)));
            int minutes = Math.Min(Config.CommissionRewardMinutesMax, Config.CommissionRewardMinutesBase + Config.CommissionRewardMinutesPerRound * round);
            long scaled = WeeklyEvents.RoundUpNice(MinutesOf(income / Units.Credits, minutes, ramp));
            long reward = Math.Min(Math.Max(Config.CommissionRewardCeilingCredits, tableCredits), Math.Max(tableCredits, scaled));
            long data = (tableData * Config.CommissionDataPermille + 999) / 1000;
            return new CommissionTerms { Index = index, Target = target, Reward = reward, Data = data };
        }

        /// <summary>a x b / c rounded down, saturating at long.MaxValue / 4 (non-negative inputs).</summary>
        private static long MulDivSat(long a, long b, long c)
        {
            if (a <= 0 || b <= 0 || c <= 0) return 0;
            decimal v = decimal.Truncate((decimal)a * b / c);
            return v >= long.MaxValue / 4 ? long.MaxValue / 4 : (long)v;
        }

        /// <summary>
        /// Moves a claimed commission's progress past its target into the next commission, as the
        /// same share of the next target, up to CommissionBoardSize - 1 targets (so up to four are
        /// ready at once). Only with the board on and the reward ramp full; else the next starts
        /// from nothing (EnsureCommissionBase). Called by ClaimContract after ContractIndex moved on.
        /// </summary>
        private void CarryCommissionProgress(long carried, long claimedTarget)
        {
            if (carried <= 0 || claimedTarget <= 0 || !InCommissions) return;
            var next = CurrentContract();
            long share = MulDivSat(carried, next.Target, claimedTarget);
            State.CommissionFor = State.ContractIndex + 1;
            State.CommissionBase = CommissionStat(KindOf(State.ContractIndex)) - share;
        }

        // ------------------------------------------------------------------ lifetime statistics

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

        /// <summary>A lifetime statistic read back from the economy vector, clamped like SatAdd.</summary>
        private static long StatClamp(long v) { return v > StatCap ? StatCap : v < -StatCap ? -StatCap : v; }

        // ------------------------------------------------------------------ deep-space trade

        /// <summary>The furthest sector with an open system, 0-based (the home sector is 0). Derived from the open systems; nothing is saved.</summary>
        public int DeepestSector()
        {
            int sector = 0;
            foreach (var s in State.Systems) sector = Math.Max(sector, s.Index / GalaxyGenerator.SectorSize);
            return sector;
        }

        /// <summary>
        /// Deep-space trade now, in permille: SectorDepthPermille compounded once for every sector
        /// from SectorDepthFreeSectors on that has an open system (0-based sectors 0-2 add nothing),
        /// at most SectorDepthGuardSectors times (an overflow guard far beyond reach); saturating.
        /// 1000 while a Refit is due or with SectorDepthPermille at 1000 (off). It changes only when
        /// a system opens (a command), and the plan is rebuilt then.
        /// </summary>
        public long SectorDepthPermilleNow()
        {
            if (RefitDue || Config.SectorDepthPermille == 1000) return 1000;
            int n = Math.Min(Math.Max(0, DeepestSector() - Config.SectorDepthFreeSectors + 1), Math.Max(0, Config.SectorDepthGuardSectors));
            long p = 1000;
            for (int i = 0; i < n; i++)
            {
                if (p > long.MaxValue / 4 / Math.Max(1, Config.SectorDepthPermille)) return long.MaxValue / 4;
                p = (p * Config.SectorDepthPermille + 999) / 1000;   // GrowCeil, one step at a time
            }
            return Math.Max(0, p);
        }

        // ------------------------------------------------------------------ the multiplier budget

        /// <summary>
        /// A Rate or ActiveRate row of the multiplier budget (MultiplierBudget.cs) read from the state
        /// now, in permille (clamped to int); 1000 for Flow and Reserved rows.
        /// </summary>
        public int MultiplierNowPermille(MultiplierSource s)
        {
            long v;
            switch (s)
            {
                case MultiplierSource.FacilityLadder: v = BestLadderPermille(); break;
                case MultiplierSource.RouteCargo:
                    v = 1000;
                    foreach (var r in State.Routes) v = Math.Max(v, RouteCargoPermille(r.FromLoc, r.Resource));
                    break;
                case MultiplierSource.HaulerLadder:
                {
                    v = 1000;
                    long first = Config.HaulerCapacity(1);
                    if (first > 0)
                        foreach (var ship in State.Ships)
                            if (ship.Role == ShipRole.Hauler) v = Math.Max(v, Config.HaulerCapacity(Math.Max(1, ship.Level)) * 1000 / first);
                    break;
                }
                case MultiplierSource.StationSale: v = StationSalePermille(StationLevel()); break;
                case MultiplierSource.Expansions: v = ExpansionPermilleNow(); break;
                case MultiplierSource.MarketGroup: v = 1000 + MarketBonusPermille(StationLevel()); break;
                case MultiplierSource.ExtractGroup: v = 1000 + Bonus(EffectKind.ExtractPermille); break;
                case MultiplierSource.RefineGroup: v = 1000 + Bonus(EffectKind.RefinePermille); break;
                case MultiplierSource.HaulGroup: v = 1000 + Bonus(EffectKind.HaulPermille); break;
                case MultiplierSource.WorldBonus:
                    v = 1000;
                    foreach (var c in State.Colonies)
                    {
                        int anomaly = Math.Max(WorldBonusPermille(c.BodyId, AnomalyOutcome.OreBonus),
                                      Math.Max(WorldBonusPermille(c.BodyId, AnomalyOutcome.PowerBonus), WorldBonusPermille(c.BodyId, AnomalyOutcome.LabBonus)));
                        v = Math.Max(v, 1000L + anomaly + TerraformBonusPermille(c.BodyId));
                    }
                    break;
                case MultiplierSource.Overdrive: v = State.OverdriveEndMs > 0 ? Config.OverdriveSalePermille : 1000; break;
                case MultiplierSource.TradeWindow: v = State.TradeEndMs > 0 ? SaleBoostPermille() : 1000; break;
                case MultiplierSource.SectorDepth: v = SectorDepthPermilleNow(); break;
                default: v = 1000; break;
            }
            return (int)Math.Min(int.MaxValue, Math.Max(0, v));
        }

        /// <summary>Best Output(def, L) / Output(def, 1) in permille over the finished Extractors, Refineries and Gas Harvesters (power is not income).</summary>
        private long BestLadderPermille()
        {
            long best = 1000;
            foreach (var c in State.Colonies)
                foreach (var f in c.Facilities)
                {
                    if (f.Level <= 0) continue;
                    if (f.Type != FacilityType.Extractor && f.Type != FacilityType.Refinery && f.Type != FacilityType.Harvester) continue;
                    FacilityDef def;
                    if (!Config.Facilities.TryGetValue(f.Type, out def)) continue;
                    long first = Config.Output(def, 1);
                    if (first > 0) best = Math.Max(best, checked(Config.Output(def, Math.Min(f.Level, def.MaxLevel)) * 1000) / first);
                }
            return best;
        }
    }
}
