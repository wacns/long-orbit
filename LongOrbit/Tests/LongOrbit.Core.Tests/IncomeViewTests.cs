using Xunit;

namespace LongOrbit.Core.Tests
{
    /// <summary>
    /// The income readout's rates (Core/IncomeView.cs, v0.28.0): credits per second from sold
    /// station deliveries and gas, data per second from laboratories, and the time until a price
    /// is affordable. Games are played through the rules, the way GuideTests builds them.
    /// </summary>
    public class IncomeViewTests
    {
        private const long T0 = 1_800_000_000_000;

        internal static int BodyOfType(Game g, BodyType type)
        {
            var sys = g.GetSystem(0);
            for (int i = 0; i < sys.Traits.Count; i++) if (sys.Traits[i].Type == type) return sys.Layout.Bodies[i].Id;
            return -1;
        }

        internal static long Survey(Game g, int bodyId, long now)
        {
            Assert.Equal(Err.Ok, g.StartSurvey(bodyId, now));
            now += g.SurveySeconds(bodyId) * 1000L + 1000;
            g.Settle(now, true);
            Assert.Equal(Err.Ok, g.ClaimMission(g.FindMissionForBody(bodyId).Id, now));
            return now;
        }

        internal static int FirstHauler(Game g)
        {
            foreach (var s in g.State.Ships) if (s.Role == ShipRole.Hauler) return s.Id;
            return -1;
        }

        /// <summary>
        /// The opening through the rules: an outpost with a Generator and an Extractor, built, and no route yet.
        /// v0.29.0: the game is made with no first launch (AutopilotDelaySeconds = 0), so the minute
        /// waited here does not let the Autopilot put the starting hauler on a route; the waiting
        /// hauler and its Autopilot have their own fixtures (OpeningTests, BuyAmountTests).
        /// </summary>
        internal static Game WithExtractor(out long now, out Colony colony)
        {
            var config = GameConfig.CreateDefault();
            config.AutopilotDelaySeconds = 0;
            var g = Game.NewGame(config, 12345, T0);
            int rocky = BodyOfType(g, BodyType.Rocky);
            now = Survey(g, rocky, T0);
            Assert.Equal(Err.Ok, g.ClaimContract(now));
            Assert.Equal(Err.Ok, g.EstablishOutpost(rocky, now));
            Assert.Equal(Err.Ok, g.ClaimContract(now));
            colony = g.FindColonyOnBody(rocky);
            Assert.Equal(Err.Ok, g.Build(colony.Id, 0, FacilityType.Generator, now));
            Assert.Equal(Err.Ok, g.Build(colony.Id, 1, FacilityType.Extractor, now));
            now += 60_000; g.Settle(now, true);
            return g;
        }

        /// <summary>The first supply line: the starting hauler carries ore from the outpost to the station, and it sells.</summary>
        internal static Game WithFirstRoute(out long now, out Colony colony)
        {
            var g = WithExtractor(out now, out colony);
            Assert.Equal(Err.Ok, g.AssignRoute(FirstHauler(g), colony.Id, 0, Res.Ore, now));
            now += 5_000; g.Settle(now, true);
            return g;
        }

