using System;
using System.IO;
using System.Text.Json;
using Xunit;

namespace LongOrbit.Core.Tests
{
    /// <summary>
    /// The Refit (v0.31.0, Game.Refit.cs): once per older save with progress, the time away is
    /// settled at the old sale and sink prices, then the client switches the rules on and shows the
    /// jump.
    ///
    /// How the late fixtures were made (before any v0.31.0 rule changed), so they are what a
    /// released build writes after a week of engaged play:
    ///   git archive v0.29.0 LongOrbit/Client.Unity/Assets/LongOrbit/Core
    ///       LongOrbit/Client.Unity/Assets/LongOrbit/Client/Guide.cs LongOrbit/Tests | tar -x -C scratch
    /// (VERSION 0.29.0, SaveVersion 2, RulesVersion 14), and the same from the v0.30.0 tag (its Core
    /// and tests are byte-identical to feature/v030: SaveVersion 3, RulesVersion 15), each with this
    /// throwaway test added to the unpacked test project and run once:
    ///   var json = new JsonSerializerOptions { IncludeFields = true };
    ///   PacingResult r = null;
    ///   int day = 8;
    ///   for (; day &lt;= 12; day++)
    ///   {
    ///       r = PacingSim.Run(99, day, PlayerProfile.Engaged);
    ///       if (r.Game.StationLevel() &gt;= 10) break;
    ///   }
    ///   File.WriteAllText(outPath, JsonSerializer.Serialize(r.Game.State, json));
    ///   Assert.Equal(10, r.Game.StationLevel());
    /// Both reached station 10 on day 8 (seed 99, engaged; 7 colonies, 13 ships, contract 93, a
    /// commission in flight, systems up to index 127):
    ///   - Fixtures/save_v0.29.0_late.json   (v0.29.0: SaveVersion 2, RulesVersion 14)
    ///   - Fixtures/save_v0.30.0_late.json   (v0.30.0: SaveVersion 3, RulesVersion 15)
    ///   - Fixtures/migration/v3_station12_commission.json: save_v0.30.0_late.json by hand with
    ///     "StationLevel":10 changed to 12 (a v0.30.0 save with its commission in flight, for the
    ///     version 3 to 4 step).
    /// verify.ps1 copies the two late saves by these names for its Refit phases.
    /// </summary>
    public class RefitTests
    {
        private static readonly JsonSerializerOptions Json = V029.Json;

        internal static GameState Fixture(string relative)
        {
            string text = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", relative));
            return JsonSerializer.Deserialize<GameState>(text, Json);
        }

        [Fact]
        public void TheLateFixturesAreWhatTheReleasedBuildsWrote()
        {
            var v029 = Fixture("save_v0.29.0_late.json");
            Assert.Equal(2, v029.SaveVersion);
            Assert.Equal(14, v029.RulesVersion);
            Assert.Equal(10, v029.StationLevel);
            var v030 = Fixture("save_v0.30.0_late.json");
            Assert.Equal(3, v030.SaveVersion);
            Assert.Equal(15, v030.RulesVersion);
            Assert.Equal(10, v030.StationLevel);
            var v3 = Fixture(Path.Combine("migration", "v3_station12_commission.json"));
            Assert.Equal(3, v3.SaveVersion);
            Assert.Equal(12, v3.StationLevel);
            Assert.True(v3.ContractIndex >= 16);
            Assert.Equal(v3.ContractIndex + 1, v3.CommissionFor);   // its commission is in flight
        }

        private static Game Load(string fixture) { return Game.FromState(GameConfig.CreateDefault(), Fixture(fixture)); }

        private const string V029Late = "save_v0.29.0_late.json", V030Late = "save_v0.30.0_late.json";

        [Fact]
        public void AnOldSaveWithProgressIsDueARefit()
        {
            foreach (var fixture in new[] { V029Late, V030Late, "save_v0.27.1.json", "save_v0.1.0.json" })
            {
                var state = Fixture(fixture);
                int rules = state.RulesVersion;
                var g = Game.FromState(GameConfig.CreateDefault(), state);
                Assert.True(g.RefitDue, fixture);
                Assert.Equal(rules, g.State.RulesVersion);   // kept until the switch
            }
        }

