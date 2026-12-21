using UnityEngine;

namespace LongOrbit.Client
{
    /// <summary>
    /// Station eras in the world (v0.31.0): the era whose look is drawn, the pull-back that reveals
    /// a new era, and the camera and station scales of each era. Presentation only: it reads
    /// GameState.EraShown through the HUD and never writes game state.
    ///
    /// Until the era look is built (<see cref="EraLookSupported"/> false) the scene keeps its one
    /// look: a pull-back applies its end state at once and never runs, and the HUD gives every era the
    /// Calm path (a banner, no card and no flight).
    /// </summary>
    public sealed partial class WorldView
    {
        /// <summary>The era whose look is drawn (1 to 4).</summary>
        public int EraDrawn = 1;

        /// <summary>True while a pull-back is playing (a tap may skip it).</summary>
        public bool EraPullBackRunning;

        /// <summary>True when the world draws the eras (station tiers 4 and 5, the wider camera, the sky elements and the pull-back).</summary>
        public static bool EraLookSupported => false;

        /// <summary>The camera's home distance and limits per era, relative to era 1.</summary>
        private static readonly float[] EraCameraScales = { 1.00f, 1.10f, 1.25f, 1.40f };

        /// <summary>The station's scale per era, relative to era 1.</summary>
        private static readonly float[] EraStationScales = { 1.00f, 1.10f, 1.20f, 1.30f };

        /// <summary>
        /// Reveals era <paramref name="toEra"/>: eases to the station, swaps its look and pulls back to
        /// the new home distance; <paramref name="instant"/> (Reduced motion) jumps to the end.
        /// Without the era look the end state applies at once and nothing runs.
        /// </summary>
        public void BeginEraPullBack(int fromEra, int toEra, bool instant)
        {
            EraDrawn = ClampEra(toEra);
            EraPullBackRunning = false;
        }

        /// <summary>Draws era <paramref name="era"/> at once; <paramref name="cameraNow"/> false leaves the camera's distance to the next view change.</summary>
        public void ApplyEraNow(int era, bool cameraNow)
        {
            EraDrawn = ClampEra(era);
        }

        /// <summary>Jumps a running pull-back to its end state.</summary>
        public void SkipEraPullBack()
        {
            EraPullBackRunning = false;
        }

        /// <summary>The camera's home distance in era <paramref name="era"/> relative to era 1: 1.00, 1.10, 1.25, 1.40.</summary>
        public static float EraCameraScale(int era) { return EraCameraScales[ClampEra(era) - 1]; }

        /// <summary>The station's scale in era <paramref name="era"/> relative to era 1: 1.00, 1.10, 1.20, 1.30.</summary>
        public static float EraStationScale(int era) { return EraStationScales[ClampEra(era) - 1]; }

        /// <summary>The station mesh tier drawn now (for the scripted checks).</summary>
        public int StationTierDrawn => _stationTier;

        /// <summary>The station's drawn scale (for the scripted checks); 0 before it exists.</summary>
        public float StationScaleDrawn => _station != null ? _station.localScale.x : 0f;

        private static int ClampEra(int era) { return Mathf.Clamp(era, 1, EraCameraScales.Length); }
    }
}
