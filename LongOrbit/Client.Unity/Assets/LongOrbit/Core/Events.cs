using System;
using System.Collections.Generic;

namespace LongOrbit.Core
{
    /// <summary>The four weekly events, in rotation order. Stored in saves by value: append only.</summary>
    public enum WeeklyEventKind
    {
        None = 0,
        /// <summary>Discoveries: worlds surveyed, star systems opened and anomalies analysed, in points.</summary>
        StarSurvey = 1,
        /// <summary>Alloy delivered to the station.</summary>
        IndustrialInitiative = 2,
        /// <summary>Research data from laboratories, plus the data cost of research projects and analyses that finish.</summary>
        ScientificBreakthrough = 3,
        /// <summary>Credits invested in colonies, facilities, ships, the station, megaprojects, terraforming and jumps.</summary>
        ColonyDevelopment = 4,
    }

    /// <summary>
    /// The weekly event calendar (v0.20.0): which week a moment falls in and which event that week
    /// runs. Weeks are UTC weeks starting Monday 00:00 UTC; week 0 starts on Monday 5 January 1970.
    /// The four kinds take turns, one a week, in the same order for everyone; the universe seed
    /// only decides where in the cycle a world starts. Nothing here reads a clock: the rules pass
    /// time in.
    /// </summary>
    public static class WeeklyEvents
    {
        public const long DayMs = 86_400_000L;
        public const long WeekMs = 7 * DayMs;
        /// <summary>Monday 1970-01-05 00:00 UTC, the start of week 0.</summary>
        public const long EpochMs = 4 * DayMs;
        /// <summary>The scoring rules events are set up with now. Stored in each event.</summary>
        public const int ScoringVersion = 1;
        public const int KindCount = 4;
        public const int Tiers = 3;
        private const long StreamEvents = 0x5745454B;   // "WEEK"

        /// <summary>The week a moment falls in (floor division, so it is right before 1970 too).</summary>
        public static int WeekOf(long ms)
        {
            long d = ms - EpochMs;
            long w = d >= 0 ? d / WeekMs : -((-d + WeekMs - 1) / WeekMs);
            return (int)w;
        }

        /// <summary>Monday 00:00 UTC of a week.</summary>
        public static long WeekStartMs(int week) { return checked(EpochMs + week * WeekMs); }

        /// <summary>The event a world runs in a week: the kinds in turn, from a start set by the seed.</summary>
        public static WeeklyEventKind KindOf(long seed, int week)
        {
            int phase = (int)(Rng.Hash(seed, StreamEvents, ScoringVersion, 0) % KindCount);
            long slot = ((long)week + phase) % KindCount;
            if (slot < 0) slot += KindCount;
            return (WeeklyEventKind)(1 + (int)slot);
        }

        /// <summary>Internal units per displayed unit of an event's score: points, alloy, data or credits.</summary>
        public static long Scale(WeeklyEventKind kind)
        {
            switch (kind)
            {
                case WeeklyEventKind.IndustrialInitiative: return Units.Alloy;
                case WeeklyEventKind.ScientificBreakthrough: return Units.Data;
                case WeeklyEventKind.ColonyDevelopment: return Units.Credits;
                default: return 1;
            }
        }

        /// <summary>
        /// Rounds a positive amount up to two significant figures (1,234 to 1,300; 87 stays 87), so
        /// goals and rewards read as round numbers.
        /// </summary>
        public static long RoundUpNice(long value)
        {
            if (value <= 100) return Math.Max(0, value);
            long step = 1;
            while (value / step >= 100) step = checked(step * 10);
            return checked((value + step - 1) / step * step);
        }
    }

