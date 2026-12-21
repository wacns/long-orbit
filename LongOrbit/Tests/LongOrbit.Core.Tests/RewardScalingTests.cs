using System;
using System.Text.Json;
using Xunit;

namespace LongOrbit.Core.Tests
{
    /// <summary>
    /// Rewards that grow with income (v0.31.0, design 2.8-2.9): the reward ramp (nothing scaled
    /// before hour 2, all of it from hour 6), the commission board (terms fixed by the command that
    /// opens each commission, never inside a settlement; progress carried into the next, up to four
    /// ready; a rate floor per kind; data halved), and milestone rewards fixed at the first command
    /// after the unlock, measured once per command with relief and the credits balance left out.
    /// </summary>
    public class RewardScalingTests
    {
        private const long T0 = V031.T0, Hour = V031.Hour;

        /// <summary>
        /// A colony that makes ore, alloy and data (two haulers: ore and alloy to the station, both
        /// sold), settled to <paramref name="hours"/> after the game started.
        /// </summary>
        private static Game Producing(double hours, out Colony colony)
        {
            long now;
            var g = V031.WithColony(out now, out colony, (FacilityType.Generator, 15), (FacilityType.Generator, 15),
                                    (FacilityType.Extractor, 12), (FacilityType.Refinery, 12), (FacilityType.Laboratory, 8));
            Assert.Equal(Err.Ok, g.BuyHauler(now));
            Ship second = null;
            foreach (var s in g.State.Ships) if (s.Role == ShipRole.Hauler && g.FindRouteByShip(s.Id) == null) second = s;
            Assert.Equal(Err.Ok, g.AssignRoute(second.Id, colony.Id, 0, Res.Alloy, now));
            Assert.Equal(Err.Ok, g.SetAutoSell(Res.Alloy, true, now));
            long end = T0 + (long)(hours * Hour);
            for (long t = now + Hour; t < end; t += Hour) g.Settle(t, true);
            g.Settle(end, true);
            return g;
        }

        /// <summary>The game moved to commission <paramref name="index"/> as a save would load it (board filled after the one in flight).</summary>
        private static Game AtCommission(Game g, int index)
        {
            g.State.ContractIndex = index;
            g.State.CommissionFor = 0;
            g.State.CommissionBoard.Clear();
            return V031.Clone(g);
        }

        private static void TableTerms(Game g, int index, out long target, out long credits, out long data)
        {
            int n = index - g.Config.Contracts.Count, steps = Math.Min(n / 4, g.Config.CommissionMaxSteps);
            long[] targets = { 150, 2500, 6000, 150 }, rewards = { 1200, 1000, 0, 1500 }, datas = { 40, 30, 80, 0 };
            int k = n % 4;
            target = GameConfig.GrowCeil(targets[k], g.Config.CommissionGrowthPermille, steps);
            credits = rewards[k] == 0 ? 0 : GameConfig.GrowCeil(rewards[k], g.Config.CommissionRewardGrowthPermille, steps);
            data = datas[k] == 0 ? 0 : GameConfig.GrowCeil(datas[k], g.Config.CommissionRewardGrowthPermille, steps);
        }

        /// <summary>Gives the current commission <paramref name="times"/> its target of progress.</summary>
        private static void Progress(Game g, long times)
        {
            var c = g.CurrentContract();
            long add = checked(c.Target * times);
            switch ((g.State.ContractIndex - g.Config.Contracts.Count) % 4)
            {
                case 0: g.State.Stats.AlloyDelivered += add * Units.Alloy; break;
                case 1: g.State.Stats.OreExtracted += add * Units.Ore; break;
                case 2: g.State.Stats.CreditsIncome += add * Units.Credits; break;
                default: g.State.Stats.DataProduced += add * Units.Data; break;
            }
        }

