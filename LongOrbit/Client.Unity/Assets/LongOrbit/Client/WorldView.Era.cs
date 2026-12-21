using UnityEngine;

namespace LongOrbit.Client
{
    /// <summary>
    /// Station eras in the world (v0.31.0): the era whose look is drawn, the pull-back that reveals
    /// a new era, and the camera and station scales of each era. Presentation only: the HUD's era
    /// machine (Hud.Era) marks GameState.EraShown and asks for the look; nothing here writes game
    /// state. Every era visual reads <see cref="EraDrawn"/>, never the station level: the camera's
    /// home distance and limits (OnFocusChanged), the station's scale (UpdateStationLook) and its
    /// tiers 4 and 5 (StationTierShown), the traffic lanes (WorldView.Space) and the home star's
    /// ring on the galaxy map (WorldView.Galaxy). At era 1 all of them are exactly the v0.30 look.
    ///
    /// The pull-back (3.0 s of real time, advanced from UpdateWorld after the camera update):
    ///   0.0-0.6 s  the camera eases to the station (target on it, in to 40% of the old home distance)
    ///   0.6 s      EraDrawn becomes the new era: the station swaps to its new tier and steps to the
    ///              new scale with a 0.25 s overshoot (1.0, 1.06, 1.0 of the new scale)
    ///   0.6-3.0 s  the camera eases back to the origin and the new home distance, 37 x EraCameraScale;
    ///              the new era's sky elements fade in
    /// A tap (Hud.Era's skip layer) jumps to the end; Reduced motion asks for the end at once (the
    /// camera snaps in the same frame). It never starts while the Fleet framing (WorldView.Feel) holds
    /// the camera, and it ends at once on a view change, a rebuild or the galaxy map, so it can never
    /// be left running.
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

        /// <summary>The system view's home framing at era 1 (OnFocusChanged): distance, zoom-out limit and pan limit.</summary>
        public const float HomeDistance = 37f, HomeMaxDistance = 66f, HomePanLimit = 13f;

        /// <summary>The station's scale at era 1.</summary>
        public const float StationBaseScale = 0.42f;

        /// <summary>Length of the pull-back and its moments, in seconds of real time.</summary>
        public const float EraPullBackSeconds = 3.0f, EraSwapSeconds = 0.6f, EraOvershootSeconds = 0.25f;

        /// <summary>Peak of the station's overshoot at the swap, relative to its new scale.</summary>
        public const float EraOvershoot = 0.06f;

        /// <summary>How close the camera comes to the station in the pull-back's first 0.6 s, as a share of the home distance it starts from.</summary>
        private const float EraCloseShare = 0.4f;

        private int _eraFrom = 1, _eraTo = 1;
        private float _eraT;
        private bool _eraSwapped;
        private Vector3 _eraStartTarget;
        private float _eraStartDistance;

        /// <summary>
        /// How far the sky elements of eras above <see cref="_eraFadeFrom"/> have faded in (0 to 1);
        /// 1 outside a pull-back.
        /// </summary>
        private float _eraSkyFade = 1f;
        private int _eraFadeFrom = 4;

        /// <summary>The station's overshoot factor this frame (1 outside the 0.25 s after the swap).</summary>
        private float _eraOvershoot = 1f;

        /// <summary>
        /// Reveals era <paramref name="toEra"/>: eases to the station, swaps its look and pulls back to
        /// the new home distance; <paramref name="instant"/> (Reduced motion) jumps to the end in this
        /// frame, the camera snapped. Never writes game state.
        /// </summary>
        public void BeginEraPullBack(int fromEra, int toEra, bool instant)
        {
            int to = ClampEra(toEra);
            int from = Mathf.Min(ClampEra(fromEra), to);
            var rig = _app != null ? _app.Rig : null;
            // The guard: the Fleet framing owns the camera (Hud.Era switches to the Map tab first).
            // Without the home system's station on stage there is nothing to fly to.
            bool canFly = EraLookSupported && !instant && rig != null && _station != null && _app.FocusedBody < 0 && !_app.GalaxyOpen && !FeelFleetFramed;
            if (!canFly)
            {
                EraPullBackRunning = false;
                ApplyEraNow(to, rig != null && !FeelFleetFramed);
                if (instant && rig != null && !FeelFleetFramed && _app.FocusedBody < 0 && !_app.GalaxyOpen) rig.Snap();
                return;
            }
            _eraFrom = from;
            _eraTo = to;
            _eraT = 0f;
            _eraSwapped = false;
            _eraStartTarget = rig.Target;
            _eraStartDistance = rig.Distance;
            _eraFadeFrom = from;
            _eraSkyFade = 0f;
            _eraOvershoot = 1f;
            EraDrawn = from;           // the old look until the swap at 0.6 s
            EraPullBackRunning = true;
        }

        /// <summary>
        /// Draws era <paramref name="era"/> at once: the station's mesh and scale, the sky elements.
        /// <paramref name="cameraNow"/> false leaves the camera's home distance to the next view
        /// change (OnFocusChanged); true sets it now when the system overview is shown. Never writes
        /// game state.
        /// </summary>
        public void ApplyEraNow(int era, bool cameraNow)
        {
            EraDrawn = ClampEra(era);
            EraPullBackRunning = false;
            _eraSkyFade = 1f;
            _eraOvershoot = 1f;
            if (_app != null && _app.Game != null && _station != null) UpdateStationLook(_app.Game);
            if (cameraNow) ApplyEraCamera(false);
        }

