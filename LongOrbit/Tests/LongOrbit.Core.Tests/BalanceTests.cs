using System;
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

        /// <summary>
        /// Facility prices grow by the facility's own factor per level, and from level 6 on by
        /// UpgradeSteepGrowthPermille as well (v0.14.0). Since v0.29.0 levels 2-5 cost less (cost
        /// growth 1300, no alloy before level 6) so the first breakpoint comes in the first minutes,
        /// and levels 6-10 more (5000, was 3000) so the last one still takes days. The promise that
        /// the first levels keep their v0.14.0 prices is retired with the first hour's (BALANCE.md).
        /// v0.31.0 (renamed from LevelsUpToFiveAreCheapAndEachLevelAfterCostsFiveTimesMoreAgain, on
        /// purpose): levels 6 and 7 still cost five times more each, but levels 8-10 only three and
        /// a half times more (UpgradeEaseGrowthPermille), so they cost 30-66% less than in v0.29 and
        /// the ladder past 10 takes over the long climb. Levels 1-7 are unchanged.
        /// </summary>
        [Fact]
        public void LevelsUpToFiveAreCheapAndEachLevelAfterCostsFiveTimesMoreToLevel7ThenThreeAndAHalfToLevel10()
        {
            var c = GameConfig.CreateDefault();
            Assert.Equal(5000, c.UpgradeSteepGrowthPermille);
            Assert.Equal(3500, c.UpgradeEaseGrowthPermille);
            Assert.Equal(8, c.UpgradeEaseFromLevel);
            foreach (var def in c.Facilities.Values)
            {
                for (int level = 1; level <= 10; level++)
                {
                    long before = GameConfig.GrowCeil(def.BaseCostCredits, def.CostGrowthPermille, level - 1);
                    long expected = level <= 5 ? before : GameConfig.GrowCeil(before, 5000, Math.Min(level, 7) - 5);
                    if (level >= 8) expected = GameConfig.GrowCeil(expected, 3500, level - 7);
                    Assert.Equal(expected, c.CostCredits(def, level));
                    if (level <= 7) Assert.Equal(GameConfig.PreLadderCostCredits(def, level), c.CostCredits(def, level));
                    else Assert.True(c.CostCredits(def, level) < GameConfig.PreLadderCostCredits(def, level));
                }
                if (def.Type != FacilityType.Harvester) Assert.Equal(0, c.CostAlloy(def, 5));
            }
            var refinery = c.Facilities[FacilityType.Refinery];
            Assert.Equal(803, c.CostCredits(refinery, 5));          // 1,837 in v0.27
            Assert.Equal(5220, c.CostCredits(refinery, 6));         // 8,820
            Assert.Equal(3_199_553, c.CostCredits(refinery, 10));   // 9,328,125 in v0.29, 4,682,853 in v0.27
            // The Generator keeps its v0.27 cost growth (1500): a level 2 costs what it did.
            Assert.Equal(90, c.CostCredits(c.Facilities[FacilityType.Generator], 2));
            // Alloy from level 6 on, then growing as before; build times are not part of the change.
            Assert.Equal(GameConfig.GrowCeil(refinery.BaseAlloyCost, 1600, 10 - refinery.AlloyFromLevel), c.CostAlloy(refinery, 10));
            Assert.Equal(10, c.CostAlloy(refinery, 6));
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