    // The weekly event rules. An event is set up when it starts: its kind from the calendar, its
    // three goals and rewards from the player's economy at that moment (WeeklyEventState holds
    // them). Progress is a lifetime counter the rules already keep, minus its value at the start,
    // so only what happens inside the week counts. A week's end is handled like a finished job: the
    // settlement stops at the first tick on or after Monday 00:00 UTC, freezes the event, keeps its
    // unclaimed rewards for one more week, then grants them, and starts the next event. So settling
    // across a week in one piece or in many gives the same state.
    public sealed partial class Game
    {
        /// <summary>Tiers reached since the last Settle report (for its lines); not saved.</summary>
        private readonly List<string> _eventNotices = new List<string>();
        // The sound kind of each notice (display only, v0.30.0): a tier reached is a TierUp moment,
        // rewards added for an event that ended are not.
        private readonly List<CompletionKind> _eventNoticeKinds = new List<CompletionKind>();

        // ------------------------------------------------------------------ lookups

        /// <summary>The event running now, or null (before an old save has loaded, or with events off).</summary>
        public WeeklyEventState CurrentEvent()
        {
            var e = State.EventNow;
            return e != null && e.WeekPlus1 > 0 && !e.Ended ? e : null;
        }

        /// <summary>Last week's event while it still has rewards to claim, or null.</summary>
        public WeeklyEventState LastEvent()
        {
            var e = State.EventLast;
            return e != null && e.WeekPlus1 > 0 ? e : null;
        }

        /// <summary>The event of a week (current or last), or null.</summary>
        public WeeklyEventState FindEvent(int week)
        {
            var now = CurrentEvent();
            if (now != null && now.WeekPlus1 == week + 1) return now;
            var last = LastEvent();
            if (last != null && last.WeekPlus1 == week + 1) return last;
            return null;
        }

        /// <summary>The week an event belongs to.</summary>
        public static int WeekOfEvent(WeeklyEventState e) { return e.WeekPlus1 - 1; }

        /// <summary>The lifetime counter a kind of event scores, in its internal units (WeeklyEvents.Scale).</summary>
        public long EventScore(WeeklyEventKind kind)
        {
            var st = State.Stats;
            switch (kind)
            {
                case WeeklyEventKind.StarSurvey:
                    return checked(st.Surveys * Config.EventPointsSurvey + st.Jumps * Config.EventPointsSystem + st.AnomaliesAnalysed * Config.EventPointsAnomaly);
                case WeeklyEventKind.IndustrialInitiative: return st.AlloyDelivered;
                case WeeklyEventKind.ScientificBreakthrough: return checked(st.DataProduced + st.BreakthroughData);
                case WeeklyEventKind.ColonyDevelopment: return st.CreditsInvested;
                default: return 0;
            }
        }

        /// <summary>Progress of an event in internal units: frozen once it ended.</summary>
        public long EventProgress(WeeklyEventState e)
        {
            if (e == null || e.WeekPlus1 == 0) return 0;
            if (e.Ended) return e.Final;
            return Math.Max(0, EventScore(e.Kind) - e.Base);
        }

        /// <summary>The goal of tier 1, 2 or 3 in internal units.</summary>
        public static long EventGoal(WeeklyEventState e, int tier) { return tier == 1 ? e.Goal1 : tier == 2 ? e.Goal2 : e.Goal3; }

        /// <summary>Reward of a tier in whole credits, alloy and research data: {credits, alloy, data}.</summary>
        public static long[] EventReward(WeeklyEventState e, int tier)
        {
            if (tier == 1) return new[] { e.Credits1, e.Alloy1, e.Data1 };
            if (tier == 2) return new[] { e.Credits2, e.Alloy2, e.Data2 };
            return new[] { e.Credits3, e.Alloy3, e.Data3 };
        }

        public static bool EventTierReached(WeeklyEventState e, int tier) { return e != null && (e.Reached & (1 << (tier - 1))) != 0; }

        public static bool EventTierClaimed(WeeklyEventState e, int tier) { return e != null && (e.Claimed & (1 << (tier - 1))) != 0; }

