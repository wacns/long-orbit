using System;

namespace LongOrbit.Core
{
    /// <summary>
    /// Return per credit of an upgrade (v0.29.1 "Hands on"), so the Upgrades view on the Colonies
    /// tab can list the best buy first. Read-only, built only from the public Game API, integer
    /// maths only (deterministic, no allocation), and never a rule: nothing here changes the game.
    ///
    /// The value is the output an upgrade adds per hour over its price, both in whole units: whole
    /// units of output per hour per whole credit, as a fixed-point number with 12 decimals (times
    /// <see cref="Fixed"/>). Its alloy is counted at the market price of alloy. One whole unit of
    /// ore, alloy, data, credits or power counts the same: counted in raw internal units (ore in
    /// thousandths, the others in millionths) an Extractor level would weigh a thousand times less
    /// than a Laboratory level, and with only 3 decimals a late level (a few ore a minute for
    /// hundreds of thousands of credits) would round to 0.
    ///
    /// What a level adds:
    ///   - a facility: GameConfig.Output at the target level less at the level paid for (Output
    ///     already doubles at a breakpoint), times what the colony's plan makes of each unit of raw
    ///     output at full power (richness, focus, research, refining ratio, market bonus);
    ///   - an Extractor or Refinery that reaches a breakpoint ahead of every other one of its kind
    ///     in the colony also doubles the cargo of the colony's routes for that resource: their
    ///     planned rate is added once per breakpoint crossed;
    ///   - a Generator adds only power the colony is short of now (power beyond the demand earns
    ///     nothing), so a colony with power enough lists its Generators at 0;
    ///   - a hauler: the rate its route moves at the target level less at its level now
    ///     (Game.RouteRate, with the route cargo of the pick-up).
    /// 0 for a facility or hauler that is missing, at its top level, with nothing to quote, or a
    /// hauler with no route; a real gain never reads 0 (it is at least 1).
    /// </summary>
    public static class UpgradeValue
    {
        /// <summary>Power is shown and planned in thousandths of a unit (GameConfig.Output of a Generator, Hud FacilityStat).</summary>
        private const long PowerScale = 1000;

        /// <summary>The fixed-point factor of the value: 12 decimals.</summary>
        public const long Fixed = 1_000_000_000_000L;

        /// <summary>
        /// Return per credit of <paramref name="levels"/> more levels of the facility in a colony's
        /// slot (Game.BuyMax: as many as can be paid now), counted from the last level paid for.
        /// </summary>
        public static long PerCredit(Game g, int colonyId, int slot, int levels)
        {
            if (g == null || levels < 0) return 0;
            var c = g.FindColony(colonyId);
            var f = c != null ? g.FindFacility(c, slot) : null;
            if (f == null) return 0;
            FacilityDef def;
            if (!g.Config.Facilities.TryGetValue(f.Type, out def)) return 0;
            int from = g.FacilityLevelPaid(colonyId, slot);
            var q = g.QuoteFacilityUpgrade(colonyId, slot, levels);
            if (q.Levels <= 0 || q.TargetLevel <= from) return 0;
            long gain = FacilityGain(g, c, f, def, from, q.TargetLevel);
            return Value(gain, ScaleOf(f.Type), Price(g, q));
        }

        /// <summary>
        /// Return per credit of <paramref name="levels"/> more levels of a hauler (Game.BuyMax: as
        /// many as can be paid now) on the route it flies; 0 with no route.
        /// </summary>
        public static long PerCreditHauler(Game g, int shipId, int levels)
        {
            if (g == null || levels < 0) return 0;
            var ship = g.FindShip(shipId);
            if (ship == null || ship.Role != ShipRole.Hauler) return 0;
            var route = g.FindRouteByShip(shipId);
            if (route == null) return 0;
            var q = g.QuoteHaulerUpgrade(shipId, levels);
            if (q.Levels <= 0 || q.TargetLevel <= ship.Level) return 0;
            long gain = g.RouteRate(q.TargetLevel, route.Resource, route.FromLoc, route.ToLoc)
                        - g.RouteRate(ship.Level, route.Resource, route.FromLoc, route.ToLoc);
            return Value(gain, Units.Scale(route.Resource), Price(g, q));
        }

