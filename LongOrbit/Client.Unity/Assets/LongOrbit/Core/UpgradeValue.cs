using System;

namespace LongOrbit.Core
{
    /// <summary>
    /// Return per credit of an upgrade (v0.29.1 "Hands on"), so the Upgrades view on the Colonies
    /// tab can list the best buy first. Read-only, built only from the public Game API, integer
    /// maths only (deterministic, no allocation), and never a rule: nothing here changes the game.
    ///
    /// The value is what an upgrade adds per hour over its price: per whole credit, as a
    /// fixed-point number with 12 decimals (times <see cref="Fixed"/>), with alloy in the price
    /// counted at the market price of alloy. It comes in two bands:
    ///   - credits (at or above <see cref="CreditBand"/>): the credits per hour the colony would
    ///     bring in after the upgrade less what it brings in now. That is the colony's flow as the
    ///     economy runs it: the ore its Extractors make less what its Refineries take, the alloy
    ///     those make, each sold only as far as the routes from the colony carry it (a sold route
    ///     at its own price), plus the gas its Harvesters sell; all at the power the colony has
    ///     (one shared throttle, as Game builds the plan: a level that draws more power than the
    ///     colony makes slows every machine there). So an Extractor whose haulers are already
    ///     full adds nothing here, and a hauler level adds only the ore there is to carry;
    ///   - other output (below <see cref="CreditBand"/>): an upgrade that adds no credits now but
    ///     makes something: data (a Laboratory), power a short colony lacks (a Generator whose
    ///     power unblocks nothing sold yet), ore or alloy no route sells yet, cargo room with
    ///     nothing to fill it. Whole units of output per hour per whole credit, one unit of each
    ///     the same. They sort below every upgrade that earns credits now.
    /// What a level adds to the flow:
    ///   - a facility: GameConfig.Output at the target level less at the level paid for (Output
    ///     already doubles at the breakpoints 5 and 10 and, past 10, follows the ladder: +10% a level
    ///     and x1.5 at 15, 20 and 25, v0.31.0), times what the colony makes of each unit of raw
    ///     output (richness, focus, research, refining ratio, market bonus, the sale), and its power
    ///     use (GameConfig.Power, which past 10 grows with the ladder and doubles at its breakpoints);
    ///   - an Extractor or Refinery that reaches a breakpoint ahead of every other one of its kind
    ///     in the colony also doubles the cargo of the colony's routes for that resource (every
    ///     breakpoint, 15, 20 and 25 included);
    ///   - a Generator: its power (power beyond the demand changes nothing);
    ///   - a hauler: the rate its route moves at the target level less at its level now
    ///     (Game.RouteRate, with the route cargo of the pick-up).
    /// 0 for a facility or hauler that is missing, at its top level, with nothing to quote, a
    /// hauler with no route, or an upgrade that changes nothing (a Generator in a colony with
    /// power enough); a real gain never reads 0 (it is at least 1).
    /// </summary>
    public static class UpgradeValue
    {
        /// <summary>Power is shown and planned in thousandths of a unit (GameConfig.Output of a Generator, Hud FacilityStat).</summary>
        private const long PowerScale = 1000;

        /// <summary>The fixed-point factor of the value: 12 decimals.</summary>
        public const long Fixed = 1_000_000_000_000L;

        /// <summary>Values at or above this add credits now; below it, only other output.</summary>
        public const long CreditBand = 1L << 62;

        /// <summary>True when a value (PerCredit, PerCreditHauler) adds credits now.</summary>
        public static bool EarnsCredits(long value) { return value >= CreditBand; }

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
            long price = Price(g, q);
            var cp = g.Plan != null ? g.Plan.FindColony(c.Id) : null;
            if (cp == null)
            {
                // No plan for the colony yet: the raw output as it is, as other output.
                long raw = g.Config.Output(def, q.TargetLevel) - g.Config.Output(def, Math.Max(0, from));
                if (f.Type == FacilityType.Refinery) raw = SatMul(raw, g.Config.RefineRatio);
                return Other(raw, ScaleOf(f.Type), price);
            }

            Flow now, next;
            long other, otherScale;
            if (!FacilityFlows(g, c, cp, f, def, from, q.TargetLevel, out now, out next, out other, out otherScale)) return 0;
            long gained = Credits(g, c, next) - Credits(g, c, now);
            if (gained > 0) return Earning(gained, price);
            return Other(other, otherScale, price);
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
            long more = g.RouteRate(q.TargetLevel, route.Resource, route.FromLoc, route.ToLoc)
                        - g.RouteRate(ship.Level, route.Resource, route.FromLoc, route.ToLoc);
            long price = Price(g, q);
            var c = g.FindColony(route.FromLoc);
            var cp = c != null && g.Plan != null ? g.Plan.FindColony(c.Id) : null;
            var rp = g.Plan != null ? g.Plan.FindRouteByShip(shipId) : null;
            if (cp != null && rp != null && more > 0)
            {
                var now = Current(cp, shipId, rp.Rate);
                var next = now;
                next.ShipRate = SatAdd(rp.Rate, more);
                long gained = Credits(g, c, next) - Credits(g, c, now);
                if (gained > 0) return Earning(gained, price);
            }
            return Other(more, Units.Scale(route.Resource), price);
        }

