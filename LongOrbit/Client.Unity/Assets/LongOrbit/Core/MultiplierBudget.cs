using System.Collections.Generic;

namespace LongOrbit.Core
{
    /// <summary>
    /// Every source that multiplies income (v0.31.0, docs/BALANCE.md "Climb past 10"). Append only:
    /// pacing reports and tests index by these values.
    /// </summary>
    public enum MultiplierSource
    {
        FacilityLadder = 0,
        RouteCargo,
        HaulerLadder,
        StationSale,
        Expansions,
        MarketGroup,
        ExtractGroup,
        RefineGroup,
        HaulGroup,
        WorldBonus,
        Commissions,
        Milestones,
        WeeklyEvents,
        Overdrive,
        TradeWindow,
        Transients,
        AtlasSets,
        CharterMarks = 17,
        /// <summary>Deep-space trade of far sectors (audit 7): no designed cap.</summary>
        SectorDepth = 18,
    }

    /// <summary>
    /// How a row is measured: Rate rows are read from the state (Game.MultiplierNowPermille), Flow rows
    /// are measured by PacingSim as a share of production, ActiveRate rows apply only while a verb
    /// runs, and Reserved rows are kept for later releases at 1000.
    /// </summary>
    public enum MultiplierKind { Rate, Flow, ActiveRate, Reserved }

    /// <summary>One row of the multiplier budget.</summary>
    public sealed class MultiplierRow
    {
        public MultiplierSource Source;
        public MultiplierKind Kind;
        /// <summary>
        /// The most the row may reach, in permille: a factor for Rate and ActiveRate rows, a share of
        /// production for Flow rows. 0 means no cap (SectorDepth), checked only by its reach window.
        /// </summary>
        public int MaxPermille;
        /// <summary>The first day (of a new game, engaged player) the row may reach ReachPermille; 0 when it has no reach window.</summary>
        public double NotBeforeDay;
        /// <summary>The value the row must not reach before NotBeforeDay; 0 when it has no reach window.</summary>
        public int ReachPermille;
        /// <summary>A second, later window (StationSale: x4 not before day 14); 0 when there is none.</summary>
        public int LateReachPermille;
        public double LateNotBeforeDay;
        /// <summary>The release that owns the source.</summary>
        public string Owner;
        /// <summary>How the row is read or measured, in words.</summary>
        public string Rule;
    }

    /// <summary>
    /// The multiplier budget (v0.31.0): one table of every source that multiplies income, its maximum
    /// and when it may be reached. PacingSim asserts the maxima and the reach windows (Part B); the
    /// constants below are the flow and cadence bands next to the table.
    /// </summary>
    public static class MultiplierBudget
    {
        /// <summary>The overflow guard: the most income per hour (whole credits) a maximal save is built to settle.</summary>
        public const long MaxIncomePerHourWhole = 50_000_000_000;
        /// <summary>Commission credits as a share of production: over days 3-29, and on any day from day 3.</summary>
        public const int CommissionMonthMaxPermille = 220, CommissionDayMaxPermille = 250;
        /// <summary>Milestone credits as a share of production: over days 3-29, on any engaged day, on any casual or daily day.</summary>
        public const int MilestoneMonthMaxPermille = 30, MilestoneDayMaxEngagedPermille = 200, MilestoneDayMaxOtherPermille = 400;
        /// <summary>Weekly event credits as a share of a week's production.</summary>
        public const int EventWeekMaxPermille = 100;
        /// <summary>
        /// Transients and Drift Caches as a share of a day's production: v0.30.0's VerbBandTests holds
        /// an active day at most 1.12 times a day without the verbs.
        /// </summary>
        public const int TransientDayMaxPermille = 120;
        /// <summary>The longest gap in hours between two income-raising events after day 3: engaged, and casual or daily players.</summary>
        public const int CadenceMaxGapHoursEngaged = 48, CadenceMaxGapHoursOther = 60;

        private static List<MultiplierRow> _rows;

        /// <summary>Every row, in MultiplierSource order (index = (int)Source).</summary>
        public static IReadOnlyList<MultiplierRow> Rows
        {
            get
            {
                if (_rows == null) _rows = Build(GameConfig.CreateDefault());
                return _rows;
            }
        }

        /// <summary>The row of a source; null for a value outside the table.</summary>
        public static MultiplierRow Find(MultiplierSource s)
        {
            var rows = Rows;
            for (int i = 0; i < rows.Count; i++) if (rows[i].Source == s) return rows[i];
            return null;
        }

