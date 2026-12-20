using System;
using System.Diagnostics;
using System.IO;
using Xunit;
using Xunit.Abstractions;

namespace Frontier.Core.Tests.Pacing
{
    /// <summary>
    /// Writes the full pacing report behind docs/BALANCE.md: five seeds, three player profiles,
    /// 30 days, before and after the v0.14.0 balance pass. Off by default (it takes about a
    /// minute); run it with FRONTIER_PACING_REPORT set to an output file:
    ///   $env:FRONTIER_PACING_REPORT = "$PWD\pacing.txt"; dotnet test Tests\Frontier.Core.Tests --filter PacingReport
    /// FRONTIER_PACING_DAYS shortens the run.
    /// </summary>
    public class PacingReport
    {
        /// <summary>
        /// The balance before the v0.14.0 pass, for comparison. The one change a config cannot
        /// undo is the Architect milestone's target (Milestones are static), which does not affect pacing.
        /// </summary>
        public static GameConfig BaselineConfig()
        {
            var c = GameConfig.CreateDefault();
            c.UpgradeSteepGrowthPermille = 1000;
            c.StationSteepGrowthPermille = 1000;
            c.CommissionMaxSteps = 60;
            return c;
        }

        [Fact]
        public void WriteFullReport()
        {
            string path = Environment.GetEnvironmentVariable("FRONTIER_PACING_REPORT");
            if (string.IsNullOrEmpty(path)) return;
            int days = 30;
            string d = Environment.GetEnvironmentVariable("FRONTIER_PACING_DAYS");
            if (!string.IsNullOrEmpty(d)) days = int.Parse(d);
            using (var w = new StreamWriter(path))
            {
                foreach (bool before in new[] { true, false })
                {
                    w.WriteLine(before ? "######## BEFORE (v0.13.0 balance)" : "######## AFTER (v0.14.0 balance)");
                    var summaries = new System.Text.StringBuilder();
                    foreach (var profile in new[] { PlayerProfile.Engaged, PlayerProfile.Casual, PlayerProfile.Daily })
                        foreach (long seed in new long[] { 2026, 7, 12345, 99, 31337 })
                        {
                            var sw = Stopwatch.StartNew();
                            bool detail = seed == 2026 && profile != PlayerProfile.Daily;
                            var r = PacingSim.Run(seed, days, profile, before ? BaselineConfig() : GameConfig.CreateDefault(), detail);
                            w.WriteLine(r.Describe(detail));
                            w.WriteLine("(" + sw.ElapsedMilliseconds + " ms)");
                            w.WriteLine();
                            if (days >= 30) summaries.AppendLine(Summary(r));
                            w.Flush();
                        }
                    w.WriteLine(summaries);
                }
            }
        }

        /// <summary>
        /// Compares balance variants (FRONTIER_PACING_SWEEP = output file). A tuning aid: edit the
        /// variants, run, read the summary lines.
        /// </summary>
        [Fact]
        public void Sweep()
        {
            string path = Environment.GetEnvironmentVariable("FRONTIER_PACING_SWEEP");
            if (string.IsNullOrEmpty(path)) return;
            var variants = new System.Collections.Generic.List<Tuple<string, Action<GameConfig>>>
            {
                Tuple.Create<string, Action<GameConfig>>("current", c => { }),
                Tuple.Create<string, Action<GameConfig>>("station steep 3000", c => { c.StationSteepGrowthPermille = 3000; }),
                Tuple.Create<string, Action<GameConfig>>("station steep 3800", c => { c.StationSteepGrowthPermille = 3800; }),
            };
            using (var w = new StreamWriter(path))
            {
                foreach (var v in variants)
                {
                    w.WriteLine("== " + v.Item1);
                    foreach (var run in new[] { Tuple.Create(2026L, PlayerProfile.Engaged), Tuple.Create(7L, PlayerProfile.Engaged), Tuple.Create(99L, PlayerProfile.Engaged), Tuple.Create(2026L, PlayerProfile.Casual), Tuple.Create(2026L, PlayerProfile.Daily) })
                    {
                        var config = GameConfig.CreateDefault();
                        v.Item2(config);
                        var r = PacingSim.Run(run.Item1, 30, run.Item2, config);
                        w.WriteLine(Summary(r));
                    }
                    w.Flush();
                }
            }
        }

        public static string Summary(PacingResult r)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append("  ").Append(r.Seed).Append(' ').Append(r.Profile).Append(": ").AppendLine(r.Ladders());
            sb.Append("    income/h");
            foreach (var w in new[] { new[] { 0.5, 1 }, new[] { 1.0, 2 }, new[] { 2.0, 6 }, new[] { 6.0, 14 } }) sb.Append(" h").Append(w[0]).Append('-').Append(w[1]).Append('=').Append(PacingResult.Short(r.IncomeBetween(w[0], w[1]) * Units.Credits));
            foreach (int d in new[] { 1, 3, 7, 14, 29 }) sb.Append(" d").Append(d).Append('=').Append(PacingResult.Short(r.DayStats[d].Produced / 24));
            sb.Append(" | station");
            foreach (int d in new[] { 1, 3, 7, 14, 29 }) sb.Append(" d").Append(d).Append('=').Append(r.DayStats[d].StationLevel);
            sb.Append(" | sector");
            foreach (int d in new[] { 3, 7, 14, 29 }) sb.Append(" d").Append(d).Append('=').Append(r.DayStats[d].Sector);
            sb.Append(" | per h at d14: alloy ").Append(r.DayStats[14].AlloyDelivered / 24).Append(" ore ").Append(r.DayStats[14].OreExtracted / 24).Append(" data ").Append(r.DayStats[14].DataProduced / 24);
            sb.AppendLine();
            sb.Append("    research");
            foreach (int d in new[] { 0, 1, 3, 7 }) sb.Append(" d").Append(d).Append('=').Append(r.DayStats[d].ResearchDone);
            sb.Append(" | commissions");
            foreach (int d in new[] { 0, 1, 7, 14, 29 }) sb.Append(" d").Append(d).Append('=').Append(r.DayStats[d].Commissions);
            sb.Append(" | levels to max");
            foreach (int d in new[] { 0, 1, 3, 7, 14 }) sb.Append(" d").Append(d).Append('=').Append(r.DayStats[d].LevelsToMax);
            sb.Append(" | milestones d7=").Append(r.DayStats[7].MilestonesClaimed).Append(" d29=").Append(r.DayStats[29].MilestonesClaimed);
            int empty = 0, checkins = 0;
            for (int d = 1; d < r.DayStats.Count; d++) { empty += r.DayStats[d].EmptyCheckIns; checkins += r.DayStats[d].CheckIns; }
            double from;
            double quiet = r.LongestQuietHours(24, out from);
            sb.Append(" | empty ").Append(empty).Append('/').Append(checkins).Append(" | quiet ").Append(quiet.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)).Append("h");
            if (r.CommissionHours.Count > 0)
            {
                double max = 0;
                for (int i = r.CommissionHours.Count - 8 < 0 ? 0 : r.CommissionHours.Count - 8; i < r.CommissionHours.Count; i++) max = Math.Max(max, r.CommissionHours[i]);
                sb.Append(" | last 8 commissions max ").Append(max.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)).Append("h");
            }
            return sb.ToString();
        }
    }
}
