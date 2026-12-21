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
    }
}
