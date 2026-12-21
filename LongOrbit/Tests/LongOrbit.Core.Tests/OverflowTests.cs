using System;
using Xunit;
using Xunit.Abstractions;

namespace LongOrbit.Core.Tests
{
    /// <summary>
    /// Overflow headroom (v0.31.0, design 2.12 and audit 7): a maximal save settles a 36-hour
    /// absence without an OverflowException, the lifetime statistics saturate instead of throwing,
    /// and every quote and measurement still runs. Deep-space trade at its guard keeps every price
    /// inside a long.
    /// </summary>
    public class OverflowTests
    {
        private readonly ITestOutputHelper _out;

        public OverflowTests(ITestOutputHelper output) { _out = output; }

        /// <summary>
        /// The released v0.30.0 late save (a week of engaged play, seven colonies, sectors up to 9)
        /// pushed to the top of everything: every facility at its maximum, haulers at 12, the station
        /// at 15, all research, every megaproject, 25 Expansions, every world it can terraform done,
        /// 10^12 credits and a lifetime income one short of the statistics' cap.
        /// </summary>
        internal static Game Maximal()
        {
            var g = V031.Late();
            var s = g.State;
            foreach (var c in s.Colonies)
            {
                c.Tier = g.Config.MaxTier;
                foreach (var f in c.Facilities)
                {
                    f.Level = g.Config.Facilities[f.Type].MaxLevel;
                    f.UpgradeEndMs = 0;
                    f.QueuedLevels = 0;
                }
            }
            foreach (var ship in s.Ships) if (ship.Role == ShipRole.Hauler) ship.Level = g.Config.HaulerMaxLevel;
            s.StationLevel = g.Config.StationMaxLevel;
            s.StationUpgradeEndMs = 0;
            foreach (var r in s.Research) { r.Status = ResearchStatus.Done; r.EndMs = 0; }
            s.Megaprojects.Clear();
            foreach (var def in g.Config.Megaprojects) s.Megaprojects.Add(new MegaprojectState { Id = def.Id, Stages = def.StageCount });
            s.ExpansionsDone = 25;
            s.Terraforms.Clear();
            foreach (var c in s.Colonies)
                if (Game.CanBeTerraformed(g.FindBody(c.BodyId))) s.Terraforms.Add(new TerraformState { BodyId = c.BodyId, Stages = TerraformCatalog.StageCount });
            s.BuildQueue.Clear();
            s.Credits = 1_000_000_000_000L * Units.Credits;
            s.Stats.CreditsIncome = long.MaxValue / 4 - 1;
            s.AccrualBudgetTicks = 36 * 3600L * 1000 / Units.TickMs;
            return V031.Clone(g);
        }

        [Fact]
        public void AMaximalSaveSettles36HoursWithoutOverflow()
        {
            var g = Maximal();
            Assert.Equal(2000, g.ExpansionPermilleNow());
            Assert.Equal(4000, g.StationSalePermille(15));
            long perHour = g.RewardBasisPerHour();
            _out.WriteLine("maximal save: " + perHour.ToString("N0") + " credits an hour, sale " + g.SalePermilleNow(15) + " permille, deepest sector " + g.DeepestSector());
            // The guard covers the maximum of every capped source; deep-space trade has no designed
            // cap, so the guard is checked with it at its base.
            Assert.True(perHour * 1000 / g.SectorDepthPermilleNow() <= MultiplierBudget.MaxIncomePerHourWhole, perHour + " an hour");

            long start = g.State.LastSettledMs;
            var report = g.Settle(start + 36 * 3600_000L, false);
            Assert.True(report.CreditsEarned > 0);
            Assert.Equal(Game.StatCap, g.State.Stats.CreditsIncome);   // saturated, not thrown
            Assert.True(g.CreditsEarnedTotal() <= Game.StatCap);
            Assert.True(g.State.Credits > 1_000_000_000_000L * Units.Credits);

            // Everything that reads the economy still runs.
            Assert.NotNull(IncomeView.Measure(g));
            g.QuoteClimbAll();
            var colony = g.State.Colonies[0];
            g.QuoteFacilityUpgrade(colony.Id, 0, Game.BuyMax);
            foreach (var d in Milestones.All) g.MilestoneRewardCredits(d.Id);
            foreach (MultiplierSource source in Enum.GetValues(typeof(MultiplierSource))) g.MultiplierNowPermille(source);
            // The next board terms: claim the commission in flight.
            var c = g.CurrentContract();
            g.State.Stats.AlloyDelivered += c.Target * Units.Alloy;
            g.State.Stats.OreExtracted += c.Target * Units.Ore;
            g.State.Stats.DataProduced += c.Target * Units.Data;
            int index = g.State.ContractIndex;
            if (g.ContractReady()) Assert.Equal(Err.Ok, g.ClaimContract(g.State.LastSettledMs));
            foreach (var t in g.State.CommissionBoard)
            {
                Assert.True(t.Target > 0);
                Assert.InRange(t.Reward, 0, g.Config.CommissionRewardCeilingCredits);
            }
            // A sale of the whole station and a scaled milestone claim saturate too.
            g.State.Stats.CreditsRewarded = long.MaxValue / 4 - 1;
            Assert.Equal(Err.Ok, g.Sell(Res.Alloy, -1, g.State.LastSettledMs));
            Assert.Equal(Game.StatCap, g.State.Stats.CreditsIncome);
        }

        [Fact]
        public void SectorDepthAtGuardDoesNotOverflow()
        {
            var g = Maximal();
            g.Config.SectorDepthPermille = SectorDepthTests.Designed;   // shipped off; the guard is checked at the designed value
            int guard = g.Config.SectorDepthGuardSectors;
            g.State.Systems.Add(new SystemState { Index = (guard + 40) * GalaxyGenerator.SectorSize });
            Assert.Equal(guard + 40, g.DeepestSector());
            long depth = g.SectorDepthPermilleNow();
            Assert.Equal(GameConfig.GrowCeil(1000, g.Config.SectorDepthPermille, guard), depth);   // capped at the guard
            Assert.Equal(4000, g.StationSalePermille(15));
            Assert.Equal(2000, g.ExpansionPermilleNow());
            long sale = g.SalePermilleNow(15);
            Assert.Equal(4000L * 2000 * depth / 1_000_000, sale);
            // Every price and rate stays a long: market prices, gas, the plan and the multiplier rows.
            Assert.True(g.MarketPriceAt(Res.Ore, 15) > 0);
            Assert.True(g.MarketPriceAt(Res.Alloy, 15) > 0);
            Assert.True(g.HarvestRate(g.Config.Facilities[FacilityType.Harvester], 25) > 0);
            Assert.True(g.MultiplierNowPermille(MultiplierSource.SectorDepth) > 1000);
            var rebuilt = V031.Clone(g);   // RebuildPlan with every factor at its top
            Assert.True(rebuilt.MarketPrice(Res.Ore) > 0);
            // Past the guard nothing grows: a damaged save with an absurd sector reads the guard.
            g.State.Systems.Add(new SystemState { Index = int.MaxValue / 2 });
            Assert.Equal(depth, g.SectorDepthPermilleNow());
        }
    }
}
