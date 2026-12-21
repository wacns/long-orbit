using System;
using System.IO;
using System.Text.Json;
using Xunit;

namespace LongOrbit.Core.Tests
{
    /// <summary>
    /// Players keep their saves across updates. Each file in Fixtures was written by a released
    /// build; every later version has to load it and carry on. Add a fixture with each release
    /// that changes the saved state, and never edit an old one.
    /// </summary>
    public class SaveCompatibilityTests
    {
        private static readonly JsonSerializerOptions Json = new JsonSerializerOptions { IncludeFields = true };

        /// <summary>
        /// The opening saves (seed 12345, one colony, one route, two facilities): every save_*.json
        /// except the late ones below, whose shape is a week of play.
        /// </summary>
        public static TheoryData<string> Fixtures()
        {
            var data = new TheoryData<string>();
            foreach (string file in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "Fixtures"), "save_*.json"))
                if (!IsLate(file)) data.Add(Path.GetFileName(file));
            return data;
        }

        /// <summary>
        /// The late saves (v0.31.0): a week of engaged play (PacingSim seed 99 to day 8, the
        /// generator is in RefitTests), with the command station at level 10. verify.ps1 loads them
        /// by these names for its Refit phases.
        /// </summary>
        public static TheoryData<string> LateFixtures()
        {
            var data = new TheoryData<string>();
            foreach (string file in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "Fixtures"), "save_*.json"))
                if (IsLate(file)) data.Add(Path.GetFileName(file));
            return data;
        }

        private static bool IsLate(string file) { return Path.GetFileNameWithoutExtension(file).EndsWith("_late", StringComparison.Ordinal); }

        [Theory]
        [MemberData(nameof(Fixtures))]
        public void ReleasedSaveStillLoadsAndPlays(string fixture)
        {
            string text = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture));
            var state = JsonSerializer.Deserialize<GameState>(text, Json);
            var game = Game.FromState(GameConfig.CreateDefault(), state);
            Assert.NotNull(game);

            // What the player had must still be there.
            Assert.Equal(12345, game.State.UniverseSeed);
            Assert.Single(game.State.Colonies);
            Assert.Single(game.State.Routes);
            long credits = game.State.Credits;
            Assert.True(credits > 0);
            var colony = game.State.Colonies[0];
            Assert.True(game.FindBody(colony.BodyId).Surveyed);
            Assert.Equal(2, colony.Facilities.Count);

            // And the game must keep running from it.
            long later = game.State.LastSettledMs + 3600_000;
            var report = game.Settle(later, false);
            Assert.True(report.OreExtracted > 0);
            Assert.True(game.State.Credits >= credits);
            Assert.Equal(Err.Ok, game.Upgrade(colony.Id, 0, later));
        }

        /// <summary>A late save keeps everything it had and keeps earning and building from it.</summary>
        [Theory]
        [MemberData(nameof(LateFixtures))]
        public void ReleasedLateSaveStillLoadsAndPlays(string fixture)
        {
            string text = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture));
            var state = JsonSerializer.Deserialize<GameState>(text, Json);
            int colonies = state.Colonies.Count, ships = state.Ships.Count, systems = state.Systems.Count;
            var game = Game.FromState(GameConfig.CreateDefault(), state);
            Assert.NotNull(game);
            Assert.Equal(99, game.State.UniverseSeed);
            Assert.Equal(10, game.StationLevel());
            Assert.Equal(colonies, game.State.Colonies.Count);
            Assert.Equal(ships, game.State.Ships.Count);
            Assert.Equal(systems, game.State.Systems.Count);

            long later = game.State.LastSettledMs + 3600_000;
            long income = game.State.Stats.CreditsIncome;
            var report = game.Settle(later, false);
            Assert.True(report.CreditsEarned > 0);
            Assert.True(game.State.Stats.CreditsIncome > income);
            // The first facility with a level left to buy takes one more (credits granted: the
            // save banks for its next goal, which may cost more than it holds).
            game.State.Credits += 1_000_000_000L * Units.Credits;
            game.State.Station.Alloy += 10_000L * Units.Alloy;
            bool bought = false;
            foreach (var c in game.State.Colonies)
                foreach (var f in c.Facilities)
                    if (!bought && game.FacilityLevelPaid(c.Id, f.Slot) < game.Config.Facilities[f.Type].MaxLevel)
                    {
                        Assert.Equal(Err.Ok, game.UpgradeLevels(c.Id, f.Slot, 1, later));
                        bought = true;
                    }
            Assert.True(bought);
        }

        [Fact]
        public void AtLeastOneReleasedSaveIsCovered()
        {
            Assert.NotEmpty(Fixtures());
            Assert.Equal(2, LateFixtures().Count);
        }
    }
}
