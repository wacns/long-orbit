namespace LongOrbit.Client
{
    /// <summary>
    /// Short vibrations (v0.30.0): a light one on a docking pop, a strong one on a breakpoint, a
    /// catch payout and a completed hold. Android only, following Settings.Haptics; off in Calm mode
    /// and silent while <see cref="Muted"/> (GameApp sets it in scripted runs).
    ///
    /// Interface stage: the calls are counted and nothing vibrates yet.
    /// </summary>
    public static class Haptics
    {
        /// <summary>True: requests are counted but nothing vibrates (scripted runs).</summary>
        public static bool Muted;

        /// <summary>How many vibrations were asked for since the app started (felt or not). Used by the scripted smoke run.</summary>
        public static int Requests { get; private set; }

        /// <summary>A light tick: a hauler docked.</summary>
        public static void Light() { Requests++; }

        /// <summary>A firm pulse: a breakpoint, a catch payout or a completed hold.</summary>
        public static void Strong() { Requests++; }
    }
}