        /// <summary>Reached and not yet received.</summary>
        public static bool EventTierClaimable(WeeklyEventState e, int tier) { return EventTierReached(e, tier) && !EventTierClaimed(e, tier); }

        /// <summary>Tiers waiting to be claimed, this week's and last week's.</summary>
        public int CountEventClaimable()
        {
            int n = 0;
            for (int tier = 1; tier <= WeeklyEvents.Tiers; tier++)
            {
                if (EventTierClaimable(CurrentEvent(), tier)) n++;
                if (EventTierClaimable(LastEvent(), tier)) n++;
            }
            return n;
        }

        // ------------------------------------------------------------------ claiming

        /// <summary>
        /// Receives the reward of a reached tier (1 to 3) of this week's event or last week's: its
        /// credits, alloy (at the station; what it cannot store is sold) and research data, and for
        /// the third tier a commendation. Once per tier. Unknown week: UnknownTarget; tier not
        /// reached: PrerequisiteMissing; already received: AlreadyDone. A failed claim changes nothing.
        /// </summary>
        public Err ClaimEventReward(int week, int tier, long nowMs)
        {
            Begin(nowMs);
            if (tier < 1 || tier > WeeklyEvents.Tiers) return Err.InvalidArgument;
            var e = FindEvent(week);
            if (e == null) return Err.UnknownTarget;
            if (EventTierClaimed(e, tier)) return Err.AlreadyDone;
            if (!EventTierReached(e, tier)) return Err.PrerequisiteMissing;
            GrantEventTier(e, tier);
            if (e.Ended && (e.Reached & ~e.Claimed) == 0) State.EventLast = new WeeklyEventState();
            return Done();
        }

        private void GrantEventTier(WeeklyEventState e, int tier)
        {
            var reward = EventReward(e, tier);
            if (reward[0] > 0) RewardCredits(checked(reward[0] * Units.Credits));
            if (reward[1] > 0) RewardAlloy(checked(reward[1] * Units.Alloy));
            if (reward[2] > 0) State.ResearchData = checked(State.ResearchData + reward[2] * Units.Data);
            if (tier == WeeklyEvents.Tiers) State.Stats.Commendations++;
            e.Claimed |= 1 << (tier - 1);
        }

        // ------------------------------------------------------------------ starting and ending

