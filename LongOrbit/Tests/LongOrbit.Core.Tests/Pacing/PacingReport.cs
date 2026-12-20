using System;
using System.Diagnostics;
using System.IO;
using Xunit;
using Xunit.Abstractions;

namespace LongOrbit.Core.Tests.Pacing
{
    /// <summary>
    /// Writes the full pacing report behind docs/BALANCE.md: five seeds, three player profiles,
    /// 30 days, before and after the latest balance change (v0.24.0: the build queue). Off by default (it takes about a
    /// minute); run it with LONGORBIT_PACING_REPORT set to an output file:
    ///   $env:LONGORBIT_PACING_REPORT = "$PWD\pacing.txt"; dotnet test Tests\LongOrbit.Core.Tests --filter PacingReport
    /// LONGORBIT_PACING_DAYS shortens the run.
    /// </summary>
    public class PacingReport
    {
        /// <summary>
        /// The balance before the v0.14.0 pass, for comparison. The one change a config cannot
        /// undo is the Architect milestone's target (Milestones are static), which does not affect pacing.
        /// </summary>
        public static GameConfig BaselineConfig()
        {
            var c = V015Config();
            c.UpgradeSteepGrowthPermille = 1000;
            c.StationSteepGrowthPermille = 1000;
            c.CommissionMaxSteps = 60;
            return c;
        }

        /// <summary>
        /// The rules of v0.15.0, before megaprojects: no megaprojects, and Autonomous Operations and
        /// Long Watch at their old prices and place in the tree. Play it with PacingBot.V015, which
        /// also has the all-or-nothing alloy auto-sell habits.
        /// </summary>
        public static GameConfig V015Config()
        {
            var c = V020Config();
            c.Megaprojects.Clear();
            var ao = c.FindResearch(7);
            ao.CostData = 80; ao.CostAlloy = 20; ao.Seconds = 300; ao.Prereqs = new[] { 5 };
            var watch = c.FindResearch(19);
            watch.CostData = 300; watch.CostAlloy = 100; watch.Seconds = 2400;
            return c;
        }

        /// <summary>
        /// The rules of v0.23.0, before the build queue: one megaproject stage and one terraforming
        /// stage at a time and nothing behind them, so the current bot plays as the v0.23.0 player did.
        /// </summary>
        public static GameConfig V023Config()
        {
            var c = GameConfig.CreateDefault();
            c.BuildQueueLimit = 0;
            return c;
        }

        /// <summary>
        /// The rules of v0.20.0, before terraforming: no Planetary Engineering project, so the
        /// current bot never terraforms and plays as the v0.20.0 player did.
        /// </summary>
        public static GameConfig V020Config()
        {
            var c = GameConfig.CreateDefault();
            c.Research.RemoveAll(r => r.Id == GameConfig.ResearchTerraforming);
            return c;
        }

        /// <summary>
        /// The rules of v0.19.0, before weekly events. The current bot finds nothing to claim there,
        /// so it plays as the v0.19.0 player did.
        /// </summary>
        public static GameConfig V019Config()
        {
            var c = V020Config();
            c.EventsEnabled = false;
            return c;
        }

        /// <summary>
        /// The rules of v0.16.0, before anomalies: no anomalies are placed and there is no Anomaly
        /// Science project. Play it with PacingBot.V016, the same player without research vessels.
        /// </summary>
        public static GameConfig V016Config()
        {
            var c = V020Config();
            c.AnomaliesPerSystem = 0;
            c.Research.RemoveAll(r => r.Id == GameConfig.ResearchAnomalyScience);
            return c;
        }

