using System;
using System.Collections.Generic;

namespace LongOrbit.Core
{
    /// <summary>Stored in saves by value: append only.</summary>
    public enum TransientKind { None = 0, IceComet = 1, PulsarEcho = 2, TradeConvoy = 3, Derelict = 4, GoldenDerelict = 5 }

    /// <summary>A Transient as the HUD and the view see it. Live false: nothing to catch.</summary>
    public struct TransientInfo
    {
        /// <summary>A slot is up, or a cache can be caught (FromCache).</summary>
        public bool Live;
        /// <summary>The catch would take the oldest Drift Cache.</summary>
        public bool FromCache;
        public long Slot;
        public TransientKind Kind;
        /// <summary>0 for a cache.</summary>
        public long AppearMs, LeaveMs;
        /// <summary>The first-ever catch: a sure comet.</summary>
        public bool Tutorial;
        /// <summary>The catch would pay the welcome multiplier (judged at LastSettledMs).</summary>
        public bool Welcome;
    }

    /// <summary>What a catch or a cache pays, in internal units.</summary>
    public struct CatchReward { public long Credits, Data, Alloy; public int TradeSeconds; public int Tier; }

    /// <summary>A catch that paid out (Game.TakeCatchReports). Text is in Line only.</summary>
    public sealed class CatchReport
    {
        public TransientKind Kind; public int Tier; public int ShipId; public bool Welcome; public bool FromCache;
        public long Credits, Data, Alloy; public int TradeSeconds; public long AtMs;
        public string Line;
    }

    /// <summary>
    /// Transients (v0.30.0): short-lived things passing the home system that a hauler can be sent to
    /// catch, on a pure schedule from the unlock (two haulers), with Drift Caches banking the ones
    /// missed. See docs/BALANCE.md and the v0.30.0 design, sections 2.5-2.7.
    ///
    /// The schedule is a pure function of the universe seed, TransientsFromMs and the slot index:
    /// slot k appears TransientFirstDelaySeconds after the unlock plus k slots (with a seeded jitter
    /// for k >= 1) and stays TransientStaySeconds. Nothing about it is stored but what the player
    /// changed: the last slot caught, the slots already decided (caught, banked or lost) and the
    /// banked caches. A slot's kind and size are seeded rolls; only the counters that change at a
    /// catch (a command) can override them (the tutorial comet, the Golden Derelict), so the kind the
    /// chip shows is the kind the catch pays. Missed slots are banked at the end of every settlement,
    /// and the payout of a catch is a job in the settlement loop, so live and offline play agree and
    /// settling once or in pieces gives the same state. Every amount is measured from the base
    /// economy (MeasureRates), never from a running Overdrive.
    /// </summary>
    public sealed partial class Game
    {
        /// <summary>The Rng stream of the Transient schedule ("TRNS").</summary>
        public const long TransientStream = 0x54524E53;

        /// <summary>Catch reports waiting for the client (TakeCatchReports); not saved, at most this many.</summary>
        private const int CatchNoticeMax = 16;
        private readonly List<CatchReport> _catchNotices = new List<CatchReport>();

        /// <summary>True once Transients have unlocked (two haulers) and the rules allow them.</summary>
        public bool TransientsUnlocked { get { return Config.TransientsEnabled && State.TransientsFromMs > 0; } }

        /// <summary>How long a live Transient stays catchable, in seconds (with milestone 42, Comet Chaser, StayBonusSeconds longer).</summary>
        public int TransientStaySeconds()
        {
            return Config.TransientStaySeconds + (IsMilestoneUnlocked(MilestoneCometChaser) ? Config.StayBonusSeconds : 0);
        }

        private long SlotMs { get { return Config.TransientSlotSeconds * 1000L; } }

        /// <summary>When slot 0 appears: TransientFirstDelaySeconds after the unlock.</summary>
        private long TransientBase0 { get { return State.TransientsFromMs + Config.TransientFirstDelaySeconds * 1000L; } }