        /// <summary>
        /// Sets up the event of <paramref name="week"/> for a player joining at <paramref name="atMs"/>
        /// (the week's first tick, or later for a new game or an older save). Goals and rewards come
        /// from the economy now; joining late in a week shortens the goals, not the rewards.
        /// </summary>
        private void StartEvent(long atMs, int week)
        {
            if (!Config.EventsEnabled) return;
            var e = new WeeklyEventState
            {
                WeekPlus1 = week + 1,
                Kind = WeeklyEvents.KindOf(State.UniverseSeed, week),
                Version = WeeklyEvents.ScoringVersion,
                StartMs = atMs,
                EndMs = WeeklyEvents.WeekStartMs(week + 1),
            };
            e.Base = EventScore(e.Kind);

            long income, alloy, lab;
            MeasureRates(out income, out alloy, out lab);
            // Rounded up: a week's event starts on the first tick at or after Monday, up to a second late.
            long window = Math.Max(0, e.EndMs - atMs);
            int share = (int)Math.Max(Config.EventMinWindowPermille, Math.Min(1000, (window * 1000 + WeeklyEvents.WeekMs - 1) / WeeklyEvents.WeekMs));
            long[] goals = new long[WeeklyEvents.Tiers];
            long scale = WeeklyEvents.Scale(e.Kind);
            for (int i = 0; i < goals.Length; i++)
            {
                // A week's worth, shortened to the share of the week left. The floors are what a new
                // empire reaches in its first hours however late in the week it starts, so they are
                // not shortened: a brand-new game's opening event is not over in its first minutes.
                long full, floor;
                switch (e.Kind)
                {
                    case WeeklyEventKind.StarSurvey: full = Config.EventSurveyGoals[i] * scale; floor = Config.EventSurveyGoalFloor[i] * scale; break;
                    case WeeklyEventKind.IndustrialInitiative: full = checked(alloy * Config.EventGoalHours[i]); floor = Config.EventAlloyGoalFloor[i] * scale; break;
                    case WeeklyEventKind.ScientificBreakthrough: full = checked(lab * Config.EventGoalHours[i]); floor = Config.EventDataGoalFloor[i] * scale; break;
                    default: full = checked(income * Config.EventInvestGoalHours[i]); floor = Config.EventInvestGoalFloor[i] * scale; break;
                }
                long shortened = full / 1000 * share + full % 1000 * share / 1000;
                long whole = (Math.Max(floor, shortened) + scale - 1) / scale;
                goals[i] = WeeklyEvents.RoundUpNice(Math.Max(1, whole));
                if (i > 0 && goals[i] <= goals[i - 1]) goals[i] = goals[i - 1] + 1;
            }
            e.Goal1 = goals[0] * scale; e.Goal2 = goals[1] * scale; e.Goal3 = goals[2] * scale;

            // Rewards: a few hours of the economy's own output, with floors for a new empire.
            long incomeWhole = income / Units.Credits, alloyWhole = alloy / Units.Alloy, labWhole = lab / Units.Data;
            e.Credits1 = Nice(Math.Max(Config.EventRewardCreditsFloor[0], incomeWhole * Config.EventRewardIncomeHours[0]));
            e.Credits2 = Nice(Math.Max(Config.EventRewardCreditsFloor[1], incomeWhole * Config.EventRewardIncomeHours[1]));
            e.Credits3 = Nice(Math.Max(Config.EventRewardCreditsFloor[2], incomeWhole * Config.EventRewardIncomeHours[2]));
            e.Alloy2 = Nice(Math.Max(Config.EventRewardAlloyFloor, alloyWhole * Config.EventRewardAlloyHours));
            e.Data3 = Nice(Math.Max(Config.EventRewardDataFloor, labWhole * Config.EventRewardDataHours));
            State.EventNow = e;
        }

        private static long Nice(long whole) { return WeeklyEvents.RoundUpNice(Math.Max(0, whole)); }

        /// <summary>True when the event running now has reached its end at <paramref name="timeMs"/>.</summary>
        private bool EventDue(long timeMs)
        {
            var e = State.EventNow;
            return e != null && e.WeekPlus1 > 0 && !e.Ended && e.EndMs <= timeMs;
        }

        /// <summary>The end of the event running now, or long.MaxValue (for Game.NextJobEndMs).</summary>
        private long NextEventEndMs()
        {
            var e = State.EventNow;
            return e != null && e.WeekPlus1 > 0 && !e.Ended ? e.EndMs : long.MaxValue;
        }

        /// <summary>
        /// A week has ended by <paramref name="timeMs"/> (a tick of the settlement; the state is
        /// current). Last week's unclaimed rewards are granted (their week of grace is over), this
        /// week's event is frozen and kept while it has rewards to claim, and the event of the week
        /// <paramref name="timeMs"/> falls in starts. After a long absence that is the current week:
        /// nothing is replayed for the weeks between.
        /// </summary>
        private void EndEvents(long timeMs)
        {
            if (!EventDue(timeMs)) return;
            var last = LastEvent();
            if (last != null)
            {
                bool granted = false;
                for (int tier = 1; tier <= WeeklyEvents.Tiers; tier++)
                {
                    if (!EventTierClaimable(last, tier)) continue;
                    GrantEventTier(last, tier);
                    granted = true;
                }
                if (granted)
                {
                    _eventNotices.Add(Strings.F("job.event_granted", Strings.EventName(last.Kind)));
                    _eventNoticeKinds.Add(CompletionKind.Other);
                }
            }
            State.EventLast = new WeeklyEventState();

            var now = State.EventNow;
            now.Final = Math.Max(0, EventScore(now.Kind) - now.Base);
            MarkReached(now, now.Final);
            now.Ended = true;
            if ((now.Reached & ~now.Claimed) != 0) State.EventLast = now;
            State.EventNow = new WeeklyEventState();
            StartEvent(timeMs, WeeklyEvents.WeekOf(timeMs));
        }

