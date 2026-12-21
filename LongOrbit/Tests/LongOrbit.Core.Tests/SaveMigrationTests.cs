using System;
using System.IO;
using System.Text.Json;
using LongOrbit.Client;
using Xunit;

namespace LongOrbit.Core.Tests
{
    /// <summary>
    /// The save loader accepts SaveVersion 1 to SaveMigration.CurrentVersion and migrates up
    /// (v0.29.0); anything else is refused. Old saves keep their opening as it was: no wait for a
    /// launch and never an Autopilot.
    ///
    /// How the v1 fixtures were made (before any v0.29.0 rule changed), so they are what a v0.27.1
    /// build writes:
    ///   git archive main LongOrbit/Client.Unity/Assets/LongOrbit/Core   (commit 2edca34, VERSION 0.27.1)
    /// unpacked into a scratch console project (net9.0, C# 9) that compiles those files unchanged and
    /// serializes GameState with System.Text.Json, IncludeFields = true (as these tests read it).
    /// Its Program.Opening(withRoute), with T0 = 1_800_000_000_000 and seed 12345:
    ///   NewGame(CreateDefault(), 12345, T0); survey the home worlds in order until one is
    ///   colonizable (StartSurvey, settle past SurveySeconds + 1 s, ClaimMission); ClaimContract;
    ///   EstablishOutpost; ClaimContract; Build Generator (slot 0) and Extractor (slot 1);
    ///   settle 20 s; ClaimContract (Power Up).
    ///   - Fixtures/migration/v1_opening_no_route.json: settle 15 s more and save (contract 4 of 16,
    ///     an Extractor working, no route: a v1 game mid-opening).
    ///   - Fixtures/save_v0.27.1.json: AssignRoute(hauler, colony, station, ore); settle 4 minutes;
    ///     ClaimContract (Supply Line); Upgrade the Extractor (slot 1) to level 2; settle 3 minutes and
    ///     save. Seed 12345, one colony, one route, two facilities, 1,282 credits: the shape
    ///     SaveCompatibilityTests asserts for every save_*.json.
    ///
    /// How the v2 fixture was made (v0.30.0), so it is what a v0.29.0 build writes: the same way,
    /// from main 68afa8d (VERSION 0.29.0, SaveVersion 2, RulesVersion 14), with T0 and seed 12345:
    ///   V029.ToPowerUp (the quick first survey, ClaimContract, EstablishOutpost, ClaimContract,
    ///   Build Generator and Extractor); grant 20,000 credits and 1,000 alloy; BuyHauler;
    ///   UpgradeLevels(extractor, 4); settle a minute at a time until the Extractor is level 5 (Twin
    ///   Drills; the Autopilot launched the first hauler on the way); settle 10 minutes and save.
    ///   - Fixtures/migration/v2_v029_breakpoint.json: two haulers (one on its route), Extractor
    ///     level 5, no v0.30.0 field at all.
    /// </summary>
    public class SaveMigrationTests
    {
        private static readonly JsonSerializerOptions Json = V029.Json;

        private static GameState Fixture(string relative)
        {
            string text = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", relative));
            return JsonSerializer.Deserialize<GameState>(text, Json);
        }