        /// <summary>When slot <paramref name="slot"/> appears (epoch ms, tick grid); 0 while locked.</summary>
        public long TransientAppearMs(long slot)
        {
            if (!TransientsUnlocked || slot < 0) return 0;
            long start = checked(TransientBase0 + slot * SlotMs);
            if (slot == 0 || Config.TransientJitterSeconds <= 0) return start;
            ulong jitter = Rng.Hash(State.UniverseSeed, TransientStream, slot, 0) % (ulong)(Config.TransientJitterSeconds + 1);
            return start + (long)jitter * 1000L;
        }

        /// <summary>When slot <paramref name="slot"/> leaves (epoch ms, tick grid); 0 while locked.</summary>
        public long TransientLeaveMs(long slot)
        {
            if (!TransientsUnlocked || slot < 0) return 0;
            return TransientAppearMs(slot) + TransientStaySeconds() * 1000L;
        }

        /// <summary>
        /// The kind slot <paramref name="slot"/> brings with the current counters: an Ice comet until
        /// the first catch, the Golden Derelict when it is due, otherwise the seeded roll. None while locked.
        /// </summary>
        public TransientKind TransientKindOf(long slot)
        {
            if (!TransientsUnlocked || slot < 0) return TransientKind.None;
            if (State.Stats.TransientsCaught == 0) return TransientKind.IceComet;
            if (State.CatchesToGolden == 1) return TransientKind.GoldenDerelict;
            return RolledKind(slot);
        }

        /// <summary>The size tier (1-3) of slot <paramref name="slot"/>; the tutorial comet's fixed tier; 0 for a golden one or while locked.</summary>
        public int TransientTierOf(long slot)
        {
            var kind = TransientKindOf(slot);
            if (kind == TransientKind.None || kind == TransientKind.GoldenDerelict) return 0;
            if (State.Stats.TransientsCaught == 0) return Math.Max(1, Math.Min(3, Config.TutorialCometTier));
            return RolledTier(slot);
        }

        /// <summary>The seeded kind roll of a slot: the cumulative kind table.</summary>
        private TransientKind RolledKind(long slot)
        {
            int r = (int)(Rng.Hash(State.UniverseSeed, TransientStream, slot, 1) % 1000);
            int[] table = Config.TransientTablePermille;
            int sum = 0;
            for (int i = 0; table != null && i < table.Length && i < 4; i++)
            {
                sum += table[i];
                if (r < sum) return (TransientKind)(i + 1);
            }
            return TransientKind.IceComet;
        }

        /// <summary>The seeded size roll of a slot (1 ordinary, 2 Rich find, 3 Motherlode): the cumulative tier table.</summary>
        private int RolledTier(long slot)
        {
            int r = (int)(Rng.Hash(State.UniverseSeed, TransientStream, slot, 3) % 1000);
            int[] table = Config.TransientTierPermille;
            int sum = 0;
            for (int i = 0; table != null && i < table.Length && i < 3; i++)
            {
                sum += table[i];
                if (r < sum) return i + 1;
            }
            return 1;
        }

        /// <summary>The slot live at <paramref name="t"/>, or -1: appeared, not yet left, not decided and not caught.</summary>
        private long LiveSlot(long t)
        {
            if (!TransientsUnlocked || SlotMs <= 0) return -1;
            long base0 = TransientBase0;
            if (t < base0) return -1;
            long k = (t - base0) / SlotMs;
            if (k < State.TransientsDecided || State.TransientCaughtPlus1 == k + 1) return -1;
            return TransientAppearMs(k) <= t && t < TransientLeaveMs(k) ? k : -1;
        }

        /// <summary>A catch at <paramref name="t"/> pays the welcome multiplier: never caught, or none for WelcomeGapSeconds.</summary>
        private bool WelcomeAt(long t)
        {
            return State.LastCatchMs == 0 || t - State.LastCatchMs >= Config.WelcomeGapSeconds * 1000L;
        }