        [Fact]
        public void AFreshGameEarnsNothingAndAFreePriceIsAffordableNow()
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 12345, T0);
            var r = IncomeView.Measure(g);
            Assert.Equal(0, r.CreditsPerSecond);
            Assert.Equal(0, r.DataPerSecond);
            Assert.Equal(0, IncomeView.CreditsPerSecond(g));
            Assert.Equal(0, IncomeView.SecondsToAfford(g, 0, 0, 0));
            // 400 starting credits: 150 now, 1000 never (nothing earns).
            Assert.Equal(0, IncomeView.SecondsToAfford(g, 150, 0, 0));
            Assert.Equal(-1, IncomeView.SecondsToAfford(g, 1000, 0, 0));
            Assert.Equal(-1, IncomeView.SecondsToAfford(g, 0, 1, 0));
            Assert.Equal(-1, IncomeView.SecondsToAfford(g, 0, 0, 1));
        }

        [Fact]
        public void TheFirstHaulerCappedOreRouteSellsItsLoadEverySecond()
        {
            long now; Colony colony;
            var g = WithFirstRoute(out now, out colony);
            var rp = g.Plan.FindRouteByShip(FirstHauler(g));
            Assert.NotNull(rp);
            Assert.True(rp.Sold);
            // The extractor makes more than one level-1 hauler carries: the hauler is the limit.
            Assert.Equal(LimitReason.HaulerCapacity, rp.Limit);
            long perSecond = rp.Rate * rp.Price * (1000 / Units.TickMs);
            Assert.Equal(perSecond, IncomeView.CreditsPerSecond(g));
            Assert.True(perSecond > 0);
        }

        [Fact]
        public void TheReadoutMatchesTheFirstMinuteOfPlay()
        {
            // The storyboard's first docking: 60 ore a trip at 2 credits, shown per second.
            long now; Colony colony;
            var g = WithFirstRoute(out now, out colony);
            var rp = g.Plan.FindRouteByShip(FirstHauler(g));
            long trip = g.Config.HaulerCapacity(1) * Units.Ore / rp.RoundTripSeconds;
            Assert.Equal(trip, rp.Rate);
            long expected = trip * g.Config.OrePrice;
            Assert.Equal(expected, IncomeView.CreditsPerSecond(g));
            // With today's numbers (60 ore on a 75 s round trip at 2 credits) that reads "1.6", as
            // the storyboard has it; checked through the config so a balance change does not break it.
            Assert.Equal(Format.Compact(expected, Units.Credits), Format.Compact(IncomeView.CreditsPerSecond(g), Units.Credits));
            if (rp.RoundTripSeconds == 75 && g.Config.HaulerCapacity(1) == 60 && g.Config.OrePrice == 2 * Units.Credits / Units.Ore)
                Assert.Equal("1.6", Format.Compact(IncomeView.CreditsPerSecond(g), Units.Credits));
            // Credits before and after the next 100 seconds of play agree with the readout.
            long before = g.State.Credits;
            now += 100_000; g.Settle(now, true);
            long earned = g.State.Credits - before;
            Assert.InRange(earned, expected * 99, expected * 101);
        }

        [Fact]
        public void ARouteThatOutrunsItsExtractorSellsWhatTheExtractorMakes()
        {
            long now; Colony colony;
            var g = WithExtractor(out now, out colony);
            g.State.Credits += 100_000L * Units.Credits;
            Assert.Equal(Err.Ok, g.BuyHauler(now));
            foreach (var s in g.State.Ships)
                if (s.Role == ShipRole.Hauler) Assert.Equal(Err.Ok, g.AssignRoute(s.Id, colony.Id, 0, Res.Ore, now));
            now += 5_000; g.Settle(now, true);
            var cp = g.Plan.FindColony(colony.Id);
            long carried = 0;
            foreach (var rp in g.Plan.Routes) carried += rp.Rate;
            Assert.True(carried > cp.ExtractRate, "two haulers should outrun one level-1 extractor");
            Assert.Equal(cp.ExtractRate * g.Config.OrePrice, IncomeView.CreditsPerSecond(g));
            Assert.Equal(cp.ExtractRate, IncomeView.Measure(g).OrePerSecond);
        }

        [Fact]
        public void WithAutoSellOffDeliveriesEarnNothing()
        {
            long now; Colony colony;
            var g = WithFirstRoute(out now, out colony);
            Assert.Equal(Err.Ok, g.SetAutoSell(Res.Ore, false, now));
            now += 2_000; g.Settle(now, true);
            Assert.Equal(0, IncomeView.CreditsPerSecond(g));
        }

        [Fact]
        public void DataPerSecondIsEveryLaboratorysRate()
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 12345, T0);
            int rocky = BodyOfType(g, BodyType.Rocky);
            long now = Survey(g, rocky, T0);
            var c = new Colony { Id = g.State.NextId++, BodyId = rocky };
            c.Facilities.Add(new Facility { Slot = 0, Type = FacilityType.Generator, Level = 3 });
            c.Facilities.Add(new Facility { Slot = 1, Type = FacilityType.Laboratory, Level = 1 });
            g.State.Colonies.Add(c);
            g = Game.FromState(g.Config, g.State);
            long lab = g.Plan.FindColony(c.Id).LabRate;
            Assert.True(lab > 0);
            Assert.Equal(lab * (1000 / Units.TickMs), IncomeView.DataPerSecond(g));
            Assert.Equal(lab * (1000 / Units.TickMs), IncomeView.Measure(g).DataPerSecond);

            // Data short by exactly 10 seconds of the lab.
            g.State.ResearchData = 0;
            long perSecond = IncomeView.DataPerSecond(g);
            long need = 10 * perSecond;
            long price = (need + Units.Data - 1) / Units.Data;   // display units, rounded up
            long expect = (price * Units.Data + perSecond - 1) / perSecond;
            Assert.Equal(expect, IncomeView.SecondsToAfford(g, 0, 0, price));
        }

        [Fact]
        public void GasHarvestersCountAsIncome()
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 12345, T0);
            int rocky = BodyOfType(g, BodyType.Rocky);
            long now = Survey(g, rocky, T0);
            var c = new Colony { Id = g.State.NextId++, BodyId = rocky };
            c.Facilities.Add(new Facility { Slot = 0, Type = FacilityType.Generator, Level = 5 });
            c.Facilities.Add(new Facility { Slot = 1, Type = FacilityType.Harvester, Level = 1 });
            g.State.Colonies.Add(c);
            g = Game.FromState(g.Config, g.State);
            long harvest = g.Plan.FindColony(c.Id).HarvestRate;
            Assert.True(harvest > 0);
            Assert.Equal(harvest * (1000 / Units.TickMs), IncomeView.CreditsPerSecond(g));
        }

        [Fact]
        public void SecondsToAffordRoundsUpAndTakesTheSlowestResource()
        {
            long now; Colony colony;
            var g = WithFirstRoute(out now, out colony);
            long rate = IncomeView.CreditsPerSecond(g);
            g.State.Credits = 0;
            long price = 1000;
            long expect = (price * Units.Credits + rate - 1) / rate;
            Assert.Equal(expect, IncomeView.SecondsToAfford(g, price, 0, 0));
            // Alloy is not coming in at all: never.
            Assert.Equal(-1, IncomeView.SecondsToAfford(g, price, 5, 0));
            // In hand already.
            g.State.Credits = price * Units.Credits;
            Assert.Equal(0, IncomeView.SecondsToAfford(g, price, 0, 0));
            Assert.Equal(0, IncomeView.SecondsToReach(5, 5, 0));
            Assert.Equal(-1, IncomeView.SecondsToReach(4, 5, 0));
            Assert.Equal(3, IncomeView.SecondsToReach(0, 5, 2));
            // A price beyond any balance does not overflow.
            Assert.True(IncomeView.SecondsToAfford(g, long.MaxValue, 0, 0) > 0);
        }

        /// <summary>A colony with a Generator, an Extractor and a Refinery (made by hand), the starting hauler carrying its alloy home.</summary>
        internal static Game WithAlloyRoute(out long now, out Colony colony)
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 12345, T0);
            int rocky = BodyOfType(g, BodyType.Rocky);
            now = Survey(g, rocky, T0);
            colony = new Colony { Id = g.State.NextId++, BodyId = rocky };
            colony.Facilities.Add(new Facility { Slot = 0, Type = FacilityType.Generator, Level = 5 });
            colony.Facilities.Add(new Facility { Slot = 1, Type = FacilityType.Extractor, Level = 3 });
            colony.Facilities.Add(new Facility { Slot = 2, Type = FacilityType.Refinery, Level = 1 });
            g.State.Colonies.Add(colony);
            g = Game.FromState(g.Config, g.State);
            colony = g.FindColony(colony.Id);
            Assert.Equal(Err.Ok, g.AssignRoute(FirstHauler(g), colony.Id, 0, Res.Alloy, now));
            now += 5_000; g.Settle(now, true);
            Assert.True(g.Plan.FindColony(colony.Id).RefineOutRate > 0);
            return g;
        }

        [Fact]
        public void AStationNearItsSellReserveStillFillsAtTheRouteRate()
        {
            // Review of v0.28.0: the alloy rate was averaged over ten minutes in which a station near
            // its reserve fills up, so every alloy ETA came out far too long.
            long now; Colony colony;
            var g = WithAlloyRoute(out now, out colony);
            Assert.Equal(Err.Ok, g.SetSellReserve(Res.Alloy, 50, now));
            g.State.Station.Alloy = 40 * Units.Alloy;
            var rates = IncomeView.Measure(g);
            long fill = rates.AlloyFillPerSecond(1);
            Assert.True(fill > 0, "the alloy route delivers");
            // The station keeps what comes in until it holds its 50: the rate is the route's, at once.
            Assert.Equal(fill, rates.AlloyPerSecond);
            Assert.Equal(IncomeView.SecondsToReach(40 * Units.Alloy, 45 * Units.Alloy, fill), IncomeView.SecondsToAfford(g, rates, 0, 45, 0));
            Assert.True(IncomeView.SecondsToAfford(g, rates, 0, 45, 0) < 600, "five alloy short at the route's rate is well under ten minutes");
            // Above the reserve the station never keeps it: no ETA, and alloy is what is short.
            Assert.Equal(-1, IncomeView.SecondsToAfford(g, rates, 0, 60, 0));
            Assert.Equal(Res.Alloy, IncomeView.ShortWithNoIncome(g, rates, 0, 60, 0));
            // At its reserve the station keeps nothing more: the readout is 0.
            g.State.Station.Alloy = 50 * Units.Alloy;
            Assert.Equal(0, IncomeView.Measure(g).AlloyPerSecond);
            // Kept unsold, it fills the same way up to the station's storage.
            Assert.Equal(Err.Ok, g.SetSellReserve(Res.Alloy, -1, now));
            g.State.Station.Alloy = 40 * Units.Alloy;
            var unsold = IncomeView.Measure(g);
            Assert.Equal(fill, unsold.AlloyPerSecond);
            Assert.Equal(IncomeView.SecondsToReach(40 * Units.Alloy, 60 * Units.Alloy, fill), IncomeView.SecondsToAfford(g, unsold, 0, 60, 0));
        }

        [Fact]
        public void KeptAlloyIsMeasuredSoTheRefineryReadsAsATrade()
        {
            // Review of v0.28.0: a refinery takes ore that used to sell, so credits per second drop;
            // the alloy it sends home is measured on its own (shown under the alloy balance).
            long now; Colony colony;
            var ore = WithFirstRoute(out now, out colony);
            Assert.Equal(0, IncomeView.Measure(ore).AlloyPerSecond);
            var alloy = WithAlloyRoute(out now, out colony);
            var rates = IncomeView.Measure(alloy);
            Assert.True(rates.AlloyPerSecond > 0, "alloy reaching the station is measured");
            Assert.Equal(rates.AlloyDeliveredPerSecond, rates.AlloyPerSecond);
        }

        [Fact]
        public void ARefineryWithNoAlloyRouteYetShowsWhatItMakes()
        {
            // Review of v0.28.0: between building the Refinery and hauling its alloy home, credits per
            // second fall and no alloy reaches the station; what the refinery makes is measured.
            long now; Colony colony;
            var g = WithFirstRoute(out now, out colony);
            long before = IncomeView.CreditsPerSecond(g);
            Assert.Equal(0, IncomeView.Measure(g).AlloyProducedPerSecond);
            g.State.Colonies[0].Facilities.Add(new Facility { Slot = 2, Type = FacilityType.Refinery, Level = 1 });
            g = Game.FromState(g.Config, g.State);
            now += 2_000; g.Settle(now, true);
            var rates = IncomeView.Measure(g);
            Assert.True(rates.CreditsPerSecond <= before);
            Assert.Equal(0, rates.AlloyPerSecond);
            Assert.True(rates.AlloyProducedPerSecond > 0, "the refinery's work is measured before any alloy is hauled");
        }

        [Fact]
        public void ShortWithNoIncomeNamesWhatIsMissing()
        {
            long now; Colony colony;
            var g = WithFirstRoute(out now, out colony);
            g.State.Credits = 0;
            g.State.ResearchData = 0;
            g.State.Station.Alloy = 0;
            var rates = IncomeView.Measure(g);
            Assert.True(rates.CreditsPerSecond > 0);
            Assert.Null(IncomeView.ShortWithNoIncome(g, rates, 100, 0, 0));
            Assert.Equal(Res.Alloy, IncomeView.ShortWithNoIncome(g, rates, 100, 10, 0));
            Assert.Equal(Res.Data, IncomeView.ShortWithNoIncome(g, rates, 100, 10, 10));
            var fresh = Game.NewGame(GameConfig.CreateDefault(), 12345, T0);
            Assert.Equal(Res.Credits, IncomeView.ShortWithNoIncome(fresh, IncomeView.Measure(fresh), 1000, 10, 10));
        }

        [Fact]
        public void MeasuringChangesNothing()
        {
            long now; Colony colony;
            var g = WithFirstRoute(out now, out colony);
            long credits = g.State.Credits, ore = colony.Inv.Ore, income = g.State.Stats.CreditsIncome, settled = g.State.LastSettledMs;
            var rp = g.Plan.FindRouteByShip(FirstHauler(g));
            long moved = rp.LastMoved;
            IncomeView.Measure(g);
            IncomeView.SecondsToAfford(g, 5000, 10, 10);
            Assert.Equal(credits, g.State.Credits);
            Assert.Equal(ore, colony.Inv.Ore);
            Assert.Equal(income, g.State.Stats.CreditsIncome);
            Assert.Equal(settled, g.State.LastSettledMs);
            Assert.Equal(moved, g.Plan.FindRouteByShip(FirstHauler(g)).LastMoved);
        }

        // ------------------------------------------------------------------ v0.30.0: honest ETAs during a burn

        /// <summary>Every rate is measured at the base economy: the same inside an Overdrive, a Trade Window or both.</summary>
        [Fact]
        public void MeasureIsTheSameInsideAndOutsideOverdrive()
        {
            long now; Colony colony;
            var g = V030.Boostable(out now, out colony);
            var outside = IncomeView.Measure(g);
            Assert.True(outside.CreditsPerSecond > 0);
            long eta = IncomeView.SecondsToAfford(g, 1_000_000, 0, 0);
            g.State.OverdriveCharge = 600;
            Assert.Equal(Err.Ok, g.FireOverdrive(now));
            Assert.Equal(5000, g.SaleBoostPermille());
            var inside = IncomeView.Measure(g);
            Assert.Equal(outside.CreditsPerSecond, inside.CreditsPerSecond);
            Assert.Equal(outside.AlloyPerSecond, inside.AlloyPerSecond);
            Assert.Equal(outside.OrePerSecond, inside.OrePerSecond);
            Assert.Equal(outside.DataPerSecond, inside.DataPerSecond);
            Assert.Equal(eta, IncomeView.SecondsToAfford(g, 1_000_000, 0, 0));
            // A Trade Window on top (x10 in all).
            g.State.TradeEndMs = now + 60_000;
            Assert.Equal(Err.Ok, g.SetAutoSell(Res.Ore, true, now));   // a command rebuilds the plan
            Assert.Equal(10_000, g.SaleBoostPermille());
            Assert.Equal(10 * g.Plan.FindRouteByShip(FirstHauler(g)).BasePrice, g.Plan.FindRouteByShip(FirstHauler(g)).Price);
            Assert.Equal(outside.CreditsPerSecond, IncomeView.Measure(g).CreditsPerSecond);
            Assert.Equal(eta, IncomeView.SecondsToAfford(g, 1_000_000, 0, 0));
        }

        [Fact]
        public void BoostedMultipliesOnlyTheDisplay()
        {
            long now; Colony colony;
            var g = V030.Boostable(out now, out colony);
            long rate = IncomeView.CreditsPerSecond(g);
            Assert.Equal(rate, IncomeView.Boosted(rate, g));
            Assert.Equal(rate, IncomeView.Boosted(rate, null));
            g.State.OverdriveCharge = 600;
            Assert.Equal(Err.Ok, g.FireOverdrive(now));
            Assert.Equal(5 * rate, IncomeView.Boosted(rate, g));
            Assert.Equal(-5 * rate, IncomeView.Boosted(-rate, g));
            Assert.Equal(0, IncomeView.Boosted(0, g));
            Assert.Equal(long.MaxValue, IncomeView.Boosted(long.MaxValue / 2, g));
            Assert.Equal(rate, IncomeView.CreditsPerSecond(g));   // the measure itself is unchanged
        }

        /// <summary>Balances near the limit of a long fall back to the plan's last tick: at the base price, too.</summary>
        [Fact]
        public void TheOverflowFallbackReadsBasePrices()
        {
            long now; Colony colony;
            var g = V030.Boostable(out now, out colony);
            long plain = IncomeView.CreditsPerSecond(g);
            g.State.OverdriveCharge = 600;
            Assert.Equal(Err.Ok, g.FireOverdrive(now));
            g.Settle(now + 2000, true);
            g.State.Credits = long.MaxValue - 1000;
            long expect = 0;
            foreach (var rp in g.Plan.Routes) if (rp.Sold && rp.DeliveredStatIdx >= 0) expect += rp.LastMoved * rp.BasePrice;
            foreach (var cp in g.Plan.Colonies) expect += cp.HarvestBase;
            Assert.True(expect > 0);
            Assert.Equal(expect * (1000 / Units.TickMs), IncomeView.CreditsPerSecond(g));
            Assert.Equal(plain, IncomeView.CreditsPerSecond(g));
        }
    }
}
