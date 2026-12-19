using System.Globalization;

namespace Frontier.Core
{
    /// <summary>Display formatting for fixed-point amounts. Presentation only; never used by rules.</summary>
    public static class Format
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        private static readonly string[] Suffix = { "", "K", "M", "B", "T" };

        /// <summary>Whole units of an internal amount, rounded down.</summary>
        public static long Whole(long internalAmount, Res r) { return internalAmount / Units.Scale(r); }

        public static string Amount(long internalAmount, Res r)
        {
            return Compact(internalAmount, Units.Scale(r));
        }

        /// <summary>Per-minute rate from an internal per-tick rate.</summary>
        public static string PerMinute(long perTickInternal, Res r)
        {
            long perMinute = perTickInternal * (60000 / Units.TickMs);
            return Compact(perMinute, Units.Scale(r)) + "/min";
        }

        public static string Compact(long value, long scale)
        {
            bool negative = value < 0;
            if (negative) value = -value;
            // Work in tenths of a unit so one decimal can be shown without floating point.
            long tenths = value / scale * 10 + value % scale * 10 / scale;
            int tier = 0;
            // Plain numbers up to 9999, then K/M/B/T with at most three digits before the suffix.
            while (tier < Suffix.Length - 1 && tenths >= (tier == 0 ? 100000 : 10000)) { tenths /= 1000; tier++; }
            // One decimal below 100 of the shown unit, whole numbers above: 12.5, 480, 9999, 12.5K, 150K, 3.2M.
            string text = (tenths / 10).ToString(Inv);
            if (tenths < 1000 && tenths % 10 != 0) text += "." + (tenths % 10).ToString(Inv);
            return (negative ? "-" : "") + text + Suffix[tier];
        }

        public static string Duration(long ms)
        {
            if (ms < 0) ms = 0;
            long s = (ms + 999) / 1000;
            if (s < 60) return s.ToString(Inv) + "s";
            long m = s / 60;
            if (m < 60) return m.ToString(Inv) + "m " + (s % 60).ToString("00", Inv) + "s";
            long h = m / 60;
            if (h < 48) return h.ToString(Inv) + "h " + (m % 60).ToString("00", Inv) + "m";
            return (h / 24).ToString(Inv) + "d " + (h % 24).ToString(Inv) + "h";
        }

        public static string Percent(int permille)
        {
            return (permille / 10).ToString(Inv) + "%";
        }

        public static string ErrorText(Err e)
        {
            switch (e)
            {
                case Err.Ok: return "Done";
                case Err.InsufficientCredits: return "Not enough credits";
                case Err.InsufficientAlloy: return "Not enough alloy at the station";
                case Err.InsufficientData: return "Not enough research data";
                case Err.UnknownTarget: return "That is no longer available";
                case Err.Busy: return "Already busy";
                case Err.NotAllowed: return "Not possible here";
                case Err.PrerequisiteMissing: return "Requirements not met yet";
                case Err.AlreadyDone: return "Already done";
                case Err.SlotOccupied: return "That site is already in use";
                case Err.MaxLevel: return "Already at the maximum level";
                case Err.LimitReached: return "Limit reached";
                case Err.NothingToDo: return "Nothing to do";
                default: return "Invalid request";
            }
        }

        public static string LimitText(LimitReason r)
        {
            switch (r)
            {
                case LimitReason.StorageFull: return "Storage full";
                case LimitReason.NoInput: return "Out of ore";
                case LimitReason.OutputFull: return "Alloy storage full";
                case LimitReason.HaulerCapacity: return "Hauler at capacity";
                case LimitReason.SourceEmpty: return "Waiting for cargo";
                case LimitReason.DestinationFull: return "Destination full";
                default: return "Running";
            }
        }
    }
}
