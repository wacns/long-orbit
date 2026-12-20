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

        public static TheoryData<string> Fixtures()
        {
            var data = new TheoryData<string>();
            foreach (string file in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "Fixtures"), "save_*.json"))
                data.Add(Path.GetFileName(file));
            return data;
        }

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

        [Fact]
        public void AtLeastOneReleasedSaveIsCovered()
        {
            Assert.NotEmpty(Fixtures());
        }
    }
}