        // ------------------------------------------------------------------ the colony's flow

        /// <summary>A colony's rates per tick (as the plan has them, after the power throttle) and the route cargo factors.</summary>
        private struct Flow
        {
            public long Extract, RefineOre, RefineOut, Harvest;
            public long OreCargoPermille, AlloyCargoPermille;
            /// <summary>One hauler's route rate in place of its planned one (-1: none).</summary>
            public int Ship;
            public long ShipRate;
        }

        /// <summary>
        /// The colony's gas sales at the base (v0.30.0): a burn or a Trade Window scales HarvestRate,
        /// and every measurement stays at the base (Game.Verbs), so the Upgrades order does not move
        /// while one runs. A plan built by hand leaves HarvestBase at 0, which reads as HarvestRate.
        /// </summary>
        private static long HarvestOf(ColonyPlan cp) { return cp.HarvestBase != 0 ? cp.HarvestBase : cp.HarvestRate; }

        private static Flow Current(ColonyPlan cp, int ship, long shipRate)
        {
            return new Flow
            {
                Extract = cp.ExtractRate, RefineOre = cp.RefineOreRate, RefineOut = cp.RefineOutRate, Harvest = HarvestOf(cp),
                OreCargoPermille = 1000, AlloyCargoPermille = 1000, Ship = ship, ShipRate = shipRate,
            };
        }

        /// <summary>
        /// Internal credits per tick the colony brings in with this flow: the Refineries take what
        /// ore they can, the rest of the ore and the alloy go as far as the routes from the colony
        /// carry them (sold routes at their price), and the gas is sold where it is skimmed.
        /// </summary>
        private static long Credits(Game g, Colony c, Flow f)
        {
            long oreIn = Math.Min(f.Extract, f.RefineOre);
            long alloy = f.RefineOre > 0 ? MulDiv(f.RefineOut, oreIn, f.RefineOre) : 0;
            long oreLeft = Math.Max(0, f.Extract - oreIn);
            long credits = Math.Max(0, f.Harvest);
            credits = SatAdd(credits, Hauled(g, c, Res.Ore, oreLeft, f.OreCargoPermille, f.Ship, f.ShipRate));
            credits = SatAdd(credits, Hauled(g, c, Res.Alloy, alloy, f.AlloyCargoPermille, f.Ship, f.ShipRate));
            return credits;
        }

        /// <summary>
        /// Credits per tick from one resource of a colony: as much of <paramref name="available"/>
        /// as its routes carry, at the routes' average base price (0 for a route that is not sold; a burn's boost is left out).
        /// </summary>
        private static long Hauled(Game g, Colony c, Res res, long available, long permille, int ship, long shipRate)
        {
            if (available <= 0 || g.Plan == null) return 0;
            long carried = 0, worth = 0;
            foreach (var r in g.State.Routes)
            {
                if (r.FromLoc != c.Id || r.Resource != res) continue;
                var rp = g.Plan.FindRouteByShip(r.ShipId);
                if (rp == null) continue;
                long rate = MulDiv(r.ShipId == ship ? shipRate : rp.Rate, permille, 1000);
                carried = SatAdd(carried, rate);
                if (rp.Sold) worth = SatAdd(worth, SatMul(rate, Math.Max(0, rp.BasePrice != 0 ? rp.BasePrice : rp.Price)));
            }
            if (carried <= 0) return 0;
            return MulDiv(Math.Min(available, carried), worth, carried);
        }

