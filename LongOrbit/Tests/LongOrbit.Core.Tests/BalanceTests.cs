using Xunit;

namespace LongOrbit.Core.Tests
{
    /// <summary>
    /// The price formulas of the v0.14.0 balance pass (docs/BALANCE.md): what changed, and that
    /// what the onboarding uses did not.
    /// </summary>
    public class BalanceTests
    {
        private const long T0 = 1_800_000_000_000;

        [Fact]
        public void FacilityPricesUpToLevelFiveAreUnchangedAndTripleEachLevelAfter()
        {
            var c = GameConfig.CreateDefault();
            foreach (var def in c.Facilities.Values)
            {
                for (int level = 1; level <= 10; level++)
                {
                    long before = GameConfig.GrowCeil(def.BaseCostCredits, def.CostGrowthPermille, level - 1);
                    long expected = level <= 5 ? before : GameConfig.GrowCeil(before, 3000, level - 5);
                    Assert.Equal(expected, c.CostCredits(def, level));
                }
            }
            var refinery = c.Facilities[FacilityType.Refinery];
            Assert.Equal(1837, c.CostCredits(refinery, 5));
            Assert.Equal(8820, c.CostCredits(refinery, 6));
            Assert.Equal(4_682_853, c.CostCredits(refinery, 10));
            // Alloy prices and build times are not part of the change.
            Assert.Equal(GameConfig.GrowCeil(refinery.BaseAlloyCost, 1600, 10 - refinery.AlloyFromLevel), c.CostAlloy(refinery, 10));
            Assert.Equal(GameConfig.GrowCeil(refinery.BuildSeconds, 1400, 9) * 1000, c.BuildMs(refinery, 10));
        }

        [Fact]
        public void StationLevelsUpToSixKeepTheirFirstSessionPrices()
        {
            var c = GameConfig.CreateDefault();
            for (int level = 2; level <= 6; level++)
                Assert.Equal(GameConfig.GrowCeil(1500, 1800, level - 2), c.StationUpgradeCredits(level));
            for (int level = 7; level <= 10; level++)
                Assert.True(c.StationUpgradeCredits(level) >= 3 * c.StationUpgradeCredits(level - 1) * 1800 / 1000);
        }

        private static Game AtCommission(int round, int kind)
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 7, T0);
            g.State.ContractIndex = g.Config.Contracts.Count + 4 * round + kind;
            return g;
        }

        [Fact]
        public void CommissionTargetsLevelOffButTheirTitlesKeepCounting()
        {
            int cap = GameConfig.CreateDefault().CommissionMaxSteps;
            Assert.Equal(18, cap);
            for (int kind = 0; kind < 4; kind++)
            {
                var below = AtCommission(cap - 1, kind).CurrentContract();
                var atCap = AtCommission(cap, kind).CurrentContract();
                var later = AtCommission(cap + 7, kind).CurrentContract();
                Assert.True(atCap.Target > below.Target);
                Assert.Equal(atCap.Target, later.Target);
                Assert.Equal(atCap.RewardCredits, later.RewardCredits);
                Assert.Equal(atCap.RewardData, later.RewardData);
                Assert.Equal(cap + 7, later.Round);
            }
            Assert.Equal("Alloy Shipment XIX", AtCommission(18, 0).CurrentContract().Title);
            Assert.Equal("Alloy Shipment XXVI", AtCommission(25, 0).CurrentContract().Title);
            Assert.Equal(33_669, AtCommission(30, 0).CurrentContract().Target);
        }

        [Fact]
        public void EveryMilestoneTargetFitsTheBaseColonyLimit()
        {
            // Architect: six colonies of four sites, without research or demolishing anything.
            var c = GameConfig.CreateDefault();
            var architect = Milestones.Find(14);
            Assert.Equal(MilestoneKind.FacilitiesBuilt, architect.Kind);
            Assert.True(architect.Target <= c.MaxColonies * c.TierSlots[2], "Architect needs " + architect.Target + " facilities");
        }
    }
}