        [Fact]
        public void ANewOrEmptySaveIsNot()
        {
            var fresh = Game.NewGame(GameConfig.CreateDefault(), 12345, V031.T0);
            Assert.False(fresh.RefitDue);
            // An older save with nothing done: no contract claimed, no colony.
            var state = fresh.State;
            state.RulesVersion = 14;
            var g = Game.FromState(GameConfig.CreateDefault(), JsonSerializer.Deserialize<GameState>(V029.Dump(state), Json));
            Assert.False(g.RefitDue);
            Assert.Equal(16, g.State.RulesVersion);
            // Rules without the ladders never refit (a config from before them).
            var old = GameConfig.CreateDefault();
            old.RulesVersion = 15;
            Assert.False(Game.FromState(old, Fixture(V029Late)).RefitDue);
        }

        [Fact]
        public void ASaveFromRules16IsNot()
        {
            var g = Load(V030Late);
            g.CompleteRefit();
            var again = V031.Clone(g);
            Assert.False(again.RefitDue);
            Assert.Equal(16, again.State.RulesVersion);
        }

        [Fact]
        public void ASaveFromRules15WithProgressIsDue()
        {
            var state = Fixture(V030Late);
            Assert.Equal(15, state.RulesVersion);
            var g = Game.FromState(GameConfig.CreateDefault(), state);
            Assert.True(g.RefitDue);
            Assert.Equal(15, g.State.RulesVersion);
            Assert.Equal(15, g.CompleteRefit().FromRules);
            Assert.Equal(16, g.State.RulesVersion);
        }

        [Fact]
        public void TheAbsenceSellsAtTheOldPriceWhileRefitDue()
        {
            // The station's job from 9 to 10 finishes an hour into a nine-hour absence.
            var state = Fixture(V029Late);
            state.StationLevel = 9;
            state.StationUpgradeEndMs = state.LastSettledMs + V031.Hour;
            var g = Game.FromState(GameConfig.CreateDefault(), state);
            Assert.True(g.RefitDue);
            long at9 = g.MarketPrice(Res.Ore);
            g.Settle(g.State.LastSettledMs + 9 * V031.Hour, false);
            Assert.Equal(10, g.StationLevel());
            Assert.True(g.RefitDue);
            Assert.Equal(1000, g.SalePermilleNow(10));
            Assert.Equal(1000, g.SinkPricePermille());
            Assert.Equal(1000, g.SectorDepthPermilleNow());
            // Only the market bonus (+2% a level) moved, not the x2 sale.
            Assert.Equal(2_000L * (1000 + g.MarketBonusPermille(10)) / 1000, g.MarketPrice(Res.Ore));
            Assert.True(g.MarketPrice(Res.Ore) < at9 * 11 / 10);
            Assert.Equal(8_000_000, g.MegaStageCredits(1, 1000));
            // The switch: x2 from now on (and deep-space trade for the far sectors it reached).
            var report = g.CompleteRefit();
            Assert.False(g.RefitDue);
            Assert.Equal(2000L * g.SectorDepthPermilleNow() / 1000, g.SalePermilleNow(10));
            Assert.Equal(2_000L * (1000 + g.MarketBonusPermille(10)) * g.SalePermilleNow(10) / 1_000_000, g.MarketPrice(Res.Ore));
            Assert.Equal(3000, g.SinkPricePermille());
            Assert.True(report.SinksTripled);
            Assert.True(report.AwayCountedBefore);
        }

        [Fact]
        public void RefitBeforeTheSwitchIsSplitInvariant()
        {
            foreach (var fixture in new[] { V029Late, V030Late })
            {
                var g = Load(fixture);
                Assert.True(g.RefitDue);
                V031.AssertSplitInvariant(g, g.State.LastSettledMs + 9 * V031.Hour);
            }
        }