        [Fact]
        public void WriteFullReport()
        {
            string path = Environment.GetEnvironmentVariable("LONGORBIT_PACING_REPORT");
            if (string.IsNullOrEmpty(path)) return;
            int days = 30;
            string d = Environment.GetEnvironmentVariable("LONGORBIT_PACING_DAYS");
            if (!string.IsNullOrEmpty(d)) days = int.Parse(d);
            using (var w = new StreamWriter(path))
            {
                foreach (bool before in new[] { true, false })
                {
                    w.WriteLine(before ? "######## BEFORE (v0.23.0: no build queue)" : "######## AFTER (v0.24.0)");
                    var summaries = new System.Text.StringBuilder();
                    foreach (var profile in new[] { PlayerProfile.Engaged, PlayerProfile.Casual, PlayerProfile.Daily })
                        foreach (long seed in new long[] { 2026, 7, 12345, 99, 31337 })
                        {
                            var sw = Stopwatch.StartNew();
                            bool detail = seed == 2026 && profile != PlayerProfile.Daily;
                            var r = before ? PacingSim.Run(seed, days, profile, V023Config(), detail)
                                           : PacingSim.Run(seed, days, profile, GameConfig.CreateDefault(), detail);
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
        /// Compares balance variants (LONGORBIT_PACING_SWEEP = output file). A tuning aid: edit the
        /// variants, run, read the summary lines.
        /// </summary>
        [Fact]
        public void Sweep()
        {
            string path = Environment.GetEnvironmentVariable("LONGORBIT_PACING_SWEEP");
            if (string.IsNullOrEmpty(path)) return;
            var variants = new System.Collections.Generic.List<Tuple<string, Action<GameConfig>>>
            {
                Tuple.Create<string, Action<GameConfig>>("current", c => { }),
                Tuple.Create<string, Action<GameConfig>>("v0.23.0", c => c.BuildQueueLimit = 0),
                Tuple.Create<string, Action<GameConfig>>("limit 2", c => c.BuildQueueLimit = 2),
                Tuple.Create<string, Action<GameConfig>>("limit 5", c => c.BuildQueueLimit = 5),
            };
            string only = Environment.GetEnvironmentVariable("LONGORBIT_PACING_SWEEP_VARIANT");
            using (var w = new StreamWriter(path))
            {
                foreach (var v in variants)
                {
                    if (!string.IsNullOrEmpty(only) && only != v.Item1) continue;
                    w.WriteLine("== " + v.Item1);
                    foreach (var run in new[] { Tuple.Create(12345L, PlayerProfile.Engaged), Tuple.Create(2026L, PlayerProfile.Engaged), Tuple.Create(7L, PlayerProfile.Engaged), Tuple.Create(99L, PlayerProfile.Engaged), Tuple.Create(2026L, PlayerProfile.Casual), Tuple.Create(7L, PlayerProfile.Casual), Tuple.Create(2026L, PlayerProfile.Daily), Tuple.Create(7L, PlayerProfile.Daily), Tuple.Create(31337L, PlayerProfile.Daily) })
                    {
                        var config = GameConfig.CreateDefault();
                        v.Item2(config);
                        var r = PacingSim.Run(run.Item1, 30, run.Item2, config, false, Environment.GetEnvironmentVariable("LONGORBIT_PACING_SWEEP_BOT") == "V015" ? PacingBot.V015 : PacingBot.Current);
                        w.WriteLine(Summary(r));
                        if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("LONGORBIT_PACING_SWEEP_DETAIL"))) w.WriteLine(r.Describe(false));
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
            foreach (var w in new[] { new[] { 0.5, 1 }, new[] { 1.0, 2 }, new[] { 2.0, 6 }, new[] { 6.0, 14 } }) sb.Append(" h").Append(w[0].ToString(System.Globalization.CultureInfo.InvariantCulture)).Append('-').Append(w[1].ToString(System.Globalization.CultureInfo.InvariantCulture)).Append('=').Append(PacingResult.Short(r.IncomeBetween(w[0], w[1]) * Units.Credits));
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
            sb.AppendLine();
            sb.Append("    credits banked");
            foreach (int d in new[] { 3, 7, 14, 21, 29 }) sb.Append(" d").Append(d).Append('=').Append(PacingResult.Short(r.DayStats[d].Credits));
            sb.Append(" | mega stages/complete");
            foreach (int d in new[] { 3, 7, 14, 21, 29 }) sb.Append(" d").Append(d).Append('=').Append(r.DayStats[d].MegaStages).Append('/').Append(r.DayStats[d].MegaComplete);
            double capped = 0;
            foreach (var day in r.DayStats) capped += day.CappedHours;
            sb.Append(" | capped h total ").Append(capped.ToString("0", System.Globalization.CultureInfo.InvariantCulture));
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
            sb.AppendLine();
            sb.Append("    data banked");
            foreach (int d in new[] { 1, 3, 7, 14, 29 }) sb.Append(" d").Append(d).Append('=').Append(PacingResult.ShortUnits(r.DayStats[d].Data));
            sb.Append(" | anomalies analysed/found");
            foreach (int d in new[] { 1, 3, 7, 14, 29 }) sb.Append(" d").Append(d).Append('=').Append(r.DayStats[d].AnomaliesAnalysed).Append('/').Append(r.DayStats[d].AnomaliesFound);
            double first = r.FirstHours("anomaly");
            sb.Append(" | first result ").Append(first < 0 ? "never" : PacingResult.Stamp((long)(first * 3600_000)));
            if (r.Weeks.Count > 0) sb.AppendLine().Append("    weekly events ").Append(r.DescribeWeeks());
            sb.AppendLine().Append("    terraforming stages/worlds");
            foreach (int d in new[] { 7, 10, 14, 21, 29 }) sb.Append(" d").Append(d).Append('=').Append(r.DayStats[d].TerraformStages).Append('/').Append(r.DayStats[d].WorldsTerraformed);
            sb.Append(" | first stage ").Append(Day(r.FirstHours("terraform"))).Append(", first world ").Append(Day(r.FirstHours("terraformed", 1)));
            sb.Append(" | first mega ").Append(Day(r.FirstHours("mega", 1))).Append(", first project ").Append(Day(r.FirstHours("megaproject", 1)));
            sb.Append(" | queued in the month: ").Append(r.MegaQueued).Append(" mega, ").Append(r.TerraformQueued).Append(" terraforming");
            return sb.ToString();
        }

        private static string Day(double hours)
        {
            return hours < 0 ? "never" : "d" + (hours / 24).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}
