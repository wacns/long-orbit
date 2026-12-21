using Xunit;

namespace LongOrbit.Core.Tests
{
    /// <summary>
    /// Return per credit (v0.29.1 "Hands on", Core/UpgradeValue.cs), the order of the Upgrades view
    /// on the Colonies tab: a breakpoint outranks a plain level of the same price, a hauler with no
    /// route is worth 0 and sorts last, nothing is left at the top level, a late level never rounds
    /// to 0, power is worth something only where it is short, and the figure is deterministic. It
    /// ranks by the credits an upgrade adds now (the supply line and the power the colony really
    /// has): ore the haulers cannot carry, cargo room with no ore for it, and a level the colony
    /// cannot power add no credits, so they rank below an upgrade that does.
    /// </summary>
    public class UpgradeValueTests
    {
        /// <summary>The opening with the Extractor (slot 1) finished at level 1; launched when asked.</summary>
        private static Game Opening(GameConfig config, bool launch, out long now, out Colony colony)
        {
            long extractorEnd;
            var g = V029.ToPowerUp(config, out now, out colony, out extractorEnd);
            now = extractorEnd + 1000;
            g.Settle(now, true);
            if (launch) Assert.Equal(Err.Ok, g.LaunchFirstHauler(now));
            return g;
        }

        /// <summary>Sets a facility's finished level with nothing running or queued.</summary>
        private static void SetLevel(Facility f, int level)
        {
            f.Level = level;
            f.UpgradeEndMs = 0;
            f.QueuedLevels = 0;
        }

        /// <summary>A copy loaded from the state, so the economy plan matches levels set by hand.</summary>
        private static Game Reloaded(Game g, out Colony colony, int colonyId)
        {
            var copy = V029.Clone(g);
            colony = copy.FindColony(colonyId);
            return copy;
        }

        [Fact]
        public void AnAffordableBreakpointOutranksAPlainLevelOfEqualPrice()
        {
            // Every Extractor level at one price, so the two quotes below cost exactly the same.
            var config = GameConfig.CreateDefault();
            var def = config.Facilities[FacilityType.Extractor];
            def.CostGrowthPermille = 1000;
            def.AlloyFromLevel = 99;
            config.UpgradeSteepGrowthPermille = 1000;
            long now; Colony colony;
            var g = Opening(config, true, out now, out colony);
            g.State.Credits = 1_000_000L * Units.Credits;
            Assert.Equal(Err.Ok, g.Build(colony.Id, 2, FacilityType.Extractor, now));
            SetLevel(g.FindFacility(colony, 1), 4);   // the next level is Twin Drills (5)
            SetLevel(g.FindFacility(colony, 2), 2);   // the next level is a plain one (3)
            // Power enough for both and a level more: a level that the colony cannot power adds nothing.
            SetLevel(g.FindFacility(colony, 0), 8);
            g = Reloaded(g, out colony, colony.Id);
            var plan = g.Plan.FindColony(colony.Id);
            Assert.Equal(1000, plan.PowerPermille);

            var bp = g.QuoteFacilityUpgrade(colony.Id, 1, 1);
            var plain = g.QuoteFacilityUpgrade(colony.Id, 2, 1);
            Assert.True(g.IsFacilityBreakpoint(FacilityType.Extractor, bp.TargetLevel));
            Assert.False(g.IsFacilityBreakpoint(FacilityType.Extractor, plain.TargetLevel));
            Assert.Equal(bp.Credits, plain.Credits);
            Assert.Equal(bp.Alloy, plain.Alloy);
            Assert.True(bp.Affordable && plain.Affordable);

            long atBreakpoint = UpgradeValue.PerCredit(g, colony.Id, 1, 1);
            long plainLevel = UpgradeValue.PerCredit(g, colony.Id, 2, 1);
            Assert.True(plainLevel > 0, "a plain level is worth something (" + plainLevel + ")");
            Assert.True(atBreakpoint > plainLevel, "the breakpoint (" + atBreakpoint + ") outranks the plain level (" + plainLevel + ")");
        }

