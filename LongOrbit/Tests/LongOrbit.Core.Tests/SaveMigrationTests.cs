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
        public void TheV027SaveLoadsAsVersionTwoAndPlaysOn()
        {
            var state = Fixture("save_v0.27.1.json");
            Assert.Equal(1, state.SaveVersion);
            Assert.Equal(13, state.RulesVersion);
            var g = Game.FromState(GameConfig.CreateDefault(), state);
            Assert.NotNull(g);
            Assert.Equal(2, g.State.SaveVersion);
            Assert.Equal(14, g.State.RulesVersion);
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
        public void MigrationFillsInOnlyWhatVersionTwoStores()
        {
            var state = Fixture("save_v0.27.1.json");
            // Odd values an edited or damaged v1 file might carry: the step sets the opening's
            // fields for an old game and never leaves a negative queue.
            state.LaunchPending = true;
            state.AutopilotAtMs = 123;
            state.Colonies[0].Facilities[1].QueuedLevels = -3;
            string before = V029.Dump(Fixture("save_v0.27.1.json"));
            Assert.True(SaveMigration.Migrate(state));
            Assert.Equal(2, state.SaveVersion);
            Assert.False(state.LaunchPending);
            Assert.Equal(0, state.AutopilotAtMs);
            Assert.Equal(0, state.Colonies[0].Facilities[1].QueuedLevels);
            // The fixture had built something, so its player is owed the note on the new levels.
            Assert.True(state.RulesNoteDue);

            // Nothing else moves: the migrated fixture differs from the file only in the version and
            // the note's flag (v0.29.0 review: a returning player is told why levels 2 to 4 give less).
            var plain = Fixture("save_v0.27.1.json");
            Assert.True(SaveMigration.Migrate(plain));
            Assert.Equal(before.Replace("\"SaveVersion\":1,", "\"SaveVersion\":2,").Replace("\"RulesNoteDue\":false", "\"RulesNoteDue\":true"), V029.Dump(plain));
            // A second pass changes nothing, and the note, once seen, stays dismissed.
            Assert.True(SaveMigration.Migrate(plain));
            Assert.Equal(2, plain.SaveVersion);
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
        public void ANewGameRoundTripsAsVersionTwoAndKeepsItsWait()
        {
            long now, extractorEnd; Colony colony;
            var g = V029.ToPowerUp(null, out now, out colony, out extractorEnd);
            g.Settle(extractorEnd + 1000, true);
            Assert.True(g.AutopilotAtMs > 0);
            g.State.Credits += 10_000L * Units.Credits;
            g.State.Station.Alloy += 100L * Units.Alloy;
            Assert.Equal(Err.Ok, g.UpgradeLevels(colony.Id, 0, 3, extractorEnd + 1000));

            string text = V029.Dump(g.State);
            Assert.Contains("\"SaveVersion\":2", text);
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
    }
}
