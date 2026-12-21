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
    /// Interface stage: every public member exists with its final signature, so the client builds
    /// against it. Nothing unlocks yet: no Transient is ever live, the commands refuse with
    /// NotAllowed, and the read-outs that only read the state or the config already give their
    /// final answer.
    /// </summary>
    public sealed partial class Game
    {
        /// <summary>The Rng stream of the Transient schedule ("TRNS").</summary>
        public const long TransientStream = 0x54524E53;

        /// <summary>True once Transients have unlocked (two haulers) and the rules allow them.</summary>
        public bool TransientsUnlocked { get { return false; } }

        /// <summary>How long a live Transient stays catchable, in seconds (with milestone 42, longer).</summary>
        public int TransientStaySeconds() { return Config.TransientStaySeconds; }

        /// <summary>When slot <paramref name="slot"/> appears (epoch ms, tick grid); 0 while locked.</summary>
        public long TransientAppearMs(long slot) { return 0; }

        /// <summary>When slot <paramref name="slot"/> leaves (epoch ms, tick grid); 0 while locked.</summary>
        public long TransientLeaveMs(long slot) { return 0; }

        /// <summary>The kind slot <paramref name="slot"/> brings with the current counters; None while locked.</summary>
        public TransientKind TransientKindOf(long slot) { return TransientKind.None; }

        /// <summary>The size tier (1-3) of slot <paramref name="slot"/>; 0 for a golden one or while locked.</summary>
        public int TransientTierOf(long slot) { return 0; }

        /// <summary>At State.LastSettledMs: a live slot, else a catchable cache, else Live false.</summary>
        public TransientInfo CurrentTransient() { return default(TransientInfo); }

        /// <summary>The next slot appearing after LastSettledMs; Live false while locked.</summary>
        public TransientInfo NextTransient() { return default(TransientInfo); }

        /// <summary>True when the chip would offer the oldest Drift Cache.</summary>
        public bool CacheCatchAvailable() { return false; }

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
        /// The smallest and (in <paramref name="max"/>) the largest a catch of this kind would pay now;
        /// a tier above 0 gives a fixed amount. Nothing while locked.
        /// </summary>
        public CatchReward PreviewRange(TransientKind kind, int tier, bool welcome, out CatchReward max)
        {
            max = default(CatchReward);
            return default(CatchReward);
        }

        /// <summary>Sends a hauler to the live Transient (or the oldest cache). Refused while nothing can be caught.</summary>
        public Err CatchTransient(long nowMs) { return Err.NotAllowed; }

        /// <summary>A catch is on its way home.</summary>
        public bool CatchInFlight { get { return State.Catch != null && State.Catch.ReturnMs > 0; } }

        /// <summary>Drift Caches banked.</summary>
        public int DriftCacheCount { get { return State.DriftCaches != null ? State.DriftCaches.Count : 0; } }

        /// <summary>What OpenDriftCaches would pay now; nothing while locked.</summary>
        public CatchReward PreviewCaches() { return default(CatchReward); }

        /// <summary>Opens every banked Drift Cache. Refused while there is nothing to open.</summary>
        public Err OpenDriftCaches(long nowMs) { return Err.NotAllowed; }

        /// <summary>The catches that paid out since the last call (returns and clears the buffer).</summary>
        public List<CatchReport> TakeCatchReports() { return new List<CatchReport>(); }

        /// <summary>True when a catch paid out since the last TakeCatchReports.</summary>
        public bool HasCatchReports { get { return false; } }
    }
}
