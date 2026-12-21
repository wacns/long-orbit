namespace LongOrbit.Core
{
    /// <summary>
    /// Overdrive and the Trade Window (v0.30.0). Overdrive charges while the haulers deliver (one
    /// notch per OverdriveNotchSeconds productive ticks, OverdriveNotches to a charge, up to
    /// OverdriveMaxCharges) from the first breakpoint on, and firing a charge multiplies every sale
    /// by OverdriveSalePermille for OverdriveSeconds. A Trade convoy catch opens a Trade Window,
    /// which multiplies sales by TradeWindowSalePermille and stacks with Overdrive. See
    /// docs/BALANCE.md and the v0.30.0 design, sections 2.3-2.4.
    ///
    /// Interface stage: every public member exists with its final signature, so the client builds
    /// against it. Nothing charges or fires yet: sales are never boosted, FireOverdrive refuses with
    /// NotAllowed, and the read-outs that only read the state or the config already give their
    /// final answer.
    /// </summary>
    public sealed partial class Game
    {
        /// <summary>Productive ticks in one charge: OverdriveNotches x OverdriveNotchSeconds (600).</summary>
        public int OverdriveChargePerCharge { get { return Config.OverdriveNotches * Config.OverdriveNotchSeconds; } }

        /// <summary>True from the first breakpoint on, when the rules allow Overdrive.</summary>
        public bool OverdriveUnlocked { get { return false; } }

        /// <summary>Whole charges banked, 0 to OverdriveMaxCharges.</summary>
        public int OverdriveCharges() { return 0; }

        /// <summary>The gauge is at its cap and has stopped charging.</summary>
        public bool OverdriveFull() { return false; }

        /// <summary>Notches of the charge under way, 0 to OverdriveNotches (all of them when a charge is banked).</summary>
        public int OverdriveNotchesFilled() { return 0; }

        /// <summary>Productive seconds until the next charge; 0 when full or locked.</summary>
        public long OverdriveSecondsToNextCharge() { return 0; }

        /// <summary>Seconds one charge burns (longer with milestone 44).</summary>
        public int OverdriveBurnSeconds() { return Config.OverdriveSeconds; }

        /// <summary>Charges a FireOverdrive(count) would spend now; 0 when none can be fired.</summary>
        public int OverdriveCanFire(int count) { return 0; }

        /// <summary>An Overdrive burn is running.</summary>
        public bool OverdriveActive { get { return false; } }

        /// <summary>When the running burn ends (tick grid); 0 when none runs.</summary>
        public long OverdriveEndsMs { get { return 0; } }

        /// <summary>A Trade Window is open.</summary>
        public bool TradeWindowActive { get { return false; } }

        /// <summary>When the open Trade Window ends (tick grid); 0 when none is open.</summary>
        public long TradeWindowEndsMs { get { return 0; } }

        /// <summary>What sales are multiplied by now, in permille: 1000, 2000, 5000 or 10000.</summary>
        public int SaleBoostPermille() { return 1000; }

        /// <summary>Fires <paramref name="count"/> banked charges at once. Refused while none can be fired.</summary>
        public Err FireOverdrive(long nowMs, int count = 1) { return Err.NotAllowed; }
    }
}
