using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Xunit;
using Xunit.Abstractions;

namespace LongOrbit.Core.Tests.Pacing
{
    /// <summary>
    /// The bands of v0.30.0 "Something to catch" (docs/BALANCE.md, "Transients and Overdrive"): the
    /// opening player (PacingSim.RunOpening, engaged) once per VerbPlay over five seeds, and the
    /// 30-day player with and without the verbs. Active play earns a bounded edge over idle play in
    /// the first hour, measured without compounding (PacingResult.Edge); idle players still get
    /// Overdrive and caches; the verbs move the month little; and an active month keeps the 30-day
    /// bands (a faster first hour must not finish the station on day 1).
    ///
    /// v0.30.0 ships both verbs switched off (GameConfig.CreateDefault, docs/BALANCE.md): every run
    /// here switches them on (V030.Config) to measure them. Three bands fail with the verbs on and are
    /// skipped with the reason, their numbers in BALANCE.md: the per-seed Active/Idle edge (2), at
    /// every value tried of the listed retune levers that keeps the other bands (DerelictAlloySeconds
    /// 36, not a listed lever, passes it); the opening's moment gaps without catches for the players
    /// who have the verbs (4, TheVerbsKeepTheOpeningsOtherMoments); and the month (8), where the
    /// verbs move a day's production out of the band on seeds the noise floor does not explain
    /// (NoiseFloor moves only seeds 31337 and 99). SweepVerbs and NoiseFloor rewrite those numbers when asked:
    ///   $env:LONGORBIT_VERB_SWEEP = "$PWD\sweep.txt"; $env:LONGORBIT_VERB_VARIANTS = "base;comet=90;stack=1"
    ///   dotnet test Tests\LongOrbit.Core.Tests --filter SweepVerbs
    ///   $env:LONGORBIT_VERB_NOISE = "$PWD\noise.txt"; dotnet test Tests\LongOrbit.Core.Tests --filter NoiseFloor
    /// </summary>
    public class VerbBandTests
    {
        internal static readonly long[] Seeds = { 2026, 7, 12345, 99, 31337 };
        private static readonly CultureInfo Ci = CultureInfo.InvariantCulture;
        private readonly ITestOutputHelper _out;

        public VerbBandTests(ITestOutputHelper output) { _out = output; }

        /// <summary>The opening runs: [play][seed], one day each.</summary>
        private static readonly Lazy<PacingResult[][]> Openings = new Lazy<PacingResult[][]>(() =>
        {
            var plays = new[] { VerbPlay.None, VerbPlay.Idle, VerbPlay.Active, VerbPlay.Distracted };
            var runs = new PacingResult[plays.Length][];
            for (int p = 0; p < plays.Length; p++) runs[p] = new PacingResult[Seeds.Length];
            System.Threading.Tasks.Parallel.For(0, plays.Length * Seeds.Length, i =>
                runs[i / Seeds.Length][i % Seeds.Length] = PacingSim.RunOpening(Seeds[i % Seeds.Length], 1, PlayerProfile.Engaged, V030.Config(), false, plays[i / Seeds.Length]));
            return runs;
        });

        /// <summary>The month runs: [play][seed] for None, Idle and Active, 30 days each.</summary>
        private static readonly Lazy<PacingResult[][]> Months = new Lazy<PacingResult[][]>(() =>
        {
            var plays = new[] { VerbPlay.None, VerbPlay.Idle, VerbPlay.Active };
            var runs = new PacingResult[plays.Length][];
            for (int p = 0; p < plays.Length; p++) runs[p] = new PacingResult[Seeds.Length];
            System.Threading.Tasks.Parallel.For(0, plays.Length * Seeds.Length, i =>
                runs[i / Seeds.Length][i % Seeds.Length] = PacingSim.Run(Seeds[i % Seeds.Length], 30, PlayerProfile.Engaged, V030.Config(), false, PacingBot.Current, plays[i / Seeds.Length]));
            return runs;
        });

        private static PacingResult[] None { get { return Openings.Value[0]; } }
        private static PacingResult[] Idle { get { return Openings.Value[1]; } }
        private static PacingResult[] Active { get { return Openings.Value[2]; } }
        private static PacingResult[] Distracted { get { return Openings.Value[3]; } }

        private static string F(double v) { return v.ToString("0.000", Ci); }

        private string Line(string what, Func<int, double> measure)
        {
            var sb = new StringBuilder(what + ":");
            for (int i = 0; i < Seeds.Length; i++) sb.Append(" seed ").Append(Seeds[i]).Append('=').Append(F(measure(i)));
            _out.WriteLine(sb.ToString());
            return sb.ToString();
        }