        /// <summary>At State.LastSettledMs: a live slot, else a catchable cache, else Live false.</summary>
        public TransientInfo CurrentTransient()
        {
            long t = State.LastSettledMs;
            long k = LiveSlot(t);
            if (k >= 0)
            {
                return new TransientInfo
                {
                    Live = true, Slot = k, Kind = TransientKindOf(k),
                    AppearMs = TransientAppearMs(k), LeaveMs = TransientLeaveMs(k),
                    Tutorial = State.Stats.TransientsCaught == 0, Welcome = WelcomeAt(t),
                };
            }
            if (CacheCatchAvailable())
            {
                var c = State.DriftCaches[0];
                return new TransientInfo { Live = true, FromCache = true, Slot = c.Slot, Kind = c.Kind, Welcome = true };
            }
            return default(TransientInfo);
        }

        /// <summary>
        /// The next slot appearing after LastSettledMs (not decided, not caught), with its kind by the
        /// current counters and the welcome judged at its appearance; Live false while locked.
        /// </summary>
        public TransientInfo NextTransient()
        {
            if (!TransientsUnlocked || SlotMs <= 0) return default(TransientInfo);
            long t = State.LastSettledMs;
            long base0 = TransientBase0;
            long k = t < base0 ? 0 : (t - base0) / SlotMs;
            if (TransientAppearMs(k) <= t) k++;
            if (k < State.TransientsDecided) k = State.TransientsDecided;
            long appear = TransientAppearMs(k);
            return new TransientInfo
            {
                Live = true, Slot = k, Kind = TransientKindOf(k), AppearMs = appear, LeaveMs = TransientLeaveMs(k),
                Tutorial = State.Stats.TransientsCaught == 0, Welcome = WelcomeAt(appear),
            };
        }

        /// <summary>
        /// True when the chip would offer the oldest Drift Cache: no slot is live, no catch is in
        /// flight, a cache is banked, and the welcome gap has passed (never caught, or none for
        /// WelcomeGapSeconds). Judged at LastSettledMs.
        /// </summary>
        public bool CacheCatchAvailable()
        {
            long t = State.LastSettledMs;
            return TransientsUnlocked && !CatchInFlight && DriftCacheCount > 0 && LiveSlot(t) < 0 && WelcomeAt(t);
        }

        /// <summary>Catches until the next Golden Derelict; 1 means the next live Transient is golden. 0 while locked.</summary>
        public int CatchesToGolden { get { return State.CatchesToGolden; } }

        /// <summary>The chance of a random kind in permille (the config table); golden 0: it is scheduled, not rolled.</summary>
        public int TransientOddsPermille(TransientKind kind)
        {
            int i = (int)kind - 1;
            int[] table = Config.TransientTablePermille;
            return kind != TransientKind.GoldenDerelict && table != null && i >= 0 && i < table.Length ? table[i] : 0;
        }

        /// <summary>The chance of size tier 1-3 in permille (the config table); 0 for any other tier.</summary>
        public int TransientTierOddsPermille(int tier)
        {
            int[] table = Config.TransientTierPermille;
            return table != null && tier >= 1 && tier <= table.Length ? table[tier - 1] : 0;
        }

        /// <summary>
        /// The smallest and (in <paramref name="max"/>) the largest a catch of this kind would pay now
        /// (one MeasureRates call): tier 1 and tier 3, or a fixed amount for a tier above 0 and for the
        /// Golden Derelict. Nothing while locked. Call it once per appearance, never per frame.
        /// </summary>
        public CatchReward PreviewRange(TransientKind kind, int tier, bool welcome, out CatchReward max)
        {
            max = default(CatchReward);
            if (!TransientsUnlocked || kind == TransientKind.None) return default(CatchReward);
            long income, alloy, lab;
            MeasureRates(out income, out alloy, out lab);
            bool mastery = IsMilestoneUnlocked(MilestoneSalvager);
            if (tier > 0 || kind == TransientKind.GoldenDerelict)
            {
                max = CatchRewardFor(Config, income, alloy, lab, kind, tier, welcome, mastery, 1000);
                return max;
            }
            max = CatchRewardFor(Config, income, alloy, lab, kind, 3, welcome, mastery, 1000);
            return CatchRewardFor(Config, income, alloy, lab, kind, 1, welcome, mastery, 1000);
        }