        [Fact]
        public void TheBreakpointAlsoCountsTheCargoItDoublesOnlyWhenItIsTheFirstThere()
        {
            var config = GameConfig.CreateDefault();
            long now; Colony colony;
            var g = Opening(config, true, out now, out colony);
            g.State.Credits = 1_000_000L * Units.Credits;
            SetLevel(g.FindFacility(colony, 1), 4);
            g = Reloaded(g, out colony, colony.Id);
            long withRoute = UpgradeValue.PerCredit(g, colony.Id, 1, 1);

            // The same colony without the ore route: the breakpoint doubles no cargo there.
            var noRoute = V029.Clone(g);
            var hauler = V029.Hauler(noRoute);
            Assert.Equal(Err.Ok, noRoute.ClearRoute(hauler.Id, now));
            long withoutRoute = UpgradeValue.PerCredit(noRoute, colony.Id, 1, 1);
            Assert.True(withoutRoute > 0);
            Assert.True(withRoute > withoutRoute, "the route's cargo adds to the breakpoint (" + withRoute + " vs " + withoutRoute + ")");
        }

        [Fact]
        public void AHaulerWithNoRouteIsWorthNothingAndSortsLast()
        {
            long now; Colony colony;
            var g = Opening(null, false, out now, out colony);
            g.State.Credits = 1_000_000L * Units.Credits;
            var hauler = V029.Hauler(g);
            Assert.Null(g.FindRouteByShip(hauler.Id));
            Assert.True(g.QuoteHaulerUpgrade(hauler.Id, 1).Affordable);
            Assert.Equal(0, UpgradeValue.PerCreditHauler(g, hauler.Id, 1));
            Assert.True(UpgradeValue.PerCredit(g, colony.Id, 1, 1) > 0, "any facility with a gain sorts above it");

            Assert.Equal(Err.Ok, g.LaunchFirstHauler(now));
            Assert.True(UpgradeValue.PerCreditHauler(g, hauler.Id, 1) > 0, "once it flies a route, a level is worth something");
            // Not a hauler, or no ship at all.
            Assert.Equal(0, UpgradeValue.PerCreditHauler(g, -5, 1));
            foreach (var s in g.State.Ships)
                if (s.Role != ShipRole.Hauler) Assert.Equal(0, UpgradeValue.PerCreditHauler(g, s.Id, 1));
        }

        [Fact]
        public void NothingIsLeftAtTheTopLevel()
        {
            long now; Colony colony;
            var g = Opening(null, true, out now, out colony);
            g.State.Credits = 1_000_000_000L * Units.Credits;
            var def = g.Config.Facilities[FacilityType.Extractor];
            SetLevel(g.FindFacility(colony, 1), def.MaxLevel);
            var hauler = V029.Hauler(g);
            hauler.Level = g.Config.HaulerMaxLevel;
            g = Reloaded(g, out colony, colony.Id);
            hauler = V029.Hauler(g);

            Assert.Equal(0, g.QuoteFacilityUpgrade(colony.Id, 1, 1).Levels);
            Assert.Equal(0, UpgradeValue.PerCredit(g, colony.Id, 1, 1));
            Assert.Equal(0, UpgradeValue.PerCreditHauler(g, hauler.Id, 1));
            // A site with nothing on it, an unknown colony, a negative count.
            Assert.Equal(0, UpgradeValue.PerCredit(g, colony.Id, 7, 1));
            Assert.Equal(0, UpgradeValue.PerCredit(g, -1, 1, 1));
            Assert.Equal(0, UpgradeValue.PerCredit(g, colony.Id, 0, -1));
        }

        [Fact]
        public void ALateLevelNeverRoundsToNothing()
        {
            long now; Colony colony;
            var g = Opening(null, true, out now, out colony);
            g.State.Credits = 1_000_000_000L * Units.Credits;
            g.State.Station.Alloy = 1_000_000L * Units.Alloy;
            SetLevel(g.FindFacility(colony, 1), 8);
            SetLevel(g.FindFacility(colony, 0), 8);   // power enough for it
            g = Reloaded(g, out colony, colony.Id);
            // Level 9 costs thousands of credits and adds a few ore a minute: still well above the 0 of "nothing to gain".
            long late = UpgradeValue.PerCredit(g, colony.Id, 1, 1);
            Assert.True(late > 1_000_000, "a late Extractor level keeps a real value (" + late + ")");
        }