        [Fact]
        public void TheV027SaveLoadsAtTheCurrentVersionAndPlaysOn()
        {
            var state = Fixture("save_v0.27.1.json");
            Assert.Equal(1, state.SaveVersion);
            Assert.Equal(13, state.RulesVersion);
            var g = Game.FromState(GameConfig.CreateDefault(), state);
            Assert.NotNull(g);
            Assert.Equal(SaveMigration.CurrentVersion, g.State.SaveVersion);
            // v0.31.0: it keeps its rules version until its Refit is completed, then records the
            // rules that apply (it was recorded at load before).
            Assert.True(g.RefitDue);
            Assert.Equal(13, g.State.RulesVersion);
            g.CompleteRefit();
            Assert.Equal(GameConfig.CreateDefault().RulesVersion, g.State.RulesVersion);
            Assert.False(g.State.LaunchPending);
            Assert.Equal(0, g.AutopilotAtMs);
            Assert.Null(g.LaunchableHauler());
            foreach (var f in g.State.Colonies[0].Facilities) Assert.Equal(0, f.QueuedLevels);

            long later = g.State.LastSettledMs + 3600_000;
            long credits = g.State.Credits;
            var report = g.Settle(later, false);
            Assert.True(report.OreDelivered > 0);
            Assert.True(g.State.Credits > credits);
            Assert.Single(g.State.Routes);
            // The new commands work on it.
            var colony = g.State.Colonies[0];
            Assert.Equal(Err.Ok, g.UpgradeLevels(colony.Id, 0, Game.BuyMax, later));
            Assert.True(g.FindFacility(colony, 0).UpgradeEndMs > later);
        }

        [Fact]
        public void AnOldGameMidOpeningNeverGetsAnAutopilot()
        {
            var state = Fixture(Path.Combine("migration", "v1_opening_no_route.json"));
            Assert.Equal(1, state.SaveVersion);
            Assert.Empty(state.Routes);
            var g = Game.FromState(GameConfig.CreateDefault(), state);
            Assert.NotNull(g);
            Assert.False(g.State.LaunchPending);
            Assert.Equal(3, g.State.ContractIndex);   // Supply Line
            Assert.Null(g.LaunchableHauler());
            Assert.Equal(Err.NothingToDo, g.LaunchFirstHauler(g.State.LastSettledMs));

            // Hours later, still no route: the player launches it the old way.
            long later = g.State.LastSettledMs + 6 * 3600_000L;
            var report = g.Settle(later, false);
            Assert.Empty(g.State.Routes);
            Assert.Equal(0, g.AutopilotAtMs);
            Assert.DoesNotContain(report.Completed, l => l.StartsWith("Autopilot", StringComparison.Ordinal));
            var ui = new GuideUi { Tab = GuideTab.Fleet, SelectedBody = -1, FocusedBody = -1, SelectedSlot = -1, SelectedStar = -1, RouteShip = -1 };
            var t = Guide.Next(g, ui);
            Assert.Equal(GuideKind.Button, t.Kind);
            Assert.StartsWith("route-edit-", t.Button);

            var colony = g.State.Colonies[0];
            Assert.Equal(Err.Ok, g.AssignRoute(V029.Hauler(g).Id, colony.Id, 0, Res.Ore, later));
            g.Settle(later + 600_000, true);
            Assert.True(g.State.Stats.OreDelivered > 0);
        }

        [Fact]
        public void MigrationFillsInOnlyWhatNewerVersionsStore()
        {
            var state = Fixture("save_v0.27.1.json");
            // Odd values an edited or damaged v1 file might carry: the step sets the opening's
            // fields for an old game and never leaves a negative queue.
            state.LaunchPending = true;
            state.AutopilotAtMs = 123;
            state.Colonies[0].Facilities[1].QueuedLevels = -3;
            string before = V029.Dump(Fixture("save_v0.27.1.json"));
            Assert.True(SaveMigration.Migrate(state));
            Assert.Equal(SaveMigration.CurrentVersion, state.SaveVersion);
            Assert.False(state.LaunchPending);
            Assert.Equal(0, state.AutopilotAtMs);
            Assert.Equal(0, state.Colonies[0].Facilities[1].QueuedLevels);
            // The fixture had built something, so its player is owed the note on the new levels.
            Assert.True(state.RulesNoteDue);

            // Nothing else moves: the migrated fixture differs from the file only in the version and
            // the note's flag (v0.29.0 review: a returning player is told why levels 2 to 4 give less).
            // The v0.30.0 step (2 to 3) fills in only empty values, which is what the file reads as.
            // The v0.31.0 step (3 to 4) also sets the era shown: this game has progress at station
            // level 1, so it starts at the first era (EraShown 1, where the file reads 0).
            var plain = Fixture("save_v0.27.1.json");
            Assert.True(SaveMigration.Migrate(plain));
            Assert.Equal(before.Replace("\"SaveVersion\":1,", "\"SaveVersion\":4,").Replace("\"RulesNoteDue\":false", "\"RulesNoteDue\":true")
                               .Replace("\"EraShown\":0,", "\"EraShown\":1,"), V029.Dump(plain));
            // A second pass changes nothing, and the note, once seen, stays dismissed.
            Assert.True(SaveMigration.Migrate(plain));
            Assert.Equal(SaveMigration.CurrentVersion, plain.SaveVersion);
            var g = Game.FromState(GameConfig.CreateDefault(), plain);
            Assert.True(g.RulesNoteDue);
            g.DismissRulesNote();
            Assert.False(g.RulesNoteDue);
            Assert.True(SaveMigration.Migrate(g.State));
            Assert.False(g.State.RulesNoteDue);
        }