        /// <summary>Marks the tiers a progress reaches and counts them. Returns true if any was new.</summary>
        private bool MarkReached(WeeklyEventState e, long progress)
        {
            bool any = false;
            for (int tier = 1; tier <= WeeklyEvents.Tiers; tier++)
            {
                int bit = 1 << (tier - 1);
                if ((e.Reached & bit) != 0 || progress < EventGoal(e, tier)) continue;
                e.Reached |= bit;
                State.Stats.EventTiers++;
                if (tier == 1) State.Stats.EventsEntered++;
                _eventNotices.Add(Strings.F("job.event_tier", Strings.EventName(e.Kind), tier));
                _eventNoticeKinds.Add(CompletionKind.Tier);
                any = true;
            }
            return any;
        }

        /// <summary>Marks the tiers the running event has reached (end of a settlement and of every command).</summary>
        private void UpdateEventTiers()
        {
            var e = CurrentEvent();
            if (e != null) MarkReached(e, EventProgress(e));
        }

        /// <summary>Adds a line for every tier reached since the last report, unless a command is settling first.</summary>
        private void ReportEvents(SettleReport report)
        {
            UpdateEventTiers();
            if (_quietSettle) return;
            for (int i = 0; i < _eventNotices.Count; i++)
                report.Add(_eventNotices[i], i < _eventNoticeKinds.Count ? _eventNoticeKinds[i] : CompletionKind.Tier);
            _eventNotices.Clear();
            _eventNoticeKinds.Clear();
        }

        /// <summary>
        /// The economy's output per hour at full speed from the current state and plan, measured by
        /// running the economy for EventMeasureHours on a copy, with every delivery to the station
        /// sold, so a full station or a reserve being filled does not hide what the colonies can do
        /// (and the accrual budget does not apply): credits from sales and gas, alloy delivered to
        /// the station, and laboratory data. Changes nothing. Always at the base prices (v0.30.0): an
        /// Overdrive or a Trade Window running now never leaks into rewards, catches or weekly goals.
        /// </summary>
        private void MeasureRates(out long income, out long alloy, out long lab)
        {
            long[] v = ToVector();
            if (_rateKey != null && ReferenceEquals(_ratePlan, Plan) && SameVector(_rateKey, v))
            {
                income = _rates[0]; alloy = _rates[1]; lab = _rates[2];
                return;
            }
            long[] start = (long[])v.Clone();
            long hours = Math.Max(1, Config.EventMeasureHours);
            Economy.Simulate(v, MeasurePlan(Plan.ReliefRate), hours * 3600_000L / Units.TickMs);

            checked
            {
                income = Math.Max(0, (v[EconomyPlan.VStatCreditsIncome] - start[EconomyPlan.VStatCreditsIncome]) / hours);
                alloy = Math.Max(0, (v[EconomyPlan.VStatAlloyDelivered] - start[EconomyPlan.VStatAlloyDelivered]) / hours);
                lab = Math.Max(0, (v[EconomyPlan.VStatDataProduced] - start[EconomyPlan.VStatDataProduced]) / hours);
            }
            _rateKey = start;
            _ratePlan = Plan;
            _rates = new[] { income, alloy, lab };
        }

        // The last measurement and what it was measured from. A pure function of both, so reusing it
        // when neither changed (weeks of absence with the accrual budget spent) changes nothing.
        private long[] _rateKey, _rates;
        private EconomyPlan _ratePlan;