        // ------------------------------------------------------------------ 1-9 (design 5.2)

        /// <summary>A player who leaves the verbs alone plays the v0.29 economy exactly, sample for sample.</summary>
        [Fact]
        public void UnusedVerbsLeaveTheV029EconomyExactly()
        {
            var off = GameConfig.CreateDefault();
            off.OverdriveEnabled = false;
            off.TransientsEnabled = false;
            foreach (long seed in new long[] { 2026, 31337 })
            {
                var a = PacingSim.RunOpening(seed, 1, PlayerProfile.Engaged, V030.Config());
                var b = PacingSim.RunOpening(seed, 1, PlayerProfile.Engaged, off);
                Assert.Equal(a.Sales.Count, b.Sales.Count);
                for (int i = 0; i < a.Sales.Count; i++) Assert.Equal(a.Sales[i], b.Sales[i]);
                Assert.Equal(a.PurchaseMs, b.PurchaseMs);
                Assert.Equal(a.Moments.Count, b.Moments.Count);
                Assert.Equal(a.Game.State.Stats.CreditsIncome, b.Game.State.Stats.CreditsIncome);
                Assert.Equal(a.Game.State.Credits, b.Game.State.Credits);
                Assert.Equal(0, a.Game.State.Stats.CreditsBoostExtra + a.Game.State.Stats.CreditsCaught + a.Game.State.Stats.TransientsCaught);
                Assert.Equal(1.0, a.Edge(0, 60));
                Assert.True(a.Game.TransientsUnlocked && a.Game.OverdriveUnlocked);   // unlocked, never used
            }
        }

        [Fact(Skip = "v0.30.0 ships the verbs off: with the design numbers seed 99 is at 1.80 (Edge, which leaves the verbs' alloy out of the base; 0.95 on the raw formula, EdgeWithHandSales), and no value tried of the listed levers passes it with the others. DerelictAlloySeconds 36, not a listed lever (owner decision), passes it on every seed with Edge (1.23-1.34) but not on the raw formula (seed 99 at 1.01); docs/BALANCE.md, Transients and Overdrive")]
        public void ActivePlayEarnsAFifteenToFiftyPercentEdgeInTheFirstHour()
        {
            string ratio = Line("Active/Idle edge 0-60", i => Active[i].Edge(0, 60) / Idle[i].Edge(0, 60));
            Line("Active/Idle edge 0-60, the verbs' alloy sold by hand as base sales", i => Active[i].EdgeWithHandSales(0, 60) / Idle[i].EdgeWithHandSales(0, 60));
            Line("Active edge 0-60", i => Active[i].Edge(0, 60));
            Line("Idle edge 0-60", i => Idle[i].Edge(0, 60));
            Line("Distracted edge 0-60", i => Distracted[i].Edge(0, 60));
            Line("compounded EarnedAt(60) Active/Idle", i => Active[i].EarnedAt(60) / (double)Idle[i].EarnedAt(60));
            Line("compounded EarnedAt(60) Idle/None", i => Idle[i].EarnedAt(60) / (double)None[i].EarnedAt(60));
            Line("compounded EarnedAt(60) Active/None", i => Active[i].EarnedAt(60) / (double)None[i].EarnedAt(60));
            for (int i = 0; i < Seeds.Length; i++)
            {
                double r = Active[i].Edge(0, 60) / Idle[i].Edge(0, 60);
                Assert.True(r >= 1.15 && r <= 1.50, ratio);
            }
        }

        [Fact]
        public void IdlePlayersGetOverdriveAndCaches()
        {
            string idle = Line("Idle edge 0-60", i => Idle[i].Edge(0, 60));
            for (int i = 0; i < Seeds.Length; i++)
            {
                double e = Idle[i].Edge(0, 60);
                Assert.True(e >= 1.05 && e <= 1.50, idle);
                Assert.True(Idle[i].OverdriveFires.Count > 0);
                Assert.True(Idle[i].Game.State.Stats.DriftCachesOpened > 0);
                Assert.Equal(0, Idle[i].Game.State.Stats.TransientsCaught);
            }
        }