        [Fact]
        public void PowerIsWorthSomethingOnlyWhereItIsShort()
        {
            long now; Colony colony;
            var g = Opening(null, true, out now, out colony);
            g.State.Credits = 1_000_000L * Units.Credits;
            g = Reloaded(g, out colony, colony.Id);
            var plan = g.Plan.FindColony(colony.Id);
            Assert.True(plan.PowerSupply >= plan.PowerDemand, "the opening's Generator covers its Extractor");
            Assert.Equal(0, UpgradeValue.PerCredit(g, colony.Id, 0, 1));

            // Two more Extractors at level 5 draw more than one Generator at level 1 makes.
            Assert.Equal(Err.Ok, g.Build(colony.Id, 2, FacilityType.Extractor, now));
            SetLevel(g.FindFacility(colony, 1), 5);
            SetLevel(g.FindFacility(colony, 2), 5);
            g = Reloaded(g, out colony, colony.Id);
            plan = g.Plan.FindColony(colony.Id);
            Assert.True(plan.PowerSupply < plan.PowerDemand, "short of power now");
            Assert.True(UpgradeValue.PerCredit(g, colony.Id, 0, 1) > 0, "a Generator level is worth something while power is short");
        }

        /// <summary>Ore per tick the colony's Extractors make beyond its Refineries, less what its ore routes carry.</summary>
        private static long OreSurplus(Game g, Colony colony)
        {
            var plan = g.Plan.FindColony(colony.Id);
            long carried = 0;
            foreach (var r in g.State.Routes)
            {
                if (r.FromLoc != colony.Id || r.Resource != Res.Ore) continue;
                var rp = g.Plan.FindRouteByShip(r.ShipId);
                if (rp != null) carried += rp.Rate;
            }
            return plan.ExtractRate - plan.RefineOreRate - carried;
        }

        [Fact]
        public void AHaulerBoundColonyRanksTheHaulerAboveTheExtractor()
        {
            long now; Colony colony;
            var g = Opening(null, true, out now, out colony);
            g.State.Credits = 1_000_000L * Units.Credits;
            SetLevel(g.FindFacility(colony, 0), 8);   // power is not what holds it back
            SetLevel(g.FindFacility(colony, 1), 3);   // the next level (4) is a plain one
            g = Reloaded(g, out colony, colony.Id);
            Assert.Equal(1000, g.Plan.FindColony(colony.Id).PowerPermille);
            Assert.True(OreSurplus(g, colony) > 0, "the Extractor makes more ore than the hauler carries (" + OreSurplus(g, colony) + ")");
            Assert.False(g.IsFacilityBreakpoint(FacilityType.Extractor, g.QuoteFacilityUpgrade(colony.Id, 1, 1).TargetLevel));

            var hauler = V029.Hauler(g);
            long extractor = UpgradeValue.PerCredit(g, colony.Id, 1, 1), haul = UpgradeValue.PerCreditHauler(g, hauler.Id, 1);
            Assert.True(UpgradeValue.EarnsCredits(haul), "a hauler level carries ore that is waiting, so it adds credits now");
            Assert.False(UpgradeValue.EarnsCredits(extractor), "more ore that no hauler can carry adds no credits now");
            Assert.True(extractor > 0, "it still makes ore (" + extractor + ")");
            Assert.True(haul > extractor, "the hauler (" + haul + ") ranks above the Extractor (" + extractor + ")");
        }

        [Fact]
        public void AnExtractorWithRoomOnItsHaulersEarnsCredits()
        {
            long now; Colony colony;
            var g = Opening(null, true, out now, out colony);
            g.State.Credits = 1_000_000L * Units.Credits;
            SetLevel(g.FindFacility(colony, 0), 8);
            var hauler = V029.Hauler(g);
            hauler.Level = 6;   // far more room than one Extractor at level 1 fills
            g = Reloaded(g, out colony, colony.Id);
            hauler = V029.Hauler(g);
            Assert.True(OreSurplus(g, colony) < 0, "the hauler has room to spare (" + OreSurplus(g, colony) + ")");
            long extractor = UpgradeValue.PerCredit(g, colony.Id, 1, 1), haul = UpgradeValue.PerCreditHauler(g, hauler.Id, 1);
            Assert.True(UpgradeValue.EarnsCredits(extractor), "ore the hauler has room for adds credits");
            Assert.False(UpgradeValue.EarnsCredits(haul), "more room with no ore to fill it adds no credits now");
            Assert.True(extractor > haul);
        }

