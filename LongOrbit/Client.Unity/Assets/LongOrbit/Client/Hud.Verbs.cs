namespace LongOrbit.Client
{
    /// <summary>
    /// The verb dock (v0.30.0): the Transient catch chip, the Drift Cache button, the Overdrive ring
    /// and its Fire control, the Overdrive vignette, the peek strip's catch pill, the coach marks and
    /// the scene launch ring. Element names: "verb-dock", "transient-catch" (classes catch-chip,
    /// catch-chip--golden, catch-chip--calm), "drift-caches", "od-tap", "od-ring" (the Button itself),
    /// "od-vignette", "peek-catch", "coach" (class coach) with its button "coach-ok", and "launch-ring".
    ///
    /// In scripted runs nothing here is shown unless a check turns it on (<see cref="VerbsInSmoke"/>,
    /// <see cref="LaunchRingInSmoke"/>), so every pinned shot stays as it was.
    ///
    /// Interface stage: the test hooks exist with their final signatures; nothing is built or shown yet.
    /// </summary>
    public sealed partial class Hud
    {
        /// <summary>Set by a scripted check to show the verbs in a smoke run (they are hidden there otherwise).</summary>
        public static bool VerbsInSmoke;

        /// <summary>Set by a scripted check to show the scene launch ring in a smoke run.</summary>
        public static bool LaunchRingInSmoke;

        /// <summary>True when the verbs may show: always in play, and in a smoke run only when a check asks.</summary>
        public bool VerbsShown { get { return _app != null && (!_app.SmokeMode || VerbsInSmoke); } }

        /// <summary>The verb dock is on screen.</summary>
        public bool VerbDockShown { get { return false; } }

        /// <summary>The catch chip ("transient-catch") is on screen.</summary>
        public bool CatchChipShown { get { return false; } }

        /// <summary>The peek strip's catch pill ("peek-catch") is on screen.</summary>
        public bool PeekCatchShown { get { return false; } }

        /// <summary>The Drift Cache button ("drift-caches") is on screen.</summary>
        public bool CacheChipShown { get { return false; } }

        /// <summary>The Overdrive ring ("od-ring") is on screen.</summary>
        public bool OverdriveRingShown { get { return false; } }

        /// <summary>The Overdrive vignette ("od-vignette") is on screen.</summary>
        public bool OverdriveVignetteShown { get { return false; } }

        /// <summary>The catch chip is in its Calm mode look (no slide, no countdown).</summary>
        public bool CatchChipCalm { get { return false; } }

        /// <summary>A Golden Derelict banner is on screen.</summary>
        public bool GoldenBannerShown { get { return false; } }

        /// <summary>The scene launch ring ("launch-ring") is on screen.</summary>
        public bool LaunchRingShown { get { return false; } }

        /// <summary>Every line of text on the catch chip, joined; "" when it is not shown.</summary>
        public string CatchChipText { get { return ""; } }

        /// <summary>The Overdrive ring's centre label; "" when it is not shown.</summary>
        public string RingText { get { return ""; } }

        /// <summary>Catch payout pops shown since the app started.</summary>
        public int CatchPopsShown { get { return 0; } }

        /// <summary>The coach mark on screen: "transients", "overdrive", or null for none.</summary>
        public string CoachShown { get { return null; } }

        /// <summary>Coach marks shown since the app started.</summary>
        public int CoachesShownTotal { get { return 0; } }
    }
}