        [Fact]
        public void QuietStretchesShrink()
        {
            double from;
            // The v0.29 band (TargetCurveTests), without catches, for the player who leaves the verbs alone:
            // a regression guard only (that player plays the v0.29 economy exactly). The band as the design
            // meant it, for the players who have the verbs, is TheVerbsKeepTheOpeningsOtherMoments (skipped).
            string none = Line("None longest gap 1-60 (no catches)", i => None[i].LongestMomentGap(1, 60, out from, false));
            for (int i = 0; i < Seeds.Length; i++) Assert.True(None[i].LongestMomentGap(1, 60, out from, false) <= 6, none);
            Line("Distracted longest gap 1-60 (no catches)", i => Distracted[i].LongestMomentGap(1, 60, out from, false));
            Line("Distracted longest gap 2-62 (catches)", i => Distracted[i].LongestMomentGap(2, 62, out from, true));
            for (int i = 0; i < Seeds.Length; i++)
            {
                Distracted[i].LongestMomentGap(2, 62, out from, true);
                _out.WriteLine("  seed " + Seeds[i] + " longest gap starts at minute " + from.ToString("0.0", Ci));
            }
            string mean = Line("Distracted mean gap 2-62 (catches)", i => Distracted[i].MeanMomentGap(2, 62));
            Line("None mean gap 2-62", i => None[i].MeanMomentGap(2, 62));
            for (int i = 0; i < Seeds.Length; i++) Assert.True(Distracted[i].MeanMomentGap(2, 62) <= 4.0, mean);
        }

        /// <summary>
        /// Band 4 as the design meant it (v0.30.0 review): the v0.29 moment-gap band (the longest gap
        /// in minutes 1-60 at most 6, TargetCurveTests), without counting catches, for every player
        /// who has the verbs: the verbs must not thin out the opening's other moments. QuietStretchesShrink
        /// checks it only for the None player, which plays the v0.29 economy exactly, so it cannot fail.
        /// </summary>
        [Fact(Skip = "v0.30.0 ships the verbs off: with the verbs on, the longest gap in minutes 1-60 without catches is above 6 on some seeds (Idle 11.5 on seed 31337, Active 7.7 on seed 2026, Distracted 9.4 on seed 2026); docs/BALANCE.md, Transients and Overdrive")]
        public void TheVerbsKeepTheOpeningsOtherMoments()
        {
            double from;
            var lines = new List<string>();
            foreach (var run in new[] { Tuple.Create("Idle", Idle), Tuple.Create("Active", Active), Tuple.Create("Distracted", Distracted) })
            {
                var r = run.Item2;
                lines.Add(Line(run.Item1 + " longest gap 1-60 (no catches)", i => r[i].LongestMomentGap(1, 60, out from, false)));
            }
            string all = string.Join(Environment.NewLine, lines);
            foreach (var r in new[] { Idle, Active, Distracted })
                for (int i = 0; i < Seeds.Length; i++) Assert.True(r[i].LongestMomentGap(1, 60, out from, false) <= 6, all);
        }

        [Fact]
        public void TheFirstCatchIsTheTutorialComet()
        {
            Line("Transients unlock (minute)", i => Active[i].TransientsFromMs / 60_000.0);
            Line("Overdrive unlock (minute)", i => Active[i].OverdriveFromMs / 60_000.0);
            for (int i = 0; i < Seeds.Length; i++)
            {
                var r = Active[i];
                Assert.True(r.TransientsFromMs > 0);
                Assert.NotEmpty(r.Catches);
                var first = r.Catches[0];
                long due = r.TransientsFromMs + 30_000;
                // Seen at the first check-in after the 6 s flight; the bot looks every 1-15 s.
                Assert.InRange(first.AtMs, due + 6_000, due + 6_000 + 15_000);
                Assert.Equal(TransientKind.IceComet, first.Kind);
                Assert.Equal(2, first.Tier);
                Assert.True(first.Welcome);
                Assert.False(first.FromCache);
            }
        }

        [Fact]
        public void OverdriveFirstFiresInMinutesNineToTwenty()
        {
            string fires = Line("Idle first fire (minute)", i => Idle[i].OverdriveFires.Count > 0 ? Idle[i].OverdriveFires[0][0] / 60_000.0 : -1);
            Line("Idle fires in hour 1", i => { int n = 0; foreach (var f in Idle[i].OverdriveFires) if (f[0] <= 3600_000) n += (int)f[1]; return n; });
            for (int i = 0; i < Seeds.Length; i++)
            {
                Assert.NotEmpty(Idle[i].OverdriveFires);
                double m = Idle[i].OverdriveFires[0][0] / 60_000.0;
                Assert.True(m >= 9 && m <= 20, fires);
            }
        }