        private static List<MultiplierRow> Build(GameConfig c)
        {
            const string v031 = "v0.31.0", v030 = "v0.30.0", earlier = "before v0.31.0";
            // The verbs' boosts come from the v0.30.0 constants, never literals: Overdrive alone, and
            // stacked with a Trade Window (multiplied, or added with the first retune lever).
            int overdrive = c.OverdriveSalePermille;
            int stacked = c.TradeWindowStacksAdditive
                ? c.OverdriveSalePermille + c.TradeWindowSalePermille - 1000
                : c.OverdriveSalePermille * c.TradeWindowSalePermille / 1000;
            return new List<MultiplierRow>
            {
                Row(MultiplierSource.FacilityLadder, MultiplierKind.Rate, 89_000, v031,
                    "best Output(def, L) / Output(def, 1) over built Extractors, Refineries and Gas Harvesters (power is not income)", 15_000, 2.5),
                Row(MultiplierSource.RouteCargo, MultiplierKind.Rate, 32_000, v031, "highest RouteCargoPermille of any route"),
                Row(MultiplierSource.HaulerLadder, MultiplierKind.Rate, 16_700, v031, "highest HaulerCapacity(L) / HaulerCapacity(1) of any hauler"),
                Row(MultiplierSource.StationSale, MultiplierKind.Rate, 4_000, v031, "StationSalePermille(StationLevel())", 2_000, 1.5, 4_000, 14),
                Row(MultiplierSource.Expansions, MultiplierKind.Rate, 2_000, v031, "ExpansionPermilleNow(): the first Expansion not before day 14", 1_001, 14),
                Row(MultiplierSource.MarketGroup, MultiplierKind.Rate, 4_000, earlier, "1000 + MarketBonusPermille (station levels and research, under the bonus ceiling)"),
                Row(MultiplierSource.ExtractGroup, MultiplierKind.Rate, 4_000, earlier, "1000 + Bonus(ExtractPermille), under the bonus ceiling"),
                Row(MultiplierSource.RefineGroup, MultiplierKind.Rate, 4_000, earlier, "1000 + Bonus(RefinePermille), under the bonus ceiling"),
                Row(MultiplierSource.HaulGroup, MultiplierKind.Rate, 4_000, earlier, "1000 + Bonus(HaulPermille), under the bonus ceiling"),
                Row(MultiplierSource.WorldBonus, MultiplierKind.Rate, 1_650, earlier, "best anomaly bonus plus terraform bonus of a world"),
                Row(MultiplierSource.Commissions, MultiplierKind.Flow, CommissionMonthMaxPermille, v031,
                    "commission credits / production over days 3-29 (any single day from day 3: CommissionDayMaxPermille)"),
                Row(MultiplierSource.Milestones, MultiplierKind.Flow, MilestoneMonthMaxPermille, v031,
                    "milestone credits / production over days 3-29, catch milestones included (any single day: MilestoneDayMax*Permille)"),
                Row(MultiplierSource.WeeklyEvents, MultiplierKind.Flow, EventWeekMaxPermille, earlier, "weekly event credits / production, per week"),
                Row(MultiplierSource.Overdrive, MultiplierKind.ActiveRate, overdrive, v030, "GameConfig.OverdriveSalePermille while a burn runs"),
                Row(MultiplierSource.TradeWindow, MultiplierKind.ActiveRate, stacked, v030,
                    "Overdrive inside a Trade Window: OverdriveSalePermille times TradeWindowSalePermille (added with TradeWindowStacksAdditive)"),
                Row(MultiplierSource.Transients, MultiplierKind.Flow, TransientDayMaxPermille, v030, "catch and Drift Cache credits / production, per day, while the verbs are on"),
                Row(MultiplierSource.AtlasSets, MultiplierKind.Reserved, 1_000, "v0.34", "reserved for the Atlas set bonuses"),
                Row(MultiplierSource.CharterMarks, MultiplierKind.Reserved, 1_000, "none", "reserved; the relaunch was skipped"),
                Row(MultiplierSource.SectorDepth, MultiplierKind.Rate, 0, v031,
                    "SectorDepthPermilleNow(): SectorDepthPermille per sector past SectorDepthFreeSectors, no cap; not above 1,500 before day 7", 1_501, 7),
            };
        }

        private static MultiplierRow Row(MultiplierSource source, MultiplierKind kind, int max, string owner, string rule,
                                         int reach = 0, double notBeforeDay = 0, int lateReach = 0, double lateNotBeforeDay = 0)
        {
            return new MultiplierRow
            {
                Source = source, Kind = kind, MaxPermille = max, Owner = owner, Rule = rule,
                ReachPermille = reach, NotBeforeDay = notBeforeDay, LateReachPermille = lateReach, LateNotBeforeDay = lateNotBeforeDay,
            };
        }
    }
}
