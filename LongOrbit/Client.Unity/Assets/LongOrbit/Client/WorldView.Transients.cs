using UnityEngine;

namespace LongOrbit.Client
{
    /// <summary>
    /// Transients and Overdrive in the scene (v0.30.0): the live Transient crossing the home system,
    /// the hauler's detour to catch it, the station's Overdrive ring and amber hauler trails, and
    /// the hauler pad point the HUD's scene launch ring follows.
    ///
    /// In scripted runs nothing here is drawn unless a check turns it on (<see cref="TransientsInSmoke"/>),
    /// so every pinned shot stays as it was.
    ///
    /// Interface stage: the test hooks exist with their final signatures; nothing is drawn yet.
    /// </summary>
    public sealed partial class WorldView
    {
        /// <summary>Set by a scripted check to draw Transients in a smoke run (they are hidden there otherwise).</summary>
        public static bool TransientsInSmoke;

        /// <summary>A live Transient is drawn in the scene.</summary>
        public bool TransientDrawn { get { return false; } }

        /// <summary>Where the drawn Transient is, in screen pixels (as HandleTap takes them).</summary>
        public Vector2 TransientScreenPoint { get { return Vector2.zero; } }

        /// <summary>The band of the screen the Transients cross, in screen pixels.</summary>
        public Rect TransientBand { get { return new Rect(0f, 0f, 0f, 0f); } }

        /// <summary>The hauler flying a catch detour, or -1 for none.</summary>
        public int DetourShipId { get { return -1; } }

        /// <summary>The station's Overdrive ring is on.</summary>
        public bool OverdriveLookOn { get { return false; } }

        /// <summary>The hauler trails are amber (sales boosted).</summary>
        public bool HaulerTrailsAmber { get { return false; } }

        /// <summary>The station in panel coordinates, for the verb dock's occlusion check.</summary>
        public Vector2 StationScreenPoint { get { return Vector2.zero; } }

        /// <summary>
        /// The idle first hauler (or its pad) in the home-system overview: its point in screen pixels
        /// (origin bottom-left) and a hit radius in pixels. False in any other view.
        /// </summary>
        public bool HaulerPadScreenPoint(int haulerId, out Vector2 p, out float radius)
        {
            p = Vector2.zero;
            radius = 0f;
            return false;
        }
    }
}