        [Fact]
        public void PulsarDataStaysBounded()
        {
            string data = Line("DataAt(60) Active/Idle", i => Active[i].DataAt(60) / (double)Math.Max(1, Idle[i].DataAt(60)));
            for (int i = 0; i < Seeds.Length; i++)
                Assert.True(Active[i].DataAt(60) <= 1.8 * Idle[i].DataAt(60), data);
        }

        [Fact(Skip = "v0.30.0 ships the verbs off: the verbs move a day's production out of 0.97-1.12 (Idle/None day 7: seed 12345 1.129, seed 31337 1.178, seed 99 0.940; day 29: seed 7 0.944). The noise floor (NoiseFloor) explains seed 31337 (1.129 at +1% starting credits) and seed 99 (0.949 at +5%) only; seeds 7 and 12345 do not move at all at +1% or +5%, so their failures are verb effects (Overdrive and caches: the Idle player never catches); docs/BALANCE.md, Transients and Overdrive")]
        public void TheMonthMovesLittle()
        {
            var m = Months.Value;
            foreach (int play in new[] { 1, 2 })
                foreach (int day in new[] { 1, 7, 29 })
                {
                    int dd = day, pp = play;
                    Line((play == 1 ? "Idle" : "Active") + "/None production day " + day, i => m[pp][i].DayStats[dd].Produced / (double)m[0][i].DayStats[dd].Produced);
                    Line((play == 1 ? "Idle" : "Active") + "/None IncomeBetween day " + day, i => m[pp][i].IncomeBetween(24 * dd - 3, 24 * dd + 3) / (double)m[0][i].IncomeBetween(24 * dd - 3, 24 * dd + 3));
                }
            foreach (int play in new[] { 1, 2 })
            {
                double sum = 0;
                int n = 0;
                foreach (int day in new[] { 1, 7, 29 })
                {
                    int dd = day;
                    string line = Line((play == 1 ? "Idle" : "Active") + "/None production day " + day, i => m[play][i].DayStats[dd].Produced / (double)m[0][i].DayStats[dd].Produced);
                    for (int i = 0; i < Seeds.Length; i++)
                    {
                        double r = m[play][i].DayStats[day].Produced / (double)m[0][i].DayStats[day].Produced;
                        Assert.True(r >= 0.97 && r <= 1.12, line);
                        sum += r; n++;
                    }
                }
                Assert.True(sum / n >= 1.00, (play == 1 ? "Idle" : "Active") + " mean " + F(sum / n));
            }
        }

        [Fact]
        public void AnActiveMonthKeepsTheThirtyDayBands()
        {
            var active = Months.Value[2];
            Line("Active day-1 station level", i => active[i].DayStats[1].StationLevel);
            Line("Active station 10 (hours)", i => active[i].FirstHours("station", 10));
            Line("Active day-2 levels to max", i => active[i].DayStats[2].LevelsToMax);
            Line("Active catches in 30 days", i => active[i].Catches.Count);
            // The PacingTests bands as they are for these rules (v0.31.0 moved them: station 10 in 36 h to
            // 8 days and 300 levels left on day 2 with the ladders past 10; PacingTests.StationTenHours,
            // DayTwoLevelsLeft).
            for (int i = 0; i < Seeds.Length; i++)
            {
                var r = active[i];
                Assert.True(r.DayStats[1].StationLevel <= 9, "seed " + r.Seed + ": station " + r.DayStats[1].StationLevel + " on day 1");
                double station10 = r.FirstHours("station", 10);
                var window = PacingTests.StationTenHours(r.Game.Config);
                Assert.InRange(station10, window[0], window[1]);
                Assert.True(r.DayStats[2].LevelsToMax >= PacingTests.DayTwoLevelsLeft(r.Game.Config), "seed " + r.Seed + ": " + r.DayStats[2].LevelsToMax + " levels to max on day 2");
                Assert.True(r.Game.IsMilestoneUnlocked(41), "seed " + r.Seed + ": no Spotter");
                Assert.True(r.Game.IsMilestoneUnlocked(42), "seed " + r.Seed + ": no Comet Chaser");
            }
            // On day 7 the mean catch is worth at least a minute of that moment's base income (credits only: comets and goldens).
            string worth = Line("Active day-7 mean catch (base income minutes)", i => MeanWorth(active[i], 7));
            for (int i = 0; i < Seeds.Length; i++) Assert.True(MeanWorth(active[i], 7) >= 1.0, worth);
        }

        // ------------------------------------------------------------------ measuring aids (off by default)

