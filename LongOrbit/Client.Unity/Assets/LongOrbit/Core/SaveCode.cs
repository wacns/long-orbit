using System;
using System.IO;
using System.IO.Compression;
using System.Text;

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
        /// The save code of a save's JSON: "LO1:" + base64(gzip(UTF-8 JSON)) + ":" + the CRC-32 of the
        /// payload's ASCII bytes as 8 lowercase hex digits. Null reads as an empty JSON string. Never
        /// throws: an empty string (which <see cref="TryDecode"/> refuses as Empty) if it cannot be made.
        /// </summary>
        public static string Encode(string saveJson)
        {
            try
            {
                byte[] raw = Utf8.GetBytes(saveJson ?? "");
                string payload;
                using (var buffer = new MemoryStream())
                {
                    using (var gzip = new GZipStream(buffer, CompressionLevel.Optimal, true)) gzip.Write(raw, 0, raw.Length);
                    payload = Convert.ToBase64String(buffer.ToArray());
                }
                return Prefix + payload + ":" + Crc32(Encoding.ASCII.GetBytes(payload)).ToString("x8", System.Globalization.CultureInfo.InvariantCulture);
            }
            catch (Exception)
            {
                return "";
            }
        }

        /// <summary>
        /// Reads a save code back to its JSON. All whitespace is removed first (a pasted code may be
        /// wrapped over lines). Then, in this order: nothing left -> Empty; no "LO1:" prefix ->
        /// WrongPrefix; no second ':' or a checksum that is not 8 hex digits or does not match the
        /// payload (any case) -> BadChecksum, checked before anything is decoded, so one changed
        /// character always reads as a damaged code; base64, gzip or UTF-8 that cannot be read ->
        /// Corrupt. It checks nothing else (the JSON itself is the client's: see CheckState). Never throws.
        /// </summary>
        public static bool TryDecode(string code, out string json, out SaveCodeError error)
        {
            json = null;
            try
            {
                string text = StripWhitespace(code);
                if (text.Length == 0) { error = SaveCodeError.Empty; return false; }
                if (!text.StartsWith(Prefix, StringComparison.Ordinal)) { error = SaveCodeError.WrongPrefix; return false; }

                // Base64 has no ':', so the checksum follows the last one.
                int split = text.LastIndexOf(':');
                if (split < Prefix.Length) { error = SaveCodeError.BadChecksum; return false; }
                string payload = text.Substring(Prefix.Length, split - Prefix.Length);
                string crcText = text.Substring(split + 1);
                uint crc;
                if (crcText.Length != 8 || !TryParseHex(crcText, out crc) || crc != Crc32(Encoding.ASCII.GetBytes(payload)))
                {
                    error = SaveCodeError.BadChecksum;
                    return false;
                }

                byte[] packed = Convert.FromBase64String(payload);
                byte[] raw;
                using (var input = new MemoryStream(packed))
                using (var gzip = new GZipStream(input, CompressionMode.Decompress))
                using (var output = new MemoryStream())
                {
                    gzip.CopyTo(output);
                    raw = output.ToArray();
                }
                json = StrictUtf8.GetString(raw);
                error = SaveCodeError.None;
                return true;
            }
            catch (Exception)
            {
                // Base64, gzip or UTF-8 that cannot be read (the checksum matched, so it was made that way).
                json = null;
                error = SaveCodeError.Corrupt;
                return false;
            }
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
        /// CRC-32 (IEEE 802.3, reflected polynomial 0xEDB88320, initial value and final XOR 0xFFFFFFFF;
        /// "123456789" gives 0xCBF43926). Null reads as no bytes.
        /// </summary>
        public static uint Crc32(byte[] data)
        {
            uint crc = 0xFFFFFFFFu;
            if (data != null)
                for (int i = 0; i < data.Length; i++)
                    crc = CrcTable[(crc ^ data[i]) & 0xFF] ^ (crc >> 8);
            return crc ^ 0xFFFFFFFFu;
        }

        private static readonly Encoding Utf8 = new UTF8Encoding(false, false);
        /// <summary>Throws on bytes that are not UTF-8 (the default decoder would quietly replace them).</summary>
        private static readonly Encoding StrictUtf8 = new UTF8Encoding(false, true);

        private static readonly uint[] CrcTable = MakeCrcTable();

        private static uint[] MakeCrcTable()
        {
            var table = new uint[256];
            for (uint n = 0; n < 256; n++)
            {
                uint c = n;
                for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
                table[n] = c;
            }
            return table;
        }

        private static string StripWhitespace(string code)
        {
            if (string.IsNullOrEmpty(code)) return "";
            var sb = new StringBuilder(code.Length);
            foreach (char c in code) if (!char.IsWhiteSpace(c)) sb.Append(c);
            return sb.ToString();
        }

        /// <summary>Exactly 8 hex digits, either case.</summary>
        private static bool TryParseHex(string text, out uint value)
        {
            value = 0;
            foreach (char c in text)
            {
                int digit;
                if (c >= '0' && c <= '9') digit = c - '0';
                else if (c >= 'a' && c <= 'f') digit = c - 'a' + 10;
                else if (c >= 'A' && c <= 'F') digit = c - 'A' + 10;
                else return false;
                value = (value << 4) | (uint)digit;
            }
            return true;
        }
    }
}