        [Fact]
        public void CompleteRefitDoublesTheSaleAndRecordsRules16()
        {
            foreach (var fixture in new[] { V029Late, V030Late })
            {
                var g = Load(fixture);
                g.Settle(g.State.LastSettledMs + 9 * V031.Hour, false);
                long rev = g.State.Revision;
                var report = g.CompleteRefit();
                Assert.Equal(fixture == V029Late ? 14 : 15, report.FromRules);
                Assert.Equal(16, report.ToRules);
                Assert.Equal(16, g.State.RulesVersion);
                Assert.True(g.State.Revision > rev);
                Assert.Equal(1000, report.SalePermilleBefore);
                Assert.Equal(2000, report.SalePermilleAfter);
                Assert.True(report.IncomeAfterPerSecond > report.IncomeBeforePerSecond, report.IncomeBeforePerSecond + " -> " + report.IncomeAfterPerSecond);
                Assert.True(report.ShowBefore);
                Assert.False(report.RulesNoteMerged);
                Assert.Equal(10, report.StationLevel);
                Assert.Equal(3, report.Era);
                Assert.True(report.SinksTripled);
                Assert.Equal(10, report.FacilityCapBefore);
                Assert.Equal(25, report.FacilityCapAfter);
                Assert.Equal(8, report.HaulerCapBefore);
                Assert.Equal(12, report.HaulerCapAfter);
                Assert.Equal(10, report.StationCapBefore);
                Assert.Equal(15, report.StationCapAfter);
                Assert.True(report.AwayCountedBefore);
                Assert.NotNull(report.CheaperLine);
                // One era behind after migration: the Refit card plays the Citadel pull-back once.
                Assert.Equal(2, g.State.EraShown);
                Assert.Equal(3, g.EraPending());
                Assert.Equal(report.IncomeAfterPerSecond, IncomeView.CreditsPerSecond(g));
            }
        }

        /// <summary>
        /// The board loaded with the old save is priced at the old sale (x1) and sink prices; the
        /// Refit prices the commissions after the one in flight again, so they are what a load of the
        /// refitted state would give, and their rewards follow the doubled income.
        /// </summary>
        [Fact]
        public void TheRefitPricesTheBoardAfterTheSwitch()
        {
            foreach (var fixture in new[] { V029Late, V030Late })
            {
                var g = Load(fixture);
                g.Settle(g.State.LastSettledMs + 9 * V031.Hour, false);
                int current = g.State.ContractIndex;
                var before = new System.Collections.Generic.Dictionary<int, long>();
                foreach (var t in g.State.CommissionBoard) before[t.Index] = t.Reward;
                Assert.Equal(3, before.Count);
                g.CompleteRefit();
                Assert.Equal(3, g.State.CommissionBoard.Count);
                var fresh = JsonSerializer.Deserialize<GameState>(V029.Dump(g.State), Json);
                fresh.CommissionBoard.RemoveAll(t => t.Index > current);
                var reloaded = Game.FromState(GameConfig.CreateDefault(), fresh);
                Assert.False(reloaded.RefitDue);
                foreach (var t in g.State.CommissionBoard)
                {
                    Assert.True(t.Index > current, fixture);
                    var r = reloaded.State.CommissionBoard.Find(x => x.Index == t.Index);
                    Assert.NotNull(r);
                    Assert.Equal(r.Target, t.Target);
                    Assert.Equal(r.Reward, t.Reward);
                    Assert.True(t.Reward >= before[t.Index], fixture + " commission " + t.Index + ": " + before[t.Index] + " -> " + t.Reward);
                }
            }
        }

        [Fact]
        public void FromStateTwiceIsIdempotent()
        {
            foreach (var fixture in new[] { V029Late, V030Late })
            {
                var g = Load(fixture);
                string once = V029.Dump(g.State);
                var twice = Game.FromState(GameConfig.CreateDefault(), JsonSerializer.Deserialize<GameState>(once, Json));
                Assert.Equal(once, V029.Dump(twice.State));
                Assert.True(twice.RefitDue);
                Assert.Equal(g.State.CommissionBoard.Count, twice.State.CommissionBoard.Count);
                Assert.Equal(3, g.State.CommissionBoard.Count);
            }
        }

        [Fact]
        public void AReloadAfterTheRefitDoesNotRefitAgain()
        {
            var g = Load(V029Late);
            g.Settle(g.State.LastSettledMs + V031.Hour, false);
            g.CompleteRefit();
            string dump = V029.Dump(g.State);
            var again = Game.FromState(GameConfig.CreateDefault(), JsonSerializer.Deserialize<GameState>(dump, Json));
            Assert.False(again.RefitDue);
            Assert.Equal(dump, V029.Dump(again.State));
            // A second CompleteRefit on a game with none due changes nothing.
            var report = again.CompleteRefit();
            Assert.Equal(dump, V029.Dump(again.State));
            Assert.Equal(report.IncomeBeforePerSecond, report.IncomeAfterPerSecond);
            Assert.False(report.AwayCountedBefore);
        }