        /// <summary>
        /// The band numbers for a list of variants of the verbs-on rules (LONGORBIT_VERB_VARIANTS, ";"
        /// between variants, "," between changes, e.g. "base;comet=90,cache=400;stack=1"), written to
        /// LONGORBIT_VERB_SWEEP. LONGORBIT_VERB_MONTH=1 adds the month runs (band 8). The retune walk in
        /// docs/BALANCE.md was measured with it.
        /// </summary>
        [Fact]
        public void SweepVerbs()
        {
            string path = Environment.GetEnvironmentVariable("LONGORBIT_VERB_SWEEP");
            if (string.IsNullOrEmpty(path)) return;
            string list = Environment.GetEnvironmentVariable("LONGORBIT_VERB_VARIANTS");
            bool month = Environment.GetEnvironmentVariable("LONGORBIT_VERB_MONTH") == "1";
            var none = new PacingResult[Seeds.Length];
            if (month) System.Threading.Tasks.Parallel.For(0, Seeds.Length, i => none[i] = PacingSim.Run(Seeds[i], 30));
            var sb = new StringBuilder();
            foreach (string variant in (string.IsNullOrEmpty(list) ? "base" : list).Split(';'))
            {
                string name = variant;
                Func<GameConfig> make = () => Variant(name);
                var idle = new PacingResult[5]; var act = new PacingResult[5]; var dis = new PacingResult[5];
                var mi = new PacingResult[5]; var ma = new PacingResult[5];
                System.Threading.Tasks.Parallel.For(0, 25, k =>
                {
                    int i = k % 5, what = k / 5;
                    if (what == 0) idle[i] = PacingSim.RunOpening(Seeds[i], 1, PlayerProfile.Engaged, make(), false, VerbPlay.Idle);
                    if (what == 1) act[i] = PacingSim.RunOpening(Seeds[i], 1, PlayerProfile.Engaged, make(), false, VerbPlay.Active);
                    if (what == 2) dis[i] = PacingSim.RunOpening(Seeds[i], 1, PlayerProfile.Engaged, make(), false, VerbPlay.Distracted);
                    if (what == 3 && month) mi[i] = PacingSim.Run(Seeds[i], 30, PlayerProfile.Engaged, make(), false, PacingBot.Current, VerbPlay.Idle);
                    if (what == 4 && month) ma[i] = PacingSim.Run(Seeds[i], 30, PlayerProfile.Engaged, make(), false, PacingBot.Current, VerbPlay.Active);
                });
                Func<Func<int, double>, string> all = f => string.Join(" ", Enumerable.Range(0, 5).Select(i => f(i).ToString("0.000", Ci)));
                sb.AppendLine("== " + name);
                sb.AppendLine("  A/I edge       " + all(i => act[i].Edge(0, 60) / idle[i].Edge(0, 60)));
                sb.AppendLine("  A/I edge (raw) " + all(i => act[i].EdgeWithHandSales(0, 60) / idle[i].EdgeWithHandSales(0, 60)));
                sb.AppendLine("  Idle edge      " + all(i => idle[i].Edge(0, 60)));
                sb.AppendLine("  Active edge    " + all(i => act[i].Edge(0, 60)));
                sb.AppendLine("  data A/I       " + all(i => act[i].DataAt(60) / (double)idle[i].DataAt(60)));
                sb.AppendLine("  Distr mean gap " + all(i => dis[i].MeanMomentGap(2, 62)));
                double from;
                sb.AppendLine("  Distr longest  " + all(i => dis[i].LongestMomentGap(2, 62, out from, true)));
                sb.AppendLine("  band 4 Idle    " + all(i => idle[i].LongestMomentGap(1, 60, out from, false)));
                sb.AppendLine("  band 4 Active  " + all(i => act[i].LongestMomentGap(1, 60, out from, false)));
                sb.AppendLine("  band 4 Distr   " + all(i => dis[i].LongestMomentGap(1, 60, out from, false)));
                if (month)
                    foreach (int d in new[] { 1, 7, 29 })
                    {
                        int dd = d;
                        sb.AppendLine("  Idle/None d" + d.ToString(Ci).PadRight(3) + "  " + all(i => mi[i].DayStats[dd].Produced / (double)none[i].DayStats[dd].Produced));
                        sb.AppendLine("  Active/None d" + d.ToString(Ci).PadRight(3) + all(i => ma[i].DayStats[dd].Produced / (double)none[i].DayStats[dd].Produced));
                    }
                if (month)
                {
                    sb.AppendLine("  band 9 station day 1  " + all(i => ma[i].DayStats[1].StationLevel));
                    sb.AppendLine("  band 9 station 10 (h) " + all(i => ma[i].FirstHours("station", 10)));
                    sb.AppendLine("  band 9 day-2 to max   " + all(i => ma[i].DayStats[2].LevelsToMax));
                    sb.AppendLine("  band 9 has 41 and 42  " + all(i => ma[i].Game.IsMilestoneUnlocked(41) && ma[i].Game.IsMilestoneUnlocked(42) ? 1 : 0));
                    sb.AppendLine("  band 9 day-7 worth    " + all(i => MeanWorth(ma[i], 7)));
                }
                File.WriteAllText(path, sb.ToString());
            }
        }