        // ------------------------------------------------------------------ facilities

        /// <summary>Internal units per tick (of the facility's product) the levels from <paramref name="from"/> to <paramref name="to"/> add.</summary>
        private static long FacilityGain(Game g, Colony c, Facility f, FacilityDef def, int from, int to)
        {
            long raw = g.Config.Output(def, to) - g.Config.Output(def, Math.Max(0, from));
            if (raw <= 0) return 0;
            var plan = g.Plan != null ? g.Plan.FindColony(c.Id) : null;

            if (f.Type == FacilityType.Generator)
            {
                if (plan == null) return 0;
                long supplyRaw = RawOutput(g, c, FacilityType.Generator);
                long power = supplyRaw > 0 && plan.PowerSupply > 0 ? MulDiv(raw, plan.PowerSupply, supplyRaw) : raw;
                long shortfall = Math.Max(0, plan.PowerDemand - plan.PowerSupply);
                return Math.Min(power, shortfall);
            }

            // What the colony makes of one unit of raw output, at full power: the plan's rate over
            // the raw output of the finished facilities of this kind. Before the plan has any
            // (nothing of this kind finished yet), the raw output as it is.
            long rate = plan != null ? PlanRate(plan, f.Type) : 0;
            if (plan != null && plan.PowerPermille > 0 && plan.PowerPermille < 1000) rate = MulDiv(rate, 1000, plan.PowerPermille);
            long sumRaw = RawOutput(g, c, f.Type);
            long gain;
            if (rate > 0 && sumRaw > 0) gain = MulDiv(raw, rate, sumRaw);
            else gain = f.Type == FacilityType.Refinery ? SatMul(raw, g.Config.RefineRatio) : raw;

            if (f.Type == FacilityType.Extractor || f.Type == FacilityType.Refinery)
                gain = SatAdd(gain, CargoGain(g, c, f, from, to));
            return gain;
        }

        /// <summary>
        /// The route cargo an Extractor or Refinery adds by reaching breakpoints no other facility of
        /// its kind in the colony has paid for: the colony's routes for that resource carry
        /// BreakpointPermille times as much for each.
        /// </summary>
        private static long CargoGain(Game g, Colony c, Facility f, int from, int to)
        {
            int others = 0;
            foreach (var x in c.Facilities)
                if (x != f && x.Type == f.Type) others = Math.Max(others, g.FacilityLevelPaid(c.Id, x.Slot));
            long permille = 1000;
            var bps = g.Config.FacilityBreakpoints;
            if (bps != null)
                foreach (int b in bps)
                    if (b > from && b <= to && b > others && g.IsFacilityBreakpoint(f.Type, b))
                        permille = SatMul(permille, g.Config.BreakpointPermille) / 1000;
            if (permille <= 1000 || g.Plan == null) return 0;
            Res res = f.Type == FacilityType.Extractor ? Res.Ore : Res.Alloy;
            long hauled = 0;
            foreach (var r in g.State.Routes)
            {
                if (r.FromLoc != c.Id || r.Resource != res) continue;
                var rp = g.Plan.FindRouteByShip(r.ShipId);
                if (rp != null) hauled = SatAdd(hauled, rp.Rate);
            }
            return MulDiv(hauled, permille - 1000, 1000);
        }

        /// <summary>Raw output (GameConfig.Output) of the finished facilities of a kind in a colony.</summary>
        private static long RawOutput(Game g, Colony c, FacilityType type)
        {
            long sum = 0;
            foreach (var x in c.Facilities)
            {
                if (x.Type != type || x.Level <= 0) continue;
                FacilityDef d;
                if (g.Config.Facilities.TryGetValue(x.Type, out d)) sum = SatAdd(sum, g.Config.Output(d, x.Level));
            }
            return sum;
        }