        /// <summary>
        /// Sends a hauler to the live Transient, or, with none live, to the oldest Drift Cache once
        /// CacheCatchAvailable (a command). The reward is fixed now (welcome judged now) and paid when
        /// the hauler docks, CatchFlightSeconds later. Locked or no hauler: NotAllowed; a catch in
        /// flight: Busy; nothing to catch: NothingToDo. A refused catch changes nothing.
        /// </summary>
        public Err CatchTransient(long nowMs)
        {
            Begin(nowMs);
            if (!TransientsUnlocked) return Err.NotAllowed;
            long t = State.LastSettledMs;
            if (CatchInFlight) return Err.Busy;
            if (CountHaulers() == 0) return Err.NotAllowed;

            long slot = LiveSlot(t);
            bool fromCache = false;
            TransientKind kind;
            int tier;
            if (slot >= 0)
            {
                kind = TransientKindOf(slot);
                tier = TransientTierOf(slot);
            }
            else if (CacheCatchAvailable())
            {
                var cache = State.DriftCaches[0];
                slot = cache.Slot;
                kind = cache.Kind;
                tier = cache.Tier;
                fromCache = true;
            }
            else return Err.NothingToDo;

            bool welcome = WelcomeAt(t);
            var reward = RewardFor(kind, tier, welcome, 1000);
            State.Catch = new TransientCatchState
            {
                Slot = slot, Kind = kind, Tier = reward.Tier, ShipId = CatchShipId(),
                Credits = reward.Credits, Data = reward.Data, Alloy = reward.Alloy, TradeSeconds = reward.TradeSeconds,
                Welcome = welcome, FromCache = fromCache,
                ReturnMs = checked(t + Math.Max(1, Config.CatchFlightSeconds) * 1000L),
            };
            if (fromCache) State.DriftCaches.RemoveAt(0);
            else State.TransientCaughtPlus1 = slot + 1;

            State.LastCatchMs = t;
            var st = State.Stats;
            st.TransientsCaught++;
            switch (kind)
            {
                case TransientKind.IceComet: st.CometsCaught++; break;
                case TransientKind.PulsarEcho: st.PulsarsCaught++; break;
                case TransientKind.TradeConvoy: st.ConvoysCaught++; break;
                case TransientKind.Derelict: st.DerelictsCaught++; break;
            }
            if (fromCache) st.CachesCaught++;
            // The golden countdown: a golden starts the next one; every other catch counts down while
            // above 1. At 1 the next live Transient is golden, and a cache caught meanwhile leaves it there.
            if (kind == TransientKind.GoldenDerelict) State.CatchesToGolden = Math.Max(2, Config.GoldenEveryCatches);
            else if (State.CatchesToGolden > 1) State.CatchesToGolden--;
            return Done();   // the catch milestones (41-44) unlock here
        }

        /// <summary>The hauler that flies a catch: the lowest-id hauler with a route, else the lowest-id hauler.</summary>
        private int CatchShipId()
        {
            int routed = int.MaxValue, any = int.MaxValue;
            foreach (var s in State.Ships)
            {
                if (s.Role != ShipRole.Hauler) continue;
                if (s.Id < any) any = s.Id;
                if (s.Id < routed && FindRouteByShip(s.Id) != null) routed = s.Id;
            }
            return routed != int.MaxValue ? routed : any != int.MaxValue ? any : -1;
        }

        /// <summary>A catch is on its way home.</summary>
        public bool CatchInFlight { get { return State.Catch != null && State.Catch.ReturnMs > 0; } }

        /// <summary>Drift Caches banked.</summary>
        public int DriftCacheCount { get { return State.DriftCaches != null ? State.DriftCaches.Count : 0; } }

        /// <summary>What OpenDriftCaches would pay now (one MeasureRates call): the sum of every cache; Tier is the largest.</summary>
        public CatchReward PreviewCaches()
        {
            if (DriftCacheCount == 0) return default(CatchReward);
            return SumCaches(null);
        }