        /// <summary>A new game, and an older save that never built anything, get no note on the new levels.</summary>
        [Fact]
        public void TheRulesNoteIsOnlyForOlderGamesThatBuilt()
        {
            Assert.False(Game.NewGame(GameConfig.CreateDefault(), 12345, 1_800_000_000_000).RulesNoteDue);
            var state = Fixture("save_v0.27.1.json");
            foreach (var c in state.Colonies) c.Facilities.Clear();
            Assert.True(SaveMigration.Migrate(state));
            Assert.False(state.RulesNoteDue);
        }

        [Fact]
        public void OnlyVersionsOneToCurrentLoad()
        {
            Assert.False(SaveMigration.Migrate(null));
            foreach (int bad in new[] { int.MinValue, -1, 0, SaveMigration.CurrentVersion + 1, 999 })
            {
                var state = Fixture("save_v0.27.1.json");
                state.SaveVersion = bad;
                Assert.False(SaveMigration.Migrate(state));
                Assert.Equal(bad, state.SaveVersion);   // left as it was
                state = Fixture("save_v0.27.1.json");
                state.SaveVersion = bad;
                Assert.Null(Game.FromState(GameConfig.CreateDefault(), state));
            }
            for (int v = 1; v <= SaveMigration.CurrentVersion; v++)
            {
                var state = Fixture("save_v0.27.1.json");
                state.SaveVersion = v;
                Assert.NotNull(Game.FromState(GameConfig.CreateDefault(), state));
            }
            Assert.Null(Game.FromState(GameConfig.CreateDefault(), null));
            // The oldest save of all still loads.
            Assert.NotNull(Game.FromState(GameConfig.CreateDefault(), Fixture("save_v0.1.0.json")));
        }

        [Fact]
        public void ANewGameRoundTripsAtTheCurrentVersionAndKeepsItsWait()
        {
            long now, extractorEnd; Colony colony;
            var g = V029.ToPowerUp(null, out now, out colony, out extractorEnd);
            g.Settle(extractorEnd + 1000, true);
            Assert.True(g.AutopilotAtMs > 0);
            g.State.Credits += 10_000L * Units.Credits;
            g.State.Station.Alloy += 100L * Units.Alloy;
            Assert.Equal(Err.Ok, g.UpgradeLevels(colony.Id, 0, 3, extractorEnd + 1000));

            string text = V029.Dump(g.State);
            Assert.Contains("\"SaveVersion\":" + SaveMigration.CurrentVersion, text);
            Assert.Contains("\"LaunchPending\":true", text);
            Assert.Contains("\"AutopilotAtMs\":" + g.AutopilotAtMs, text);
            Assert.Contains("\"QueuedLevels\":2", text);
            var copy = Game.FromState(g.Config, JsonSerializer.Deserialize<GameState>(text, Json));
            Assert.Equal(text, V029.Dump(copy.State));
            Assert.NotNull(copy.LaunchableHauler());
            Assert.Equal(V029.Hauler(copy).Id, copy.LaunchableHauler().Id);

            // Both fire the Autopilot on the same tick and go on identically.
            long later = extractorEnd + 3600_000L;
            g.Settle(later, false);
            copy.Settle(later, false);
            Assert.Equal(V029.Dump(g.State), V029.Dump(copy.State));
            Assert.Single(copy.State.Routes);
        }