        [Fact]
        public void ALevelTheColonyCannotPowerAddsNothingAndTheGeneratorThatUnblocksItRanksFirst()
        {
            long now; Colony colony;
            var g = Opening(null, true, out now, out colony);
            g.State.Credits = 1_000_000L * Units.Credits;
            var hauler = V029.Hauler(g);
            hauler.Level = 6;   // the haulers are not what holds it back
            Assert.Equal(Err.Ok, g.Build(colony.Id, 2, FacilityType.Extractor, now));
            SetLevel(g.FindFacility(colony, 1), 5);
            SetLevel(g.FindFacility(colony, 2), 3);
            g = Reloaded(g, out colony, colony.Id);
            var plan = g.Plan.FindColony(colony.Id);
            Assert.True(plan.PowerPermille < 1000, "short of power (" + plan.PowerPermille + ")");

            long extractor = UpgradeValue.PerCredit(g, colony.Id, 2, 1), generator = UpgradeValue.PerCredit(g, colony.Id, 0, 1);
            Assert.False(UpgradeValue.EarnsCredits(extractor), "an Extractor level that only draws more of the power the colony lacks adds no credits (" + extractor + ")");
            Assert.True(UpgradeValue.EarnsCredits(generator), "the Generator's power runs the machines faster, so it adds credits");
            Assert.True(generator > extractor);
        }

        [Fact]
        public void TheValueIsDeterministic()
        {
            long now; Colony colony;
            var g = Opening(null, true, out now, out colony);
            g.State.Credits = 50_000L * Units.Credits;
            var hauler = V029.Hauler(g);
            long f1 = UpgradeValue.PerCredit(g, colony.Id, 1, 1), f4 = UpgradeValue.PerCredit(g, colony.Id, 1, 4), h1 = UpgradeValue.PerCreditHauler(g, hauler.Id, 1);
            // Again on the same game, and on a copy loaded from the same state.
            Assert.Equal(f1, UpgradeValue.PerCredit(g, colony.Id, 1, 1));
            var copy = V029.Clone(g);
            Assert.Equal(f1, UpgradeValue.PerCredit(copy, colony.Id, 1, 1));
            Assert.Equal(f4, UpgradeValue.PerCredit(copy, colony.Id, 1, 4));
            Assert.Equal(h1, UpgradeValue.PerCreditHauler(copy, hauler.Id, 1));
            // Reading it changes nothing.
            Assert.Equal(V029.Dump(g.State), V029.Dump(copy.State));
        }

        /// <summary>
        /// v0.30.0 review: the Upgrades order is measured at the base economy, like every other
        /// measurement (Game.Verbs): a burn (x5) or a burn with a Trade Window (x10) scales the sale
        /// price and the gas sales, but not the return per credit, so the order never moves while one runs.
        /// </summary>
        [Fact]
        public void PerCreditIsTheSameBeforeAndDuringAnOverdrive()
        {
            long now; Colony colony;
            var g = V030.Boostable(out now, out colony);
            Assert.Equal(Err.Ok, g.SetAutoSell(Res.Ore, true, now));
            var hauler = V029.Hauler(g);
            long extractor = UpgradeValue.PerCredit(g, colony.Id, 1, 1);
            long harvester = UpgradeValue.PerCredit(g, colony.Id, 2, 1);
            long ship = UpgradeValue.PerCreditHauler(g, hauler.Id, 1);
            // The colony is hauler-bound here: the hauler level and the Harvester level (gas sold where
            // it is skimmed) add credits, the route price and the gas sales being what a burn scales.
            Assert.True(UpgradeValue.EarnsCredits(ship), "the hauler level earns credits (" + ship + ")");
            Assert.True(UpgradeValue.EarnsCredits(harvester), "the Harvester level earns credits (" + harvester + ")");

            g.State.OverdriveCharge = 600;
            Assert.Equal(Err.Ok, g.FireOverdrive(now));
            Assert.Equal(5000, g.SaleBoostPermille());
            Assert.NotEqual(g.Plan.FindRouteByShip(hauler.Id).BasePrice, g.Plan.FindRouteByShip(hauler.Id).Price);
            Assert.Equal(extractor, UpgradeValue.PerCredit(g, colony.Id, 1, 1));
            Assert.Equal(harvester, UpgradeValue.PerCredit(g, colony.Id, 2, 1));
            Assert.Equal(ship, UpgradeValue.PerCreditHauler(g, hauler.Id, 1));

            // A Trade Window on top (x10 in all).
            g.State.TradeEndMs = now + 60_000;
            Assert.Equal(Err.Ok, g.SetAutoSell(Res.Ore, true, now));   // a command rebuilds the plan
            Assert.Equal(10_000, g.SaleBoostPermille());
            Assert.Equal(extractor, UpgradeValue.PerCredit(g, colony.Id, 1, 1));
            Assert.Equal(harvester, UpgradeValue.PerCredit(g, colony.Id, 2, 1));
            Assert.Equal(ship, UpgradeValue.PerCreditHauler(g, hauler.Id, 1));
        }

