using System;
using System.IO;
using System.Text;
using System.Text.Json;
using Xunit;

namespace LongOrbit.Core.Tests
{
    /// <summary>
    /// The save code (v0.32.0): a whole game as "LO1:" + base64(gzip(JSON)) + ":" + CRC-32. A code
    /// round-trips a real save exactly, one changed character reads as a damaged code (never as a
    /// different game), a code that is not ours or is empty is named as such, an old save in a code
    /// migrates like an old save file, and a save from a newer version is refused with its own line.
    /// The client parses the JSON with JsonUtility; these tests use System.Text.Json with fields, as
    /// the other save tests do.
    /// </summary>
    public class SaveCodeTests
    {
        private const long T0 = 1_800_000_000_000;
        private static readonly JsonSerializerOptions Json = new JsonSerializerOptions { IncludeFields = true };

        private static string Dump(GameState s) { return JsonSerializer.Serialize(s, Json); }

        private static Game Load(string json) { return Game.FromState(GameConfig.CreateDefault(), JsonSerializer.Deserialize<GameState>(json, Json)); }

        private static int BodyOfType(Game g, BodyType type)
        {
            var sys = g.GetSystem(0);
            for (int i = 0; i < sys.Traits.Count; i++) if (sys.Traits[i].Type == type) return sys.Layout.Bodies[i].Id;
            return -1;
        }