        /// <summary>
        /// A copy of the plan for a measurement: ticks write what they did into it, every delivery to
        /// the station sells at the base price, gas at its base harvest, and relief grants at
        /// <paramref name="reliefRate"/> (0: none).
        /// </summary>
        private EconomyPlan MeasurePlan(long reliefRate)
        {
            var plan = new EconomyPlan
            {
                Colonies = new ColonyPlan[Plan.Colonies.Length],
                Routes = new RoutePlan[Plan.Routes.Length],
                StationOreCap = Plan.StationOreCap, StationAlloyCap = Plan.StationAlloyCap,
                RefineRatio = Plan.RefineRatio, ReliefRate = reliefRate, ReliefFloor = Plan.ReliefFloor,
                VectorSize = Plan.VectorSize,
            };
            for (int i = 0; i < plan.Colonies.Length; i++)
            {
                plan.Colonies[i] = Plan.Colonies[i].Copy();
                plan.Colonies[i].HarvestRate = plan.Colonies[i].HarvestBase;
            }
            for (int i = 0; i < plan.Routes.Length; i++)
            {
                var r = Plan.Routes[i].Copy();
                if (r.DeliveredStatIdx >= 0)
                {
                    r.Sold = true;
                    r.Reserve = 0;
                    r.Price = MarketPrice(r.Resource);
                    r.BasePrice = r.Price;
                }
                plan.Routes[i] = r;
            }
            return plan;
        }

        /// <summary>
        /// The reward basis (v0.31.0): MeasureRates' side run with relief off (a relief grant is never
        /// income for a reward), per hour: credits from sales and gas, alloy delivered to the station,
        /// ore extracted and laboratory data, internal units. Changes nothing; a pure function of the
        /// plan's rates and the stocks the run starts from. With relief off the run never reads the
        /// credits balance, and the data balance and the lifetime counters only accumulate, so the
        /// cache key leaves them out and compares the plan by its rates, not by the object: claiming
        /// several rewards in a row (each a command that rebuilds the plan) reuses one measurement.
        /// </summary>
        internal void MeasureRewardBasis(out long income, out long alloy, out long ore, out long lab)
        {
            long[] v = ToVector();
            long[] key = BasisKey(v);
            if (_basisKey != null && SameMeasurePlan(_basisPlan, Plan) && SameVector(_basisKey, key))
            {
                income = _basis[0]; alloy = _basis[1]; ore = _basis[2]; lab = _basis[3];
                return;
            }
            long[] start = (long[])v.Clone();
            long hours = Math.Max(1, Config.EventMeasureHours);
            Economy.Simulate(v, MeasurePlan(0), hours * 3600_000L / Units.TickMs);
            checked
            {
                income = Math.Max(0, (v[EconomyPlan.VStatCreditsIncome] - start[EconomyPlan.VStatCreditsIncome]) / hours);
                alloy = Math.Max(0, (v[EconomyPlan.VStatAlloyDelivered] - start[EconomyPlan.VStatAlloyDelivered]) / hours);
                ore = Math.Max(0, (v[EconomyPlan.VStatOreExtracted] - start[EconomyPlan.VStatOreExtracted]) / hours);
                lab = Math.Max(0, (v[EconomyPlan.VStatDataProduced] - start[EconomyPlan.VStatDataProduced]) / hours);
            }
            _basisKey = key;
            _basisPlan = Plan;
            _basis = new[] { income, alloy, ore, lab };
            RewardBasisMeasurements++;
        }

        /// <summary>
        /// What the reward basis depends on besides the plan's rates: the station's and colonies'
        /// stocks and the market prices the measurement sells at (the balances and counters zeroed).
        /// </summary>
        private long[] BasisKey(long[] v)
        {
            var key = new long[v.Length + 2];
            Array.Copy(v, key, v.Length);
            for (int i = 0; i < EconomyPlan.VColonyBase && i < key.Length; i++)
                if (i != EconomyPlan.VStationOre && i != EconomyPlan.VStationAlloy) key[i] = 0;
            key[v.Length] = MarketPrice(Res.Ore);
            key[v.Length + 1] = MarketPrice(Res.Alloy);
            return key;
        }