        /// <summary>
        /// Opens every banked Drift Cache at once (a command): each pays DriftCachePermille of its
        /// slot's reward, measured now (no welcome), credits, data, alloy or Trade Window seconds.
        /// Nothing banked: NothingToDo.
        /// </summary>
        public Err OpenDriftCaches(long nowMs)
        {
            Begin(nowMs);
            if (DriftCacheCount == 0) return Err.NothingToDo;
            long t = State.LastSettledMs;
            // Every amount from one measurement, before any of them is paid (paying moves the balances
            // the measurement is keyed on).
            var rewards = new List<CatchReward>();
            SumCaches(rewards);
            foreach (var r in rewards)
            {
                if (r.Credits > 0)
                {
                    RewardCredits(r.Credits);
                    State.Stats.CreditsCaught = checked(State.Stats.CreditsCaught + r.Credits);
                }
                if (r.Data > 0) State.ResearchData = checked(State.ResearchData + r.Data);
                if (r.Alloy > 0) RewardAlloy(r.Alloy);
                if (r.TradeSeconds > 0) AddTradeWindow(t, r.TradeSeconds);
            }
            State.Stats.DriftCachesOpened += rewards.Count;
            State.DriftCaches.Clear();
            return Done();   // rebuilds the plan: a convoy cache's Trade Window applies at once
        }

        /// <summary>Every cache's reward at DriftCachePermille from one measurement, summed; each one added to <paramref name="each"/> when given.</summary>
        private CatchReward SumCaches(List<CatchReward> each)
        {
            long income, alloy, lab;
            MeasureRates(out income, out alloy, out lab);
            bool mastery = IsMilestoneUnlocked(MilestoneSalvager);
            var sum = new CatchReward();
            foreach (var c in State.DriftCaches)
            {
                var r = CatchRewardFor(Config, income, alloy, lab, c.Kind, c.Tier, false, mastery, Config.DriftCachePermille);
                if (each != null) each.Add(r);
                sum.Credits = SatSum(sum.Credits, r.Credits);
                sum.Data = SatSum(sum.Data, r.Data);
                sum.Alloy = SatSum(sum.Alloy, r.Alloy);
                sum.TradeSeconds = (int)Math.Min(int.MaxValue, (long)sum.TradeSeconds + r.TradeSeconds);
                sum.Tier = Math.Max(sum.Tier, r.Tier);
            }
            return sum;
        }

        /// <summary>The catches that paid out since the last call (returns and clears the buffer).</summary>
        public List<CatchReport> TakeCatchReports()
        {
            var list = new List<CatchReport>(_catchNotices);
            _catchNotices.Clear();
            return list;
        }

        /// <summary>True when a catch paid out since the last TakeCatchReports.</summary>
        public bool HasCatchReports { get { return _catchNotices.Count > 0; } }

        // ------------------------------------------------------------------ rewards

        /// <summary>What a catch of this kind and tier pays now (one MeasureRates call), with the welcome and milestone 43 as they stand.</summary>
        private CatchReward RewardFor(TransientKind kind, int tier, bool welcome, int permille)
        {
            long income, alloy, lab;
            MeasureRates(out income, out alloy, out lab);
            return CatchRewardFor(Config, income, alloy, lab, kind, tier, welcome, IsMilestoneUnlocked(MilestoneSalvager), permille);
        }