        [Fact]
        public void AFileWithoutTheNewFieldsReadsAsAnOldGame()
        {
            // A v1 file has no LaunchPending, AutopilotAtMs or QueuedLevels keys at all.
            string text = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "migration", "v1_opening_no_route.json"));
            Assert.DoesNotContain("LaunchPending", text);
            Assert.DoesNotContain("AutopilotAtMs", text);
            Assert.DoesNotContain("QueuedLevels", text);
            var state = JsonSerializer.Deserialize<GameState>(text, Json);
            Assert.False(state.LaunchPending);
            Assert.Equal(0, state.AutopilotAtMs);
            Assert.Equal(0, state.Colonies[0].Facilities[1].QueuedLevels);
        }

        // ------------------------------------------------------------------ v0.30.0: save version 3

        /// <summary>
        /// A v0.29.0 game with two haulers and Twin Drills has earned both verbs: they unlock the
        /// moment it loads, and its absence then charges Overdrive and banks Drift Caches.
        /// </summary>
        [Fact]
        public void TheV029SaveLoadsAsVersionThreeWithItsVerbsUnlocked()
        {
            var state = Fixture(Path.Combine("migration", "v2_v029_breakpoint.json"));
            Assert.Equal(2, state.SaveVersion);
            Assert.Equal(14, state.RulesVersion);
            long at = state.LastSettledMs;
            var g = Game.FromState(V030.Config(), state);
            Assert.NotNull(g);
            // v0.31.0: on to save version 4; the rules version is recorded once the Refit is completed.
            Assert.Equal(SaveMigration.CurrentVersion, g.State.SaveVersion);
            Assert.True(g.RefitDue);
            Assert.Equal(14, g.State.RulesVersion);
            Assert.Equal(2, g.CountHaulers());
            Assert.True(g.OverdriveUnlocked);
            Assert.Equal(at, g.State.OverdriveFromMs);
            Assert.Equal(300, g.State.OverdriveCharge);
            Assert.Equal(6, g.OverdriveNotchesFilled());
            Assert.True(g.TransientsUnlocked);
            Assert.Equal(at, g.State.TransientsFromMs);
            Assert.Equal(8, g.CatchesToGolden);
            Assert.False(g.CatchInFlight);
            Assert.Equal(0, g.DriftCacheCount);

            // Loading the saved game again changes nothing (the unlock is not repeated).
            string loaded = V029.Dump(g.State);
            var again = Game.FromState(V030.Config(), JsonSerializer.Deserialize<GameState>(loaded, Json));
            Assert.Equal(loaded, V029.Dump(again.State));

            // Two hours away: the gauge fills to its cap and the bank holds three comets (never caught: the tutorial rule).
            g.Settle(at + 2 * 3600_000L, false);
            Assert.Equal(1800, g.State.OverdriveCharge);
            Assert.True(g.OverdriveFull());
            Assert.Equal(3, g.OverdriveCharges());
            Assert.Equal(3, g.DriftCacheCount);
            foreach (var c in g.State.DriftCaches)
            {
                Assert.Equal(TransientKind.IceComet, c.Kind);
                Assert.InRange(c.Tier, 1, 3);
            }
            var now = g.CurrentTransient();
            Assert.True(now.Live);
            Assert.True(now.FromCache);
            Assert.True(now.Welcome);
            Assert.Equal(g.State.DriftCaches[0].Slot, now.Slot);
        }

        /// <summary>A v0.27.1 save (one hauler, Extractor level 2) migrates 1 to 2 to 3 and stays locked.</summary>
        [Fact]
        public void AVersionOneSaveLandsOnThree()
        {
            var state = Fixture("save_v0.27.1.json");
            Assert.Equal(1, state.SaveVersion);
            Assert.True(SaveMigration.Migrate(state));
            Assert.Equal(SaveMigration.CurrentVersion, state.SaveVersion);   // 3 in v0.30.0, 4 since v0.31.0
            var g = Game.FromState(V030.Config(), Fixture("save_v0.27.1.json"));
            Assert.Equal(SaveMigration.CurrentVersion, g.State.SaveVersion);
            Assert.Equal(1, g.CountHaulers());
            Assert.False(g.OverdriveUnlocked);
            Assert.False(g.TransientsUnlocked);
            g.Settle(g.State.LastSettledMs + 2 * 3600_000L, false);
            Assert.False(g.OverdriveUnlocked);
            Assert.False(g.TransientsUnlocked);
            Assert.Equal(0, g.State.OverdriveCharge);
            Assert.Equal(0, g.DriftCacheCount);
            Assert.False(g.CurrentTransient().Live);
            Assert.Equal(Err.NotAllowed, g.FireOverdrive(g.State.LastSettledMs));
            Assert.Equal(Err.NotAllowed, g.CatchTransient(g.State.LastSettledMs));
        }

        /// <summary>A v2 file has none of the v0.30.0 keys, and reads as empty verbs.</summary>
        [Fact]
        public void AFileWithoutTheV030FieldsReadsAsAnOldGame()
        {
            string text = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "migration", "v2_v029_breakpoint.json"));
            foreach (string key in new[] { "Overdrive", "TradeEndMs", "Transient", "DriftCaches", "LastCatchMs", "CatchesToGolden", "\"Catch\"", "CreditsCaught", "CreditsBoostExtra", "Caught" })
                Assert.DoesNotContain(key, text);
            Assert.Contains("\"SaveVersion\":2,", text);
            var state = JsonSerializer.Deserialize<GameState>(text, Json);
            Assert.Equal(0, state.OverdriveFromMs + state.OverdriveCharge + state.OverdriveEndMs + state.TradeEndMs);
            Assert.Equal(0, state.TransientsFromMs + state.TransientsDecided + state.TransientCaughtPlus1 + state.LastCatchMs);
            Assert.Equal(0, state.CatchesToGolden);
            Assert.NotNull(state.DriftCaches);
            Assert.Empty(state.DriftCaches);
            Assert.NotNull(state.Catch);
            Assert.Equal(0, state.Catch.ReturnMs);
            Assert.Equal(0, state.Stats.TransientsCaught + state.Stats.CreditsBoostExtra);
            // Version 2 with every v0.30.0 field damaged or missing still loads.
            state.DriftCaches = null;
            state.Catch = null;
            state.OverdriveCharge = -5;
            var g = Game.FromState(V030.Config(), state);
            Assert.NotNull(g);
            Assert.NotNull(g.State.Catch);
            Assert.NotNull(g.State.DriftCaches);
            Assert.Equal(300, g.State.OverdriveCharge);
        }

        // ------------------------------------------------------------------ v0.31.0: save version 4

        /// <summary>
        /// A v0.30.0 save (version 3) migrates to 4: a game with progress is one era behind its
        /// station (station 3 and 7: era 1 shown; station 12: era 2, so the Refit card plays the
        /// Citadel pull-back once), a game without progress starts at the first era; the board is
        /// empty, the kind rates 0, no Expansion, no breakpoint seen, and nothing else changes.
        /// Fixture: Fixtures/migration/v3_station12_commission.json (how it was made: RefitTests).
        /// </summary>
        [Fact]
        public void V3SavesMigrateTo4()
        {
            string file = Path.Combine("migration", "v3_station12_commission.json");
            var state = Fixture(file);
            Assert.Equal(3, state.SaveVersion);
            Assert.Equal(12, state.StationLevel);
            string before = V029.Dump(Fixture(file));
            Assert.Contains("\"EraShown\":0,", before);
            Assert.True(SaveMigration.Migrate(state));
            Assert.Equal(4, state.SaveVersion);
            Assert.Equal(2, state.EraShown);
            Assert.Empty(state.CommissionBoard);
            Assert.Equal(new long[4], state.CommissionKindRate);
            Assert.Empty(state.MilestoneTerms);
            Assert.Equal(0, state.ExpansionsDone + state.ExpansionEndMs + state.LadderSeenMask);
            // Field by field: only the version and the era shown moved.
            Assert.Equal(before.Replace("\"SaveVersion\":3,", "\"SaveVersion\":4,").Replace("\"EraShown\":0,", "\"EraShown\":2,"), V029.Dump(state));
            Assert.True(SaveMigration.Migrate(state));   // a second pass changes nothing
            Assert.Equal(2, state.EraShown);

            foreach (var station in new[] { 1, 3, 5, 6, 7, 9, 10, 14, 15 })
            {
                var s = Fixture(file);
                s.StationLevel = station;
                Assert.True(SaveMigration.Migrate(s));
                int era = Game.StationEra(GameConfig.CreateDefault(), station);
                Assert.Equal(System.Math.Max(1, era - 1), s.EraShown);
            }
            // Without progress (no contract claimed, no colony): the first era.
            var empty = Fixture(file);
            empty.ContractIndex = 0;
            empty.Colonies.Clear();
            Assert.True(SaveMigration.Migrate(empty));
            Assert.Equal(1, empty.EraShown);
            // Damaged lists are rebuilt.
            var damaged = Fixture(file);
            damaged.CommissionBoard = null;
            damaged.CommissionKindRate = new long[2];
            damaged.MilestoneTerms = null;
            Assert.True(SaveMigration.Migrate(damaged));
            Assert.NotNull(damaged.CommissionBoard);
            Assert.Equal(4, damaged.CommissionKindRate.Length);
            Assert.NotNull(damaged.MilestoneTerms);
        }

        /// <summary>A file of version 3 has none of the v0.31.0 keys, and reads as empty.</summary>
        [Fact]
        public void AFileWithoutTheV031FieldsReadsAsAnOldGame()
        {
            string text = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "migration", "v3_station12_commission.json"));
            foreach (string key in new[] { "CommissionBoard", "CommissionKindRate", "MilestoneTerms", "EraShown", "ExpansionsDone", "ExpansionEndMs", "LadderSeenMask" })
                Assert.DoesNotContain(key, text);
            var g = Game.FromState(GameConfig.CreateDefault(), JsonSerializer.Deserialize<GameState>(text, Json));
            Assert.NotNull(g);
            Assert.Equal(SaveMigration.CurrentVersion, g.State.SaveVersion);
            Assert.True(g.RefitDue);
            Assert.Equal(3, g.EraPending());
        }

        /// <summary>Every released save, from v0.1.0 on, still loads through every step to version 4.</summary>
        [Fact]
        public void EveryFixtureLoadsThroughEveryStep()
        {
            var files = new[]
            {
                "save_v0.1.0.json", "save_v0.27.1.json", "save_v0.29.0_late.json", "save_v0.30.0_late.json",
                Path.Combine("migration", "v1_opening_no_route.json"), Path.Combine("migration", "v2_v029_breakpoint.json"),
                Path.Combine("migration", "v3_station12_commission.json"),
            };
            foreach (var file in files)
            {
                var g = Game.FromState(GameConfig.CreateDefault(), Fixture(file));
                Assert.NotNull(g);
                Assert.Equal(4, g.State.SaveVersion);
                Assert.True(g.State.EraShown >= 1, file);
                g.Settle(g.State.LastSettledMs + 3600_000L, false);
                g.CompleteRefit();
                Assert.Equal(GameConfig.LadderRulesVersion, g.State.RulesVersion);
            }
        }
    }
}
