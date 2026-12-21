using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace LongOrbit.Core.Tests.Pacing
{
    /// <summary>How often the simulated player opens the game after the first session.</summary>
    public enum PlayerProfile
    {
        /// <summary>Seven check-ins a day (07:30 to 22:30, about every 2.5 hours), 2-5 minutes each.</summary>
        Engaged = 0,
        /// <summary>Two check-ins a day (08:00 and 22:00): the day gap is 14 hours, past the 12 hour accrual cap.</summary>
        Casual = 1,
        /// <summary>One check-in a day (20:00), 24 hours apart: every absence runs into the accrual cap.</summary>
        Daily = 2,
    }

    /// <summary>Which habits the simulated player has.</summary>
    public enum PacingBot
    {
        /// <summary>
        /// v0.21.0: sells alloy above a reserve, saves for and builds megaprojects, buys research
        /// vessels to analyse anomalies, claims weekly event rewards as soon as they are reached,
        /// and terraforms its colony worlds one after another once the station is finished. Since
        /// v0.24.0 it queues stages behind those under way when the rules have a build queue.
        /// </summary>
        Current = 0,
        /// <summary>
        /// The v0.15.0 player, for the "before" runs: all-or-nothing alloy auto-sell, no
        /// megaprojects, and the old research order (Autonomous Operations eleventh).
        /// </summary>
        V015 = 1,
        /// <summary>The v0.16.0 player, for the v0.19.0 "before" runs: everything but anomalies.</summary>
        V016 = 2,
        /// <summary>
        /// v0.31.0, reported only (never banded): the Current player, except that from station level
        /// 10 it keeps saving for station levels 11-15 before a megaproject stage (it skips the
        /// "megaproject stage first" habit of Reserve). It bounds the upside of rushing the sale steps
        /// (docs/BALANCE.md, "Climb past 10"). With the station capped at 10 it plays exactly as Current.
        /// </summary>
        StationFirst = 3,
    }

    /// <summary>
    /// How the simulated player uses Transients and Overdrive (v0.30.0). None leaves both alone (the
    /// v0.29 player; every existing band and the baseline report use it).
    /// </summary>
    public enum VerbPlay
    {
        /// <summary>Never catches, opens or fires.</summary>
        None = 0,
        /// <summary>Opens Drift Caches whenever there are any and fires every charge it can (auto-fire); never catches.</summary>
        Idle = 1,
        /// <summary>
        /// Catches whatever is up (a live Transient, or the oldest cache once one can be caught), then
        /// opens the rest; fires everything inside a Trade Window, otherwise all charges but one once
        /// it has two (keeping one for a window), or a full gauge.
        /// </summary>
        Active = 2,
        /// <summary>Active, but looks away for 30% of the live Transients (a seeded choice per slot).</summary>
        Distracted = 3,
    }

    /// <summary>A catch that paid out in a verb run (PacingResult.Catches).</summary>
    public sealed class PacingCatch
    {
        /// <summary>Game time of the check-in that saw the payout.</summary>
        public long AtMs;
        public TransientKind Kind;
        public int Tier;
        public bool FromCache, Welcome;
        public long Credits, Data, Alloy;
        public int TradeSeconds;
        /// <summary>The base income per second (IncomeView) when the check-in saw it, internal credits.</summary>
        public long BasePerSecond;
    }

    /// <summary>Something the player would notice: a contract, a milestone, a new system, a research result...</summary>
    public sealed class PacingEvent
    {
        /// <summary>Game time since the game was created.</summary>
        public long AtMs;
        /// <summary>contract, commission, milestone, research, station, systems, sector, colonies, scouts, haulers, tier, facility, mega (a megaproject stage; Value = stages built in total), megaproject (a whole project; Value = projects complete), vessels (research vessels owned), anomaly (a result chosen; Value = results chosen in total), event (a weekly event tier claimed; Value = the tier), terraform (a terraforming stage; Value = stages finished in total), terraformed (a whole world; Value = worlds complete).</summary>
        public string Kind;
        public string Label;
        public long Value;

        public double Hours { get { return AtMs / 3600_000.0; } }

        /// <summary>True for events that count as progress the player can feel (not plain facility upgrades).</summary>
        public bool Meaningful { get { return Kind != "facility"; } }
    }

    /// <summary>A snapshot taken at the end of each simulated day.</summary>
    public sealed class PacingDay
    {
        public int Day;
        public long Credits;
        /// <summary>Credits earned during the day: sales, gas and rewards.</summary>
        public long Earned;
        /// <summary>Credits earned from production only (no rewards).</summary>
        public long Produced;
        public int StationLevel;
        public int Systems;
        public int Sector;
        public int Colonies;
        public long ResearchDone;
        public int ContractIndex;
        public long Commissions;
        public int MilestonesClaimed;
        public long HighestFacilityLevel;
        public long FacilityLevels;
        /// <summary>
        /// Levels still to buy before every standing facility is at its maximum, on the sites the
        /// worlds came with. The site a terraformed world opens (v0.21.0) is counted apart, in
        /// NewSiteLevelsToMax: it is built late, so it would otherwise reopen the ladder.
        /// </summary>
        public long LevelsToMax;
        /// <summary>Levels still to buy on the sites terraforming opened.</summary>
        public long NewSiteLevelsToMax;
        /// <summary>Whole units produced during the day: alloy delivered, ore extracted, research data.</summary>
        public long AlloyDelivered, OreExtracted, DataProduced;
        public int Haulers;
        public int Scouts;
        /// <summary>Megaproject stages built in total, and whole projects complete.</summary>
        public int MegaStages, MegaComplete;
        /// <summary>Research data banked at the end of the day, whole units.</summary>
        public long Data;
        /// <summary>Anomalies found and analyses finished, in total.</summary>
        public long AnomaliesFound, AnomaliesAnalysed;
        /// <summary>Terraforming stages finished and worlds fully terraformed, in total (v0.21.0).</summary>
        public int TerraformStages, WorldsTerraformed;
        /// <summary>Hours of absence during the day in which nothing was produced because the accrual cap ran out.</summary>
        public double CappedHours;
        public int CheckIns;
        /// <summary>Check-ins in which the player found nothing to buy or start (claims aside).</summary>
        public int EmptyCheckIns;
        /// <summary>The cheapest thing the player wanted but could not afford at the day's last check-in, in hours of income.</summary>
        public string Waiting;

        // ------------------------------------------------------------------ climb past 10 (v0.31.0)

        /// <summary>Game time at the end of the day, in ms since the game started: DayStats[d] is taken at 24 d + 15 hours (the game starts at 09:00).</summary>
        public long AtMs;
        /// <summary>Credits paid by the commissions claimed during the day (internal units): the Commissions flow row of the multiplier budget.</summary>
        public long CommissionCredits;
        /// <summary>Credits paid by the milestones claimed during the day (internal units): the Milestones flow row.</summary>
        public long MilestoneCredits;
        /// <summary>Credits paid by the weekly event tiers claimed during the day (internal units): the WeeklyEvents flow row.</summary>
        public long EventCredits;
        /// <summary>
        /// Income-raising events that finished during the day (PacingResult.IncomeEventMs): a producer
        /// level past 10 (Extractor, Refinery, Gas Harvester), a station level of 10 or more, an Expansion.
        /// </summary>
        public int IncomeEvents;
        /// <summary>The longest gap so far between two income-raising events, counting the gaps that end after hour 72 (ms; 0 before).</summary>
        public long MaxIncomeEventGapMs;
        /// <summary>Expansions finished in total.</summary>
        public int Expansions;
        /// <summary>Generator levels still to buy: MaxLevel minus the level, over every Generator.</summary>
        public long GeneratorLevelsLeft;
        /// <summary>Colonies short of power at the end of the day (ColonyPlan.PowerPermille under 1000).</summary>
        public int ThrottledColonies;
        /// <summary>
        /// The cheapest next sink at the end of the day, whole credits: the next Expansion (once they are
        /// open), megaproject stage, terraforming stage or station level; 0 when there is none.
        /// </summary>
        public long NextSinkPrice;
        /// <summary>Game.MultiplierNowPermille of every budget row at the end of the day, indexed by MultiplierSource.</summary>
        public int[] MultiplierPermille;
        /// <summary>Game.DeepestSector() at the end of the day (0-based: the home sector is 0).</summary>
        public int DeepestSector;
    }

    /// <summary>One weekly event as the simulated player saw it.</summary>
    public sealed class PacingWeek
    {
        public int Week;
        public WeeklyEventKind Kind;
        public long StartMs, EndMs;
        /// <summary>Highest tier reached (0-3).</summary>
        public int TiersReached;
        /// <summary>Goals and progress (display units) when last seen.</summary>
        public long Goal1, Goal3, Progress;
    }

    public sealed class PacingResult
    {
        public long Seed;
        public PlayerProfile Profile;
        public int Days;
        public readonly List<PacingEvent> Events = new List<PacingEvent>();
        public readonly List<PacingDay> DayStats = new List<PacingDay>();
        /// <summary>Hours each commission took from the claim before it to its own claim.</summary>
        public readonly List<double> CommissionHours = new List<double>();
        public Game Game;
        /// <summary>Stages the player queued behind one under way (v0.24.0), megaprojects and terraforming.</summary>
        public int MegaQueued, TerraformQueued;

        // ------------------------------------------------------------------ climb past 10 (v0.31.0)

        /// <summary>The habits the player had.</summary>
        public PacingBot Bot;
        /// <summary>
        /// When each income-raising event finished (game time in ms, in time order once the run is
        /// done): a producer level past 10 (Extractor, Refinery or Gas Harvester; Generators are power,
        /// not income), a station level of 10 or more, or an Expansion. Exact times: a level queued
        /// behind another starts at its end (Game.Buy.cs), so each finish is reconstructed from the end
        /// time seen when it was bought.
        /// </summary>
        public readonly List<long> IncomeEventMs = new List<long>();
        /// <summary>The highest Game.MultiplierNowPermille seen for each budget row (index as MultiplierBudget.Rows), at every check-in and day end.</summary>
        public int[] MultiplierMax;
        /// <summary>
        /// When each budget row first reached its ReachPermille and LateReachPermille (game time in ms;
        /// -1 if never). Exact for the station's sale (the station level's end), Expansions (the
        /// Expansion's end) and the facility ladder (the level's end); for the other rows the first
        /// check-in that saw it (at most one look late).
        /// </summary>
        public long[] MultiplierReachMs, MultiplierLateReachMs;

        /// <summary>Production income per hour on a day (sales and gas, no rewards), whole credits.</summary>
        public double ProducedPerHour(int day) { return DayStats[day].Produced / 24.0 / Units.Credits; }

        /// <summary>The longest gap in hours between two income-raising events, counting the gaps that end after <paramref name="afterHours"/>; with <paramref name="toEnd"/> also the stretch from the last one to the end of the run.</summary>
        public double LongestIncomeEventGapHours(double afterHours, bool toEnd = false)
        {
            var times = new List<long>(IncomeEventMs);
            times.Sort();
            long longest = 0;
            for (int i = 1; i < times.Count; i++)
                if (times[i] > afterHours * 3600_000 && times[i] - times[i - 1] > longest) longest = times[i] - times[i - 1];
            if (toEnd && times.Count > 0) longest = Math.Max(longest, Days * 24 * 3600_000L - 9 * 3600_000L - times[times.Count - 1]);
            return longest / 3600_000.0;
        }

        // ------------------------------------------------------------------ verb play (v0.30.0)

        /// <summary>How the player used Transients and Overdrive.</summary>
        public VerbPlay Verbs;
        /// <summary>Every catch that paid out, in order.</summary>
        public readonly List<PacingCatch> Catches = new List<PacingCatch>();
        /// <summary>{game time in ms, charges fired} for every Overdrive fire.</summary>
        public readonly List<long[]> OverdriveFires = new List<long[]>();
        /// <summary>When Transients and Overdrive unlocked (game time in ms), -1 if never.</summary>
        public long TransientsFromMs = -1, OverdriveFromMs = -1;
        /// <summary>
        /// Read right after the settlement of every check-in: {game time in ms, Stats.CreditsIncome,
        /// Stats.CreditsBoostExtra, Stats.CreditsCaught, CreditsEarnedTotal, data gained, hand sales}. Data
        /// gained is data produced plus data rewards: what the claims paid and what the verbs paid (catches
        /// and caches). Hand sales are the credits from Game.Sell (station stock sold by hand), part of CreditsIncome.
        /// </summary>
        public readonly List<long[]> VerbSamples = new List<long[]>();

        private long[] SampleAtOrAfter(double minutes)
        {
            foreach (var s in VerbSamples) if (s[0] >= minutes * 60_000) return s;
            return null;
        }

        private long[] SampleAtOrBefore(double minutes)
        {
            long[] best = null;
            foreach (var s in VerbSamples) if (s[0] <= minutes * 60_000) best = s;
            return best;
        }

        /// <summary>
        /// The edge the verbs give, without compounding, between two minutes: (sales + catch credits) /
        /// (sales - the boost's extra), each the difference between the check-ins bounding the window.
        /// 1 for a player who never fires or catches. A Derelict's alloy (v0.30.0 measurement note): the
        /// opening player sells its spare station alloy by hand, so alloy a catch brought in turns into
        /// sales, which would count it as base economy. The base therefore leaves out the market value of
        /// the alloy the verbs paid, up to what was sold by hand in the window (EdgeWithHandSales keeps
        /// it in, the uncorrected measure, for the report).
        /// </summary>
        public double Edge(double fromMinutes, double toMinutes) { return Edge(fromMinutes, toMinutes, false); }

        /// <summary>As Edge, with the verbs' alloy sold by hand counted as base sales (the uncorrected measure, reported only).</summary>
        public double EdgeWithHandSales(double fromMinutes, double toMinutes) { return Edge(fromMinutes, toMinutes, true); }

        private double Edge(double fromMinutes, double toMinutes, bool handSales)
        {
            var a = SampleAtOrAfter(fromMinutes);
            var b = SampleAtOrBefore(toMinutes);
            if (a == null || b == null || b[0] <= a[0]) return 0;
            double sales = b[1] - a[1], boost = b[2] - a[2], caught = b[3] - a[3];
            double verbAlloy = handSales ? 0 : Math.Min(b[6] - a[6], b[7] - a[7]);
            double baseSales = sales - boost - verbAlloy;
            return baseSales <= 0 ? 0 : (sales + caught) / baseSales;
        }

        /// <summary>Credits earned in total (sales and rewards, compounded) by a minute; reported, not asserted.</summary>
        public long EarnedAt(double minutes) { var s = SampleAtOrBefore(minutes); return s == null ? 0 : s[4]; }

        /// <summary>Research data gained by a minute: produced, plus what catches and caches paid.</summary>
        public long DataAt(double minutes) { var s = SampleAtOrBefore(minutes); return s == null ? 0 : s[5]; }

        /// <summary>Mean minutes between big moments from <paramref name="fromMinutes"/> to <paramref name="toMinutes"/>, both ends counted as moments.</summary>
        public double MeanMomentGap(double fromMinutes, double toMinutes, bool withCatches = true)
        {
            int n = 0;
            foreach (var e in Moments)
            {
                double m = e.AtMs / 60_000.0;
                if (m <= fromMinutes || m >= toMinutes || (!withCatches && e.Kind == "catch")) continue;
                n++;
            }
            return (toMinutes - fromMinutes) / (n + 1);
        }

        /// <summary>True once every megaproject and every world the player could terraform is done: nothing is left to spend on.</summary>
        public bool EverythingBuilt()
        {
            if (Game.MegaprojectsCompleted() < Game.Config.Megaprojects.Count) return false;
            foreach (var c in Game.State.Colonies)
                if (Game.CanBeTerraformed(Game.FindBody(c.BodyId)) && !Game.TerraformComplete(c.BodyId)) return false;
            return true;
        }
        /// <summary>{game time in ms, lifetime credits from production} at every check-in.</summary>
        public readonly List<long[]> Production = new List<long[]>();

        /// <summary>Average production income per hour between two times (hours), in whole credits.</summary>
        public long IncomeBetween(double fromHours, double toHours)
        {
            long[] a = null, b = null;
            foreach (var p in Production)
            {
                if (a == null && p[0] >= fromHours * 3600_000) a = p;
                if (p[0] <= toHours * 3600_000) b = p;
            }
            if (a == null || b == null || b[0] <= a[0]) return 0;
            return (long)((decimal)(b[1] - a[1]) / Units.Credits * 3600_000 / (b[0] - a[0]));
        }

        /// <summary>Bottleneck dumps (2 h, 6 h, days 1, 3 and 10) when requested; null otherwise.</summary>
        public StringBuilder Diagnostics;

        // ------------------------------------------------------------------ the opening (v0.29.0)

        /// <summary>True for a run with the opening schedule (PacingSim.RunOpening).</summary>
        public bool Opening;
        /// <summary>{game time in ms, Game.SalesPerTick(), credits, station alloy, alloy sell reserve (whole units, -1 keeps all), Stats.CreditsIncome} read right after the settlement of every check-in of an opening run.</summary>
        public readonly List<long[]> Sales = new List<long[]>();
        /// <summary>The first sales rate above zero (internal credits per tick) and when it was seen; R0 of the target curve.</summary>
        public long R0;
        public long FirstSaleMs = -1;
        /// <summary>Check-ins (game time in ms) in which the player bought something: credits invested or a research project started.</summary>
        public readonly List<long> PurchaseMs = new List<long>();
        /// <summary>Big moments of an opening run: breakpoint, survey, system, colony, research, station.</summary>
        public readonly List<PacingEvent> Moments = new List<PacingEvent>();
        /// <summary>What the opening player bought or started at each check-in of its first two hours ("Extractor 3-5 Kepra", "hauler 2", ...), for the trace.</summary>
        public readonly List<PacingEvent> Actions = new List<PacingEvent>();

        /// <summary>
        /// Income multiple at a minute of the opening: the mean sales rate of the check-ins in the
        /// window ending then, over R0. 0 before the first sale.
        /// </summary>
        public double MultipleAt(double minutes, double windowMinutes)
        {
            if (R0 <= 0) return 0;
            double sum = 0;
            int n = 0;
            long to = (long)(minutes * 60_000), from = (long)((minutes - windowMinutes) * 60_000);
            foreach (var s in Sales)
                if (s[0] > from && s[0] <= to) { sum += s[1]; n++; }
            return n == 0 ? 0 : sum / n / R0;
        }

        /// <summary>
        /// Income multiple at the end of day <paramref name="day"/>: production income (sales, gas,
        /// no rewards) per second over the six hours around that moment, over R0.
        /// </summary>
        public double DayMultiple(int day)
        {
            if (R0 <= 0) return 0;
            double hour = 24.0 * day;
            long perHour = IncomeBetween(hour - 3, hour + 3);
            return perHour * (double)Units.Credits / 3600.0 / R0;
        }

        /// <summary>Median seconds between consecutive purchase check-ins, for gaps ending in (fromMinutes, toMinutes]. -1 with none.</summary>
        public double MedianPurchaseGap(double fromMinutes, double toMinutes)
        {
            var gaps = new List<double>();
            for (int i = 1; i < PurchaseMs.Count; i++)
            {
                long t = PurchaseMs[i];
                if (t <= fromMinutes * 60_000 || t > toMinutes * 60_000) continue;
                gaps.Add((t - PurchaseMs[i - 1]) / 1000.0);
            }
            if (gaps.Count == 0) return -1;
            gaps.Sort();
            int m = gaps.Count / 2;
            return gaps.Count % 2 == 1 ? gaps[m] : (gaps[m - 1] + gaps[m]) / 2;
        }

        /// <summary>Longest stretch (minutes) between big moments from <paramref name="fromMinutes"/> to <paramref name="toMinutes"/>, counting both ends.</summary>
        public double LongestMomentGap(double fromMinutes, double toMinutes, out double startsAt)
        {
            return LongestMomentGap(fromMinutes, toMinutes, out startsAt, true);
        }

        /// <summary>As LongestMomentGap, counting catches (verb runs, v0.30.0) as moments or not.</summary>
        public double LongestMomentGap(double fromMinutes, double toMinutes, out double startsAt, bool withCatches)
        {
            double last = fromMinutes, longest = 0;
            startsAt = fromMinutes;
            foreach (var e in Moments)
            {
                double m = e.AtMs / 60_000.0;
                if (m < fromMinutes || (!withCatches && e.Kind == "catch")) continue;
                if (m > toMinutes) break;
                if (m - last > longest) { longest = m - last; startsAt = last; }
                last = m;
            }
            if (toMinutes - last > longest) { longest = toMinutes - last; startsAt = last; }
            return longest;
        }

        /// <summary>Every weekly event the player saw, by week (v0.20.0).</summary>
        public readonly SortedDictionary<int, PacingWeek> Weeks = new SortedDictionary<int, PacingWeek>();

        /// <summary>The weekly events that ended before the run did.</summary>
        public List<PacingWeek> EndedWeeks()
        {
            var list = new List<PacingWeek>();
            foreach (var w in Weeks.Values) if (w.EndMs <= PacingSim.StartMs + Days * 24 * 3600_000L) list.Add(w);
            return list;
        }

        /// <summary>"w2902 Industrial 3/3 (64h), ..." for messages and the report.</summary>
        public string DescribeWeeks()
        {
            var sb = new StringBuilder();
            foreach (var w in Weeks.Values)
            {
                if (sb.Length > 0) sb.Append(", ");
                sb.Append(w.Kind.ToString().Substring(0, 5)).Append(' ').Append(w.TiersReached).Append("/3");
                sb.Append(" (").Append(((w.EndMs - w.StartMs) / 3600_000).ToString(CultureInfo.InvariantCulture)).Append("h");
                if (w.EndMs > PacingSim.StartMs + Days * 24 * 3600_000L) sb.Append(", running");
                sb.Append(')');
            }
            return sb.ToString();
        }

        /// <summary>Events in time order (research and station events are logged when they finish, which can be before the check-in that notices them).</summary>
        public void SortEvents()
        {
            var ordered = new List<PacingEvent>(Events);
            // Stable: equal times keep their logged order.
            var index = new Dictionary<PacingEvent, int>();
            for (int i = 0; i < ordered.Count; i++) index[ordered[i]] = i;
            ordered.Sort((a, b) => a.AtMs != b.AtMs ? a.AtMs.CompareTo(b.AtMs) : index[a].CompareTo(index[b]));
            Events.Clear();
            Events.AddRange(ordered);
        }

        /// <summary>First time (hours) an event of this kind happened, optionally with at least this value; -1 if never.</summary>
        public double FirstHours(string kind, long minValue = long.MinValue)
        {
            foreach (var e in Events) if (e.Kind == kind && e.Value >= minValue) return e.Hours;
            return -1;
        }

        public double FirstHours(string kind, string label)
        {
            foreach (var e in Events) if (e.Kind == kind && e.Label == label) return e.Hours;
            return -1;
        }

        public int Count(string kind, double beforeHours)
        {
            int n = 0;
            foreach (var e in Events) if (e.Kind == kind && e.Hours <= beforeHours) n++;
            return n;
        }

        /// <summary>Longest stretch (hours) without a meaningful event between <paramref name="fromHours"/> and the end of the run.</summary>
        public double LongestQuietHours(double fromHours, out double startsAt)
        {
            double last = fromHours, longest = 0;
            startsAt = fromHours;
            foreach (var e in Events)
            {
                if (!e.Meaningful || e.Hours < fromHours) continue;
                if (e.Hours - last > longest) { longest = e.Hours - last; startsAt = last; }
                last = e.Hours;
            }
            double end = Days * 24.0;
            if (end - last > longest) { longest = end - last; startsAt = last; }
            return longest;
        }

        public string Describe(bool withEvents)
        {
            var sb = new StringBuilder();
            var ci = CultureInfo.InvariantCulture;
            sb.AppendLine("seed " + Seed + ", " + Profile + ", " + Days + " days");
            if (withEvents)
            {
                foreach (var e in Events)
                {
                    if (e.Kind == "facility" || e.Kind == "commission") continue;
                    sb.AppendLine(string.Format(ci, "  {0,8}  {1,-10} {2}", Stamp(e.AtMs), e.Kind, e.Label));
                }
            }
            sb.AppendLine(" day  credits   earned/h  prod/h   stn sys sec col res  con  com  ms  maxLv lvls tomax hl sc mega    data  anom  capped  empty  waiting for");
            foreach (var d in DayStats)
            {
                sb.AppendLine(string.Format(ci, " {0,3} {1,9} {2,9} {3,8} {4,4} {5,3} {6,3} {7,3} {8,3} {9,4} {10,4} {11,3} {12,5} {13,5} {14,5} {15,2} {16,2} {21,2}/{22} {23,7} {24,3}/{25,-3} {17,6:0.0}h {18,3}/{19,-2} {20}",
                    d.Day, Short(d.Credits), Short(d.Earned / 24), Short(d.Produced / 24), d.StationLevel, d.Systems, d.Sector, d.Colonies,
                    d.ResearchDone, d.ContractIndex, d.Commissions, d.MilestonesClaimed, d.HighestFacilityLevel, d.FacilityLevels, d.LevelsToMax,
                    d.Haulers, d.Scouts, d.CappedHours, d.EmptyCheckIns, d.CheckIns, d.Waiting, d.MegaStages, d.MegaComplete,
                    ShortUnits(d.Data), d.AnomaliesAnalysed, d.AnomaliesFound));
            }
            if (CommissionHours.Count > 0)
            {
                sb.Append("commission hours:");
                for (int i = 0; i < CommissionHours.Count; i++)
                {
                    if (i % 4 == 0) sb.Append(" |");
                    sb.Append(' ').Append(CommissionHours[i].ToString("0.0", ci));
                }
                sb.AppendLine();
            }
            sb.AppendLine("ladders: " + Ladders());
            if (Diagnostics != null) sb.Append(Diagnostics);
            double from;
            double quiet = LongestQuietHours(24, out from);
            sb.AppendLine(string.Format(ci, "longest quiet stretch after day 1: {0:0.0} h from {1}", quiet, Stamp((long)(from * 3600_000))));
            return sb.ToString();
        }

        /// <summary>When each finite ladder ran out (all research, station 10, every colony, a level 10 facility, all milestones).</summary>
        public string Ladders()
        {
            var g = Game;
            int milestones = 0;
            // The catch milestones (v0.30.0) need catches: a player who never catches is not counted short of them.
            foreach (var m in Milestones.All) if (Verbs != VerbPlay.None || m.Kind != MilestoneKind.TransientsCaught) milestones++;
            string maxed = "never";
            foreach (var d in DayStats) if (d.LevelsToMax == 0 && d.Colonies >= g.MaxColonies()) { maxed = "day " + d.Day; break; }
            // v0.31.0: the station goes past 10 ("station max"), and so do the facility ladders.
            bool climb = g.Config.StationMaxLevel > 10;
            int topLevel = 0;
            foreach (var def in g.Config.Facilities.Values) topLevel = Math.Max(topLevel, def.MaxLevel);
            return "research " + When("research", g.Config.Research.Count, true)
                + ", station 5 " + When("station", 5, false)
                + ", station 10 " + When("station", Math.Min(10, g.Config.StationMaxLevel), false)
                + (climb ? ", station max " + When("station", g.Config.StationMaxLevel, false) : "")
                + ", all facilities maxed " + maxed
                + ", 50 commissions " + When("commission", 50, true)
                + ", 16 contracts " + When("contract", g.Config.Contracts.Count, false)
                + ", " + g.MaxColonies() + " colonies " + When("colonies", g.MaxColonies(), false)
                + ", level 10 " + When("facility", 10, false)
                + (topLevel > 10 ? ", level 15 " + When("facility", 15, false) + ", level 20 " + When("facility", 20, false) + ", level 25 " + When("facility", 25, false) : "")
                + (g.Config.ExpansionBaseCredits > 0 && Count("expansion", Days * 24) > 0 ? ", expansion 1 " + When("expansion", 1, false) : "")
                + ", sector 2 " + When("sector", 2, false)
                + ", sector 3 " + When("sector", 3, false)
                + ", milestones " + When("milestone", milestones, true)
                + ", accrual 24h " + When("research", "Autonomous Operations")
                + ", mega stage 1 " + When("mega", 1, false)
                + ", mega 1 done " + When("megaproject", 1, false)
                + ", mega 2 done " + When("megaproject", 2, false)
                + ", anomaly 1 " + When("anomaly", 1, false)
                + ", anomaly 25 " + When("anomaly", 25, false)
                + ", terraform stage 1 " + When("terraform", 1, false)
                + ", world 1 terraformed " + When("terraformed", 1, false)
                + ", world 2 " + When("terraformed", 2, false);
        }

        /// <summary>Time of the first event of a kind with this label; "never" otherwise.</summary>
        private string When(string kind, string label)
        {
            foreach (var e in Events) if (e.Kind == kind && e.Label == label) return Stamp(e.AtMs);
            return "never";
        }

        /// <summary>Time the n-th event of a kind happened (count), or its value first reached n; "never" otherwise.</summary>
        private string When(string kind, long n, bool count)
        {
            int seen = 0;
            foreach (var e in Events)
            {
                if (e.Kind != kind) continue;
                seen++;
                if (count ? seen >= n : e.Value >= n) return Stamp(e.AtMs);
            }
            return "never (" + (count ? seen.ToString(CultureInfo.InvariantCulture) : "-") + ")";
        }

        public static string Stamp(long ms)
        {
            long minutes = ms / 60_000;
            long days = minutes / 1440;
            minutes %= 1440;
            return (days > 0 ? "d" + days + " " : "") + (minutes / 60).ToString("00") + ":" + (minutes % 60).ToString("00");
        }

        public static string Short(long credits) { return ShortUnits(credits / Units.Credits); }

        /// <summary>Whole units, shortened like Short.</summary>
        public static string ShortUnits(long c)
        {
            if (Math.Abs(c) >= 10_000_000) return (c / 1_000_000) + "M";
            if (Math.Abs(c) >= 10_000) return (c / 1_000) + "K";
            return c.ToString(CultureInfo.InvariantCulture);
        }
    }

    /// <summary>
    /// Plays the game like an engaged idle player, using only public commands, over days of game
    /// time. Deterministic for a seed: the universe and the check-in times both come from it.
    ///
    /// The player's habits:
    /// - Day 0 starts at 09:00 with a two hour session: a check-in every 15 seconds for the first
    ///   20 minutes (a new player taps through the opening), then every 10 minutes.
    /// - After that, check-ins at fixed times of day (see PlayerProfile) with a little jitter; each
    ///   lasts 2-5 minutes and the player acts at its start, every 2 minutes and at its end.
    /// - In between the game is closed: Settle(present: false) semantics, so the accrual cap applies.
    ///
    /// What the player does at a check-in, repeated until nothing more can be done:
    /// claim arrived scouts, the contract and milestones; start research in a fixed sensible order;
    /// keep enough alloy for the next purchases (since v0.16.0 by setting the auto-sell reserve to
    /// the smallest option that covers them; PacingBot.V015 switched auto-sell off and on); found
    /// colonies on the best surveyed worlds (industry on ore-rich ones, one science colony, gas
    /// giants once possible); build each colony's template; staff routes, buying haulers; buy
    /// scouts; jump towards the current sector's gate, then through it; upgrade the station;
    /// from station level 8, build megaprojects one stage after another (MegaOrder), saving for a
    /// stage once it is within eight hours of income (jumps wait for it, as for the station); and
    /// with what is left, fix each colony's bottleneck (power, then extraction or refining, then
    /// hauler capacity). Credits for a jump, station level or megaproject stage that is within
    /// three hours of income are saved rather than spent on upgrades. Once the station is
    /// finished it also tops off any facility level costing at most eight hours of income.
    /// Since v0.19.0 it also buys research vessels, analyses the furthest anomaly its spare data
    /// allows and picks a result at once (Anomalies, ChooseResult). Since v0.20.0 it claims every
    /// weekly event tier it has reached at each check-in (Claims); it does not play for the events.
    /// Since v0.21.0 it terraforms once the station is finished (Terraforming): its most productive
    /// world first, a stage whenever one is within eight hours of income and none is under way,
    /// but while saving for a megaproject stage only a stage costing at most a quarter of its
    /// credits; it keeps the alloy and data for the next stage, and builds on the site a finished
    /// world opens like on any other (the templates have a sixth entry for a terraformed ocean world).
    /// Since v0.24.0, on leaving, it queues the next megaproject and terraforming stages (QueueStages)
    /// while the stages under way and queued would finish before it looks again, as far as the queue
    /// limit and its credits (after the usual reserve), alloy and data allow: a daily player fills
    /// both lines for the day, an engaged one seldom needs to. With the queue off (the v0.23.0 rules)
    /// it plays exactly as before.
    /// Since v0.29.0 RunOpening plays the same player with a new player's first hour (the target
    /// curve, TargetCurveTests): see RunOpening and docs/BALANCE.md. Run keeps the habits above.
    /// Since v0.31.0 the station goes to 15, so "once the station is finished" above means once it is
    /// settled at level 10 (StationSettledLevel); from there a megaproject stage being saved for comes
    /// before station levels 11-15 (PacingBot.StationFirst, reported only, keeps saving for the
    /// station), and once every megaproject is complete it starts an Expansion whenever none runs and
    /// one is affordable after the reserve (Expansions). With the station capped at 10 (the v0.29 rules,
    /// PacingReport.UndoV031Tuning) every one of these plays exactly as before. It also records what the
    /// v0.31.0 bands read: the credits each claim pays, income-raising events at their exact times, the
    /// multiplier budget's rows, Generator levels left, throttled colonies and the next sink's price.
    /// </summary>
    public sealed class PacingSim
    {
        public const long StartMs = 1_800_000_000_000;
        private const long Second = 1000, Minute = 60_000, Hour = 3600_000, DayMs = 24 * Hour;
        /// <summary>The game is created at 09:00 on day 0.</summary>
        private const long StartOfDay = 9 * Hour;

        private enum Role { Industry, Science, Harvest }

        // Research order: the onboarding projects, then the cheap bonuses, then the long ones.
        // Autonomous Operations (7) needs the Colonial Charter (20) since v0.16.0, so it comes last
        // with Long Watch (19); the v0.15.0 player researched it eleventh.
        // Anomaly Science (23, v0.19.0) and Planetary Engineering (24, v0.21.0) come last. Research runs one project at a time and most
        // finish between check-ins, so a project earlier in the order moves every later one back a
        // check-in (Autonomous Operations by a night): see docs/BALANCE.md.
        private static readonly int[] ResearchOrderCurrent = { 1, 2, 3, 6, 5, 4, 8, 9, 10, 14, 18, 15, 16, 11, 22, 12, 13, 17, 20, 21, 7, 19, 23, 24 };
        private static readonly int[] ResearchOrderV016 = { 1, 2, 3, 6, 5, 4, 8, 9, 10, 14, 18, 15, 16, 11, 22, 12, 13, 17, 20, 21, 7, 19 };
        private static readonly int[] ResearchOrderV015 = { 1, 2, 3, 6, 5, 4, 8, 9, 10, 14, 7, 18, 15, 16, 11, 22, 12, 13, 17, 19, 20, 21 };

        // Megaprojects in the order the player builds them: income first, then production, storage, data, jumps and power.
        private static readonly int[] MegaOrder =
        {
            MegaprojectCatalog.TradeConcourse, MegaprojectCatalog.StellarFoundry, MegaprojectCatalog.OrbitalRing,
            MegaprojectCatalog.DeepSpaceArray, MegaprojectCatalog.HyperlaneBeacon, MegaprojectCatalog.DysonLattice,
        };

        private readonly PacingBot _bot;
        /// <summary>True for the players with every habit of the current one (Current, and the station-first variant of v0.31.0).</summary>
        private bool CurrentHabits { get { return _bot == PacingBot.Current || _bot == PacingBot.StationFirst; } }

        /// <summary>
        /// v0.31.0: the station level from which the player counts the station as settled and turns
        /// to the late game (terraforming, keeping alloy for several stages, topping off facilities),
        /// although levels 11-15 are still to buy. It was the station's maximum (10) before: without
        /// this the player would wait for station 15 to start terraforming or top off a facility.
        /// </summary>
        private const int StationSettledLevel = 10;

        /// <summary>True once the station is settled (StationSettledLevel, or the maximum when that is lower).</summary>
        private bool StationSettled { get { return _g.StationLevel() >= Math.Min(_g.Config.StationMaxLevel, StationSettledLevel); } }
        private int[] ResearchOrder { get { return _bot == PacingBot.V015 ? ResearchOrderV015 : _bot == PacingBot.V016 ? ResearchOrderV016 : ResearchOrderCurrent; } }

        // The sixth site only exists on a terraformed ocean world (v0.21.0).
        private static readonly FacilityType[] IndustryTemplate = { FacilityType.Generator, FacilityType.Extractor, FacilityType.Refinery, FacilityType.Refinery, FacilityType.Generator, FacilityType.Refinery };
        private static readonly FacilityType[] ScienceTemplate = { FacilityType.Generator, FacilityType.Laboratory, FacilityType.Laboratory, FacilityType.Laboratory, FacilityType.Generator, FacilityType.Laboratory };
        private static readonly FacilityType[] HarvestTemplate = { FacilityType.Generator, FacilityType.Harvester, FacilityType.Harvester, FacilityType.Harvester, FacilityType.Generator };

        private readonly Game _g;
        private readonly PacingResult _r;
        private Rng _rng;
        private long _now;
        private readonly Dictionary<int, Role> _roles = new Dictionary<int, Role>();
        private readonly List<long[]> _earnings = new List<long[]>();   // {time, credits earned total}
        private bool _didSomething;
        private string _waiting = "";

        // Last seen values, for the event log.
        private int _systems, _sector, _colonies, _scouts, _haulers, _station, _tiers;
        private long _highestLevel;
        private readonly HashSet<int> _researchSeen = new HashSet<int>();
        private long _lastCommissionClaimMs = -1;

        /// <summary>The opening player (RunOpening): checks in every few seconds for the first hour and buys several levels at once.</summary>
        private bool _opening;
        /// <summary>False for the v0.27 rules' opening player: one level per command and nothing queued, as v0.27 had no x10 / Max.</summary>
        private bool _multiBuy;
        private Rng _openRng;

        private PacingSim(long seed, PlayerProfile profile, int days, GameConfig config, PacingBot bot)
        {
            _bot = bot;
            _g = Game.NewGame(config ?? GameConfig.CreateDefault(), seed, StartMs);
            _rng = new Rng(Rng.Hash(seed, 0x50414345, (long)profile, 1));   // "PACE"
            _r = new PacingResult { Seed = seed, Profile = profile, Days = days, Game = _g, Bot = bot };
            int rows = MultiplierBudget.Rows.Count;
            _r.MultiplierMax = new int[rows];
            _r.MultiplierReachMs = new long[rows];
            _r.MultiplierLateReachMs = new long[rows];
            for (int i = 0; i < rows; i++) { _r.MultiplierReachMs[i] = -1; _r.MultiplierLateReachMs[i] = -1; }
            _systems = _g.State.Systems.Count;
            _sector = 1;
            _scouts = _g.CountScouts();
            _haulers = _g.CountHaulers();
            _station = 1;
        }

        /// <summary>
        /// The opening player of the v0.29.0 target curve: the same habits as Run, but for the first
        /// ten minutes it looks every 1-5 seconds and for the rest of the first hour every 5-15
        /// seconds (an active new player with the game open), launches the waiting hauler as soon as
        /// it can (hold to launch), and buys upgrades several levels at a time (x10 / Max, through
        /// UpgradeLevels and UpgradeHaulerLevels), queueing behind a level under construction; with
        /// <paramref name="legacyBuying"/> one level per command, as before v0.29.0. From
        /// the second hour it looks in like <paramref name="profile"/>. Records the sales rate after
        /// every settlement, the check-ins with a purchase and the big moments (PacingResult).
        /// </summary>
        public static PacingResult RunOpening(long seed, int days, PlayerProfile profile = PlayerProfile.Engaged, GameConfig config = null, bool legacyBuying = false,
                                              VerbPlay verbs = VerbPlay.None)
        {
            var sim = new PacingSim(seed, profile, days, config, PacingBot.Current);
            sim._verbs = verbs;
            sim._r.Verbs = verbs;
            sim._opening = true;
            sim._multiBuy = !legacyBuying;
            sim._openRng = new Rng(Rng.Hash(seed, 0x4F50454E, (long)profile, 2));   // "OPEN"
            sim._r.Opening = true;
            sim.Play(days, profile);
            sim._r.SortEvents();
            sim._r.IncomeEventMs.Sort();
            return sim._r;
        }

        public static PacingResult Run(long seed, int days, PlayerProfile profile = PlayerProfile.Engaged, GameConfig config = null, bool diagnose = false, PacingBot bot = PacingBot.Current,
                                       VerbPlay verbs = VerbPlay.None)
        {
            var sim = new PacingSim(seed, profile, days, config, bot);
            sim._verbs = verbs;
            sim._r.Verbs = verbs;
            if (diagnose) sim._r.Diagnostics = new StringBuilder();
            sim.Play(days, profile);
            sim._r.SortEvents();
            sim._r.IncomeEventMs.Sort();
            return sim._r;
        }

        // ------------------------------------------------------------------ schedule

        private void Play(int days, PlayerProfile profile)
        {
            var dayStats = new PacingDay { Day = 0 };
            _gap = DayMs / Slots(profile).Length;
            long firstSessionEnd = 2 * Hour;
            if (_opening)
            {
                long t = 0;
                while (t < 10 * Minute) { long step = _openRng.Range(1, 6) * Second; CheckIn(t, dayStats, step); t += step; }
                while (t < Hour) { long step = _openRng.Range(5, 16) * Second; CheckIn(t, dayStats, step); t += step; }
                for (t = Hour; t <= firstSessionEnd; t += 10 * Minute) CheckIn(t, dayStats, 10 * Minute);
            }
            else
            {
                for (long t = 0; t < 20 * Minute; t += 15 * Second) CheckIn(t, dayStats, 15 * Second);
                for (long t = 20 * Minute; t <= firstSessionEnd; t += 10 * Minute) CheckIn(t, dayStats, 10 * Minute);
            }

            for (int day = 0; day < days; day++)
            {
                long dayStart = day * DayMs - StartOfDay;   // midnight of this day, relative to the game start
                foreach (long slot in Slots(profile))
                {
                    long at = dayStart + slot + _rng.Range(-20, 21) * Minute;
                    if (at <= firstSessionEnd + 30 * Minute) continue;   // day 0 morning is the first session
                    long length = _rng.Range(2, 6) * Minute;
                    bool did = false;
                    for (long t = at; t < at + length; t += 2 * Minute) did |= CheckIn(t, dayStats, 2 * Minute);
                    did |= CheckIn(at + length, dayStats, DayMs / Slots(profile).Length);
                    dayStats.CheckIns++;
                    if (!did) dayStats.EmptyCheckIns++;
                }
                EndDay(day, dayStart + DayMs, dayStats);
                dayStats = new PacingDay { Day = day + 1 };
            }
        }

        private static long[] Slots(PlayerProfile profile)
        {
            if (profile == PlayerProfile.Casual) return new[] { 8 * Hour, 22 * Hour };
            if (profile == PlayerProfile.Daily) return new[] { 20 * Hour };
            return new[] { 7 * Hour + 30 * Minute, 10 * Hour, 12 * Hour + 30 * Minute, 15 * Hour, 17 * Hour + 30 * Minute, 20 * Hour, 22 * Hour + 30 * Minute };
        }

        /// <summary>Opens the game at <paramref name="t"/> and plays. Returns true if the player bought or started anything.</summary>
        /// <param name="away">Roughly how long until the player looks again (decides auto-sell on leaving).</param>
        private bool CheckIn(long t, PacingDay day, long away)
        {
            if (t <= _now && _now > 0) return false;
            _now = t;
            _day = day;
            long abs = StartMs + t;
            var report = _g.Settle(abs, true);
            day.CappedHours += report.IdleTicks / 3600.0;
            NoteJobs();
            NoteWeek(_g.CurrentEvent());
            NoteWeek(_g.LastEvent());
            _earnings.Add(new[] { t, _g.CreditsEarnedTotal() });
            _r.Production.Add(new[] { t, _g.State.Stats.CreditsIncome });
            long invested = _g.State.Stats.CreditsInvested;
            int started = ResearchStarted();
            var before = _opening && t <= 2 * Hour ? Holdings() : null;
            if (_opening && t <= 2 * Hour)
            {
                // Read right after the settlement, before any command rebuilds the plan.
                long sales = _g.SalesPerTick();
                _r.Sales.Add(new[] { t, sales, _g.State.Credits, _g.State.Station.Alloy, _g.SellReserve(Res.Alloy), _g.State.Stats.CreditsIncome });
                if (_r.R0 == 0 && sales > 0) { _r.R0 = sales; _r.FirstSaleMs = t; }
            }
            _r.VerbSamples.Add(new[] { t, _g.State.Stats.CreditsIncome, _g.State.Stats.CreditsBoostExtra, _g.State.Stats.CreditsCaught,
                                       _g.CreditsEarnedTotal(), _g.State.Stats.DataProduced + _verbData + _dataRewards, _handSales, _verbAlloyValue });
            Verbs(abs, t);

            _didSomething = false;
            _away = away;
            for (int pass = 0; pass < 12; pass++)
            {
                bool any = Step(abs);
                if (!any) break;
            }
            Leave(abs, away);
            Observe();
            if (_opening && t <= 2 * Hour)
            {
                if (_g.State.Stats.CreditsInvested > invested || ResearchStarted() > started) _r.PurchaseMs.Add(t);
                NoteMoments(t);
                var after = Holdings();
                foreach (var kv in after)
                {
                    string old;
                    if (before.TryGetValue(kv.Key, out old) && old == kv.Value) continue;
                    _r.Actions.Add(new PacingEvent { AtMs = t, Kind = "action", Label = kv.Key + " " + (old ?? "-") + ">" + kv.Value });
                }
            }
            if (_r.Diagnostics != null && _diagnosed < DiagnoseHours.Length && t >= DiagnoseHours[_diagnosed] * Hour) { _diagnosed++; Diagnose(PacingResult.Stamp(t)); }
            return _didSomething;
        }

        private static readonly int[] DiagnoseHours = { 2, 6, 24, 72, 240 };
        private int _diagnosed;

        /// <summary>What limits each colony and route right now, for the report.</summary>
        private void Diagnose(string when)
        {
            var sb = _r.Diagnostics;
            sb.AppendLine("  " + when + " bottlenecks (credits " + PacingResult.Short(_g.State.Credits) + ", income/h " + PacingResult.Short(IncomePerHour()) + ", haulers " + _g.CountHaulers() + "/" + _g.MaxHaulers() + "):");
            foreach (var c in _g.State.Colonies)
            {
                var cp = _g.Plan.FindColony(c.Id);
                var levels = new StringBuilder();
                foreach (var f in c.Facilities) levels.Append(f.Type.ToString().Substring(0, 3)).Append(f.Level).Append(' ');
                sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "    {0,-8} {1,-8} t{2} power {3,4} extract {4} refine {5}  {6}",
                    _roles[c.Id], _g.FindBody(c.BodyId).Type, c.Tier, cp.PowerPermille, cp.ExtractLimit, cp.RefineLimit, levels));
            }
            foreach (var r in _g.State.Routes)
            {
                var rp = _g.Plan.FindRouteByShip(r.ShipId);
                sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "    route {0} -> {1} {2,-5} hauler L{3} {4}/min {5}",
                    _g.FindColony(r.FromLoc) != null ? _g.FindBody(_g.FindColony(r.FromLoc).BodyId).Type.ToString() : "station", r.ToLoc == 0 ? "station" : "colony",
                    r.Resource, _g.FindShip(r.ShipId).Level, rp.Rate * 60 / Units.Scale(r.Resource), rp.Limit));
            }
        }

        private void EndDay(int day, long endMs, PacingDay d)
        {
            var report = _g.Settle(StartMs + endMs, false);
            d.CappedHours += report.IdleTicks / 3600.0;
            NoteJobs();
            NoteWeek(_g.CurrentEvent());
            NoteWeek(_g.LastEvent());
            var st = _g.State;
            long earned = _g.CreditsEarnedTotal();
            long produced = st.Stats.CreditsIncome;
            d.AlloyDelivered = (st.Stats.AlloyDelivered - _dayStats[0]) / Units.Alloy;
            d.OreExtracted = (st.Stats.OreExtracted - _dayStats[1]) / Units.Ore;
            d.DataProduced = (st.Stats.DataProduced - _dayStats[2]) / Units.Data;
            _dayStats = new[] { st.Stats.AlloyDelivered, st.Stats.OreExtracted, st.Stats.DataProduced };
            d.Earned = earned - _dayEarnedStart;
            d.Produced = produced - _dayProducedStart;
            _dayEarnedStart = earned;
            _dayProducedStart = produced;
            d.Credits = st.Credits;
            d.StationLevel = _g.StationLevel();
            d.Systems = st.Systems.Count;
            d.Sector = _g.FurthestSector();
            d.Colonies = st.Colonies.Count;
            d.ResearchDone = _g.CountResearchDone();
            d.ContractIndex = Math.Min(st.ContractIndex, _g.Config.Contracts.Count);
            d.Commissions = st.Stats.CommissionsCompleted;
            d.MilestonesClaimed = st.MilestonesClaimed.Count;
            d.HighestFacilityLevel = _g.HighestFacilityLevel();
            long levels = 0;
            foreach (var c in st.Colonies) foreach (var f in c.Facilities) levels += f.Level;
            d.FacilityLevels = levels;
            long toMax = 0;
            long newSites = 0;
            foreach (var c in st.Colonies)
            {
                int own = _g.SiteCount(_g.FindBody(c.BodyId));
                foreach (var f in c.Facilities)
                {
                    long left = _g.Config.Facilities[f.Type].MaxLevel - f.Level;
                    if (f.Slot >= own) newSites += left; else toMax += left;
                }
            }
            d.LevelsToMax = toMax;
            d.NewSiteLevelsToMax = newSites;
            d.Haulers = _g.CountHaulers();
            d.Scouts = _g.CountScouts();
            d.MegaStages = _g.MegaStagesTotal();
            d.MegaComplete = _g.MegaprojectsCompleted();
            d.TerraformStages = _g.TerraformStagesTotal();
            d.WorldsTerraformed = _g.WorldsTerraformed();
            d.Data = st.ResearchData / Units.Data;
            d.AnomaliesFound = st.Stats.AnomaliesFound;
            d.AnomaliesAnalysed = st.Stats.AnomaliesAnalysed;
            d.Waiting = _queueNote.Length > 0 ? _waiting + "; queue: " + _queueNote : _waiting;
            ClimbDay(d, endMs);
            _r.DayStats.Add(d);
        }

        private long _dayEarnedStart, _dayProducedStart;
        private long[] _dayStats = new long[3];

        // ------------------------------------------------------------------ one pass of decisions

        private bool Step(long now)
        {
            bool any = false;
            // Claims only ever add data (missions, contracts, milestones, events, anomaly results): what
            // they add is the data rewards of DataAt (v0.30.0). Reading it changes nothing.
            long data = _g.State.ResearchData;
            any |= Claims(now);
            _dataRewards += Math.Max(0, _g.State.ResearchData - data);
            // The opening player holds Launch the moment the hauler is ready (v0.29.0).
            if (_opening && _g.LaunchableHauler() != null) any |= Did(_g.LaunchFirstHauler(now));
            any |= Research(now);
            ManageAlloy(now);
            any |= Colonies(now);
            any |= Logistics(now);
            any |= Exploration(now);
            any |= Station(now);
            any |= Terraforming(now);
            any |= Megaprojects(now);
            any |= QueueStages(now);
            any |= Anomalies(now);
            any |= Upgrades(now);
            any |= Expansions(now);
            return any;
        }

        // ------------------------------------------------------------------ anomalies (v0.19.0)

        /// <summary>
        /// The v0.19.0 player buys research vessels (the first at once, the second once it costs
        /// at most a quarter of the credits), sends each idle one to the furthest anomaly found
        /// that the data allows, keeping back the data the next research project and megaproject
        /// stage need, and picks a result as soon as an analysis is done (see ChooseResult).
        /// </summary>
        private bool Anomalies(long now)
        {
            if (!CurrentHabits || !_g.HasResearchVessels()) return false;
            bool any = false;
            int owned = _g.CountResearchVessels();
            if (owned < _g.MaxResearchVessels())
            {
                long credits = _g.ResearchVesselBuyCredits(), alloy = _g.ResearchVesselBuyAlloy();
                bool want = owned == 0 || credits * Units.Credits <= _g.State.Credits / 4;
                if (want && Affordable(credits, alloy, false) && Did(_g.BuyResearchVessel(now)))
                {
                    any = true;
                    Add("vessels", (owned + 1) + " research vessels", owned + 1);
                }
            }
            if (_g.IdleResearchVessel() == null) return any;

            // Data kept back: the next project in the research order not started yet (even if its
            // prerequisites are still running), and the next megaproject stage.
            long reserve = 0;
            foreach (int id in ResearchOrder)
            {
                var def = _g.Config.FindResearch(id);
                if (def == null || _g.FindResearch(id).Status != ResearchStatus.NotStarted) continue;
                reserve += def.CostData;
                break;
            }
            reserve += MegaDataWanted();
            reserve += TerraformDataWanted();
            // The most valuable one the data allows: the furthest sector first (bigger rewards),
            // falling back to cheaper ones nearer home when data is short.
            foreach (var a in AnomalyCandidates())
            {
                if (_g.IdleResearchVessel() == null) break;
                if (_g.AnomalyStatusOf(a.Id) != AnomalyStatus.Found) continue;
                if (_g.State.ResearchData < (_g.AnomalyDataCost(a) + reserve) * Units.Data) continue;
                if (Did(_g.StartAnalysis(a.Id, now))) any = true;
            }
            return any;
        }

        /// <summary>Found anomalies not yet analysed, dearest first (then by id). Cached until a survey or an analysis changes them.</summary>
        private List<AnomalySpec> AnomalyCandidates()
        {
            long key = _g.State.Stats.AnomaliesFound * 100_000 + _g.State.Anomalies.Count;
            if (key == _candidatesKey && _candidates != null) return _candidates;
            _candidatesKey = key;
            _candidates = new List<AnomalySpec>();
            foreach (var a in _g.RevealedAnomalies()) if (_g.AnomalyStatusOf(a.Id) == AnomalyStatus.Found) _candidates.Add(a);
            _candidates.Sort((x, y) =>
            {
                int c = _g.AnomalyDataCost(y).CompareTo(_g.AnomalyDataCost(x));
                return c != 0 ? c : x.Id.CompareTo(y.Id);
            });
            return _candidates;
        }

        private List<AnomalySpec> _candidates;
        private long _candidatesKey = -1;

        /// <summary>
        /// Which result the player picks (from 1): a world bonus where it has a colony; alloy while
        /// the megaproject stage it saves for is short of alloy; otherwise credits, then alloy, then
        /// a world bonus for later, then saved coordinates, and data only when nothing else is on
        /// offer. (A player who takes coordinates jumps more, and jumps take the alloy megaprojects
        /// need: see docs/BALANCE.md.)
        /// </summary>
        private int ChooseResult(AnomalySpec a)
        {
            var outcomes = _g.AnomalyOutcomes(a);
            // Short of alloy for the megaproject stage being saved for: alloy comes first.
            long megaAlloy = MegaAlloyWanted();
            bool alloyShort = megaAlloy > 0 && _g.State.Station.Alloy < megaAlloy * Units.Alloy;
            int pick = 0, rank = int.MaxValue;
            for (int i = 0; i < outcomes.Length; i++)
            {
                int r;
                switch (outcomes[i])
                {
                    case AnomalyOutcome.OreBonus:
                    case AnomalyOutcome.PowerBonus:
                    case AnomalyOutcome.LabBonus: r = _g.FindColonyOnBody(a.BodyId) != null ? 0 : 5; break;
                    case AnomalyOutcome.Credits: r = 2; break;
                    case AnomalyOutcome.Alloy: r = alloyShort ? 1 : 3; break;
                    case AnomalyOutcome.Coordinates: r = 6; break;
                    case AnomalyOutcome.Data: r = 7; break;
                    default: r = 8; break;
                }
                if (r < rank) { rank = r; pick = i + 1; }
            }
            return pick;
        }

        // ------------------------------------------------------------------ megaprojects

        /// <summary>The project the player builds next (the first unfinished one in MegaOrder), or 0.</summary>
        private int NextMegaproject()
        {
            if (_bot == PacingBot.V015) return 0;
            foreach (int id in MegaOrder)
                if (_g.Config.FindMegaproject(id) != null && !_g.MegaprojectComplete(id)) return id;
            return 0;
        }

        /// <summary>
        /// Credits (internal) for the next megaproject stage while the player is saving for it, or 0.
        /// The player turns to megaprojects once the station is at level 8 or more and the next
        /// station level is not being saved for, and only while no stage is under way; like the
        /// station, a stage is saved for when it is at most eight hours of income away.
        /// </summary>
        private long MegaGoal()
        {
            int id = NextMegaproject();
            if (id == 0 || !_g.MegaprojectsUnlocked() || _g.ActiveMegaproject() != null) return 0;
            // v0.31.0: once the station is settled (level 10) a megaproject stage is a goal even while
            // a station level 11-15 is being saved for; before, the station came first.
            if (_g.StationLevel() < 8 || StationGoal() > 0 && _g.StationLevel() < StationSettledLevel) return 0;
            long cost = _g.MegaStageCredits(_g.MegaNextStage(id)) * Units.Credits;
            return cost <= _g.State.Credits + 8 * IncomePerHour() ? cost : 0;
        }

        /// <summary>
        /// Alloy (whole units) for the megaproject stage the player will start next, counting the
        /// one after a stage under way, so the station fills up while it is built. 0 before the
        /// player turns to megaprojects.
        /// </summary>
        private long MegaAlloyWanted()
        {
            if (Queueing)
            {
                // The stages that would start before it looks again, after the line's stage under way
                // and queue (at least the next one, at most a full queue's worth), so the station
                // fills up for all of them. A player back within hours (engaged), or still building the
                // station, keeps alloy for the next one only, as before: keeping more sells less alloy
                // and slows its first week (casual seed 7 reached station level 10 three days later).
                if (!_g.MegaprojectsUnlocked() || _g.StationLevel() < 8) return 0;
                long sum = 0, ms = BusyFor(BuildKind.Megaproject);
                int n = 0;
                var underWay = _g.ActiveMegaproject();
                foreach (int mega in MegaOrder)
                {
                    var def = _g.Config.FindMegaproject(mega);
                    if (def == null) continue;
                    int planned = _g.MegaStagesDone(mega) + (underWay != null && underWay.Id == mega ? 1 : 0) + _g.MegaStagesQueued(mega);
                    for (int st = planned + 1; st <= def.StageCount; st++)
                    {
                        if (n > 0 && (ms >= _gap || n > _g.BuildQueueLimit() || !KeepsAlloyAhead)) return sum;
                        sum += _g.MegaStageAlloy(st);
                        ms += _g.MegaStageMs(st);
                        n++;
                    }
                }
                return sum;
            }
            int id = NextMegaproject();
            if (id == 0 || !_g.MegaprojectsUnlocked() || _g.StationLevel() < 8) return 0;
            int stage = _g.MegaNextStage(id);
            var active = _g.ActiveMegaproject();
            if (active != null && active.Id == id)
            {
                stage++;
                if (stage > _g.Config.FindMegaproject(id).StageCount)
                {
                    id = 0;
                    foreach (int other in MegaOrder)
                        if (other != active.Id && _g.Config.FindMegaproject(other) != null && !_g.MegaprojectComplete(other)) { id = other; break; }
                    if (id == 0) return 0;
                    stage = _g.MegaNextStage(id);
                }
            }
            return _g.MegaStageAlloy(stage);
        }

        /// <summary>Research data (whole units) for the megaproject stage the player will start or queue next, 0 before megaprojects.</summary>
        private long MegaDataWanted()
        {
            if (!Queueing)
            {
                int mega = NextMegaproject();
                return mega != 0 && _g.MegaprojectsUnlocked() && _g.StationLevel() >= 8 ? _g.MegaStageData(_g.MegaNextStage(mega)) : 0;
            }
            if (!_g.MegaprojectsUnlocked() || _g.StationLevel() < 8) return 0;
            var next = NextMegaPlanned();
            return next != null ? next.Data : 0;
        }

        private bool Megaprojects(long now)
        {
            if (MegaGoal() == 0) return false;
            int id = NextMegaproject();
            return Did(_g.StartMegaproject(id, now));
        }

        private int _megaStages, _megaComplete, _anomalies;

        // ------------------------------------------------------------------ the build queue (v0.24.0)

        /// <summary>True when the rules have a build queue and this player uses it.</summary>
        private bool Queueing { get { return CurrentHabits && _g.BuildQueueLimit() > 0; } }

        /// <summary>Roughly how long until the player looks again (set at each check-in).</summary>
        private long _away;

        /// <summary>The usual time between two visits of this player (a day divided by its check-ins).</summary>
        private long _gap;

        /// <summary>From this gap between visits on (casual, daily) the player keeps alloy for more than the next stage.</summary>
        private const long LongGap = 6 * Hour;

        /// <summary>True when the player keeps alloy for the stages it will queue, not only the next: away for long and the station finished.</summary>
        private bool KeepsAlloyAhead { get { return _gap >= LongGap && StationSettled; } }

        /// <summary>The first project in MegaOrder with a stage left to start or queue, or 0.</summary>
        private int NextMegaToQueueId()
        {
            foreach (int id in MegaOrder)
                if (_g.Config.FindMegaproject(id) != null && _g.NextMegaToQueue(id) != null) return id;
            return 0;
        }

        /// <summary>The megaproject stage the player starts or queues next, priced, or null.</summary>
        private PlannedBuild NextMegaPlanned()
        {
            int id = NextMegaToQueueId();
            return id != 0 ? _g.NextMegaToQueue(id) : null;
        }

        /// <summary>The colony whose world the player queues next: the one started (or queued) first, else the best new one (as TerraformColony). 0 when none.</summary>
        private int TerraformQueueColony()
        {
            if (!_g.HasTerraforming()) return 0;
            Colony best = null;
            long bestScore = -1;
            foreach (var c in _g.State.Colonies)
            {
                Err why;
                if (!_g.CanTerraform(c.Id, out why) && why != Err.Busy) continue;
                if (_g.NextTerraformToQueue(c.Id) == null) continue;
                var cp = _g.Plan.FindColony(c.Id);
                Role role;
                _roles.TryGetValue(c.Id, out role);
                var ts = _g.FindTerraform(c.BodyId);
                bool started = ts != null && (ts.Stages > 0 || ts.EndMs > 0) || _g.TerraformStagesQueued(c.BodyId) > 0;
                long score = started ? long.MaxValue
                           : cp == null ? 0 : role == Role.Industry ? 1_000_000_000L + cp.ExtractRate : cp.LabRate / 1000;
                if (score > bestScore) { best = c; bestScore = score; }
            }
            return best != null ? best.Id : 0;
        }

        private string _queueNote = "";

        /// <summary>
        /// Hours of income the player keeps after paying for a queued stage. Without it an engaged
        /// player pays stages hours early that it would have started at its next look, and builds
        /// fewer (seed 2026: 14 megaproject stages by day 29 instead of 19).
        /// </summary>
        private const long QueueKeepHours = 4;

        /// <summary>What a stage the player wants to queue is short of, for the day table.</summary>
        private string Need(PlannedBuild p)
        {
            var sb = new StringBuilder();
            long reserve = Reserve();
            if (_g.State.Credits - p.Credits * Units.Credits < reserve) sb.Append("credits ").Append(PacingResult.Short(p.Credits * Units.Credits + reserve)).Append(' ');
            if (_g.State.Station.Alloy < p.Alloy * Units.Alloy) sb.Append("alloy ").Append(p.Alloy).Append('/').Append(_g.State.Station.Alloy / Units.Alloy).Append(" cap ").Append(_g.Plan.StationAlloyCap / Units.Alloy).Append(' ');
            if (_g.State.ResearchData < p.Data * Units.Data) sb.Append("data ").Append(p.Data).Append('/').Append(_g.State.ResearchData / Units.Data);
            return sb.ToString().Trim();
        }

        /// <summary>How long a line stays busy from now with its stage under way and queue, in ms (0 when idle).</summary>
        private long BusyFor(BuildKind kind)
        {
            long until = LineBusyUntil(kind);
            return until > 0 ? Math.Max(0, until - (StartMs + _now)) : 0;
        }

        /// <summary>When a line's stage under way and everything queued behind it will be done (epoch ms), or 0 when it is idle.</summary>
        private long LineBusyUntil(BuildKind kind)
        {
            long until = 0;
            if (kind == BuildKind.Megaproject) { var ms = _g.ActiveMegaproject(); if (ms != null) until = ms.EndMs; }
            else { var ts = _g.ActiveTerraform(); if (ts != null) until = ts.EndMs; }
            if (until == 0) return 0;
            foreach (var p in _g.PlanBuildQueue()) if (p.Kind == kind && p.EndMs > until) until = p.EndMs;
            return until;
        }

        /// <summary>
        /// On leaving (the check-in's last action), queues stages behind those under way so each line
        /// keeps building until the player is back: megaprojects first, then terraforming. A stage is
        /// queued only when its credits leave the usual reserve (a station level or jump being saved
        /// for) and four hours of income, and its alloy and data are at the station; megaproject
        /// stages wait while the next station level is being saved for, as a Start does. While a megaproject stage is wanted but
        /// not affordable, a terraforming stage only goes ahead at a quarter of the credits, as at a Start.
        /// </summary>
        private bool QueueStages(long now)
        {
            if (!Queueing || _g.StationLevel() < 8) return false;
            bool any = false;
            long back = now + _away;
            bool megaWaits = false;
            _queueNote = "";
            // Credits kept back: the usual reserve, and a few hours of income for upgrades.
            long keep = Math.Max(Reserve(), QueueKeepHours * IncomePerHour());
            // As at a Start (MegaGoal): a station level being saved for comes first.
            while (_g.MegaprojectsUnlocked() && StationGoal() == 0 && _g.BuildLineBusy(BuildKind.Megaproject) && !_g.QueueFull(BuildKind.Megaproject))
            {
                if (LineBusyUntil(BuildKind.Megaproject) >= back) break;
                int id = NextMegaToQueueId();
                if (id == 0) break;
                var p = _g.NextMegaToQueue(id);
                if (!Affordable(p.Credits, p.Alloy, keep) || _g.State.ResearchData < p.Data * Units.Data)
                {
                    megaWaits = true;
                    _queueNote = "mega " + _g.Config.FindMegaproject(id).Name + " " + p.Stage + " " + Need(p);
                    break;
                }
                if (!Did(_g.QueueMegaproject(id, now))) break;
                _r.MegaQueued++;
                any = true;
            }
            while (StationSettled && _g.BuildLineBusy(BuildKind.Terraform) && !_g.QueueFull(BuildKind.Terraform))
            {
                if (LineBusyUntil(BuildKind.Terraform) >= back) break;
                int colony = TerraformQueueColony();
                if (colony == 0) break;
                var p = _g.NextTerraformToQueue(colony);
                if (megaWaits && p.Credits * Units.Credits > _g.State.Credits / 4) { _queueNote += ", terraforming waits for it"; break; }
                if (!Affordable(p.Credits, p.Alloy, keep) || _g.State.ResearchData < p.Data * Units.Data)
                {
                    _queueNote += (_queueNote.Length > 0 ? ", " : "") + "terraform " + p.Stage + " " + Need(p);
                    break;
                }
                if (!Did(_g.QueueTerraform(colony, now))) break;
                _r.TerraformQueued++;
                any = true;
            }
            return any;
        }

        // ------------------------------------------------------------------ terraforming (v0.21.0)

        /// <summary>
        /// The colony the player terraforms next: the world already under way, else its most
        /// productive fully grown colony on a world with a surface (industry first, by extraction;
        /// then science, by laboratory output). 0 when there is none or the research is missing.
        /// </summary>
        private int TerraformColony()
        {
            if (!CurrentHabits || !_g.HasTerraforming()) return 0;
            Colony best = null;
            long bestScore = -1;
            var active = _g.ActiveTerraform();
            foreach (var c in _g.State.Colonies)
            {
                Err why;
                if (!_g.CanTerraform(c.Id, out why) && why != Err.Busy) continue;
                var cp = _g.Plan.FindColony(c.Id);
                Role role;
                _roles.TryGetValue(c.Id, out role);
                bool started = _g.TerraformStagesDone(c.BodyId) > 0 || active != null && active.BodyId == c.BodyId;
                long score = started ? long.MaxValue
                           : cp == null ? 0 : role == Role.Industry ? 1_000_000_000L + cp.ExtractRate : cp.LabRate / 1000;
                if (score > bestScore) { best = c; bestScore = score; }
            }
            return best != null ? best.Id : 0;
        }

        /// <summary>
        /// Credits (internal) for the next terraforming stage while the player is saving for it, or 0.
        /// The player terraforms once the station is finished, alongside megaprojects, while no
        /// stage is under way; like a megaproject stage, one within eight hours of income is saved for.
        /// </summary>
        private long TerraformGoal()
        {
            if (!StationSettled || _g.ActiveTerraform() != null) return 0;
            int id = TerraformColony();
            if (id == 0) return 0;
            long cost = _g.TerraformStageCredits(_g.TerraformNextStage(_g.FindColony(id).BodyId)) * Units.Credits;
            return cost <= _g.State.Credits + 8 * IncomePerHour() ? cost : 0;
        }

        /// <summary>The stage the player will start next: the next on the chosen world, counting one under way. 0 when none.</summary>
        private int TerraformStageWanted(out int colonyId)
        {
            colonyId = 0;
            if (!StationSettled) return 0;
            if (Queueing)
            {
                colonyId = TerraformQueueColony();
                var next = colonyId != 0 ? _g.NextTerraformToQueue(colonyId) : null;
                return next != null ? next.Stage : 0;
            }
            colonyId = TerraformColony();
            if (colonyId == 0) return 0;
            var c = _g.FindColony(colonyId);
            int stage = _g.TerraformNextStage(c.BodyId);
            var active = _g.ActiveTerraform();
            if (active != null && active.BodyId == c.BodyId) stage++;
            return stage <= TerraformCatalog.StageCount ? stage : 1;
        }

        /// <summary>Alloy (whole units) for the terraforming stage the player will start next, so the station fills up for it.</summary>
        private long TerraformAlloyWanted()
        {
            int colony;
            int stage = TerraformStageWanted(out colony);
            if (stage > 0 && Queueing)
            {
                // As for megaprojects: the stages of this world that would start before it is back.
                long sum = 0, ms = BusyFor(BuildKind.Terraform);
                for (int s = stage, n = 0; s <= TerraformCatalog.StageCount; s++, n++)
                {
                    if (n > 0 && (ms >= _gap || n > _g.BuildQueueLimit() || !KeepsAlloyAhead)) break;
                    sum += _g.TerraformStageAlloy(s);
                    ms += _g.TerraformStageMs(s);
                }
                return sum;
            }
            return stage > 0 ? _g.TerraformStageAlloy(stage) : 0;
        }

        /// <summary>Research data (whole units) for the terraforming stage the player will start next.</summary>
        private long TerraformDataWanted()
        {
            int colony;
            int stage = TerraformStageWanted(out colony);
            if (stage > 0 && Queueing) return _g.NextTerraformToQueue(colony).Data;
            return stage > 0 ? _g.TerraformStageData(stage) : 0;
        }

        private bool Terraforming(long now)
        {
            long cost = TerraformGoal();
            if (cost == 0) return false;
            // While saving for a megaproject stage, a terraforming stage only goes ahead when it
            // costs at most a quarter of the credits banked: megaprojects stay the main sink.
            if (MegaGoal() > 0 && cost > _g.State.Credits / 4) return false;
            var c = _g.FindColony(TerraformColony());
            return Did(_g.StartTerraform(c.Id, now));
        }

        private int _terraformStages, _worldsTerraformed;

        private bool Did(Err e)
        {
            if (e != Err.Ok) return false;
            _didSomething = true;
            return true;
        }

        private bool Claims(long now)
        {
            bool any = false;
            foreach (var m in new List<Mission>(_g.State.Missions))
                if (m.State == MissionState.Arrived && _g.ClaimMission(m.Id, now) == Err.Ok) any = true;

            // The credits each claim pays are counted by day (v0.31.0, the multiplier budget's flow rows):
            // a claim settles nothing new (the check-in already settled to this moment), so what the
            // balance gains is the reward.
            while (_g.ContractReady())
            {
                var c = _g.CurrentContract();
                long credits = _g.State.Credits;
                if (_g.ClaimContract(now) != Err.Ok) break;
                any = true;
                long t = now - StartMs;
                if (c.IsCommission)
                {
                    _day.CommissionCredits += _g.State.Credits - credits;
                    if (_lastCommissionClaimMs >= 0) _r.CommissionHours.Add((t - _lastCommissionClaimMs) / 3600_000.0);
                    else _r.CommissionHours.Add(0);
                    _lastCommissionClaimMs = t;
                    Add("commission", c.Title, _g.State.Stats.CommissionsCompleted);
                }
                else
                {
                    Add("contract", (c.Index + 1) + " " + c.Title, c.Index + 1);
                    if (_g.InCommissions) _lastCommissionClaimMs = t;
                }
            }

            foreach (var def in Milestones.All)
            {
                if (!_g.MilestoneClaimable(def.Id)) continue;
                long credits = _g.State.Credits;
                if (_g.ClaimMilestone(def.Id, now) != Err.Ok) continue;
                _day.MilestoneCredits += _g.State.Credits - credits;
                any = true;
                Add("milestone", def.Name, def.Id);
            }

            // Weekly event rewards, this week's and last week's (v0.20.0).
            foreach (var e in new[] { _g.CurrentEvent(), _g.LastEvent() })
            {
                if (e == null) continue;
                int week = Game.WeekOfEvent(e);
                for (int tier = 1; tier <= WeeklyEvents.Tiers; tier++)
                {
                    long credits = _g.State.Credits;
                    if (!Game.EventTierClaimable(e, tier) || _g.ClaimEventReward(week, tier, now) != Err.Ok) continue;
                    _day.EventCredits += _g.State.Credits - credits;
                    any = true;
                    Add("event", e.Kind + " tier " + tier, tier);
                }
            }

            // Analyses with results waiting: pick one (v0.19.0).
            if (_g.CountAnomaliesReady() > 0)
                foreach (var st in new List<AnomalyState>(_g.State.Anomalies))
                {
                    if (st.Status != AnomalyStatus.Ready) continue;
                    var a = _g.FindAnomaly(st.Id);
                    int choice = ChooseResult(a);
                    if (_g.ChooseAnomalyOutcome(st.Id, choice, now) != Err.Ok) continue;
                    any = true;
                    _anomalies++;
                    Add("anomaly", _g.Config.Anomalies.Find(d => d.Kind == a.Kind).Name + ": " + _g.AnomalyOutcomes(a)[choice - 1] + " (sector " + (a.Sector + 1) + ")", _anomalies);
                }
            return any;
        }

        private bool Research(long now)
        {
            if (_g.ActiveResearch() != null) return false;
            foreach (int id in ResearchOrder)
            {
                var def = _g.Config.FindResearch(id);
                if (def == null || _g.IsResearched(id) || !_g.ResearchAvailable(def)) continue;
                if (Did(_g.StartResearch(id, now))) return true;
            }
            return false;
        }

        /// <summary>The first project in order that is not done yet and can be started once paid for.</summary>
        private ResearchDef NextResearch()
        {
            foreach (int id in ResearchOrder)
            {
                var def = _g.Config.FindResearch(id);
                if (def != null && !_g.IsResearched(id) && _g.FindResearch(id).Status == ResearchStatus.NotStarted && _g.ResearchAvailable(def)) return def;
            }
            return null;
        }

        /// <summary>
        /// Keeps enough station alloy for the next research, station level and jump (plus a little
        /// for facility upgrades) and sells the rest. While short, auto-sell stays off, even when
        /// leaving: the player accepts that the routes may stall at a full station to get the alloy.
        /// </summary>
        private void ManageAlloy(long now)
        {
            long cap = _g.Plan.StationAlloyCap / Units.Alloy;
            // A little for facility upgrades. The opening player keeps less in its first hour (v0.29.0):
            // with 150 the smallest reserve on the button that covers its wants is 500, and alloy worth
            // more than half its income piled up unsold through minutes 3-10 (BALANCE.md).
            long want = _opening && _now < Hour ? 50 : 150;
            var next = NextResearch();
            if (next != null) want += next.CostAlloy;
            if (_g.StationLevel() < _g.Config.StationMaxLevel) want += _g.Config.StationUpgradeAlloy(_g.StationLevel() + 1);
            if (_g.HasJumpDrive())
            {
                bool progress;
                int target = JumpTarget(out progress);
                if (target >= 0) want += _g.JumpCostAlloy(target);
            }
            want += MegaAlloyWanted();
            want += TerraformAlloyWanted();
            if (KeepLevelAlloy && StationSettled) want += LevelAlloyWanted();
            want = Math.Min(want, cap * 9 / 10);
            _alloyWant = want;
            long have = _g.State.Station.Alloy / Units.Alloy;
            if (_bot == PacingBot.V015)
            {
                bool sell = have >= want;
                if (sell != _g.State.AutoSellAlloy) _g.SetAutoSell(Res.Alloy, sell, now);
            }
            else
            {
                // Sell above a reserve: the smallest option on the button that covers what is
                // wanted, so deliveries top the station up to it and the rest is sold. Routes never
                // stall, and nothing is sold that is needed.
                long[] steps = _g.SellReserveSteps(Res.Alloy);
                long reserve = steps[steps.Length - 1];   // the largest fills the station, selling only the overflow
                foreach (long step in steps) if (step >= want) { reserve = step; break; }
                if (reserve != _g.SellReserve(Res.Alloy)) _g.SetSellReserve(Res.Alloy, reserve, now);
            }
            // The opening player also sells what it does not need in its first hour (v0.29.0), before the
            // Jump Drive: the reserve rounds up to a step on the button, and a new player short of credits sells.
            if (have > want && (_g.HasJumpDrive() || _opening && _now < Hour))
            {
                // What the player sells by hand is counted apart (v0.30.0, PacingResult.Edge): reading it changes nothing.
                long income = _g.State.Stats.CreditsIncome;
                _g.Sell(Res.Alloy, have - want, now);
                _handSales += _g.State.Stats.CreditsIncome - income;
            }
        }

        private long _alloyWant;

        /// <summary>
        /// v0.31.0 review: once the station is settled the player also keeps the alloy of its next
        /// ladder level (the largest next-level alloy over its producers and Generators), so a level
        /// that costs alloy past 10 (Gas Harvester 1,420+ from Lv 10) is not sold away before it can be
        /// bought. Off by default: the bands were measured with the bot that sells it, and with it on
        /// TheLadderLastsTheMonth fails (seed 99 engaged buys out the ladder on day 26, first Lv 25 on
        /// day 19.0) while LadderGrowthPermille 1450 or 1500 fails five other bands (docs/BALANCE.md;
        /// a lead decision). LONGORBIT_PACING_LEVEL_ALLOY=1 turns it on for a measurement.
        /// </summary>
        internal static bool KeepLevelAlloy = Environment.GetEnvironmentVariable("LONGORBIT_PACING_LEVEL_ALLOY") == "1";

        /// <summary>The largest alloy price of a next level over the finished Extractors, Refineries, Gas Harvesters and Generators below their ceiling.</summary>
        private long LevelAlloyWanted()
        {
            long most = 0;
            foreach (var c in _g.State.Colonies)
                foreach (var f in c.Facilities)
                {
                    if (f.Level <= 0) continue;
                    if (f.Type != FacilityType.Extractor && f.Type != FacilityType.Refinery && f.Type != FacilityType.Harvester && f.Type != FacilityType.Generator) continue;
                    var def = _g.Config.Facilities[f.Type];
                    int next = Paid(f) + 1;
                    if (next > def.MaxLevel) continue;
                    most = Math.Max(most, _g.Config.CostAlloy(def, next));
                }
            return most;
        }

        /// <summary>
        /// Before closing the game. While saving alloy, auto-sell is off; but if the haulers would
        /// fill the station long before the next visit the routes would stall there (the HUD says
        /// "station full"), so the player turns auto-sell back on, unless the alloy still missing
        /// is more than a few minutes of deliveries: then they accept one stalled absence to get it.
        /// </summary>
        private void Leave(long now, long away)
        {
            // With a reserve the routes never stall: nothing to decide on the way out.
            if (_g.State.AutoSellAlloy || _bot != PacingBot.V015) return;
            long inflow = 0;   // internal alloy per tick
            foreach (var rp in _g.Plan.Routes)
                if (rp.Resource == Res.Alloy && !rp.Sold && _g.FindRouteByShip(rp.ShipId).ToLoc == 0) inflow += rp.Rate;
            if (inflow <= 0) return;
            long space = _g.Plan.StationAlloyCap - _g.State.Station.Alloy;
            long missing = _alloyWant * Units.Alloy - _g.State.Station.Alloy;
            bool wouldStall = inflow * (away / Units.TickMs) > 2 * space;
            bool bigNeed = missing > inflow * 240;
            if (wouldStall && !bigNeed) _g.SetAutoSell(Res.Alloy, true, now);
        }

        // ------------------------------------------------------------------ colonies

        private Role RoleFor(BodyState body)
        {
            if (Game.IsOrbital(body)) return Role.Harvest;
            bool science = false;
            foreach (var r in _roles.Values) if (r == Role.Science) science = true;
            if (!science && (body.Type == BodyType.Desert || body.Type == BodyType.Frozen || body.Type == BodyType.Ocean)) return Role.Science;
            return Role.Industry;
        }

        /// <summary>How much the player wants a colony on this world; 0 when not at all.</summary>
        private long Score(BodyState body)
        {
            if (!_g.CanSettle(body) || _g.FindColonyOnBody(body.Id) != null) return 0;
            var role = RoleFor(body);
            if (role == Role.Harvest) return 3000;
            if (role == Role.Science) return 1200 + body.LabBonus / 10;
            int hops = Math.Max(0, _g.Galaxy.Hops(0, WorldGenerator.SystemOf(body.Id)));
            long value = (long)body.OreRichness * body.RefineBonus / 1000;
            // Haulers from far away spend minutes in jump lanes, so a distant world must be richer.
            return value * 120 / (120 + 180 * hops);
        }

        private bool Colonies(long now)
        {
            bool any = false;
            // Found a colony on the best surveyed world. Until the contracts ask for five colonies
            // the player settles what the contracts need; after that only good worlds.
            if (_g.State.Colonies.Count < _g.MaxColonies())
            {
                BodyState best = null;
                long bestScore = 0;
                bool needAbroad = !_g.InCommissions && _g.CurrentContract().Index == 11;
                foreach (var sys in _g.State.Systems)
                    foreach (var b in sys.Bodies)
                    {
                        long s = Score(b);
                        if (needAbroad && sys.Index != 0) s += 10_000;
                        if (s > bestScore) { bestScore = s; best = b; }
                    }
                int count = _g.State.Colonies.Count;
                bool wanted = best != null && (count < 2 || count < 5 && _g.State.ContractIndex >= 10 || bestScore >= 1300 || needAbroad);
                if (count == 1 && _g.State.ContractIndex < 6) wanted = false;   // the onboarding asks for the second colony later
                if (wanted)
                {
                    var role = RoleFor(best);
                    if (Did(_g.EstablishOutpost(best.Id, now)))
                    {
                        _roles[_g.FindColonyOnBody(best.Id).Id] = role;
                        any = true;
                    }
                }
            }

            foreach (var c in _g.State.Colonies)
            {
                Role role;
                if (!_roles.TryGetValue(c.Id, out role)) { role = RoleFor(_g.FindBody(c.BodyId)); _roles[c.Id] = role; }
                if (c.Focus == Focus.None && _g.State.ContractIndex >= 6)
                    any |= Did(_g.SetFocus(c.Id, role == Role.Science ? Focus.Science : role == Role.Harvest ? Focus.Industry : Focus.Mining, now));

                var template = role == Role.Industry ? IndustryTemplate : role == Role.Science ? ScienceTemplate : HarvestTemplate;
                int slots = _g.UnlockedSlots(c);
                bool full = true;
                for (int slot = 0; slot < slots && slot < template.Length; slot++)
                {
                    if (_g.FindFacility(c, slot) != null) continue;
                    full = false;
                    if (Did(_g.Build(c.Id, slot, template[slot], now))) any = true;
                }
                var body = _g.FindBody(c.BodyId);
                if (full && c.Tier < _g.Config.MaxTier && _g.SiteCount(body) > slots && _g.State.ContractIndex >= 8)
                    any |= Did(_g.UpgradeTier(c.Id, now));
            }
            return any;
        }

        // ------------------------------------------------------------------ haulers and routes

        private bool Logistics(long now)
        {
            bool any = false;
            var desired = new List<int[]>();   // {colony, resource}
            foreach (var c in _g.State.Colonies)
            {
                if (_roles[c.Id] != Role.Industry) continue;
                bool refinery = false;
                foreach (var f in c.Facilities) if (f.Type == FacilityType.Refinery && f.Level > 0) refinery = true;
                bool extractor = false;
                foreach (var f in c.Facilities) if (f.Type == FacilityType.Extractor && f.Level > 0) extractor = true;
                if (!extractor) continue;
                if (refinery) desired.Add(new[] { c.Id, (int)Res.Alloy });
                if (!refinery || _g.State.ContractIndex < 6) desired.Add(new[] { c.Id, (int)Res.Ore });
            }
            foreach (var c in _g.State.Colonies)
            {
                if (_roles[c.Id] != Role.Industry) continue;
                var cp = _g.Plan.FindColony(c.Id);
                if (cp != null && cp.ExtractLimit == LimitReason.StorageFull && !Has(desired, c.Id, Res.Ore)) desired.Add(new[] { c.Id, (int)Res.Ore });
            }
            // A second alloy route when the first is a fully upgraded hauler running at capacity.
            foreach (var c in _g.State.Colonies)
            {
                if (_roles[c.Id] != Role.Industry) continue;
                bool capped = false, any0 = false;
                foreach (var r in _g.State.Routes)
                {
                    if (r.FromLoc != c.Id || r.Resource != Res.Alloy) continue;
                    any0 = true;
                    var rp = _g.Plan.FindRouteByShip(r.ShipId);
                    capped = rp != null && rp.Limit == LimitReason.HaulerCapacity && _g.FindShip(r.ShipId).Level >= _g.Config.HaulerMaxLevel;
                }
                if (any0 && capped) desired.Add(new[] { c.Id, (int)Res.Alloy });
            }

            var claimed = new HashSet<int>();   // route ids that serve a desired item
            var missing = new List<int[]>();
            foreach (var want in desired)
            {
                Route match = null;
                foreach (var r in _g.State.Routes)
                    if (!claimed.Contains(r.Id) && r.FromLoc == want[0] && r.ToLoc == 0 && (int)r.Resource == want[1]) { match = r; break; }
                if (match != null) claimed.Add(match.Id);
                else missing.Add(want);
            }
            foreach (var want in missing)
            {
                Ship ship = null;
                foreach (var s in _g.State.Ships)
                    if (s.Role == ShipRole.Hauler && _g.FindRouteByShip(s.Id) == null) { ship = s; break; }
                if (ship == null)
                    foreach (var s in _g.State.Ships)
                    {
                        if (s.Role != ShipRole.Hauler) continue;
                        var r = _g.FindRouteByShip(s.Id);
                        if (r != null && !claimed.Contains(r.Id)) { ship = s; break; }
                    }
                if (ship == null && _g.CountHaulers() < _g.MaxHaulers() && Affordable(_g.Config.HaulerBuyCredits(_g.CountHaulers()), _g.Config.HaulerBuyAlloy(_g.CountHaulers()), true))
                {
                    if (Did(_g.BuyHauler(now)))
                    {
                        any = true;
                        ship = _g.State.Ships[_g.State.Ships.Count - 1];
                    }
                }
                if (ship == null) continue;
                if (Did(_g.AssignRoute(ship.Id, want[0], 0, (Res)want[1], now)))
                {
                    any = true;
                    claimed.Add(_g.FindRouteByShip(ship.Id).Id);
                }
            }
            return any;
        }

        private static bool Has(List<int[]> list, int colony, Res res)
        {
            foreach (var w in list) if (w[0] == colony && w[1] == (int)res) return true;
            return false;
        }

        // ------------------------------------------------------------------ scouts, jumps and surveys

        private bool Exploration(long now)
        {
            bool any = false;
            int scouts = _g.CountScouts();
            if (scouts < _g.MaxScouts())
            {
                long price = _g.Config.ScoutBuyCredits(scouts);
                bool contract = !_g.InCommissions && _g.State.ContractIndex >= 12 && scouts < 2;
                if ((contract || price * Units.Credits <= _g.State.Credits / 4 && _g.State.ContractIndex >= 10) && Did(_g.BuyScout(now))) any = true;
            }

            if (_g.HasJumpDrive())
            {
                bool progress;
                int target = JumpTarget(out progress);
                if (target >= 0)
                {
                    long credits = _g.JumpCostCredits(target);
                    // The opening player explores more freely in its first hour (v0.29.0): a side trip
                    // when the jump costs at most half its credits (a third otherwise).
                    bool comfortable = credits * Units.Credits <= _g.State.Credits / (_opening && _now < Hour ? 2 : 3);
                    // A station level being saved for (or a cheaper one) comes first.
                    long station = StationGoal();
                    if (station == 0 && StationCost() > 0 && StationCost() < credits * Units.Credits) station = StationCost();
                    // A megaproject stage being saved for waits for nothing either (v0.16.0 player).
                    if (station == 0) station = MegaGoal();
                    bool waitForStation = station > 0 && _g.State.Credits < station + credits * Units.Credits;
                    if ((progress && !waitForStation || comfortable) && Did(_g.StartJump(target, now))) any = true;
                }
            }

            foreach (var sys in _g.State.Systems)
                foreach (var b in sys.Bodies)
                {
                    if (b.Surveyed || _g.FindMissionForBody(b.Id) != null) continue;
                    if (_g.IdleScout() == null) return any;
                    if (Did(_g.StartSurvey(b.Id, now))) any = true;
                }
            return any;
        }

        /// <summary>
        /// The system to jump to next: on the way to the current sector's exit star, or through its
        /// gate once that star is open. <paramref name="progress"/> is false for a side trip.
        /// </summary>
        private int JumpTarget(out bool progress)
        {
            // Cached until the state changes (any command bumps the revision; jobs change the systems).
            if (_jumpRevision == _g.State.Revision && _jumpSystems == _g.State.Systems.Count && _jumpMissions == _g.State.Missions.Count && _jumpResearch == _g.CountResearchDone())
            {
                progress = _jumpProgress;
                return _jumpTarget;
            }
            _jumpRevision = _g.State.Revision;
            _jumpSystems = _g.State.Systems.Count;
            _jumpMissions = _g.State.Missions.Count;
            _jumpResearch = _g.CountResearchDone();
            _jumpTarget = FindJumpTarget(out _jumpProgress);
            progress = _jumpProgress;
            return _jumpTarget;
        }

        private long _jumpRevision = -1;
        private int _jumpSystems = -1, _jumpMissions = -1, _jumpTarget = -1;
        private bool _jumpProgress;
        private long _jumpResearch = -1;

        private int FindJumpTarget(out bool progress)
        {
            progress = false;
            var map = _g.Galaxy;
            int sector = _g.FurthestSector() - 1;
            int goal = GalaxyGenerator.ExitStarOf(sector);
            if (_g.IsSystemUnlocked(goal)) goal = GalaxyGenerator.EntryStarOf(sector + 1);
            if (goal >= map.Stars.Count) return -1;

            // Lane distance of every star to the goal, in one search.
            int n = map.Stars.Count;
            var adjacent = new List<int>[n];
            for (int i = 0; i < n; i++) adjacent[i] = new List<int>();
            foreach (var l in map.Lanes) { adjacent[l[0]].Add(l[1]); adjacent[l[1]].Add(l[0]); }
            var dist = new int[n];
            for (int i = 0; i < n; i++) dist[i] = int.MaxValue - 1;
            var queue = new Queue<int>();
            dist[goal] = 0;
            queue.Enqueue(goal);
            while (queue.Count > 0)
            {
                int cur = queue.Dequeue();
                foreach (int next in adjacent[cur])
                    if (dist[next] > dist[cur] + 1) { dist[next] = dist[cur] + 1; queue.Enqueue(next); }
            }

            int openDist = int.MaxValue;
            var candidates = new HashSet<int>();
            foreach (var s in _g.State.Systems)
            {
                if (dist[s.Index] < openDist) openDist = dist[s.Index];
                foreach (int next in adjacent[s.Index]) candidates.Add(next);
            }
            int best = -1, bestDist = int.MaxValue, bestSeconds = int.MaxValue;
            foreach (int i in candidates)
            {
                Err why;
                if (!_g.CanJumpTo(i, out why)) continue;
                int d = dist[i];
                int sec = _g.JumpSeconds(i);
                if (d < bestDist || d == bestDist && (sec < bestSeconds || sec == bestSeconds && i < best)) { best = i; bestDist = d; bestSeconds = sec; }
            }
            progress = best >= 0 && bestDist < openDist;
            return best;
        }

        // ------------------------------------------------------------------ station

        private bool Station(long now)
        {
            if (_g.StationUpgrading() || _g.StationLevel() >= _g.Config.StationMaxLevel) return false;
            return Did(_g.UpgradeStation(now));
        }

        /// <summary>Credits (internal) for the next jump towards the gate, or 0 when there is none.</summary>
        private long ProgressJumpCost()
        {
            if (!_g.HasJumpDrive()) return 0;
            bool progress;
            int target = JumpTarget(out progress);
            return target >= 0 && progress ? _g.JumpCostCredits(target) * Units.Credits : 0;
        }

        /// <summary>
        /// The next station level when the player is saving for it: it takes at most a day of
        /// income. Jumps wait for it, so an expensive level is not starved by an endless run of
        /// cheaper jumps. 0 when the station is not the goal.
        /// </summary>
        private long StationGoal()
        {
            long cost = StationCost();
            if (cost <= 0) return 0;
            // The opening player's first hour (v0.29.0): as for its reserve, only a level within five
            // minutes of income is a goal that jumps wait for.
            long horizon = _opening && _now < Hour ? IncomePerHour() / 12 : 24 * IncomePerHour();
            return cost <= _g.State.Credits + horizon ? cost : 0;
        }

        /// <summary>Credits (internal) for the next station level, or 0 when it cannot be bought now.</summary>
        private long StationCost()
        {
            if (_g.StationUpgrading() || _g.StationLevel() >= _g.Config.StationMaxLevel) return 0;
            return _g.Config.StationUpgradeCredits(_g.StationLevel() + 1) * Units.Credits;
        }

        // ------------------------------------------------------------------ upgrades

        private long IncomePerHour()
        {
            if (_earnings.Count < 2) return 0;
            var last = _earnings[_earnings.Count - 1];
            long[] first = _earnings[0];
            for (int i = _earnings.Count - 1; i >= 0; i--)
            {
                first = _earnings[i];
                if (last[0] - _earnings[i][0] >= DayMs) break;
            }
            long span = last[0] - first[0];
            if (span < 10 * Minute) return 0;
            // Internal credits times an hour in milliseconds overflows a long late in the game.
            return (long)((decimal)(last[1] - first[1]) * Hour / span);
        }

        /// <summary>Credits kept back for a jump or station level the player is saving for.</summary>
        private long Reserve()
        {
            long goal = long.MaxValue;
            string what = "";
            if (_g.HasJumpDrive())
            {
                bool progress;
                int target = JumpTarget(out progress);
                if (target >= 0 && progress) { goal = _g.JumpCostCredits(target) * Units.Credits; what = "jump"; }
                else if (!_g.HasSectorGates() && _g.IsSystemUnlocked(GalaxyGenerator.ExitStarOf(_g.FurthestSector() - 1))) what = "gate research";
            }
            long station = StationGoal();
            // v0.31.0: from station level 10 a megaproject stage being saved for comes before the station
            // levels 11-15. The station-first player (PacingBot.StationFirst, reported only) keeps saving
            // for the station.
            if (_bot != PacingBot.StationFirst && station > 0 && _g.StationLevel() >= StationSettledLevel && MegaGoal() > 0) station = 0;
            if (station > 0) { goal = station; what = "station " + (_g.StationLevel() + 1); }
            else if (StationCost() > 0 && StationCost() < goal) { goal = StationCost(); what = "station " + (_g.StationLevel() + 1); }
            long mega = station > 0 ? 0 : MegaGoal();
            if (mega > 0) { goal = mega; what = "megaproject " + _g.Config.FindMegaproject(NextMegaproject()).Name + " " + _g.MegaNextStage(NextMegaproject()); }
            long terraform = station > 0 || mega > 0 ? 0 : TerraformGoal();
            if (terraform > 0) { goal = terraform; what = "terraforming " + _g.BodyName(_g.FindColony(TerraformColony()).BodyId) + " " + _g.TerraformNextStage(_g.FindColony(TerraformColony()).BodyId); }
            long income = IncomePerHour();
            _waiting = goal == long.MaxValue ? what : what + " " + PacingResult.Short(goal) + (income > 0 ? string.Format(CultureInfo.InvariantCulture, " ({0:0.0}h)", Math.Max(0, goal - _g.State.Credits) / (double)income) : "");
            if (goal == long.MaxValue) return 0;
            // The opening player (v0.29.0) holds credits back in its first hour only for a goal within
            // five minutes of income: with x10 / Max on screen it buys growth rather than save.
            long horizon = _opening && _now < Hour ? income / 12 : 3 * income;
            if (goal <= _g.State.Credits + horizon) return goal;
            return 0;
        }

        private bool Affordable(long credits, long alloy, bool essential)
        {
            return Affordable(credits, alloy, essential ? 0 : Reserve());
        }

        private bool Affordable(long credits, long alloy, long reserve)
        {
            return _g.State.Credits - credits * Units.Credits >= reserve && _g.State.Station.Alloy >= alloy * Units.Alloy;
        }

        /// <summary>
        /// v0.31.0: once every megaproject is complete, the player starts the next Expansion whenever
        /// none is under way and it is affordable after the usual reserve. It does not save for one:
        /// facility levels it tops off come first (Step runs this after Upgrades).
        /// </summary>
        private bool Expansions(long now)
        {
            // Nothing else is read while they are closed (Reserve would rewrite the day's "waiting for").
            if (!_g.ExpansionsOpen() || _g.State.ExpansionEndMs > 0 || _g.State.ExpansionsDone >= _g.Config.ExpansionMax) return false;
            if (!Affordable(_g.ExpansionCredits(), 0, false)) return false;
            if (!Did(_g.StartExpansion(now))) return false;
            Add("expansion", "expansion " + (_g.State.ExpansionsDone + 1) + " started", _g.State.ExpansionsDone + 1);
            return true;
        }

        private bool Upgrades(long now)
        {
            var candidates = new List<long[]>();   // {cost, kind (0 facility, 1 hauler), colony or ship, slot}
            foreach (var c in _g.State.Colonies)
            {
                var cp = _g.Plan.FindColony(c.Id);
                if (cp == null) continue;
                var role = _roles[c.Id];
                FacilityType want;
                if (cp.PowerPermille < 1000) want = FacilityType.Generator;
                else if (role == Role.Harvest) want = FacilityType.Harvester;
                else if (role == Role.Science) want = DataWanted() ? FacilityType.Laboratory : FacilityType.None;
                else if (cp.RefineRate() == 0 || cp.RefineLimit == LimitReason.NoInput) want = FacilityType.Extractor;
                else if (cp.RefineLimit == LimitReason.OutputFull) want = FacilityType.None;   // the hauler is the limit
                else want = FacilityType.Refinery;
                if (want == FacilityType.None) continue;
                Facility pick = null;
                foreach (var f in c.Facilities)
                {
                    // The opening player queues levels behind one under construction (x10 / Max).
                    if (f.Type != want || f.Level <= 0 || f.UpgradeEndMs > 0 && !_multiBuy) continue;
                    if (Paid(f) >= _g.Config.Facilities[f.Type].MaxLevel) continue;
                    if (pick == null || Paid(f) < Paid(pick)) pick = f;
                }
                if (pick == null) continue;
                var def = _g.Config.Facilities[pick.Type];
                candidates.Add(new[] { _g.FacilityCostCredits(def, Paid(pick) + 1), 0, c.Id, pick.Slot, _g.Config.CostAlloy(def, Paid(pick) + 1) });
            }
            foreach (var r in _g.State.Routes)
            {
                var rp = _g.Plan.FindRouteByShip(r.ShipId);
                var ship = _g.FindShip(r.ShipId);
                if (rp == null || ship == null || ship.Level >= _g.Config.HaulerMaxLevel) continue;
                if (rp.Limit != LimitReason.HaulerCapacity) continue;
                candidates.Add(new[] { _g.Config.HaulerUpgradeCredits(ship.Level + 1), 1, ship.Id, 0, _g.Config.HaulerUpgradeAlloy(ship.Level + 1) });
            }
            // The opening player (v0.29.0) reads the facility card ("Next: Twin Drills at Lv 5 (x2 ore,
            // x2 ore cargo)", hud.breakpoint.next) and follows the guide's breakpoint step. While a route from a colony is held
            // back by its hauler, the Extractor (ore) or Refinery (alloy) there is worth levelling
            // towards its next breakpoint, which doubles that route's cargo.
            if (_multiBuy)
                foreach (var r in _g.State.Routes)
                {
                    var rp = _g.Plan.FindRouteByShip(r.ShipId);
                    var c = _g.FindColony(r.FromLoc);
                    if (rp == null || c == null || rp.Limit != LimitReason.HaulerCapacity) continue;
                    var type = r.Resource == Res.Ore ? FacilityType.Extractor : FacilityType.Refinery;
                    Facility pick = null;
                    foreach (var f in c.Facilities)
                    {
                        if (f.Type != type || f.Level <= 0 || _g.NextFacilityBreakpoint(type, Paid(f)) == 0) continue;
                        if (pick == null || Paid(f) > Paid(pick)) pick = f;   // the highest one sets the route's cargo
                    }
                    if (pick == null) continue;
                    bool listed = false;
                    foreach (var cand in candidates) if (cand[1] == 0 && cand[2] == c.Id && cand[3] == pick.Slot) listed = true;
                    if (listed) continue;
                    var def = _g.Config.Facilities[type];
                    candidates.Add(new[] { _g.FacilityCostCredits(def, Paid(pick) + 1), 0, c.Id, pick.Slot, _g.Config.CostAlloy(def, Paid(pick) + 1) });
                }
            long reserve = Reserve();
            // Anything costing under 5% of the spare credits is worth doing anyway: a player with
            // money to spare queues upgrades everywhere, not only at the bottleneck.
            long spare = (_g.State.Credits - reserve) / Units.Credits;
            // Once the station is finished, the v0.16.0 player also tops off any facility level
            // costing at most eight hours of income: credits no longer pile up to make the last
            // levels look cheap, but they still get bought.
            long cheap = spare / 20;
            if (_bot != PacingBot.V015 && StationSettled)
                cheap = Math.Max(cheap, Math.Min(spare, 8 * IncomePerHour() / Units.Credits));
            var picked = new HashSet<long>();
            foreach (var cand in candidates) if (cand[1] == 0) picked.Add(cand[2] * 100 + cand[3]);
            foreach (var c in _g.State.Colonies)
                foreach (var f in c.Facilities)
                {
                    if (f.Level <= 0 || f.UpgradeEndMs > 0 || picked.Contains(c.Id * 100L + f.Slot)) continue;
                    var def = _g.Config.Facilities[f.Type];
                    if (f.Level >= def.MaxLevel) continue;
                    long cost = _g.FacilityCostCredits(def, f.Level + 1);
                    if (cost * 20 <= spare || cost <= cheap) candidates.Add(new[] { cost, 0, c.Id, f.Slot, _g.Config.CostAlloy(def, f.Level + 1) });
                }
            candidates.Sort((a, b) => a[0] != b[0] ? a[0].CompareTo(b[0]) : a[2] != b[2] ? a[2].CompareTo(b[2]) : a[3].CompareTo(b[3]));

            bool any = false;
            foreach (var cand in candidates)
            {
                if (!Affordable(cand[0], cand[4], reserve)) continue;
                Err e;
                if (_multiBuy) e = BuyLevels(cand, reserve, now);
                else e = cand[1] == 0 ? _g.Upgrade((int)cand[2], (int)cand[3], now) : _g.UpgradeHauler((int)cand[2], now);
                if (Did(e)) any = true;
            }
            return any;
        }

        /// <summary>The highest level paid for: the level, one under construction and those queued behind it.</summary>
        private static int Paid(Facility f) { return f.Level + (f.UpgradeEndMs > 0 ? 1 : 0) + f.QueuedLevels; }

        /// <summary>
        /// The opening player's buy (v0.29.0): as many levels as the credits above the reserve pay
        /// for, up to ten (BuyMax with nothing held back, otherwise a count of 1 to 10). The HUD's
        /// Max button stops at the next breakpoint (v0.29.0 review) and this player may not; it is
        /// left as it was, since the 30-day bands were tuned with it.
        /// </summary>
        private Err BuyLevels(long[] cand, long reserve, long now)
        {
            bool facility = cand[1] == 0;
            int colony = (int)cand[2], slot = (int)cand[3], ship = (int)cand[2];
            if (reserve <= 0)
                return facility ? _g.UpgradeLevels(colony, slot, Game.BuyMax, now) : _g.UpgradeHaulerLevels(ship, Game.BuyMax, now);
            int best = 0;
            for (int n = 1; n <= 10; n++)
            {
                var q = facility ? _g.QuoteFacilityUpgrade(colony, slot, n) : _g.QuoteHaulerUpgrade(ship, n);
                if (q.Levels < n || !Affordable(q.Credits, q.Alloy, reserve)) break;
                best = n;
            }
            if (best == 0) return Err.InsufficientCredits;
            return facility ? _g.UpgradeLevels(colony, slot, best, now) : _g.UpgradeHaulerLevels(ship, best, now);
        }

        /// <summary>What the player owns and has started, by name, for the opening trace's list of actions.</summary>
        private Dictionary<string, string> Holdings()
        {
            var d = new Dictionary<string, string>();
            var st = _g.State;
            foreach (var c in st.Colonies)
                foreach (var f in c.Facilities)
                    d[_g.BodyName(c.BodyId) + "." + f.Slot + " " + f.Type] = Paid(f).ToString(CultureInfo.InvariantCulture);
            int h = 0;
            foreach (var s in st.Ships)
                if (s.Role == ShipRole.Hauler)
                {
                    h++;
                    var r = _g.FindRouteByShip(s.Id);
                    d["hauler" + h] = "L" + s.Level + (r == null ? " idle" : " " + (r.FromLoc == 0 ? "station" : _g.LocName(r.FromLoc)) + ">" + (r.ToLoc == 0 ? "station" : _g.LocName(r.ToLoc)) + " " + r.Resource);
                }
            d["scouts"] = _g.CountScouts().ToString(CultureInfo.InvariantCulture);
            d["station"] = _g.StationLevel() + (_g.StationUpgrading() ? "+" : "");
            var active = _g.ActiveResearch();
            d["research"] = active != null ? _g.Config.FindResearch(active.Id).Name : "-";
            d["contract"] = st.ContractIndex.ToString(CultureInfo.InvariantCulture);
            d["jumps"] = _g.SystemsOpenOrOpening().ToString(CultureInfo.InvariantCulture);
            foreach (var c in st.Colonies) d[_g.BodyName(c.BodyId) + " tier"] = c.Tier + "/" + c.Focus;
            return d;
        }

        private int ResearchStarted()
        {
            int n = 0;
            foreach (var r in _g.State.Research) if (r.Status != ResearchStatus.NotStarted) n++;
            return n;
        }

        // ------------------------------------------------------------------ big moments (v0.29.0)

        private long _momentSurveys;
        private int _momentSystems = 1, _momentColonies, _momentStation = 1;
        private long _momentResearch;
        private readonly Dictionary<long, int> _momentLevels = new Dictionary<long, int>();
        private readonly Dictionary<int, int> _momentHaulers = new Dictionary<int, int>();

        /// <summary>Logs what the opening player would notice as a big moment since the last look.</summary>
        private void NoteMoments(long t)
        {
            var st = _g.State;
            if (st.Stats.Surveys > _momentSurveys) { _momentSurveys = st.Stats.Surveys; Moment(t, "survey", "world revealed (" + _momentSurveys + ")"); }
            if (st.Systems.Count > _momentSystems) { _momentSystems = st.Systems.Count; Moment(t, "system", _momentSystems + " systems open"); }
            if (st.Colonies.Count > _momentColonies) { _momentColonies = st.Colonies.Count; Moment(t, "colony", _momentColonies + " colonies"); }
            if (_g.CountResearchDone() > _momentResearch) { _momentResearch = _g.CountResearchDone(); Moment(t, "research", _momentResearch + " projects done"); }
            if (_g.StationLevel() > _momentStation) { _momentStation = _g.StationLevel(); Moment(t, "station", "station level " + _momentStation); }
            foreach (var c in st.Colonies)
                foreach (var f in c.Facilities)
                {
                    long key = c.Id * 100L + f.Slot;
                    int seen;
                    _momentLevels.TryGetValue(key, out seen);
                    for (int level = seen + 1; level <= f.Level; level++)
                        if (_g.IsFacilityBreakpoint(f.Type, level)) Moment(t, "breakpoint", Strings.BreakpointName(f.Type, level) + " (" + f.Type + " " + level + ")");
                    _momentLevels[key] = f.Level;
                }
            foreach (var s in st.Ships)
            {
                if (s.Role != ShipRole.Hauler) continue;
                int seen;
                if (!_momentHaulers.TryGetValue(s.Id, out seen)) seen = 1;
                for (int level = seen + 1; level <= s.Level; level++)
                    if (_g.IsHaulerBreakpoint(level)) Moment(t, "breakpoint", Strings.HaulerBreakpointName(level) + " (hauler " + level + ")");
                _momentHaulers[s.Id] = s.Level;
            }
        }

        private void Moment(long t, string kind, string label) { _r.Moments.Add(new PacingEvent { AtMs = t, Kind = kind, Label = label }); }

        // ------------------------------------------------------------------ Transients and Overdrive (v0.30.0)

        private VerbPlay _verbs;
        /// <summary>Data the verbs paid so far (catches and caches), internal units.</summary>
        private long _verbData;
        /// <summary>Data the other rewards paid so far (the claims of Step), internal units.</summary>
        private long _dataRewards;
        /// <summary>Credits from selling station stock by hand (Game.Sell), internal units, also in Stats.CreditsIncome.</summary>
        private long _handSales;
        /// <summary>The alloy the verbs paid (Derelicts and their caches), at the market price when it came in, internal credits.</summary>
        private long _verbAlloyValue;
        /// <summary>The "MISS" stream: which live Transients the distracted player looks away from.</summary>
        private const long StreamMiss = 0x4D495353;

        /// <summary>
        /// The verb habits (VerbPlay), right after the settlement of a check-in and before the other
        /// decisions: catches paid since the last look are recorded, then the player catches, opens
        /// caches and fires as its habit says. The None player does nothing here at all.
        /// </summary>
        private void Verbs(long now, long t)
        {
            if (_verbs == VerbPlay.None) return;
            if (_r.TransientsFromMs < 0 && _g.TransientsUnlocked) _r.TransientsFromMs = _g.State.TransientsFromMs - StartMs;
            if (_r.OverdriveFromMs < 0 && _g.OverdriveUnlocked) _r.OverdriveFromMs = _g.State.OverdriveFromMs - StartMs;
            NoteCatches(t);

            if (_verbs != VerbPlay.Idle)
            {
                var up = _g.CurrentTransient();
                bool skip = _verbs == VerbPlay.Distracted && !up.FromCache && Rng.Hash(_r.Seed, StreamMiss, up.Slot, 0) % 10 < 3;
                if (up.Live && !skip) _g.CatchTransient(now);
            }
            if (_g.DriftCacheCount > 0)
            {
                long data = _g.State.ResearchData, alloy = _g.State.Station.Alloy;
                if (_g.OpenDriftCaches(now) == Err.Ok)
                {
                    _verbData += Math.Max(0, _g.State.ResearchData - data);
                    _verbAlloyValue += Math.Max(0, _g.State.Station.Alloy - alloy) * _g.MarketPrice(Res.Alloy);
                }
            }
            int charges = _g.OverdriveCharges();
            int fire = charges;
            if (_verbs != VerbPlay.Idle && !_g.TradeWindowActive)
                fire = charges >= 2 ? charges - 1 : _g.OverdriveFull() ? charges : 0;
            int n = _g.OverdriveCanFire(fire);
            if (n > 0 && _g.FireOverdrive(now, n) == Err.Ok) _r.OverdriveFires.Add(new[] { t, (long)n });
        }

        /// <summary>Records the catches paid since the last look (a catch is a big moment of the opening).</summary>
        private void NoteCatches(long t)
        {
            if (!_g.HasCatchReports) return;
            long basePerSecond = IncomeView.CreditsPerSecond(_g);
            foreach (var c in _g.TakeCatchReports())
            {
                _verbData += c.Data;
                _verbAlloyValue += c.Alloy * _g.MarketPrice(Res.Alloy);
                _r.Catches.Add(new PacingCatch
                {
                    AtMs = t, Kind = c.Kind, Tier = c.Tier, FromCache = c.FromCache, Welcome = c.Welcome,
                    Credits = c.Credits, Data = c.Data, Alloy = c.Alloy, TradeSeconds = c.TradeSeconds, BasePerSecond = basePerSecond,
                });
                if (_opening && t <= 2 * Hour) Moment(t, "catch", c.Kind + " tier " + c.Tier + (c.FromCache ? " (cache)" : ""));
            }
        }

        // ------------------------------------------------------------------ climb past 10 (v0.31.0)

        /// <summary>The day being played (CheckIn), for the credits the claims pay.</summary>
        private PacingDay _day;

        /// <summary>An income-raising event is a producer level past this, or a station level of at least this.</summary>
        private const int IncomeLevelFrom = 10;

        /// <summary>Last seen level of every facility (colony id * 100 + slot), and the end of the level under way then (game time, 0 when none).</summary>
        private readonly Dictionary<long, int> _levelSeen = new Dictionary<long, int>();
        private readonly Dictionary<long, long> _levelEnd = new Dictionary<long, long>();
        private long _expansionEnd;
        private int _expansionsSeen;
        private long _lastDayEndMs;

        private static bool IsIncome(FacilityType type)
        {
            return type == FacilityType.Extractor || type == FacilityType.Refinery || type == FacilityType.Harvester;
        }

        /// <summary>
        /// Records the facility levels and Expansions finished since the last look at their exact end
        /// times: the first at the end seen then, each queued level after it BuildMs later (a queued level
        /// starts at the end of the one before, Game.Buy.cs). Income-raising events and the facility
        /// ladder's reach come from them. Reads the state only.
        /// </summary>
        private void NoteLevelsAndExpansions()
        {
            foreach (var c in _g.State.Colonies)
                foreach (var f in c.Facilities)
                {
                    long key = c.Id * 100L + f.Slot;
                    int seen;
                    if (_levelSeen.TryGetValue(key, out seen) && f.Level > seen)
                    {
                        var def = _g.Config.Facilities[f.Type];
                        long end;
                        _levelEnd.TryGetValue(key, out end);
                        long at = end > 0 ? end : _now;
                        for (int level = seen + 1; level <= f.Level; level++)
                        {
                            if (level > seen + 1) at += _g.BuildMs(def, level);
                            if (!IsIncome(f.Type)) continue;
                            if (level > IncomeLevelFrom) _r.IncomeEventMs.Add(at);
                            long first = _g.Config.Output(def, 1);
                            if (first > 0) NoteReach(MultiplierSource.FacilityLadder, _g.Config.Output(def, level) * 1000 / first, at);
                        }
                    }
                    _levelSeen[key] = f.Level;
                    _levelEnd[key] = f.UpgradeEndMs > 0 ? f.UpgradeEndMs - StartMs : 0;
                }
            while (_expansionsSeen < _g.State.ExpansionsDone)
            {
                _expansionsSeen++;
                long at = _expansionEnd > 0 ? _expansionEnd : _now;
                _r.IncomeEventMs.Add(at);
                NoteReach(MultiplierSource.Expansions, _g.ExpansionPermilleNow(), at);
                _expansionEnd = 0;
            }
            if (_g.State.ExpansionEndMs > 0) _expansionEnd = _g.State.ExpansionEndMs - StartMs;
        }

        private static int RowIndex(MultiplierSource source)
        {
            var rows = MultiplierBudget.Rows;
            for (int i = 0; i < rows.Count; i++) if (rows[i].Source == source) return i;
            return -1;
        }

        /// <summary>Notes a budget row's value at a game time: the first time it reached the row's reach values (ReachPermille, LateReachPermille).</summary>
        private void NoteReach(MultiplierSource source, long value, long at)
        {
            int i = RowIndex(source);
            if (i < 0) return;
            var row = MultiplierBudget.Rows[i];
            if (row.ReachPermille > 0 && value >= row.ReachPermille && (_r.MultiplierReachMs[i] < 0 || at < _r.MultiplierReachMs[i])) _r.MultiplierReachMs[i] = at;
            if (row.LateReachPermille > 0 && value >= row.LateReachPermille && (_r.MultiplierLateReachMs[i] < 0 || at < _r.MultiplierLateReachMs[i])) _r.MultiplierLateReachMs[i] = at;
        }

        /// <summary>Reads every budget row now (Game.MultiplierNowPermille): the highest seen, and the first look that saw a reach value. Returns the values.</summary>
        private int[] NoteMultipliers(long at)
        {
            var rows = MultiplierBudget.Rows;
            var now = new int[rows.Count];
            for (int i = 0; i < rows.Count; i++)
            {
                int v = _g.MultiplierNowPermille(rows[i].Source);
                now[i] = v;
                if (v > _r.MultiplierMax[i]) _r.MultiplierMax[i] = v;
                NoteReach(rows[i].Source, v, at);
            }
            return now;
        }

        /// <summary>The v0.31.0 fields of a day's snapshot (PacingDay), at the end of the day.</summary>
        private void ClimbDay(PacingDay d, long endMs)
        {
            var st = _g.State;
            d.AtMs = endMs;
            d.Expansions = st.ExpansionsDone;
            foreach (var c in st.Colonies)
            {
                var cp = _g.Plan.FindColony(c.Id);
                if (cp != null && cp.PowerPermille < 1000) d.ThrottledColonies++;
                foreach (var f in c.Facilities)
                    if (f.Type == FacilityType.Generator) d.GeneratorLevelsLeft += Math.Max(0, _g.Config.Facilities[f.Type].MaxLevel - f.Level);
            }
            d.NextSinkPrice = NextSinkPrice();
            d.MultiplierPermille = NoteMultipliers(endMs);
            d.DeepestSector = _g.DeepestSector();
            var times = new List<long>();
            foreach (long t in _r.IncomeEventMs)
            {
                if (t > endMs) continue;
                times.Add(t);
                if (t > _lastDayEndMs) d.IncomeEvents++;
            }
            times.Sort();
            for (int i = 1; i < times.Count; i++)
                if (times[i] > 72 * Hour) d.MaxIncomeEventGapMs = Math.Max(d.MaxIncomeEventGapMs, times[i] - times[i - 1]);
            _lastDayEndMs = endMs;
        }

        /// <summary>
        /// The cheapest next sink in whole credits (the bank band): the next Expansion not yet paid for
        /// once they are open (priced as Game.ExpansionCredits), the next megaproject stage to start or
        /// queue, the next terraforming stage of a world that can still be terraformed, or the next
        /// station level not yet paid for. 0 when there is none.
        /// </summary>
        private long NextSinkPrice()
        {
            long best = 0;
            // An Expansion under way is paid: the next one is the one after it (as for the station below).
            int expansions = _g.State.ExpansionsDone + (_g.State.ExpansionEndMs > 0 ? 1 : 0);
            if (_g.ExpansionsOpen() && expansions < _g.Config.ExpansionMax)
                best = Cheaper(best, GameConfig.GrowCeil(_g.Config.ExpansionBaseCredits, _g.Config.ExpansionGrowthPermille, expansions));
            if (_g.MegaprojectsUnlocked())
                foreach (int id in MegaOrder)
                {
                    if (_g.Config.FindMegaproject(id) == null) continue;
                    var p = _g.NextMegaToQueue(id);
                    if (p != null) best = Cheaper(best, p.Credits);
                }
            if (_g.HasTerraforming())
                foreach (var c in _g.State.Colonies)
                {
                    if (!Game.CanBeTerraformed(_g.FindBody(c.BodyId)) || _g.TerraformComplete(c.BodyId)) continue;
                    var p = _g.NextTerraformToQueue(c.Id);
                    if (p != null) best = Cheaper(best, p.Credits);
                }
            int next = _g.StationLevel() + (_g.StationUpgrading() ? 2 : 1);
            if (next <= _g.Config.StationMaxLevel) best = Cheaper(best, _g.Config.StationUpgradeCredits(next));
            return best;
        }

        private static long Cheaper(long best, long price) { return price > 0 && (best == 0 || price < best) ? price : best; }

        private bool DataWanted()
        {
            if (_g.InCommissions && _g.CurrentContract().TextKey == "commission.data") return true;
            long megaData = MegaDataWanted();
            if (megaData > 0 && _g.State.ResearchData < megaData * Units.Data) return true;
            long terraformData = TerraformDataWanted();
            if (terraformData > 0 && _g.State.ResearchData < terraformData * Units.Data) return true;
            var next = NextResearch();
            return next != null && _g.State.ResearchData < next.CostData * Units.Data;
        }

        // ------------------------------------------------------------------ event log

        private void NoteWeek(WeeklyEventState e)
        {
            if (e == null) return;
            int week = Game.WeekOfEvent(e);
            PacingWeek w;
            if (!_r.Weeks.TryGetValue(week, out w))
            {
                w = new PacingWeek { Week = week, Kind = e.Kind, StartMs = e.StartMs, EndMs = e.EndMs };
                _r.Weeks[week] = w;
            }
            int tiers = 0;
            for (int tier = 1; tier <= WeeklyEvents.Tiers; tier++) if (Game.EventTierReached(e, tier)) tiers = tier;
            w.TiersReached = Math.Max(w.TiersReached, tiers);
            long scale = WeeklyEvents.Scale(e.Kind);
            w.Goal1 = e.Goal1 / scale;
            w.Goal3 = e.Goal3 / scale;
            w.Progress = _g.EventProgress(e) / scale;
        }

        private void Add(string kind, string label, long value)
        {
            _r.Events.Add(new PacingEvent { AtMs = _now, Kind = kind, Label = label, Value = value });
        }

        private readonly Dictionary<int, long> _researchEnds = new Dictionary<int, long>();
        private long _stationEnd;

        /// <summary>Records finished research and station levels at the time they actually finished.</summary>
        private void NoteJobs()
        {
            foreach (var rs in _g.State.Research)
            {
                if (rs.Status == ResearchStatus.InProgress) _researchEnds[rs.Id] = rs.EndMs - StartMs;
                if (rs.Status == ResearchStatus.Done && _researchSeen.Add(rs.Id))
                {
                    long at;
                    if (!_researchEnds.TryGetValue(rs.Id, out at)) at = _now;
                    _r.Events.Add(new PacingEvent { AtMs = at, Kind = "research", Label = _g.Config.FindResearch(rs.Id).Name, Value = rs.Id });
                }
            }
            if (_g.State.StationUpgradeEndMs > 0) _stationEnd = _g.State.StationUpgradeEndMs - StartMs;
            if (_g.StationLevel() > _station)
            {
                _station = _g.StationLevel();
                long at = _stationEnd > 0 ? _stationEnd : _now;
                _r.Events.Add(new PacingEvent { AtMs = at, Kind = "station", Label = "station level " + _station, Value = _station });
                // v0.31.0: a station level of 10 or more raises every sale.
                if (_station >= IncomeLevelFrom) _r.IncomeEventMs.Add(at);
                NoteReach(MultiplierSource.StationSale, _g.StationSalePermille(_station), at);
            }
            NoteLevelsAndExpansions();
            // Megaproject and terraforming stages, logged when they finished. Since v0.24.0 several can
            // finish between two looks (queued stages start by themselves), so the end of every stage
            // under way or queued is remembered by project or world and stage.
            foreach (var ms in _g.State.Megaprojects)
                if (ms.EndMs > 0) _stageEnds[StageKey(BuildKind.Megaproject, ms.Id, ms.Stages + 1)] = ms.EndMs - StartMs;
            foreach (var ts in _g.State.Terraforms)
                if (ts.EndMs > 0) _stageEnds[StageKey(BuildKind.Terraform, ts.BodyId, ts.Stages + 1)] = ts.EndMs - StartMs;
            if (_g.State.BuildQueue.Count > 0)
                foreach (var p in _g.PlanBuildQueue())
                    if (p.Stage > 0) _stageEnds[StageKey(p.Kind, p.Kind == BuildKind.Megaproject ? p.Target : p.BodyId, p.Stage)] = p.EndMs - StartMs;

            if (_g.MegaStagesTotal() > _megaStages)
            {
                var done = new List<long[]>();   // {finished at, project, stage}
                foreach (var ms in _g.State.Megaprojects)
                {
                    int seen;
                    _megaSeen.TryGetValue(ms.Id, out seen);
                    for (int stage = seen + 1; stage <= ms.Stages; stage++) done.Add(new[] { StageEnd(BuildKind.Megaproject, ms.Id, stage), ms.Id, stage });
                    _megaSeen[ms.Id] = ms.Stages;
                }
                done.Sort((a, b) => a[0] != b[0] ? a[0].CompareTo(b[0]) : a[1] != b[1] ? a[1].CompareTo(b[1]) : a[2].CompareTo(b[2]));
                foreach (var d in done)
                {
                    int id = (int)d[1];
                    var def = _g.Config.FindMegaproject(id);
                    _megaStages++;
                    _r.Events.Add(new PacingEvent { AtMs = d[0], Kind = "mega", Label = def.Name + " stage " + d[2], Value = _megaStages });
                    if (d[2] >= def.StageCount)
                    {
                        _megaComplete++;
                        _r.Events.Add(new PacingEvent { AtMs = d[0], Kind = "megaproject", Label = def.Name + " complete", Value = _megaComplete });
                    }
                }
                _megaStages = _g.MegaStagesTotal();
            }
            if (_g.TerraformStagesTotal() > _terraformStages)
            {
                var done = new List<long[]>();   // {finished at, world, stage}
                foreach (var ts in _g.State.Terraforms)
                {
                    int seen;
                    _terraformSeen.TryGetValue(ts.BodyId, out seen);
                    int stages = Math.Min(ts.Stages, TerraformCatalog.StageCount);
                    for (int stage = seen + 1; stage <= stages; stage++) done.Add(new[] { StageEnd(BuildKind.Terraform, ts.BodyId, stage), ts.BodyId, stage });
                    _terraformSeen[ts.BodyId] = stages;
                }
                done.Sort((a, b) => a[0] != b[0] ? a[0].CompareTo(b[0]) : a[1] != b[1] ? a[1].CompareTo(b[1]) : a[2].CompareTo(b[2]));
                foreach (var d in done)
                {
                    int bodyId = (int)d[1];
                    _terraformStages++;
                    string world = _g.BodyName(bodyId) + " (" + _g.FindBody(bodyId).Type + ")";
                    _r.Events.Add(new PacingEvent { AtMs = d[0], Kind = "terraform", Label = world + " stage " + d[2], Value = _terraformStages });
                    if (d[2] >= TerraformCatalog.StageCount)
                    {
                        _worldsTerraformed++;
                        _r.Events.Add(new PacingEvent { AtMs = d[0], Kind = "terraformed", Label = world + " terraformed", Value = _worldsTerraformed });
                    }
                }
                _terraformStages = _g.TerraformStagesTotal();
            }
        }

        private readonly Dictionary<long, long> _stageEnds = new Dictionary<long, long>();
        private readonly Dictionary<int, int> _megaSeen = new Dictionary<int, int>();
        private readonly Dictionary<int, int> _terraformSeen = new Dictionary<int, int>();

        private static long StageKey(BuildKind kind, int target, int stage) { return ((long)kind * 1_000_000_000L + target) * 100 + stage; }

        /// <summary>When a stage finished (game time), or now if its end was never seen.</summary>
        private long StageEnd(BuildKind kind, int target, int stage)
        {
            long at;
            return _stageEnds.TryGetValue(StageKey(kind, target, stage), out at) ? at : _now;
        }

        private void Observe()
        {
            NoteJobs();
            NoteMultipliers(_now);
            NoteWeek(_g.CurrentEvent());
            NoteWeek(_g.LastEvent());
            var st = _g.State;
            if (st.Systems.Count > _systems) { _systems = st.Systems.Count; Add("systems", _systems + " systems open", _systems); }
            if (_g.FurthestSector() > _sector) { _sector = _g.FurthestSector(); Add("sector", "sector " + _sector, _sector); }
            if (st.Colonies.Count > _colonies) { _colonies = st.Colonies.Count; Add("colonies", _colonies + " colonies", _colonies); }
            if (_g.CountScouts() > _scouts) { _scouts = _g.CountScouts(); Add("scouts", _scouts + " scouts", _scouts); }
            if (_g.CountHaulers() > _haulers) { _haulers = _g.CountHaulers(); Add("haulers", _haulers + " haulers", _haulers); }
            int tiers = 0;
            foreach (var c in st.Colonies) tiers += c.Tier - 1;
            if (tiers > _tiers) { _tiers = tiers; Add("tier", "colony tier up (" + tiers + " total)", tiers); }
            if (_g.HighestFacilityLevel() > _highestLevel)
            {
                _highestLevel = _g.HighestFacilityLevel();
                Add("facility", "facility level " + _highestLevel, _highestLevel);
            }
        }
    }

    internal static class PacingExtensions
    {
        public static long RefineRate(this ColonyPlan cp) { return cp.RefineOreRate; }
    }
}
