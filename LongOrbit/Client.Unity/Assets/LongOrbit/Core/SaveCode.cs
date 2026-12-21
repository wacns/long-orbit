using System;

namespace LongOrbit.Core
{
    /// <summary>Why a save code was refused (v0.32.0). None when it was read.</summary>
    public enum SaveCodeError { None = 0, Empty = 1, WrongPrefix = 2, BadChecksum = 3, Corrupt = 4, TooNew = 5, Unreadable = 6 }

    /// <summary>
    /// What the save code confirm shows for a game, before and after: credits (internal units),
    /// station level, colonies, systems and the time since the game started.
    /// </summary>
    public struct SaveSummary
    {
        /// <summary>Credits on hand, in internal units (Format.Amount with Res.Credits shows them).</summary>
        public long Credits;
        public int StationLevel;
        public int Colonies;
        public int Systems;
        /// <summary>max(0, LastSettledMs - CreatedMs).</summary>
        public long PlayMs;
    }

    /// <summary>
    /// The save code (v0.32.0): a whole game as one line of text the player can copy, keep and paste
    /// back, on this phone or another. No account and no network. The code is
    /// "LO1:" + base64(gzip(UTF-8 save JSON)) + ":" + the CRC-32 of the ASCII payload as 8 lowercase
    /// hex digits. Reading a code checks the prefix, then the checksum (before decoding), then
    /// base64 and gzip, and nothing else: the client parses the JSON the same way as a save file
    /// (JsonUtility, SaveMigration) and asks <see cref="CheckState"/> whether it can load it.
    /// Pure: no UnityEngine, no clock, no files.
    /// </summary>
    public static class SaveCode
    {
        public const string Prefix = "LO1:";

        /// <summary>
        /// The save code of a save's JSON. The codec is built by v0.32.0 Part B; until then this
        /// returns an empty string, which <see cref="TryDecode"/> refuses as empty.
        /// </summary>
        public static string Encode(string saveJson)
        {
            return "";
        }

        /// <summary>
        /// Reads a save code back to its JSON. Strips whitespace; checks the prefix, then the
        /// checksum (before decoding), then base64 and gzip; nothing else. The codec is built by
        /// v0.32.0 Part B; until then every code is refused as Corrupt.
        /// </summary>
        public static bool TryDecode(string code, out string json, out SaveCodeError error)
        {
            json = null;
            error = SaveCodeError.Corrupt;
            return false;
        }

        /// <summary>
        /// Whether a state read from a code can be loaded: Unreadable when there is none, it has no
        /// star systems or its SaveVersion is below 1; TooNew when it was saved by a newer version
        /// (SaveVersion above <see cref="SaveMigration.CurrentVersion"/>); otherwise None.
        /// </summary>
        public static SaveCodeError CheckState(GameState state)
        {
            if (state == null || state.Systems == null || state.Systems.Count == 0 || state.SaveVersion < 1) return SaveCodeError.Unreadable;
            if (state.SaveVersion > SaveMigration.CurrentVersion) return SaveCodeError.TooNew;
            return SaveCodeError.None;
        }

        /// <summary>The confirm's summary of a game (all zero for none).</summary>
        public static SaveSummary Summarize(Game game)
        {
            var summary = new SaveSummary();
            if (game == null || game.State == null) return summary;
            var s = game.State;
            summary.Credits = s.Credits;
            summary.StationLevel = game.StationLevel();
            summary.Colonies = s.Colonies != null ? s.Colonies.Count : 0;
            summary.Systems = s.Systems != null ? s.Systems.Count : 0;
            summary.PlayMs = Math.Max(0L, s.LastSettledMs - s.CreatedMs);
            return summary;
        }

        /// <summary>String table key of a refusal ("hud.savecode.err.checksum"); null for None.</summary>
        public static string ErrorKey(SaveCodeError error)
        {
            switch (error)
            {
                case SaveCodeError.None: return null;
                case SaveCodeError.Empty: return "hud.savecode.err.empty";
                case SaveCodeError.WrongPrefix: return "hud.savecode.err.prefix";
                case SaveCodeError.BadChecksum: return "hud.savecode.err.checksum";
                case SaveCodeError.TooNew: return "hud.savecode.err.newer";
                case SaveCodeError.Unreadable: return "hud.savecode.err.unreadable";
                case SaveCodeError.Corrupt:
                default: return "hud.savecode.err.corrupt";
            }
        }

        /// <summary>
        /// CRC-32 (IEEE 802.3, reflected polynomial 0xEDB88320; "123456789" gives 0xCBF43926). Built
        /// by v0.32.0 Part B with the codec; until then it returns 0.
        /// </summary>
        public static uint Crc32(byte[] data)
        {
            return 0u;
        }
    }
}