        [Fact]
        public void ASaveWrittenBeforeTheSwitchRefitsAgainFromTheSameState()
        {
            var g = Load(V030Late);
            g.Settle(g.State.LastSettledMs + 3 * V031.Hour, false);
            string written = V029.Dump(g.State);   // the app killed before the switch
            Assert.Contains("\"RulesVersion\":15,", written);
            var reloaded = Game.FromState(GameConfig.CreateDefault(), JsonSerializer.Deserialize<GameState>(written, Json));
            Assert.True(reloaded.RefitDue);
            Assert.Equal(written, V029.Dump(reloaded.State));
            var a = g.CompleteRefit();
            var b = reloaded.CompleteRefit();
            Assert.Equal(V029.Dump(g.State), V029.Dump(reloaded.State));
            Assert.Equal(a.IncomeAfterPerSecond, b.IncomeAfterPerSecond);
            Assert.Equal(a.IncomeBeforePerSecond, b.IncomeBeforePerSecond);
        }

        [Fact]
        public void NothingIsPaidRetroactively()
        {
            var g = Load(V029Late);
            g.Settle(g.State.LastSettledMs + 9 * V031.Hour, false);
            long credits = g.State.Credits, income = g.State.Stats.CreditsIncome, rewarded = g.State.Stats.CreditsRewarded, alloy = g.State.Station.Alloy;
            g.CompleteRefit();
            Assert.Equal(credits, g.State.Credits);
            Assert.Equal(income, g.State.Stats.CreditsIncome);
            Assert.Equal(rewarded, g.State.Stats.CreditsRewarded);
            Assert.Equal(alloy, g.State.Station.Alloy);
        }

        [Fact]
        public void AV1SaveMergesTheRulesNoteAndShowsNoBefore()
        {
            var g = Load("save_v0.27.1.json");
            Assert.True(g.RefitDue);
            Assert.True(g.RulesNoteDue);
            var report = g.CompleteRefit();
            Assert.False(report.ShowBefore);
            Assert.True(report.RulesNoteMerged);
            Assert.Equal(13, report.FromRules);
            Assert.Equal(1000, report.SalePermilleBefore);
            Assert.Equal(1000, report.SalePermilleAfter);   // station level 1: no sale step yet
            Assert.False(report.SinksTripled);
            Assert.Equal(1, g.State.EraShown);
            Assert.Equal(0, g.EraPending());
            // The note itself is the card's to dismiss.
            Assert.True(g.RulesNoteDue);
        }

        [Fact]
        public void TheCheaperLineNamesAFacilityNowAffordable()
        {
            long now; Colony colony;
            var g = V031.WithColony(out now, out colony, (FacilityType.Generator, 10), (FacilityType.Extractor, 7));
            var extractor = g.Config.Facilities[FacilityType.Extractor];
            Assert.Equal(49_963, g.FacilityCostCredits(extractor, 8));
            Assert.Equal(71_375, GameConfig.PreLadderCostCredits(extractor, 8));
            g.State.Credits = 60_000L * Units.Credits;   // the new price of level 8, not the old one
            string line = g.RefitCheaperLine();
            Assert.Equal(Strings.F("hud.refit.cheaper_one", Strings.FacilityName(FacilityType.Extractor), Strings.ShortName(g.BodyName(colony.BodyId)), 8), line);
            Assert.Contains("Lv 8", line);
            // Rich enough for the old price too, or too poor for the new: the general line.
            g.State.Credits = 100_000L * Units.Credits;
            Assert.Equal(Strings.T("hud.refit.cheaper"), g.RefitCheaperLine());
            g.State.Credits = 40_000L * Units.Credits;
            Assert.Equal(Strings.T("hud.refit.cheaper"), g.RefitCheaperLine());
            // It counts from the level paid for: a queued level 8 makes level 9 the next.
            g.State.Credits = 60_000L * Units.Credits;
            g.FindFacility(colony, 1).QueuedLevels = 1;
            g.FindFacility(colony, 1).UpgradeEndMs = now + 1000;
            Assert.Equal(Strings.T("hud.refit.cheaper"), g.RefitCheaperLine());
        }

        [Fact]
        public void AnAbsenceUnderAMinuteIsNotCountedBefore()
        {
            var g = Load(V030Late);
            g.Settle(g.State.LastSettledMs + 30_000, true);
            Assert.False(g.CompleteRefit().AwayCountedBefore);
        }
    }
}