        /// <summary>Jumps a running pull-back to its end state (the camera snapped there).</summary>
        public void SkipEraPullBack()
        {
            if (!EraPullBackRunning) return;
            FinishEraPullBack(true);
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

        /// <summary>
        /// The era the world's look follows: <see cref="EraDrawn"/>, or 1 while the era look is
        /// switched off (<see cref="EraLookSupported"/> false: the HUD then gives every era the Calm
        /// path and the scene keeps the one look it always had).
        /// </summary>
        private int EraLook { get { return EraLookSupported ? EraDrawn : 1; } }

        /// <summary>The era a game has shown (GameState.EraShown, 0 in a state made before it was set, read as 1).</summary>
        private static int ShownEra(LongOrbit.Core.Game game)
        {
            return game != null && game.State != null ? ClampEra(game.State.EraShown) : 1;
        }

        /// <summary>The station's scale for the era drawn, with the swap's overshoot.</summary>
        private float StationScaleNow() { return StationBaseScale * EraStationScale(EraLook) * _eraOvershoot; }

        /// <summary>
        /// The system overview's home framing for the era drawn: distance, zoom-out limit and pan limit
        /// scaled by <see cref="EraCameraScale"/> (the near limit stays 10). Only in the system
        /// overview and never over the Fleet framing; <paramref name="snap"/> jumps the camera there.
        /// </summary>
        private void ApplyEraCamera(bool snap)
        {
            if (_app == null || _app.Rig == null || _app.FocusedBody >= 0 || _app.GalaxyOpen || FeelFleetFramed) return;
            var rig = _app.Rig;
            float s = EraCameraScale(EraLook);
            rig.MaxDistance = HomeMaxDistance * s;
            rig.PanLimit = HomePanLimit * s;
            rig.Distance = HomeDistance * s;
            if (snap) rig.Snap();
        }

        /// <summary>
        /// One frame of a running pull-back, after the camera update (UpdateWorld). Real time, so a
        /// paused or skipped game clock never holds it.
        /// </summary>
        private void AdvanceEraPullBack()
        {
            if (!EraPullBackRunning) return;
            var rig = _app.Rig;
            if (rig == null || _station == null || _app.FocusedBody >= 0 || FeelFleetFramed)
            {
                FinishEraPullBack(false);
                return;
            }
            _eraT += Time.unscaledDeltaTime;
            float fromScale = EraCameraScale(_eraFrom);
            if (_eraT < EraSwapSeconds)
            {
                float u = Ease(_eraT / EraSwapSeconds);
                rig.Target = Vector3.Lerp(_eraStartTarget, StationWorld(), u);
                rig.Distance = Mathf.Lerp(_eraStartDistance, HomeDistance * fromScale * EraCloseShare, u);
                return;
            }
            if (!_eraSwapped)
            {
                _eraSwapped = true;
                EraDrawn = _eraTo;
                // The new limits now, so the pull back to the wider home distance is not clamped.
                rig.MaxDistance = HomeMaxDistance * EraCameraScale(_eraTo);
                rig.PanLimit = HomePanLimit * EraCameraScale(_eraTo);
            }
            float since = _eraT - EraSwapSeconds;
            _eraOvershoot = since < EraOvershootSeconds ? 1f + EraOvershoot * Mathf.Sin(Mathf.PI * since / EraOvershootSeconds) : 1f;
            if (_eraT >= EraPullBackSeconds)
            {
                FinishEraPullBack(false);
                return;
            }
            float back = Ease(since / (EraPullBackSeconds - EraSwapSeconds));
            _eraSkyFade = back;
            Vector3 close = StationWorld();
            rig.Target = Vector3.Lerp(close, Vector3.zero, back);
            rig.Distance = Mathf.Lerp(HomeDistance * fromScale * EraCloseShare, HomeDistance * EraCameraScale(_eraTo), back);
            UpdateStationLook(_app.Game);
        }

        /// <summary>
        /// Ends a pull-back in its end state: the new era drawn, no overshoot, the sky elements whole,
        /// and in the system overview the camera at the origin and the new home distance (snapped
        /// when <paramref name="snap"/>). Also used when a view change interrupts it.
        /// </summary>
        private void FinishEraPullBack(bool snap)
        {
            if (!EraPullBackRunning) return;
            EraPullBackRunning = false;
            EraDrawn = _eraTo;
            _eraSkyFade = 1f;
            _eraOvershoot = 1f;
            if (_app != null && _app.Rig != null && _app.FocusedBody < 0 && !_app.GalaxyOpen && !FeelFleetFramed) _app.Rig.Target = Vector3.zero;
            ApplyEraCamera(snap);
            if (_app != null && _app.Game != null && _station != null) UpdateStationLook(_app.Game);
        }

        /// <summary>Ends any pull-back without touching the camera (a rebuild, the galaxy map, a view change takes it).</summary>
        private void StopEraPullBack()
        {
            if (!EraPullBackRunning) return;
            EraPullBackRunning = false;
            EraDrawn = _eraTo;
            _eraSkyFade = 1f;
            _eraOvershoot = 1f;
        }

        /// <summary>The fade (0 to 1) of a sky element that belongs to era <paramref name="era"/>: 0 until it is drawn, rising through a pull-back.</summary>
        private float EraElementAlpha(int era)
        {
            if (EraLook < era) return 0f;
            return era > _eraFadeFrom ? _eraSkyFade : 1f;
        }

        private static float Ease(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * (3f - 2f * x);
        }
    }
}