        /// <summary>True when two plans run the economy the same way (every rate, cap, price and index a tick reads).</summary>
        private static bool SameMeasurePlan(EconomyPlan a, EconomyPlan b)
        {
            if (ReferenceEquals(a, b)) return true;
            if (a == null || b == null) return false;
            if (a.StationOreCap != b.StationOreCap || a.StationAlloyCap != b.StationAlloyCap || a.RefineRatio != b.RefineRatio
                || a.ReliefFloor != b.ReliefFloor || a.VectorSize != b.VectorSize
                || a.Colonies.Length != b.Colonies.Length || a.Routes.Length != b.Routes.Length) return false;
            for (int i = 0; i < a.Colonies.Length; i++)
            {
                var x = a.Colonies[i];
                var y = b.Colonies[i];
                if (x.ColonyId != y.ColonyId || x.OreIdx != y.OreIdx || x.AlloyIdx != y.AlloyIdx || x.ExtractRate != y.ExtractRate
                    || x.RefineOreRate != y.RefineOreRate || x.RefineOutRate != y.RefineOutRate || x.LabRate != y.LabRate
                    || x.HarvestBase != y.HarvestBase || x.OreCap != y.OreCap || x.AlloyCap != y.AlloyCap) return false;
            }
            for (int i = 0; i < a.Routes.Length; i++)
            {
                var x = a.Routes[i];
                var y = b.Routes[i];
                if (x.Resource != y.Resource || x.SrcIdx != y.SrcIdx || x.DstIdx != y.DstIdx || x.Sold != y.Sold || x.Reserve != y.Reserve
                    || x.BasePrice != y.BasePrice || x.Rate != y.Rate || x.DstCap != y.DstCap || x.DeliveredStatIdx != y.DeliveredStatIdx) return false;
            }
            return true;
        }

        private long[] _basisKey, _basis;
        private EconomyPlan _basisPlan;

        /// <summary>How many reward-basis side runs this Game has made (tests: one per command however many rewards it fixes).</summary>
        internal int RewardBasisMeasurements;

        /// <summary>
        /// The reward basis for display only (whole credits per hour): measured once per plan, so a
        /// card that shows "what a command now would fix" every frame does not run the economy every
        /// frame. Never used for a rule: FreezeMilestoneTerms and ComputeTerms use MeasureRewardBasis.
        /// </summary>
        private long RewardBasisForDisplay()
        {
            if (_displayBasisPlan != null && ReferenceEquals(_displayBasisPlan, Plan)) return _displayBasis;
            _displayBasis = RewardBasisPerHour();
            _displayBasisPlan = Plan;
            return _displayBasis;
        }

        private long _displayBasis;
        private EconomyPlan _displayBasisPlan;

        private static bool SameVector(long[] a, long[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        /// <summary>Counts credits paid for something that grows the empire (Colony Development scores it).</summary>
        private void NoteInvested(long credits)
        {
            if (credits > 0) State.Stats.CreditsInvested = SatAdd(State.Stats.CreditsInvested, checked(credits * Units.Credits));   // v0.31.0: saturates
        }

        /// <summary>
        /// On load: an older save has no event yet and joins the event of the week it was last
        /// settled in, from that moment; the settlement then carries it to today like any week.
        /// Nothing happens for a save that already has one, so loading twice gives the same state.
        /// </summary>
        private void LoadEvents()
        {
            if (State.EventNow == null) State.EventNow = new WeeklyEventState();
            if (State.EventLast == null) State.EventLast = new WeeklyEventState();
            if (State.EventNow.WeekPlus1 == 0) StartEvent(State.LastSettledMs, WeeklyEvents.WeekOf(State.LastSettledMs));
        }
    }
}