        /// <summary>
        /// The reward rule (design 2.6), pure: from the base economy's output per hour (internal
        /// units, as MeasureRates gives them), the kind and tier, the welcome, milestone 43 (mastery)
        /// and a permille (DriftCachePermille for a cache opened together, 1000 otherwise). In order:
        /// the raw amount (seconds of output x the tier multiplier), x the welcome, x mastery, x the
        /// permille, rounded up to whole units, at least the floor (x the tier multiplier, x the
        /// permille), then made a nice number (WeeklyEvents.RoundUpNice). Trade Window seconds take
        /// only the permille, rounded up. Saturates instead of overflowing.
        /// </summary>
        public static CatchReward CatchRewardFor(GameConfig config, long incomePerHour, long alloyPerHour, long labPerHour,
                                                 TransientKind kind, int tier, bool welcome, bool mastery, int permille)
        {
            var r = new CatchReward();
            if (config == null) return r;
            permille = Math.Max(0, permille);
            int t = kind == TransientKind.GoldenDerelict ? 0 : Math.Max(1, Math.Min(3, tier));
            long m = t == 0 || config.TransientTierMultiplier == null || config.TransientTierMultiplier.Length < t
                ? 1 : Math.Max(1, config.TransientTierMultiplier[t - 1]);
            r.Tier = t;
            switch (kind)
            {
                case TransientKind.IceComet:
                    r.Credits = Amount(config, incomePerHour, SatMul(config.CometIncomeSeconds, m), config.CometFloorCredits, m, Units.Credits, welcome, mastery, permille);
                    break;
                case TransientKind.PulsarEcho:
                    r.Data = Amount(config, labPerHour, SatMul(config.PulsarLabSeconds, m), config.PulsarFloorData, m, Units.Data, welcome, mastery, permille);
                    break;
                case TransientKind.Derelict:
                    r.Alloy = Amount(config, alloyPerHour, SatMul(config.DerelictAlloySeconds, m), config.DerelictFloorAlloy, m, Units.Alloy, welcome, mastery, permille);
                    break;
                case TransientKind.GoldenDerelict:
                    r.Credits = Amount(config, incomePerHour, config.GoldenIncomeSeconds, config.GoldenFloorCredits, 1, Units.Credits, welcome, mastery, permille);
                    break;
                case TransientKind.TradeConvoy:
                {
                    int[] secs = config.TradeWindowTierSeconds;
                    long s = secs != null && secs.Length >= t ? Math.Max(0, secs[t - 1]) : 0;
                    r.TradeSeconds = (int)Math.Min(int.MaxValue, (SatMul(s, permille) + 999) / 1000);
                    break;
                }
            }
            return r;
        }

        private static long Amount(GameConfig config, long perHour, long seconds, long floorWhole, long tierMultiplier, long scale,
                                   bool welcome, bool mastery, int permille)
        {
            long raw = SatMul(Math.Max(0, perHour) / 3600, Math.Max(0, seconds));   // divide first: no overflow
            if (welcome) raw = SatPermille(raw, config.WelcomeCatchPermille);
            if (mastery) raw = SatPermille(raw, config.CatchMasteryPermille);
            raw = SatPermille(raw, permille);
            long whole = raw / scale + (raw % scale != 0 ? 1 : 0);
            long floor = SatMul(Math.Max(0, floorWhole), tierMultiplier);
            floor = (SatMul(floor, permille) + 999) / 1000;
            whole = Math.Max(whole, floor);
            if (whole <= 0) return 0;
            // RoundUpNice adds at most one step (under 1% above 100), so a value this far below the
            // limit cannot overflow there or when scaled back.
            long limit = long.MaxValue / 2 / scale;
            if (whole > limit) whole = limit;
            return SatMul(WeeklyEvents.RoundUpNice(whole), scale);
        }

        private static long SatMul(long a, long b)
        {
            if (a <= 0 || b <= 0) return 0;
            return a > long.MaxValue / b ? long.MaxValue : a * b;
        }

        /// <summary>a x p / 1000 for a, p >= 0, split so nothing overflows, saturating.</summary>
        private static long SatPermille(long a, long permille)
        {
            if (a <= 0 || permille <= 0) return 0;
            long whole = a / 1000, rest = a % 1000;
            long high = SatMul(whole, permille), low = rest * permille / 1000;
            return high > long.MaxValue - low ? long.MaxValue : high + low;
        }

        /// <summary>a + b for a sum of catch rewards, saturating at long.MaxValue (Game.SatAdd is the lifetime statistics' clamp).</summary>
        private static long SatSum(long a, long b) { return b > 0 && a > long.MaxValue - b ? long.MaxValue : a + b; }

        // ------------------------------------------------------------------ settlement hooks (Game.cs)

        /// <summary>A catch's hauler docks at or before <paramref name="timeMs"/> (its payout is due).</summary>
        private bool CatchDue(long timeMs) { return State.Catch != null && State.Catch.ReturnMs > 0 && State.Catch.ReturnMs <= timeMs; }