        [Fact]
        public void RampIsZeroBeforeHourTwoAndFullAtHourSix()
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 12345, T0);
            Assert.Equal(0, g.RewardRampPermille(T0 + Hour));
            Assert.Equal(0, g.RewardRampPermille(T0 + 2 * Hour));
            Assert.Equal(250, g.RewardRampPermille(T0 + 3 * Hour));
            Assert.Equal(500, g.RewardRampPermille(T0 + 4 * Hour));
            Assert.Equal(1000, g.RewardRampPermille(T0 + 6 * Hour));
            Assert.Equal(1000, g.RewardRampPermille(T0 + 60 * Hour));
        }

        [Fact]
        public void TheBoardHoldsFourTermsFixedWhenOpened()
        {
            Colony colony;
            var g = AtCommission(Producing(7, out colony), 16);
            // An index in flight from an older save has no board entry; the next three do.
            Assert.Equal(new[] { 17, 18, 19 }, g.State.CommissionBoard.ConvertAll(t => t.Index).ToArray());
            Progress(g, 1);
            Assert.Equal(Err.Ok, g.ClaimContract(g.State.LastSettledMs));
            Assert.Equal(17, g.State.ContractIndex);
            Assert.Equal(new[] { 17, 18, 19, 20 }, g.State.CommissionBoard.ConvertAll(t => t.Index).ToArray());
            var terms17 = g.State.CommissionBoard[0];
            Assert.Equal(terms17.Target, g.CurrentContract().Target);
            Assert.Equal(terms17.Reward, g.CurrentContract().RewardCredits);
            Assert.Equal(terms17.Data, g.CurrentContract().RewardData);

            // The terms survive a save and a later settlement unchanged.
            string json = V031.Dump(g.State);
            var back = Game.FromState(g.Config, JsonSerializer.Deserialize<GameState>(json, V029.Json));
            Assert.Equal(json, V031.Dump(back.State));
            long target = terms17.Target;
            back.Settle(back.State.LastSettledMs + 5 * Hour, true);
            Assert.Equal(target, back.State.CommissionBoard[0].Target);
            Assert.Equal(target, back.CurrentContract().Target);
        }

        [Fact]
        public void TermsAreNeverSetInsideSettle()
        {
            Colony colony;
            var g = AtCommission(Producing(7, out colony), 17);
            // The board deleted in memory (a load would fill it): settling across hours of commission
            // progress in one piece or seven never sets a term.
            var once = V031.Clone(g);
            var seven = V031.Clone(g);
            once.State.CommissionBoard.Clear();
            seven.State.CommissionBoard.Clear();
            long from = g.State.LastSettledMs, end = from + 6 * Hour;
            once.Settle(end, true);
            for (int i = 1; i <= 7; i++) seven.Settle(from + (end - from) * i / 7, true);
            Assert.Equal(V031.Dump(once.State), V031.Dump(seven.State));
            Assert.Empty(once.State.CommissionBoard);
            Assert.True(once.ContractReady());
            // A command fills it: the claim.
            Progress(once, 1);
            Assert.Equal(Err.Ok, once.ClaimContract(end));
            Assert.Equal(4, once.State.CommissionBoard.Count);
        }

        [Fact]
        public void ProgressCarriesIntoTheNextCommissionUpToFourReady()
        {
            Colony colony;
            var g = AtCommission(Producing(7, out colony), 16);
            Assert.Equal(0, g.CommissionsReady());
            Progress(g, 10);
            Assert.Equal(4, g.CommissionsReady());   // capped at the board's four
            for (int ready = 3; ready >= 0; ready--)
            {
                Assert.Equal(Err.Ok, g.ClaimContract(g.State.LastSettledMs));
                Assert.Equal(ready, g.CommissionsReady());
                if (ready > 0) Assert.True(g.ContractReady());
            }
            Assert.False(g.ContractReady());
            // Partly done: the share of the target carries over.
            Progress(g, 1);
            var c = g.CurrentContract();
            long extra = c.Target / 2;
            Assert.Equal(0, (g.State.ContractIndex - 16) % 4);   // 20: an Alloy commission
            g.State.Stats.AlloyDelivered += extra * Units.Alloy;
            Assert.Equal(Err.Ok, g.ClaimContract(g.State.LastSettledMs));
            var next = g.CurrentContract();
            long progress = next.Progress(g)[0];
            Assert.Equal(extra * next.Target / c.Target, progress);
        }

        [Fact]
        public void NoCarryBeforeHourSix()
        {
            Colony colony;
            var g = AtCommission(Producing(3, out colony), 16);
            Assert.True(g.RewardRampPermille(g.State.LastSettledMs) < 1000);
            Progress(g, 10);
            Assert.Equal(4, g.CommissionsReady());
            Assert.Equal(Err.Ok, g.ClaimContract(g.State.LastSettledMs));
            Assert.Equal(0, g.CommissionsReady());
            Assert.Equal(0, g.CurrentContract().Progress(g)[0]);
        }

        [Fact]
        public void TheTargetIs180MinutesOfTheKindsOutputWithTableFloor()
        {
            Colony colony;
            var g = AtCommission(Producing(7, out colony), 16);
            long income, alloy, ore, lab;
            g.MeasureRewardBasis(out income, out alloy, out ore, out lab);
            Assert.True(alloy > 0 && ore > 0 && lab > 0 && income > 0);
            long[] rates = { alloy / Units.Alloy, ore / Units.Ore, income / Units.Credits, lab / Units.Data };
            foreach (var terms in g.State.CommissionBoard)
            {
                int k = (terms.Index - 16) % 4;
                long tableTarget, tableCredits, tableData;
                TableTerms(g, terms.Index, out tableTarget, out tableCredits, out tableData);
                Assert.Equal(Math.Max(tableTarget, WeeklyEvents.RoundUpNice(rates[k] * 180 / 60)), terms.Target);
                Assert.Equal(rates[k], g.State.CommissionKindRate[k]);
            }
            // Early in a game (ramp 0) every kind gets its table target.
            var early = AtCommission(Producing(1.5, out colony), 16);
            foreach (var terms in early.State.CommissionBoard)
            {
                long tableTarget, tableCredits, tableData;
                TableTerms(early, terms.Index, out tableTarget, out tableCredits, out tableData);
                Assert.Equal(tableTarget, terms.Target);
                Assert.Equal(tableCredits, terms.Reward);
            }
        }

        [Fact]
        public void TheTargetRateNeverFallsBelow75PercentOfTheHighestForItsKind()
        {
            Colony colony;
            var g = AtCommission(Producing(7, out colony), 17);   // the board holds 18-20; 20 is an Alloy one
            long alloyRate = g.State.CommissionKindRate[0];
            Assert.True(alloyRate > 0);
            // The player takes the alloy route off just before the next Alloy commission opens.
            foreach (var s in g.State.Ships)
            {
                var r = g.FindRouteByShip(s.Id);
                if (r != null && r.Resource == Res.Alloy) Assert.Equal(Err.Ok, g.ClearRoute(s.Id, g.State.LastSettledMs));
            }
            long income, alloy, ore, lab;
            g.MeasureRewardBasis(out income, out alloy, out ore, out lab);
            Assert.Equal(0, alloy);
            for (int i = 17; i <= 20; i++)
            {
                Progress(g, 1);
                Assert.Equal(Err.Ok, g.ClaimContract(g.State.LastSettledMs));   // the claim of 20 opens 24, the next Alloy commission
            }
            long floor = alloyRate * 750 / 1000;
            Assert.Equal(alloyRate, g.State.CommissionKindRate[0]);   // the highest rate is kept, not the floor
            var terms24 = g.State.CommissionBoard.Find(t => t.Index == 24);
            Assert.Equal(WeeklyEvents.RoundUpNice(floor * 180 / 60), terms24.Target);
        }

        /// <summary>
        /// The exploit the floor exists for (review of v0.31.0): clearing every alloy route around each
        /// Alloy claim, round after round. The floor is a share of the highest rate measured, so the
        /// Alloy target falls one floor step once and then holds; it never compounds toward the table.
        /// </summary>
        [Fact]
        public void ClearingRoutesAroundEveryClaimNeverCompoundsTheFloor()
        {
            Colony colony;
            var g = AtCommission(Producing(7, out colony), 17);
            long alloyRate = g.State.CommissionKindRate[0];
            Assert.True(alloyRate > 0);
            var cleared = new System.Collections.Generic.List<int>();
            foreach (var s in g.State.Ships)
            {
                var r = g.FindRouteByShip(s.Id);
                if (r != null) { Assert.Equal(Err.Ok, g.ClearRoute(s.Id, g.State.LastSettledMs)); cleared.Add(s.Id); }
            }
            long income, alloy, ore, lab;
            g.MeasureRewardBasis(out income, out alloy, out ore, out lab);
            Assert.Equal(0, alloy);
            long oneStep = WeeklyEvents.RoundUpNice(alloyRate * 750 / 1000 * 180 / 60);
            // Five rounds of four commissions, every route off at every claim: Alloy commissions 24 to 36.
            var targets = new System.Collections.Generic.Dictionary<int, long>();
            for (int i = 17; i < 37; i++)
            {
                Progress(g, 1);
                Assert.Equal(Err.Ok, g.ClaimContract(g.State.LastSettledMs));
                foreach (var t in g.State.CommissionBoard) targets[t.Index] = t.Target;
            }
            for (int index = 24; index <= 36; index += 4)
            {
                Assert.True(targets.ContainsKey(index), "Alloy commission " + index + " never opened");
                Assert.True(targets[index] >= oneStep, "Alloy commission " + index + ": target " + targets[index] + " under one floor step " + oneStep);
            }
            Assert.Equal(alloyRate, g.State.CommissionKindRate[0]);
        }

        [Fact]
        public void RewardIs25To35MinutesWithTableFloorAndCeiling()
        {
            Colony colony;
            var g = Producing(7, out colony);
            long perHour = g.RewardBasisPerHour();
            Assert.True(perHour > 0);
            foreach (int index in new[] { 17, 19, 20, 23, 24, 40 })
            {
                var at = AtCommission(V031.Clone(g), index - 1);
                var terms = at.State.CommissionBoard.Find(t => t.Index == index);
                int minutes = index < 20 ? 25 : index < 24 ? 30 : 35;   // rounds 0, 1 and 2 on
                long tableTarget, tableCredits, tableData;
                TableTerms(at, index, out tableTarget, out tableCredits, out tableData);
                Assert.Equal(Math.Max(tableCredits, WeeklyEvents.RoundUpNice(perHour * minutes / 60)), terms.Reward);
            }
            // The ceiling.
            var capped = V031.Clone(g);
            capped.Config.CommissionRewardCeilingCredits = 3000;
            capped = AtCommission(capped, 17);
            foreach (var t in capped.State.CommissionBoard)
            {
                long tableTarget, tableCredits, tableData;
                TableTerms(capped, t.Index, out tableTarget, out tableCredits, out tableData);
                Assert.Equal(Math.Max(3000, tableCredits), t.Reward);
            }
        }

        [Fact]
        public void CreditsCommissionsNowPayCredits()
        {
            Colony colony;
            var g = AtCommission(Producing(7, out colony), 17);
            var credits18 = g.State.CommissionBoard.Find(t => t.Index == 18);
            long tableTarget, tableCredits, tableData;
            TableTerms(g, 18, out tableTarget, out tableCredits, out tableData);
            Assert.Equal(0, tableCredits);
            Assert.True(credits18.Reward > 0);
        }

        [Fact]
        public void CommissionDataIsHalfTheTable()
        {
            Colony colony;
            var g = AtCommission(Producing(7, out colony), 17);
            Progress(g, 1);
            Assert.Equal(Err.Ok, g.ClaimContract(g.State.LastSettledMs));
            foreach (var t in g.State.CommissionBoard)
            {
                long tableTarget, tableCredits, tableData;
                TableTerms(g, t.Index, out tableTarget, out tableCredits, out tableData);
                Assert.Equal((tableData + 1) / 2, t.Data);
            }
            Assert.Equal(20, g.State.CommissionBoard.Find(t => t.Index == 21).Data);   // Ore, round 1: the table's 39, halved and rounded up
        }

        [Fact]
        public void AnInFlightCommissionFromAnOlderSaveKeepsItsTableTerms()
        {
            var g = V031.Loaded(System.IO.Path.Combine("migration", "v3_station12_commission.json"));
            int index = g.State.ContractIndex;
            long tableTarget, tableCredits, tableData;
            TableTerms(g, index, out tableTarget, out tableCredits, out tableData);
            Assert.Null(g.State.CommissionBoard.Find(t => t.Index == index));
            Assert.Equal(tableTarget, g.CurrentContract().Target);
            Assert.Equal(tableCredits, g.CurrentContract().RewardCredits);
            Assert.Equal(tableData, g.CurrentContract().RewardData);
            Assert.Equal(new[] { index + 1, index + 2, index + 3 }, g.State.CommissionBoard.ConvertAll(t => t.Index).ToArray());
            // Loading it again adds nothing.
            Assert.Equal(V031.Dump(g.State), V031.Dump(V031.Clone(g).State));
        }

        // ------------------------------------------------------------------ milestones

        private static Game Unlocked(int milestone, out Colony colony)
        {
            var g = Producing(7, out colony);
            Assert.True(g.IsMilestoneUnlocked(milestone));
            Assert.False(g.IsMilestoneClaimed(milestone));
            return g;
        }

        [Fact]
        public void MilestoneRewardIsFrozenAtTheFirstCommandAfterUnlock()
        {
            Colony colony;
            var g = Unlocked(16, out colony);   // Pinnacle: a facility at level 10, tier 3, 90 minutes
            // Settlements fix nothing; the first command does.
            g.State.MilestoneTerms.Clear();
            g.Settle(g.State.LastSettledMs + 60_000, true);
            Assert.Empty(g.State.MilestoneTerms);
            long perHour = g.RewardBasisPerHour();
            long expected = Math.Max(10_000, WeeklyEvents.RoundUpNice(perHour * 90 / 60));
            long rev = g.State.Revision;
            Assert.Equal(Err.NothingToDo, g.ClearRoute(987654, g.State.LastSettledMs));   // even a refused command
            var term = g.State.MilestoneTerms.Find(t => t.Id == 16);
            Assert.NotNull(term);
            Assert.Equal(expected, term.Credits);
            Assert.True(g.State.Revision > rev);
            Assert.Equal(expected, g.MilestoneRewardCredits(16));
            Assert.Equal(90, g.MilestoneRewardMinutes(16));

            // Double the income (the station's sale), then claim: it pays the fixed value.
            g.State.StationLevel = 10;
            g = V031.Clone(g);
            Assert.True(g.RewardBasisPerHour() > perHour * 3 / 2);
            long credits = g.State.Credits, rewarded = g.State.Stats.CreditsRewarded;
            Assert.Equal(Err.Ok, g.ClaimMilestone(16, g.State.LastSettledMs));
            Assert.Equal(credits + expected * Units.Credits, g.State.Credits);
            Assert.Equal(rewarded + expected * Units.Credits, g.State.Stats.CreditsRewarded);
            Assert.Null(g.State.MilestoneTerms.Find(t => t.Id == 16));
            Assert.Equal(Err.AlreadyDone, g.ClaimMilestone(16, g.State.LastSettledMs));
        }

        /// <summary>
        /// The "N min of income" chip says what the fixed reward really is (review of v0.31.0): its
        /// minutes times the ramp it was fixed at, and nothing when the table value pays.
        /// </summary>
        [Fact]
        public void TheMinutesShownFollowTheRampTheRewardWasFixedAt()
        {
            Colony colony;
            var g = Unlocked(16, out colony);   // Pinnacle: 90 minutes
            g.State.MilestoneTerms.Clear();
            Assert.Equal(Err.NothingToDo, g.ClearRoute(987654, g.State.LastSettledMs));   // fixed at hour 7: full ramp
            var term = g.State.MilestoneTerms.Find(t => t.Id == 16);
            Assert.Equal(1000, term.RampPermille);
            Assert.Equal(90, g.MilestoneRewardMinutesNow(16));
            // The same reward fixed at hour 3 (ramp 250): 22 minutes, whatever the ramp is later.
            term.RampPermille = 250;
            Assert.Equal(22, g.MilestoneRewardMinutesNow(16));
            // The table value paying (a scaled value under it): no minutes at all.
            term.Credits = Milestones.Find(16).RewardCredits;
            Assert.Equal(0, g.MilestoneRewardMinutesNow(16));
            // Not yet fixed: the ramp a command now would use.
            g.State.MilestoneTerms.Clear();
            Assert.Equal(90, g.MilestoneRewardMinutesNow(16));
        }

        [Fact]
        public void FreezingSeveralMilestonesMeasuresOnce()
        {
            Colony colony;
            var g = Producing(7, out colony);
            g.State.MilestoneTerms.Clear();
            int scaled = 0;
            foreach (int id in g.State.MilestonesUnlocked)
                if (!g.IsMilestoneClaimed(id) && Milestones.Find(id).RewardMinutes > 0) scaled++;
            Assert.True(scaled >= 2, "milestones that scale: " + scaled);
            g = V031.Clone(g);
            int before = g.RewardBasisMeasurements;
            Assert.Equal(Err.NothingToDo, g.ClearRoute(987654, g.State.LastSettledMs));
            Assert.Equal(scaled, g.State.MilestoneTerms.Count);
            Assert.Equal(before + 1, g.RewardBasisMeasurements);
            // Claiming them all in a row (Collect all) measures nothing more.
            int after = g.RewardBasisMeasurements;
            foreach (var t in g.State.MilestoneTerms.ToArray()) Assert.Equal(Err.Ok, g.ClaimMilestone(t.Id, g.State.LastSettledMs));
            Assert.Equal(after, g.RewardBasisMeasurements);
        }

        [Fact]
        public void TheRewardBasisIgnoresReliefAndTheCreditsBalance()
        {
            Colony colony;
            var g = Producing(7, out colony);
            var rich = V031.Clone(g);
            var broke = V031.Clone(g);
            broke.State.Credits = 0;   // below the relief floor: the station would pay relief
            Assert.Equal(rich.RewardBasisPerHour(), broke.RewardBasisPerHour());
            // A game with no income at all has a basis of 0 even when relief would pay.
            var idle = Game.NewGame(GameConfig.CreateDefault(), 12345, T0);
            idle.State.Credits = 0;
            Assert.Equal(0, idle.RewardBasisPerHour());
        }

        [Fact]
        public void MilestoneTier1PaysTheTable()
        {
            Colony colony;
            var g = Producing(7, out colony);
            int tier1 = -1;
            foreach (int id in g.State.MilestonesUnlocked)
                if (!g.IsMilestoneClaimed(id) && Milestones.Find(id).Tier == 1) { tier1 = id; break; }
            Assert.True(tier1 > 0);
            var def = Milestones.Find(tier1);
            Assert.Equal(0, def.RewardMinutes);
            long credits = g.State.Credits;
            Assert.Equal(Err.Ok, g.ClaimMilestone(tier1, g.State.LastSettledMs));
            Assert.Equal(credits + def.RewardCredits * Units.Credits, g.State.Credits);
            Assert.Null(g.State.MilestoneTerms.Find(t => t.Id == tier1));
            Assert.Equal(def.RewardCredits, g.MilestoneRewardCredits(tier1));
            Assert.Equal(0, g.MilestoneRewardMinutes(tier1));
        }

        [Fact]
        public void EarlyMilestonesPayTheirTableAndRewardsOffPayTheTable()
        {
            // Before hour 2 the ramp is 0: a scaled milestone fixed then pays its table reward.
            Colony colony;
            var early = Producing(1.5, out colony);
            Assert.Equal(Err.NothingToDo, early.ClearRoute(987654, early.State.LastSettledMs));
            foreach (var t in early.State.MilestoneTerms) Assert.Equal(Milestones.Find(t.Id).RewardCredits, t.Credits);

            var config = GameConfig.CreateDefault();
            config.MilestoneRewardsScale = false;
            long now;
            var off = V031.WithColony(out now, out colony, config, (FacilityType.Generator, 10), (FacilityType.Extractor, 10));
            off.Settle(T0 + 7 * Hour, true);
            Assert.True(off.IsMilestoneUnlocked(16));
            Assert.Equal(Err.NothingToDo, off.ClearRoute(987654, off.State.LastSettledMs));
            Assert.Empty(off.State.MilestoneTerms);
            Assert.Equal(10_000, off.MilestoneRewardCredits(16));
            Assert.Equal(0, off.MilestoneRewardMinutes(16));
        }

        [Fact]
        public void NewLadderMilestonesUnlockAt15_20_25()
        {
            int[] ids = { Milestones.SummitId, Milestones.ZenithId, Milestones.ApexId };
            int[] levels = { 15, 20, 25 };
            int[] tiers = { 2, 3, 3 };
            int[] minutes = { 30, 90, 120 };
            for (int i = 0; i < 3; i++)
            {
                var def = Milestones.Find(ids[i]);
                Assert.Equal(MilestoneKind.FacilityLevel, def.Kind);
                Assert.Equal(levels[i], def.Target);
                Assert.Equal(tiers[i], def.Tier);
                Assert.Equal(minutes[i], def.RewardMinutes);
            }
            Assert.Equal("Summit", Strings.MilestoneName(Milestones.SummitId));
            Assert.Equal("Zenith", Strings.MilestoneName(Milestones.ZenithId));
            Assert.Equal("Apex", Strings.MilestoneName(Milestones.ApexId));
            for (int i = 0; i < 3; i++)
            {
                long now; Colony colony;
                var g = V031.WithColony(out now, out colony, (FacilityType.Generator, 10), (FacilityType.Extractor, levels[i] - 1));
                g.State.Station.Alloy = 100_000L * Units.Alloy;
                Assert.False(g.IsMilestoneUnlocked(ids[i]));
                Assert.Equal(Err.Ok, g.UpgradeLevels(colony.Id, 1, 1, now));
                var report = g.Settle(now + V031.Hour, true);
                Assert.True(g.IsMilestoneUnlocked(ids[i]));
                Assert.Contains(ids[i], report.Milestones);
                for (int j = i + 1; j < 3; j++) Assert.False(g.IsMilestoneUnlocked(ids[j]));
            }
        }

        [Fact]
        public void ApexIsReachable()
        {
            long now; Colony colony;
            var g = V031.WithColony(out now, out colony, (FacilityType.Generator, 25), (FacilityType.Harvester, 10));
            g.State.Credits = 1_000_000_000_000L * Units.Credits;
            g.State.Station.Alloy = 100_000L * Units.Alloy;
            Assert.Equal(Err.Ok, g.UpgradeLevels(colony.Id, 1, Game.BuyMax, now));
            g.Settle(now + 2 * 24 * V031.Hour, true);
            Assert.Equal(25, g.FindFacility(colony, 1).Level);
            Assert.True(g.IsMilestoneUnlocked(Milestones.ApexId));
            Assert.Equal(Err.Ok, g.ClaimMilestone(Milestones.ApexId, g.State.LastSettledMs));
        }

        [Fact]
        public void MilestoneCatalogueValidates()
        {
            Assert.Null(Milestones.Validate());
            Assert.Equal(47, Milestones.All.Count);
            foreach (var d in Milestones.All)
            {
                Assert.True(d.RewardMinutes >= 0);
                if (d.Id == Milestones.ApexId) Assert.Equal(120, d.RewardMinutes);
                else Assert.Equal(d.Tier == 1 ? 0 : d.Tier == 2 ? 30 : 90, d.RewardMinutes);
            }
        }
    }
}
