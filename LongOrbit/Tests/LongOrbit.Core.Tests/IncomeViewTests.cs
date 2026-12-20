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

        /// <summary>The opening through the rules: an outpost with a Generator and an Extractor, built, and no route yet.</summary>
        internal static Game WithExtractor(out long now, out Colony colony)
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 12345, T0);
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
    }
}