        /// <summary>
        /// Pays the catch in flight at tick <paramref name="timeMs"/> (the state's balances must be
        /// current): credits as a reward, data, alloy to the station, a Trade Window; buffers its
        /// CatchReport for the client. True when a Trade Window started or grew (the plan must be rebuilt).
        /// </summary>
        private bool ApplyDueCatch(long timeMs)
        {
            if (!CatchDue(timeMs)) return false;
            var c = State.Catch;
            if (c.Credits > 0)
            {
                RewardCredits(c.Credits);
                State.Stats.CreditsCaught = checked(State.Stats.CreditsCaught + c.Credits);
            }
            if (c.Data > 0) State.ResearchData = checked(State.ResearchData + c.Data);
            if (c.Alloy > 0) RewardAlloy(c.Alloy);
            bool window = c.TradeSeconds > 0;
            if (window) AddTradeWindow(timeMs, c.TradeSeconds);
            if (c.Kind == TransientKind.GoldenDerelict) State.Stats.GoldenDerelicts++;

            _catchNotices.Add(new CatchReport
            {
                Kind = c.Kind, Tier = c.Tier, ShipId = c.ShipId, Welcome = c.Welcome, FromCache = c.FromCache,
                Credits = c.Credits, Data = c.Data, Alloy = c.Alloy, TradeSeconds = c.TradeSeconds, AtMs = timeMs,
                Line = CatchLine(c),
            });
            while (_catchNotices.Count > CatchNoticeMax) _catchNotices.RemoveAt(0);
            State.Catch = new TransientCatchState();
            return window;
        }

        /// <summary>The reward line of a catch (job.catch.N), in the language current now.</summary>
        private string CatchLine(TransientCatchState c)
        {
            string key = "job.catch." + (int)c.Kind;
            switch (c.Kind)
            {
                case TransientKind.PulsarEcho: return Strings.F(key, Format.Amount(c.Data, Res.Data));
                case TransientKind.TradeConvoy: return Strings.F(key, Config.TradeWindowSalePermille / 1000, Format.Duration(c.TradeSeconds * 1000L));
                case TransientKind.Derelict: return Strings.F(key, Format.Amount(c.Alloy, Res.Alloy));
                default: return Strings.F(key, Format.Amount(c.Credits, Res.Credits));
            }
        }

        /// <summary>
        /// End of every settlement: decides every slot that has left by <paramref name="atMs"/>. A
        /// slot not caught is banked as a Drift Cache while the bank has room (its rolled kind and
        /// size; a missed tutorial slot banks a comet of its rolled size, a missed golden slot a
        /// tier-1 comet, since the golden waits for the next live slot). Once the bank is full the
        /// rest is skipped in one step, so a month away costs no more than a minute.
        /// </summary>
        private void SettleTransients(long atMs)
        {
            if (!TransientsUnlocked || SlotMs <= 0) return;
            long k = Math.Max(0, State.TransientsDecided);
            int max = Math.Max(0, Config.DriftCacheMax);
            while (true)
            {
                if (State.DriftCaches.Count >= max)
                {
                    // Fast path: every slot before the one under way at atMs has left; that one has
                    // left only if its own leave time has passed.
                    long base0 = TransientBase0;
                    if (atMs >= base0)
                    {
                        long under = (atMs - base0) / SlotMs;
                        long next = TransientLeaveMs(under) <= atMs ? under + 1 : under;
                        if (next > k) k = next;
                    }
                    break;
                }
                if (TransientLeaveMs(k) > atMs) break;
                if (State.TransientCaughtPlus1 != k + 1) State.DriftCaches.Add(MissedCache(k));
                k++;
            }
            State.TransientsDecided = k;
        }

        /// <summary>What a missed slot banks (see SettleTransients).</summary>
        private DriftCacheState MissedCache(long slot)
        {
            var kind = TransientKindOf(slot);
            if (State.Stats.TransientsCaught == 0) return new DriftCacheState { Slot = slot, Kind = TransientKind.IceComet, Tier = RolledTier(slot) };
            if (kind == TransientKind.GoldenDerelict) return new DriftCacheState { Slot = slot, Kind = TransientKind.IceComet, Tier = 1 };
            return new DriftCacheState { Slot = slot, Kind = kind, Tier = RolledTier(slot) };
        }
    }
}
