using System.Globalization;

namespace LongOrbit.Core
{
    /// <summary>
    /// Display formatting for fixed-point amounts. Presentation only; never used by rules. Digits are
    /// culture-invariant; units, suffixes and messages come from the string table (Strings).
    /// </summary>
    public static class Format
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        /// <summary>String table keys of the thousand, million, ... suffixes (tier 0 has none).</summary>
        private static readonly string[] SuffixKeys = { null, "fmt.suffix.thousand", "fmt.suffix.million", "fmt.suffix.billion", "fmt.suffix.trillion" };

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
            return Strings.F("fmt.per_minute", Compact(perMinute, Units.Scale(r)));
        }

        /// <summary>
        /// The figure of <see cref="PerMinute"/> without its unit ("48", "1.2K"), for a template that
        /// names the unit once after two rates ("Haulers move 48 of 78/min").
        /// </summary>
        public static string PerMinuteNumber(long perTickInternal, Res r)
        {
            return Compact(perTickInternal * (60000 / Units.TickMs), Units.Scale(r));
        }

        /// <summary>Per-second rate from an internal per-tick rate ("12.5/s", "1.2K/s"; v0.32.0).</summary>
        public static string PerSecond(long perTickInternal, Res r)
        {
            return Strings.F("fmt.per_second", PerSecondNumber(perTickInternal, r));
        }

        /// <summary>
        /// The figure of <see cref="PerSecond"/> without its unit ("12.5", "1.2K"). Below one unit a
        /// second it keeps hundredths ("0.05", "0.12"; "&lt;0.01" for less), so a slow laboratory or a
        /// colony short of power never reads 0 while it still makes something.
        /// </summary>
        public static string PerSecondNumber(long perTickInternal, Res r)
        {
            long perSecond = perTickInternal * 1000 / Units.TickMs, scale = Units.Scale(r);
            long size = perSecond < 0 ? -perSecond : perSecond;
            if (size == 0 || size >= scale) return Compact(perSecond, scale);
            long hundredths = size * 100 / scale;
            string sign = perSecond < 0 ? "-" : "";
            if (hundredths == 0) return sign + "<0.01";
            string text = "0." + (hundredths / 10).ToString(Inv);
            if (hundredths % 10 != 0) text += (hundredths % 10).ToString(Inv);
            return sign + text;
        }

        /// <summary>
        /// A stock on hand (v0.32.0): whole units (rounded toward zero, invariant digits) below 1000
        /// of the unit ("79" for 79.4, "999"), then K/M/B/T from 1000 up ("1K", "1.5K", "12.5K",
        /// "3.2M"), the same shortening as <see cref="Compact"/> but starting at 1000 rather than 10000.
        /// </summary>
        public static string Stock(long internalAmount, Res r)
        {
            long scale = Units.Scale(r);
            long whole = internalAmount / scale;
            if (whole < 1000 && whole > -1000) return whole.ToString(Inv);
            return Shorten(internalAmount, scale, 10000);
        }

        /// <summary>Plain numbers up to 9999, then K/M/B/T with at most three digits before the suffix ("12.5K", "3.2M").</summary>
        public static string Compact(long value, long scale)
        {
            return Shorten(value, scale, 100000);
        }

        /// <summary>
        /// One decimal below 100 of the shown unit, whole numbers above, and a suffix once the amount
        /// in tenths reaches <paramref name="plainLimitTenths"/> (and every 1000 after that).
        /// </summary>
        private static string Shorten(long value, long scale, long plainLimitTenths)
        {
            bool negative = value < 0;
            if (negative) value = -value;
            // Work in tenths of a unit so one decimal can be shown without floating point.
            long tenths = value / scale * 10 + value % scale * 10 / scale;
            int tier = 0;
            while (tier < SuffixKeys.Length - 1 && tenths >= (tier == 0 ? plainLimitTenths : 10000)) { tenths /= 1000; tier++; }
            // One decimal below 100 of the shown unit, whole numbers above: 12.5, 480, 9999, 12.5K, 150K, 3.2M.
            string text = (tenths / 10).ToString(Inv);
            if (tenths < 1000 && tenths % 10 != 0) text += "." + (tenths % 10).ToString(Inv);
            return (negative ? "-" : "") + text + (tier == 0 ? "" : Strings.T(SuffixKeys[tier]));
        }

        public static string Duration(long ms)
        {
            if (ms < 0) ms = 0;
            long s = (ms + 999) / 1000;
            if (s < 60) return Strings.F("fmt.seconds", s.ToString(Inv));
            long m = s / 60;
            if (m < 60) return Strings.F("fmt.minutes_seconds", m.ToString(Inv), (s % 60).ToString("00", Inv));
            long h = m / 60;
            if (h < 48) return Strings.F("fmt.hours_minutes", h.ToString(Inv), (m % 60).ToString("00", Inv));
            return Strings.F("fmt.days_hours", (h / 24).ToString(Inv), (h % 24).ToString(Inv));
        }

        public static string Percent(int permille)
        {
            return Strings.F("fmt.percent", (permille / 10).ToString(Inv));
        }

        public static string ErrorText(Err e) { return Strings.T(ErrorKey(e)); }

        /// <summary>String table key of a command result ("err.insufficient_credits").</summary>
        public static string ErrorKey(Err e)
        {
            switch (e)
            {
                case Err.Ok: return "err.ok";
                case Err.InsufficientCredits: return "err.insufficient_credits";
                case Err.InsufficientAlloy: return "err.insufficient_alloy";
                case Err.InsufficientData: return "err.insufficient_data";
                case Err.UnknownTarget: return "err.unknown_target";
                case Err.Busy: return "err.busy";
                case Err.NotAllowed: return "err.not_allowed";
                case Err.PrerequisiteMissing: return "err.prerequisite_missing";
                case Err.AlreadyDone: return "err.already_done";
                case Err.SlotOccupied: return "err.slot_occupied";
                case Err.MaxLevel: return "err.max_level";
                case Err.LimitReached: return "err.limit_reached";
                case Err.NothingToDo: return "err.nothing_to_do";
                default: return "err.invalid";
            }
        }

        public static string LimitText(LimitReason r) { return Strings.T(LimitKey(r)); }

        /// <summary>String table key of a production or hauling limit ("limit.storage_full").</summary>
        public static string LimitKey(LimitReason r)
        {
            switch (r)
            {
                case LimitReason.StorageFull: return "limit.storage_full";
                case LimitReason.NoInput: return "limit.no_input";
                case LimitReason.OutputFull: return "limit.output_full";
                case LimitReason.HaulerCapacity: return "limit.hauler_capacity";
                case LimitReason.SourceEmpty: return "limit.source_empty";
                case LimitReason.DestinationFull: return "limit.destination_full";
                default: return "limit.running";
            }
        }
    }
}