        /// <summary>The colony plan's rate of a facility kind's product, internal units per tick.</summary>
        private static long PlanRate(ColonyPlan p, FacilityType type)
        {
            switch (type)
            {
                case FacilityType.Extractor: return p.ExtractRate;
                case FacilityType.Refinery: return p.RefineOutRate;
                case FacilityType.Laboratory: return p.LabRate;
                case FacilityType.Harvester: return p.HarvestRate;
                default: return 0;
            }
        }

        /// <summary>Internal units per whole unit of a facility kind's product.</summary>
        private static long ScaleOf(FacilityType type)
        {
            switch (type)
            {
                case FacilityType.Extractor: return Units.Ore;
                case FacilityType.Refinery: return Units.Alloy;
                case FacilityType.Laboratory: return Units.Data;
                case FacilityType.Harvester: return Units.Credits;
                case FacilityType.Generator: return PowerScale;
                default: return Units.Credits;
            }
        }

        // ------------------------------------------------------------------ shared

        /// <summary>A quote's price in internal credits, its alloy at the market price.</summary>
        private static long Price(Game g, Game.BuyQuote q)
        {
            long alloy = SatMul(SatMul(q.Alloy, Units.Alloy), Math.Max(0, g.MarketPrice(Res.Alloy)));
            return SatAdd(SatMul(q.Credits, Units.Credits), alloy);
        }

        /// <summary>
        /// Output per tick (internal units at <paramref name="scale"/>) as output per hour at the
        /// credits scale (so whole units times Units.Credits), times <see cref="Fixed"/>, over the
        /// price in internal credits (whole credits times Units.Credits). At least 1 for a real gain.
        /// </summary>
        private static long Value(long gainPerTick, long scale, long price)
        {
            if (gainPerTick <= 0 || scale <= 0) return 0;
            long ticksPerHour = 3_600_000L / Units.TickMs;
            long perHour = MulDiv(gainPerTick, ticksPerHour * Units.Credits, scale);
            long value = MulDiv(perHour, Fixed, Math.Max(1, price));
            return Math.Max(1, value);
        }

        private static long SatAdd(long a, long b)
        {
            long s = a + b;
            return ((a ^ s) & (b ^ s)) < 0 ? (a < 0 ? long.MinValue : long.MaxValue) : s;
        }

        private static long SatMul(long a, long b)
        {
            if (a == 0 || b == 0) return 0;
            if (a < 0 || b < 0) return checked(a * b);   // never asked for here; kept exact or loud
            return a > long.MaxValue / b ? long.MaxValue : a * b;
        }

        /// <summary>
        /// a * b / c for a, b at least 0 and c above 0, rounded down, without 128-bit maths: exact
        /// while a * b fits, then split by the quotient and remainder of a / c, and past that with
        /// both factors halved until they fit (a few low digits lost, still deterministic).
        /// Saturates at long.MaxValue.
        /// </summary>
        internal static long MulDiv(long a, long b, long c)
        {
            if (a <= 0 || b <= 0 || c <= 0) return 0;
            if (a <= long.MaxValue / b) return a * b / c;
            long q = a / c, r = a % c;
            long high = SatMul(q, b);
            if (high == long.MaxValue) return long.MaxValue;
            long low;
            if (r == 0) low = 0;
            else if (r <= long.MaxValue / b) low = r * b / c;
            else
            {
                // r < c: shift r and c together until r * b fits; the ratio r / c is kept.
                long rs = r, cs = c;
                while (rs > long.MaxValue / b && cs > 1) { rs >>= 1; cs >>= 1; }
                low = cs > 0 ? rs * b / cs : 0;
            }
            return SatAdd(high, low);
        }
    }
}