        /// <summary>
        /// The colony's flow now and after the facility's levels <paramref name="from"/> to
        /// <paramref name="to"/>, both through the same power throttle, and the output gain in
        /// whole-unit terms (the "other output" band). False when the levels change nothing.
        /// </summary>
        private static bool FacilityFlows(Game g, Colony c, ColonyPlan cp, Facility f, FacilityDef def, int from, int to,
                                          out Flow now, out Flow next, out long other, out long otherScale)
        {
            now = Current(cp, -1, 0);
            next = now;
            other = 0;
            otherScale = ScaleOf(f.Type);
            long raw = g.Config.Output(def, to) - g.Config.Output(def, Math.Max(0, from));
            if (raw <= 0) return false;

            // Power: the demand and supply after the levels, and the shared throttle then.
            var body = g.FindBody(c.BodyId);
            long upkeep = body != null ? body.PowerUpkeep : 1000;
            long demand = SatAdd(cp.PowerDemand, Math.Max(0, (g.Config.Power(def, to) - g.Config.Power(def, Math.Max(0, from))) * upkeep / 1000));
            long supply = cp.PowerSupply;
            long powerAdded = 0;
            if (f.Type == FacilityType.Generator)
            {
                long supplyRaw = RawOutput(g, c, FacilityType.Generator);
                powerAdded = supplyRaw > 0 && cp.PowerSupply > 0 ? MulDiv(raw, cp.PowerSupply, supplyRaw) : raw;
                supply = SatAdd(supply, powerAdded);
            }
            int pm = cp.PowerPermille;
            int pmNext = demand <= 0 ? 1000 : (int)Math.Min(1000, MulDiv(supply, 1000, demand));

            // Full-speed rates (the plan's over the throttle); with no power at all they are not known.
            long extract = Full(cp.ExtractRate, pm), refineOre = Full(cp.RefineOreRate, pm), harvest = Full(HarvestOf(cp), pm);
            long lab = Full(cp.LabRate, pm);
            long added = 0;
            if (f.Type != FacilityType.Generator && pm > 0)
            {
                // What the colony makes of one unit of raw output: the full-speed rate over the raw
                // output of the finished facilities of this kind (a Refinery's in ore taken per
                // tick, as Output counts it). Before any of this kind is finished, the raw output.
                long rate = f.Type == FacilityType.Extractor ? extract : f.Type == FacilityType.Refinery ? refineOre
                          : f.Type == FacilityType.Laboratory ? lab : f.Type == FacilityType.Harvester ? harvest : 0;
                long sumRaw = RawOutput(g, c, f.Type);
                added = rate > 0 && sumRaw > 0 ? MulDiv(raw, rate, sumRaw) : raw;
            }

            now.Extract = Throttle(extract, pm);
            now.RefineOre = Throttle(refineOre, pm);
            now.RefineOut = SatMul(now.RefineOre, g.Config.RefineRatio);
            now.Harvest = Throttle(harvest, pm);
            long labNow = Throttle(lab, pm);

            switch (f.Type)
            {
                case FacilityType.Extractor: extract = SatAdd(extract, added); break;
                case FacilityType.Refinery: refineOre = SatAdd(refineOre, added); break;
                case FacilityType.Laboratory: lab = SatAdd(lab, added); break;
                case FacilityType.Harvester: harvest = SatAdd(harvest, added); break;
            }
            next.Extract = Throttle(extract, pmNext);
            next.RefineOre = Throttle(refineOre, pmNext);
            next.RefineOut = SatMul(next.RefineOre, g.Config.RefineRatio);
            next.Harvest = Throttle(harvest, pmNext);
            long labNext = Throttle(lab, pmNext);

            if (f.Type == FacilityType.Extractor) next.OreCargoPermille = CargoPermille(g, c, f, from, to);
            if (f.Type == FacilityType.Refinery) next.AlloyCargoPermille = CargoPermille(g, c, f, from, to);

            // The other-output gain: what the facility's own product rises by, or the power a short colony gets.
            switch (f.Type)
            {
                case FacilityType.Extractor: other = next.Extract - now.Extract; break;
                case FacilityType.Refinery: other = next.RefineOut - now.RefineOut; break;
                case FacilityType.Laboratory: other = labNext - labNow; break;
                case FacilityType.Harvester: other = next.Harvest - now.Harvest; break;
                case FacilityType.Generator: other = Math.Min(powerAdded, Math.Max(0, cp.PowerDemand - cp.PowerSupply)); break;
            }
            return true;
        }

        /// <summary>A planned (throttled) rate at full power; 0 when the colony has no power at all.</summary>
        private static long Full(long rate, int permille)
        {
            if (permille >= 1000) return rate;
            return permille > 0 ? MulDiv(rate, 1000, permille) : 0;
        }

        private static long Throttle(long full, int permille)
        {
            return permille >= 1000 ? full : MulDiv(full, permille, 1000);
        }

        /// <summary>
        /// The route cargo factor (permille) an Extractor or Refinery brings by reaching breakpoints
        /// no other facility of its kind in the colony has paid for: the colony's routes for that
        /// resource carry BreakpointPermille times as much for each. 1000 for none.
        /// </summary>
        private static long CargoPermille(Game g, Colony c, Facility f, int from, int to)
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
            return permille;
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

        /// <summary>Credits per tick gained, as a value in the credits band.</summary>
        private static long Earning(long creditsPerTick, long price)
        {
            long v = Value(creditsPerTick, Units.Credits, price);
            if (v <= 0) return 0;
            return CreditBand + Math.Min(v, long.MaxValue - CreditBand);
        }

        /// <summary>Other output per tick gained, as a value below the credits band.</summary>
        private static long Other(long gainPerTick, long scale, long price)
        {
            return Math.Min(Value(gainPerTick, scale, price), CreditBand - 1);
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