        /// <summary>The fixed-seed game a few commands in (a surveyed world, an outpost, two facilities) and an hour later.</summary>
        private static Game PlayedGame()
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 12345, T0);
            long now = T0;
            g.State.Credits = 50_000 * Units.Credits;   // TEST GRANT, so the commands never wait on income
            int rocky = BodyOfType(g, BodyType.Rocky);
            Assert.Equal(Err.Ok, g.StartSurvey(rocky, now));
            now += g.SurveySeconds(rocky) * 1000L + 1000;
            g.Settle(now, true);
            var mission = g.FindMissionForBody(rocky);
            Assert.Equal(Err.Ok, g.ClaimMission(mission.Id, now));
            Assert.Equal(Err.Ok, g.EstablishOutpost(rocky, now));
            int colony = g.FindColonyOnBody(rocky).Id;
            Assert.Equal(Err.Ok, g.Build(colony, 0, FacilityType.Generator, now));
            Assert.Equal(Err.Ok, g.Build(colony, 1, FacilityType.Extractor, now));
            now += 3600_000;
            g.Settle(now, true);
            return g;
        }

        /// <summary>A valid code of the played game, and its parts.</summary>
        private static string Code(out string payload, out string crc)
        {
            string code = SaveCode.Encode(Dump(PlayedGame().State));
            int split = code.LastIndexOf(':');
            payload = code.Substring(SaveCode.Prefix.Length, split - SaveCode.Prefix.Length);
            crc = code.Substring(split + 1);
            return code;
        }

        /// <summary>The same text with one character at <paramref name="index"/> replaced by another of the same kind.</summary>
        private static string ChangeAt(string text, int index)
        {
            char c = text[index];
            char other = c == 'A' ? 'B' : c == '0' ? '1' : c == 'a' ? 'b' : char.IsDigit(c) ? '0' : char.IsUpper(c) ? 'A' : 'a';
            return text.Substring(0, index) + other + text.Substring(index + 1);
        }

        [Fact]
        public void Crc32IsTheIeeeChecksum()
        {
            Assert.Equal(0xCBF43926u, SaveCode.Crc32(Encoding.ASCII.GetBytes("123456789")));
            Assert.Equal(0u, SaveCode.Crc32(new byte[0]));
            Assert.Equal(0u, SaveCode.Crc32(null));
        }

        [Fact]
        public void CodeHasThePrefixABase64PayloadAndAnEightDigitLowercaseChecksum()
        {
            string payload, crc;
            string code = Code(out payload, out crc);
            Assert.StartsWith("LO1:", code);
            Assert.Equal(SaveCode.Prefix, "LO1:");
            Assert.Matches("^[0-9a-f]{8}$", crc);
            Assert.Matches("^[A-Za-z0-9+/=]+$", payload);
            Assert.Equal(SaveCode.Crc32(Encoding.ASCII.GetBytes(payload)).ToString("x8"), crc);
            // Gzip makes the code shorter than the JSON it holds.
            Assert.True(code.Length < Dump(PlayedGame().State).Length, "the code is no shorter than its JSON");
        }

        [Fact]
        public void RealSaveRoundTripsExactlyAndLoadsTheSameGame()
        {
            var game = PlayedGame();
            string json = Dump(game.State);
            string code = SaveCode.Encode(json);
            string decoded;
            SaveCodeError error;
            Assert.True(SaveCode.TryDecode(code, out decoded, out error));
            Assert.Equal(SaveCodeError.None, error);
            Assert.Equal(json, decoded);

            // FromState may touch the state it is handed, so both sides go through it.
            var original = Load(json);
            var fromCode = Load(decoded);
            Assert.NotNull(fromCode);
            Assert.Equal(SaveCodeError.None, SaveCode.CheckState(fromCode.State));
            Assert.Equal(Dump(original.State), Dump(fromCode.State));
            Assert.Equal(SaveMigration.CurrentVersion, fromCode.State.SaveVersion);
        }

        [Fact]
        public void NonAsciiTextSurvivesTheRoundTrip()
        {
            string json = "{\"Name\":\"\u00c9llun \u2013 \u4e2d\u6587 \ud83d\ude80\"}";
            string decoded;
            SaveCodeError error;
            Assert.True(SaveCode.TryDecode(SaveCode.Encode(json), out decoded, out error));
            Assert.Equal(json, decoded);
        }

        [Fact]
        public void OneChangedCharacterInThePayloadIsABadChecksum()
        {
            string payload, crc;
            Code(out payload, out crc);
            foreach (int index in new[] { 0, payload.Length / 2, payload.Length - 3 })
            {
                string damaged = SaveCode.Prefix + ChangeAt(payload, index) + ":" + crc;
                string json;
                SaveCodeError error;
                Assert.False(SaveCode.TryDecode(damaged, out json, out error));
                Assert.Equal(SaveCodeError.BadChecksum, error);
                Assert.Null(json);
            }
        }

        [Fact]
        public void OneChangedCharacterInTheChecksumIsABadChecksum()
        {
            string payload, crc;
            Code(out payload, out crc);
            for (int index = 0; index < crc.Length; index++)
            {
                char c = crc[index];
                char other = c == '0' ? '1' : '0';
                string damaged = SaveCode.Prefix + payload + ":" + crc.Substring(0, index) + other + crc.Substring(index + 1);
                string json;
                SaveCodeError error;
                Assert.False(SaveCode.TryDecode(damaged, out json, out error));
                Assert.Equal(SaveCodeError.BadChecksum, error);
            }
        }

        [Fact]
        public void ACodeCutShortOrWithoutItsChecksumIsABadChecksum()
        {
            string payload, crc;
            string code = Code(out payload, out crc);
            foreach (string damaged in new[]
                     {
                         code.Substring(0, code.Length - 1),            // a digit of the checksum lost
                         code.Substring(0, code.Length / 2),            // cut in the middle of the payload
                         SaveCode.Prefix + payload,                      // no checksum at all
                         SaveCode.Prefix + payload + ":",                // an empty checksum
                         SaveCode.Prefix + payload + ":" + crc + "0",    // nine digits
                         SaveCode.Prefix + payload + ":zzzzzzzz",        // not hex
                         SaveCode.Prefix,                                // the prefix alone
                     })
            {
                string json;
                SaveCodeError error;
                Assert.False(SaveCode.TryDecode(damaged, out json, out error));
                Assert.Equal(SaveCodeError.BadChecksum, error);
            }
        }

        [Fact]
        public void TheChecksumMatchesInEitherCase()
        {
            string payload, crc;
            Code(out payload, out crc);
            string json;
            SaveCodeError error;
            Assert.True(SaveCode.TryDecode(SaveCode.Prefix + payload + ":" + crc.ToUpperInvariant(), out json, out error));
            Assert.Equal(SaveCodeError.None, error);
        }

        [Fact]
        public void AWrongPrefixOrRawJsonIsNotOurCode()
        {
            string payload, crc;
            string code = Code(out payload, out crc);
            string raw = Dump(PlayedGame().State);
            foreach (string other in new[] { "LO2:" + payload + ":" + crc, raw, "lo1:" + payload + ":" + crc, "hello" })
            {
                string json;
                SaveCodeError error;
                Assert.False(SaveCode.TryDecode(other, out json, out error));
                Assert.Equal(SaveCodeError.WrongPrefix, error);
                Assert.Null(json);
            }
        }

        [Fact]
        public void EmptyOrWhitespaceIsEmpty()
        {
            foreach (string blank in new[] { null, "", " ", "\n\t  \r\n" })
            {
                string json;
                SaveCodeError error;
                Assert.False(SaveCode.TryDecode(blank, out json, out error));
                Assert.Equal(SaveCodeError.Empty, error);
            }
        }

        [Fact]
        public void ACodeWrappedOverLinesAndSpacesStillDecodes()
        {
            string payload, crc;
            string code = Code(out payload, out crc);
            var wrapped = new StringBuilder("  \r\n");
            for (int i = 0; i < code.Length; i++)
            {
                wrapped.Append(code[i]);
                if (i % 60 == 59) wrapped.Append("\r\n");
                else if (i % 17 == 16) wrapped.Append(' ');
                else if (i % 29 == 28) wrapped.Append('\t');
            }
            wrapped.Append("\n ");
            string json;
            SaveCodeError error;
            Assert.True(SaveCode.TryDecode(wrapped.ToString(), out json, out error));
            Assert.Equal(SaveCodeError.None, error);
            Assert.Equal(Dump(PlayedGame().State), json);
        }

        [Fact]
        public void AMatchingChecksumOverAPayloadThatIsNotGzipIsCorrupt()
        {
            // Made by hand with a valid checksum: only the decoding can fail.
            foreach (string payload in new[]
                     {
                         Convert.ToBase64String(Encoding.UTF8.GetBytes("not gzip at all")),
                         "@@@@notbase64",
                         Convert.ToBase64String(GzipOf(new byte[] { 0xC3, 0x28, 0xFF })),   // gzip of bytes that are not UTF-8
                     })
            {
                string code = SaveCode.Prefix + payload + ":" + SaveCode.Crc32(Encoding.ASCII.GetBytes(payload)).ToString("x8");
                string json;
                SaveCodeError error;
                Assert.False(SaveCode.TryDecode(code, out json, out error));
                Assert.Equal(SaveCodeError.Corrupt, error);
                Assert.Null(json);
            }
        }

        private static byte[] GzipOf(byte[] data)
        {
            using (var buffer = new MemoryStream())
            {
                using (var gzip = new System.IO.Compression.GZipStream(buffer, System.IO.Compression.CompressionLevel.Optimal, true)) gzip.Write(data, 0, data.Length);
                return buffer.ToArray();
            }
        }

        [Fact]
        public void TheDecoderChecksNothingButTheCode()
        {
            // Any text in a well-made code comes back: whether it is a game is CheckState's question.
            string json;
            SaveCodeError error;
            Assert.True(SaveCode.TryDecode(SaveCode.Encode("not json"), out json, out error));
            Assert.Equal("not json", json);
            Assert.True(SaveCode.TryDecode(SaveCode.Encode(null), out json, out error));
            Assert.Equal("", json);
        }

        [Fact]
        public void TheFirstReleasedSaveInACodeMigratesToTheCurrentVersion()
        {
            string text = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "save_v0.27.1.json"));
            var before = JsonSerializer.Deserialize<GameState>(text, Json);
            Assert.True(before.SaveVersion < SaveMigration.CurrentVersion, "the fixture is an old save");

            string json;
            SaveCodeError error;
            Assert.True(SaveCode.TryDecode(SaveCode.Encode(text), out json, out error));
            Assert.Equal(text, json);
            var state = JsonSerializer.Deserialize<GameState>(json, Json);
            Assert.Equal(SaveCodeError.None, SaveCode.CheckState(state));
            var game = Game.FromState(GameConfig.CreateDefault(), state);
            Assert.NotNull(game);
            Assert.Equal(SaveMigration.CurrentVersion, game.State.SaveVersion);
            Assert.Equal(GameConfig.CreateDefault().RulesVersion, game.State.RulesVersion);
            Assert.Equal(12345, game.State.UniverseSeed);
        }

        [Fact]
        public void ASaveFromANewerVersionIsRefusedWithItsOwnLine()
        {
            var state = JsonSerializer.Deserialize<GameState>(Dump(PlayedGame().State), Json);
            state.SaveVersion = SaveMigration.CurrentVersion + 1;
            string json;
            SaveCodeError error;
            Assert.True(SaveCode.TryDecode(SaveCode.Encode(Dump(state)), out json, out error));
            var read = JsonSerializer.Deserialize<GameState>(json, Json);
            Assert.Equal(SaveCodeError.TooNew, SaveCode.CheckState(read));
            Assert.Null(Game.FromState(GameConfig.CreateDefault(), read));
            Assert.Equal("This code is from a newer version of Long Orbit.", Strings.English.T(SaveCode.ErrorKey(SaveCodeError.TooNew)));
        }

        [Fact]
        public void AStateWithNoGameInItIsUnreadable()
        {
            Assert.Equal(SaveCodeError.Unreadable, SaveCode.CheckState(null));
            Assert.Equal(SaveCodeError.Unreadable, SaveCode.CheckState(JsonSerializer.Deserialize<GameState>("{}", Json)));
            var noVersion = JsonSerializer.Deserialize<GameState>(Dump(PlayedGame().State), Json);
            noVersion.SaveVersion = 0;
            Assert.Equal(SaveCodeError.Unreadable, SaveCode.CheckState(noVersion));
            var noSystems = JsonSerializer.Deserialize<GameState>(Dump(PlayedGame().State), Json);
            noSystems.Systems = null;
            Assert.Equal(SaveCodeError.Unreadable, SaveCode.CheckState(noSystems));
            var current = JsonSerializer.Deserialize<GameState>(Dump(PlayedGame().State), Json);
            Assert.Equal(SaveCodeError.None, SaveCode.CheckState(current));
        }

        [Fact]
        public void SummarizeReadsCreditsStationColoniesSystemsAndTimeSinceTheStart()
        {
            var game = PlayedGame();
            var s = game.State;
            var summary = SaveCode.Summarize(game);
            Assert.Equal(s.Credits, summary.Credits);
            Assert.Equal(game.StationLevel(), summary.StationLevel);
            Assert.Equal(s.Colonies.Count, summary.Colonies);
            Assert.Equal(1, summary.Colonies);
            Assert.Equal(s.Systems.Count, summary.Systems);
            Assert.True(summary.Systems >= 1);
            Assert.Equal(s.LastSettledMs - s.CreatedMs, summary.PlayMs);
            Assert.True(summary.PlayMs >= 3600_000, "an hour and more since the start, got " + summary.PlayMs);

            // A clock that went backwards never shows a negative time; no game is all zero.
            s.CreatedMs = s.LastSettledMs + 5000;
            Assert.Equal(0L, SaveCode.Summarize(game).PlayMs);
            var none = SaveCode.Summarize(null);
            Assert.Equal(0L, none.Credits);
            Assert.Equal(0, none.Systems);
        }

        [Fact]
        public void EveryErrorHasAnEnglishLineAndNoneHasNone()
        {
            Assert.Null(SaveCode.ErrorKey(SaveCodeError.None));
            foreach (SaveCodeError error in Enum.GetValues(typeof(SaveCodeError)))
            {
                if (error == SaveCodeError.None) continue;
                string key = SaveCode.ErrorKey(error);
                Assert.StartsWith("hud.savecode.err.", key);
                string text = Strings.English.T(key);
                Assert.False(string.IsNullOrEmpty(text));
                Assert.False(StringTable.IsMissing(text), key + " is missing");
                Assert.DoesNotContain("!", text);
            }
            Assert.Equal("hud.savecode.err.empty", SaveCode.ErrorKey(SaveCodeError.Empty));
            Assert.Equal("hud.savecode.err.prefix", SaveCode.ErrorKey(SaveCodeError.WrongPrefix));
            Assert.Equal("hud.savecode.err.checksum", SaveCode.ErrorKey(SaveCodeError.BadChecksum));
            Assert.Equal("hud.savecode.err.corrupt", SaveCode.ErrorKey(SaveCodeError.Corrupt));
            Assert.Equal("hud.savecode.err.newer", SaveCode.ErrorKey(SaveCodeError.TooNew));
            Assert.Equal("hud.savecode.err.unreadable", SaveCode.ErrorKey(SaveCodeError.Unreadable));
            // Every other key the save code rows and the confirm read.
            foreach (string key in new[]
                     {
                         "hud.savecode.title", "hud.savecode.info", "hud.savecode.copy", "hud.savecode.copied", "hud.savecode.load",
                         "hud.savecode.paste", "hud.savecode.field_hint", "hud.savecode.confirm_title", "hud.savecode.confirm_text",
                         "hud.savecode.col_now", "hud.savecode.col_code", "hud.savecode.row_credits", "hud.savecode.row_station",
                         "hud.savecode.row_colonies", "hud.savecode.row_systems", "hud.savecode.row_time", "hud.savecode.confirm_ok",
                         "hud.savecode.confirm_cancel", "hud.savecode.loaded", "hud.settings.smooth", "hud.settings.smooth_note",
                     })
                Assert.False(StringTable.IsMissing(Strings.English.T(key)), key + " is missing");
        }

        [Fact]
        public void EncodingIsDeterministicAndNeverThrows()
        {
            string json = Dump(PlayedGame().State);
            Assert.Equal(SaveCode.Encode(json), SaveCode.Encode(json));
            // A save of 100 KB and more still makes a code that reads back.
            var big = new StringBuilder();
            var random = new Random(7);
            while (big.Length < 150_000) big.Append(random.Next().ToString("x8"));
            string bigJson = "{\"x\":\"" + big + "\"}";
            string code = SaveCode.Encode(bigJson);
            string back;
            SaveCodeError error;
            Assert.True(SaveCode.TryDecode(code, out back, out error));
            Assert.Equal(bigJson, back);
        }
    }
}