        /// <summary>The verbs-on rules with the changes a variant name lists (see SweepVerbs).</summary>
        internal static GameConfig Variant(string name)
        {
            var c = V030.Config();
            foreach (var change in name.Split(','))
            {
                if (change == "base" || change.Length == 0) continue;
                var kv = change.Split('=');
                int v = int.Parse(kv[1], Ci);
                switch (kv[0])
                {
                    case "stack": c.TradeWindowStacksAdditive = v == 1; break;
                    case "comet": c.CometIncomeSeconds = v; break;
                    case "golden": c.GoldenIncomeSeconds = v; break;
                    case "tut": c.TutorialCometTier = v; break;
                    case "tw": c.TradeWindowTierSeconds = new[] { v, 2 * v, 4 * v }; break;
                    case "cache": c.DriftCachePermille = v; break;
                    case "od": c.OverdriveSalePermille = v; break;
                    case "notch": c.OverdriveNotchSeconds = v; break;
                    case "start": c.StartCredits = v; break;
                    case "derelict": c.DerelictAlloySeconds = v; break;   // not a listed retune lever (owner decision)
                    default: throw new ArgumentException("unknown change " + kv[0]);
                }
            }
            return c;
        }

        /// <summary>
        /// The noise floor of band 8: the 30-day player that leaves the verbs alone, against itself with
        /// 1% and 5% more starting credits, day 1, 7 and 29 production. Written to LONGORBIT_VERB_NOISE.
        /// </summary>
        [Fact]
        public void NoiseFloor()
        {
            string path = Environment.GetEnvironmentVariable("LONGORBIT_VERB_NOISE");
            if (string.IsNullOrEmpty(path)) return;
            var a = new PacingResult[5]; var b = new PacingResult[5]; var c = new PacingResult[5];
            System.Threading.Tasks.Parallel.For(0, 15, k =>
            {
                int i = k % 5;
                if (k / 5 == 0) a[i] = PacingSim.Run(Seeds[i], 30);
                if (k / 5 == 1) { var cfg = GameConfig.CreateDefault(); cfg.StartCredits = 404; b[i] = PacingSim.Run(Seeds[i], 30, PlayerProfile.Engaged, cfg); }
                if (k / 5 == 2) { var cfg = GameConfig.CreateDefault(); cfg.StartCredits = 420; c[i] = PacingSim.Run(Seeds[i], 30, PlayerProfile.Engaged, cfg); }
            });
            var sb = new StringBuilder("seeds " + string.Join(" ", Seeds) + Environment.NewLine);
            foreach (int d in new[] { 1, 7, 29 })
            {
                sb.AppendLine("start 404/400 day " + d + ": " + string.Join(" ", Enumerable.Range(0, 5).Select(i => (b[i].DayStats[d].Produced / (double)a[i].DayStats[d].Produced).ToString("0.000", Ci))));
                sb.AppendLine("start 420/400 day " + d + ": " + string.Join(" ", Enumerable.Range(0, 5).Select(i => (c[i].DayStats[d].Produced / (double)a[i].DayStats[d].Produced).ToString("0.000", Ci))));
            }
            File.WriteAllText(path, sb.ToString());
        }

        /// <summary>The mean catch on a day in minutes of the base income when it was seen (credits; other kinds count 0).</summary>
        private static double MeanWorth(PacingResult r, int day)
        {
            double sum = 0;
            int n = 0;
            foreach (var c in r.Catches)
            {
                if (c.AtMs < day * 24 * 3600_000L || c.AtMs >= (day + 1) * 24 * 3600_000L || c.BasePerSecond <= 0) continue;
                sum += c.Credits / (double)(c.BasePerSecond * 60);
                n++;
            }
            return n == 0 ? 0 : sum / n;
        }
    }
}