        [Fact]
        public void TheScaledDivisionNeverOverflows()
        {
            Assert.Equal(6, UpgradeValue.MulDiv(4, 3, 2));
            Assert.Equal(0, UpgradeValue.MulDiv(0, 3, 2));
            Assert.Equal(0, UpgradeValue.MulDiv(5, 3, 0));
            // a * b past long: still close to the true value, and never negative.
            long big = UpgradeValue.MulDiv(long.MaxValue / 2, 6, 3);
            Assert.True(big > long.MaxValue / 2 && big <= long.MaxValue);
            Assert.Equal(long.MaxValue, UpgradeValue.MulDiv(long.MaxValue, long.MaxValue, 1));
            long a = 3_000_000_000_000L, b = 3_600_000_000L, c = 7_000_000_000_000L;
            long exact = (long)((System.Numerics.BigInteger)a * b / c);
            Assert.InRange(UpgradeValue.MulDiv(a, b, c), exact - exact / 1_000_000, exact);
        }

        // ------------------------------------------------------------------ the ladder past 10 (v0.31.0)

        /// <summary>
        /// Past level 10 the value follows the ladder's own factors (v0.31.0), read from
        /// GameConfig.Output: +10% a level, x1.5 at 15, 20 and 25. With no route the gain is ore that
        /// nothing sells yet (the other band), so the value is the output gained per credit.
        /// </summary>
        [Fact]
        public void PastTenAPlainLevelIsWorthItsTenPercentAndABreakpointItsFifty()
        {
            long now; Colony colony;
            var g = V031.WithColony(out now, out colony, (FacilityType.Generator, 25), (FacilityType.Extractor, 13), (FacilityType.Extractor, 14));
            Assert.Equal(Err.Ok, g.ClearRoute(V029.Hauler(g).Id, now));
            var def = g.Config.Facilities[FacilityType.Extractor];
            long plain = UpgradeValue.PerCredit(g, colony.Id, 1, 1);        // 13 -> 14
            long breakpoint = UpgradeValue.PerCredit(g, colony.Id, 2, 1);   // 14 -> 15 (Core Tap)
            Assert.False(UpgradeValue.EarnsCredits(plain));
            Assert.False(UpgradeValue.EarnsCredits(breakpoint));
            // value = output gained / price: the ratio of the two is the ratio of the ladder's gains over the prices.
            double expected = (double)(g.Config.Output(def, 15) - g.Config.Output(def, 14)) / g.FacilityCostCredits(def, 15)
                            / ((double)(g.Config.Output(def, 14) - g.Config.Output(def, 13)) / g.FacilityCostCredits(def, 14));
            double actual = (double)breakpoint / plain;
            Assert.InRange(actual, expected * 0.99, expected * 1.01);
            Assert.True(breakpoint > plain, "Core Tap (" + breakpoint + ") is worth more per credit than a plain level (" + plain + ")");
        }

        /// <summary>A ladder breakpoint of the colony's first Extractor still doubles its route cargo (v0.31.0), and that counts.</summary>
        [Fact]
        public void ALadderBreakpointStillCountsTheCargoItDoubles()
        {
            long now; Colony colony;
            var g = V031.WithColony(out now, out colony, (FacilityType.Generator, 25), (FacilityType.Extractor, 14));
            Assert.Equal(4_000, g.RouteCargoPermille(colony.Id, Res.Ore));
            long withRoute = UpgradeValue.PerCredit(g, colony.Id, 1, 1);
            var noRoute = V029.Clone(g);
            Assert.Equal(Err.Ok, noRoute.ClearRoute(V029.Hauler(noRoute).Id, now));
            long withoutRoute = UpgradeValue.PerCredit(noRoute, colony.Id, 1, 1);
            Assert.True(UpgradeValue.EarnsCredits(withRoute));
            Assert.False(UpgradeValue.EarnsCredits(withoutRoute));
            // A hauler level to Titan Hull is worth something on a route.
            Assert.True(UpgradeValue.PerCreditHauler(g, V029.Hauler(g).Id, 11) > 0);
        }
    }
}
