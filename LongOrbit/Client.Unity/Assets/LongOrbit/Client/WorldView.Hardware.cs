using System.Collections.Generic;
using LongOrbit.Core;
using UnityEngine;

namespace LongOrbit.Client
{
    /// <summary>
    /// Ships, the station, buildings and the colony framing (the hardware art track, v0.27.0).
    ///
    ///  - Hull look. The ship, site, station and platform materials turn on the Toon shader's hull
    ///    path (_HullDetail 1). It runs only when the detail layers are ready and the quality is
    ///    High; otherwise the old seam-grid look runs, and these materials keep their old ambient
    ///    and rim so the fallback looks as it always did (see ApplyHullProfile).
    ///  - Paint. Two colours per colony (from its world's VisualSeed) and per ship (from its id),
    ///    drawn from a curated desaturated range, set on each world's and each ship's own copy of
    ///    the hull material together with the ground below (hemisphere ambient) and the window
    ///    boost at night (no property blocks, so the SRP Batcher keeps them; tune 1). A building
    ///    going up has a block for its construction cut. No fixed global palette.
    ///  - Engines. Per nozzle an additive flare, a stretched streak and (High quality) a crossed-quad
    ///    plume whose length follows the ship's speed.
    ///  - Sites. A slab with a dust apron under every building, a pulsing ring on an empty site,
    ///    and the site footprints written to the planet material for its contact shadows. Every
    ///    world but the focused one (or one the camera is close to) draws its sites at far detail
    ///    (MeshBuilder.Far), which keeps the system view within its triangle budget. A building
    ///    going up uses LongOrbit/ToonCut.
    ///
    /// Everything that pulses stops under Reduced motion. Meshes made here use the MeshBuilder API
    /// as it stood at the art seam and are cached for the life of the app.
    /// </summary>
    public sealed partial class WorldView
    {
        // ------------------------------------------------------------------ shader properties (Toon hull path)

        private static readonly int HullDetailId = Shader.PropertyToID("_HullDetail");
        private static readonly int PaintAId = Shader.PropertyToID("_PaintA");
        private static readonly int PaintBId = Shader.PropertyToID("_PaintB");
        private static readonly int HullTileId = Shader.PropertyToID("_HullTile");
        private static readonly int WindowCellId = Shader.PropertyToID("_WindowCell");
        private static readonly int WindowBoostId = Shader.PropertyToID("_WindowBoost");
        private static readonly int BuildCutId = Shader.PropertyToID("_BuildCut");
        private static readonly int BuildCutWidthId = Shader.PropertyToID("_BuildCutWidth");
        private static readonly int BuildCutColorId = Shader.PropertyToID("_BuildCutColor");
        private static readonly int GroundColorId = Shader.PropertyToID("_GroundColor");
        private static readonly int GroundPosId = Shader.PropertyToID("_GroundPos");
        private static readonly int AmbientId = Shader.PropertyToID("_Ambient");
        private static readonly int RimStrengthId = Shader.PropertyToID("_RimStrength");
        // Site footprints for the planet shader's contact shadows (read by the planets track).
        private static readonly int SiteDataId = Shader.PropertyToID("_SiteData");
        private static readonly int SiteCountId = Shader.PropertyToID("_SiteCount");
        // The hull's sky light (ours), from the space track's sky cube average when it has one.
        private static readonly int HullSkyId = Shader.PropertyToID("_LO_HullSky");
        private static readonly int SkyTintId = Shader.PropertyToID("_LO_SkyTint");
        private static readonly int SkyCubeReadyId = Shader.PropertyToID("_LO_SkyCubeReady");

        /// <summary>Resources name of LongOrbit/ToonCut, the Toon shader with the construction reveal.</summary>
        private const string ToonCutShader = "LongOrbitToonCut";

        // ------------------------------------------------------------------ tunables

        // Hull path: one ambient model for ground and buildings (the planet's 0.22 base; the shader
        // adds the hemisphere term), a little less on ships and the station, a thin rim.
        private const float HullAmbientSite = 0.22f, HullAmbientShip = 0.18f, HullRim = 0.2f;
        // The fallback look keeps the values it always had.
        private const float LegacyAmbientSite = 0.5f, LegacyRimSite = 0.25f, LegacyAmbientShip = 0.45f, LegacyRimShip = 0.35f;
        private const float HullTileSite = 2f, HullTileShip = 2.5f, HullTileStation = 2f;
        private const float WindowCellSite = 0.06f, WindowCellShip = 0.05f, WindowCellStation = 0.05f;
        private const float BuildCutWidth = 0.035f;
        // Render queues of the hardware's see-through parts (tune 1). The transparent queue sorts
        // back to front, so aprons (alpha), rings, headlights and engine glows (additive) were
        // interleaved with every halo, orbit line and trail, each switch a SetPass call. These
        // queues sit after the opaque world (2000) and before the transparent queue (2501 and up),
        // where URP draws them front to back in two runs, one per blend state. The sky is drawn
        // first (Background) and the camera clears to a colour, so nothing paints over them. They
        // write no depth, and they all lie on or near the hulls, so drawing them before the
        // transparent halos (additive too) and lines changes almost nothing on screen.
        private const int ApronQueue = 2460, GlowQueue = 2470;
        // The glow band under a construction's reveal: just over the bloom threshold (it covers a
        // whole slab top at the start of a build, so a brighter one read as a glowing plate).
        private static readonly Color BuildCutColor = new Color(0.22f, 0.9f, 0.85f, 1f);
        /// <summary>_BuildCut when nothing is being built (the shader clips only from -0.5 up).</summary>
        private const float BuildCutOff = -1f;
        /// <summary>Window emission multiplier on the night side (1 by day): the panes are 1.15-1.6 HDR by day (Toon shader), so up to about 2.2 at night.</summary>
        private const float WindowBoostNight = 1.4f;
        /// <summary>_GroundPos.w: 1 a ship or platform near a world (hemisphere light), 2 a surface part (also the sun's horizon).</summary>
        private const float GroundNear = 1f, GroundSurface = 2f;
        // Hull sky: the built-in sky colour (mean 0.38), and how far the space track's tint, brought
        // to that level, replaces it.
        private static readonly Color HullSkyDefault = new Color(0.30f, 0.36f, 0.48f, 1f);
        private const float HullSkyLevel = 0.38f, HullSkyShare = 0.65f;
        /// <summary>Apron brightness at night, as a share of its daylight colour.</summary>
        private const float ApronNight = 0.05f;
        /// <summary>Camera distances, in world radii, inside which an unfocused world's sites switch to full detail, and outside which they go back to far.</summary>
        private const float SiteNearRadii = 8f, SiteFarRadii = 9f;
        /// <summary>Camera distances (world units) inside which a ship is drawn at full detail (about 80 px long and up), and outside which at far detail.</summary>
        private const float ShipNearDistance = 20f, ShipFarDistance = 24f;

        // Site furniture, in site-local units (one unit = SiteScale of the unit globe).
        private const float DeckTop = 0.07f;                 // facility models stand on the slab's deck (frozen pad dimensions)
        private const float SiteSink = 0.012f / SiteScale;   // the site root sits this far below the nominal ground
        private const float ApronRadius = 0.9f;
        private const float ApronLift = 0.02f;               // above the nominal ground, site units
        private const float RingLift = 0.05f;                // above the nominal ground, site units
        private const float RingPulseSeconds = 2.2f;
        private const float RingIntensity = 1.1f, RingSwing = 0.45f;
        private static readonly Color RingColor = new Color(0.37f, 0.94f, 0.9f, 1f);

        // Engines: sizes in nozzle radii, plume length in ship-mesh units.
        private const float FlareSize = 5f, StreakSize = 12f, PlumeWidth = 1.3f;
        private const float FlareIntensity = 7f, StreakIntensity = 4f, PlumeIntensity = 2.2f;
        private const float PlumeMin = 0.3f, PlumeMax = 1.4f, PlumeFullSpeed = 0.8f;   // world units per second for the longest plume
        private const float PlumeFlicker = 0.07f;
        private const float EngineJump = 1.5f;                // a per-frame move longer than this is a jump, not flight
        private static readonly Color EngineScout = new Color(0.37f, 0.94f, 0.9f, 1f);
        private static readonly Color EngineHauler = new Color(1f, 0.68f, 0.24f, 1f);
        private static readonly Color EngineResearch = new Color(0.76f, 0.66f, 1f, 1f);

        // Rover headlights, in rover-mesh units (frozen headlight points).
        private static readonly Vector3[] HeadlightPoints = { new Vector3(-0.035f, 0.06f, 0.125f), new Vector3(0.035f, 0.06f, 0.125f) };
        private const float HeadlightSize = 0.07f, HeadlightIntensity = 3f;

        // Colony close-up framing (tune 1): a three-quarter look down at the cap of the globe that
        // holds the sites, pulled back so the cluster, the tallest buildings and the limb of the
        // globe fit in the band the HUD leaves free (Hud.FreeBandPixels). See FitToBand.
        private const float SurfacePitch = 52f;          // degrees above the local ground
        private const float SurfaceGlobePitch = 80f;     // at the whole-globe end of the pinch
        private const float SunSideAngle = 55f;          // the sun this far to one side of the camera: a 3/4 key light
        private const float SurfaceTargetLift = 0.12f;   // target this many site units above the ground: mid-building
        /// <summary>Height the fit allows for a building, in site units: a tier 3 Extractor with its beacon (1.62 x 0.82).</summary>
        private const float SurfaceFitHeight = 1.35f;
        /// <summary>Share of the free band's height, and of the screen's half-width, the fitted points may span.</summary>
        private const float BandFill = 0.74f, BandWidthFill = 0.8f;
        /// <summary>The free band until the HUD has a layout, as shares of the screen height from the top (the colony sheet's usual band).</summary>
        private const float DefaultBandTop = 0.14f, DefaultBandBottom = 0.41f;
        /// <summary>A reported band thinner than this share of the screen (an overlay) is not used for the fit.</summary>
        private const float MinBandShare = 0.12f;
        /// <summary>Seconds after a focus during which the fit follows the band while the HUD settles (unless the player zooms).</summary>
        private const float RefitSeconds = 2f;

        // ------------------------------------------------------------------ state

        /// <summary>One renderer whose block this view rewrites every frame, with its construction cut.</summary>
        private struct HullPart
        {
            public Renderer Renderer;
            public bool Building;
            public float CutMin, CutMax;
            public long StartMs, EndMs;
        }

        /// <summary>The flare, streak and plume of one engine nozzle.</summary>
        private sealed class EngineFx
        {
            public Transform Flare, Streak, Plume;
            public float Radius;
        }

        private static readonly Dictionary<string, Mesh> HardwareMeshes = new Dictionary<string, Mesh>();
        private static readonly Vector4[] SiteDataBuffer = new Vector4[8];

        private readonly MaterialPropertyBlock _block = new MaterialPropertyBlock();
        private Material _stationMat, _siteRingMat, _headlightMat;
        private Material _siteCutMat;   // LongOrbit/ToonCut copy of _siteMat, for buildings going up; null if the shader is missing
        private readonly Material[] _flareMats = new Material[4], _streakMats = new Material[4], _plumeMats = new Material[4];
        private readonly Dictionary<BodyType, Material> _apronMats = new Dictionary<BodyType, Material>();
        private int _hullProfile = -1;   // 1 hull path values on the materials, 0 fallback values, -1 not yet set
        private int _stationTierOverride;   // scripted art shots only: show this station tier (0 = the real one)
        private int _facilityTierOverride;  // scripted art shots only (v0.31.0): show every built facility at this tier (0 = its own)
        private Color _stationPaintA, _stationPaintB;
        private Color _hullSkyShown = Color.clear;

        // Start of each first construction seen this session, by world and site, so a re-seat (a
        // reload of the view, a system switch, focus) never moves its reveal back: the build time is
        // worked out from today's research, which can have changed since the build began.
        private readonly Dictionary<long, long> _buildEnds = new Dictionary<long, long>();
        private readonly Dictionary<long, long> _buildStarts = new Dictionary<long, long>();

        // Surface framing of the focused colony: its centre and local frame in the globe.
        private int _surfaceBody = -1;
        private Vector3 _surfaceDir = Vector3.up;
        private Quaternion _surfaceBasis = Quaternion.identity;

        // The band fit of the focused world (colony close-up or orbital platforms): the distance it
        // set (a different rig distance means the player zoomed), the band height it was made for,
        // and the offset that turns the band's centre into the rig's lift. Refit until _fitUntil.
        private int _fitBody = -1;
        private float _fitDistance = -1f, _fitBandHeight, _fitOffset, _fitUntil;
        private readonly List<Vector3> _fitPoints = new List<Vector3>();

        // ------------------------------------------------------------------ materials

        /// <summary>Sets the hull-path values on the shared materials and makes the construction material (Init).</summary>
        private void InitHullMaterials()
        {
            SetHullValues(_shipMat, HullTileShip, WindowCellShip);
            SetHullValues(_siteMat, HullTileSite, WindowCellSite);
            var cut = Resources.Load<Shader>(ToonCutShader);
            if (cut != null && _siteMat != null)
            {
                _siteCutMat = new Material(cut);
                _siteCutMat.CopyPropertiesFromMaterial(_siteMat);
            }
            _hullProfile = -1;
            Shader.SetGlobalColor(HullSkyId, HullSkyDefault);
            _hullSkyShown = HullSkyDefault;
        }

        private static void SetHullValues(Material m, float tile, float cell)
        {
            if (m == null) return;
            m.SetFloat(HullDetailId, 1f);
            m.SetFloat(HullTileId, tile);
            m.SetFloat(WindowCellId, cell);
            m.SetFloat(BuildCutWidthId, BuildCutWidth);
            m.SetColor(BuildCutColorId, BuildCutColor);
            m.SetFloat(BuildCutId, BuildCutOff);
        }

        /// <summary>True when the Toon shader takes its hull path: detail layers ready and High quality.</summary>
        private static bool HullPathOn()
        {
            return Shader.GetGlobalFloat(ArtCatalog.ArtReadyId) * Shader.GetGlobalFloat(ArtCatalog.QualityId) > 0.5f;
        }

        /// <summary>
        /// Puts the ambient and rim of the path the shader will take on the hull materials: the hull
        /// path's darker, hemisphere-lit values, or the old ones so the fallback (Low quality, -noart,
        /// art not loaded) looks as it always did. Cheap when nothing changed.
        /// </summary>
        private void ApplyHullProfile(bool force)
        {
            UpdateHullSky();
            int want = HullPathOn() ? 1 : 0;
            if (want == _hullProfile && !force) return;
            int was = _hullProfile;
            _hullProfile = want;
            bool hull = want == 1;
            SetLook(_shipMat, hull ? HullAmbientShip : LegacyAmbientShip, hull ? HullRim : LegacyRimShip);
            SetLook(_stationMat, hull ? HullAmbientShip : LegacyAmbientShip, hull ? HullRim : LegacyRimShip);
            SetLook(_siteMat, hull ? HullAmbientSite : LegacyAmbientSite, hull ? HullRim : LegacyRimSite);
            SetLook(_siteWorkMat, hull ? HullAmbientSite : LegacyAmbientSite, hull ? HullRim : LegacyRimSite);
            SetLook(_siteCutMat, hull ? HullAmbientSite : LegacyAmbientSite, hull ? HullRim : LegacyRimSite);
            SetLook(_megaMat, hull ? MegaAmbient : MegaLegacyAmbient, hull ? HullRim : MegaLegacyRim);
            // The per-world and per-ship copies follow (their paint and ground light stay: the
            // fallback reads nothing from them, and they cost nothing there).
            foreach (var bv in _bodies)
            {
                SetLook(bv.HullMat, hull ? HullAmbientSite : LegacyAmbientSite, hull ? HullRim : LegacyRimSite);
                SetLook(bv.WorkMat, hull ? HullAmbientSite : LegacyAmbientSite, hull ? HullRim : LegacyRimSite);
            }
            foreach (var view in _ships.Values)
                SetLook(view.Mat, hull ? HullAmbientShip : LegacyAmbientShip, hull ? HullRim : LegacyRimShip);
            if (was < 0) return;
            // The construction cut's block: the whole look on the hull path, the cut alone on the fallback.
            foreach (var bv in _bodies)
                foreach (var part in bv.Parts)
                    if (part.Building && part.Renderer != null) part.Renderer.SetPropertyBlock(null);
        }

        /// <summary>
        /// Per frame: the hull's sky light (_LO_HullSky). The space track's _LO_SkyTint is the plain
        /// average of the baked sky cube, mostly black space, so it is used for its hue: brought up
        /// to the built-in sky's level and blended with it. The built-in colour until the cube is ready.
        /// </summary>
        private void UpdateHullSky()
        {
            Color sky = HullSkyDefault;
            if (Shader.GetGlobalFloat(SkyCubeReadyId) >= 0.5f)
            {
                Vector4 t = Shader.GetGlobalVector(SkyTintId);
                float mean = (t.x + t.y + t.z) / 3f;
                if (mean > 0.002f)
                {
                    float gain = HullSkyLevel / Mathf.Max(mean, 0.01f);
                    var tinted = new Color(Mathf.Min(t.x * gain, 1f), Mathf.Min(t.y * gain, 1f), Mathf.Min(t.z * gain, 1f), 1f);
                    sky = Color.Lerp(HullSkyDefault, tinted, HullSkyShare);
                }
            }
            sky.a = 1f;
            if (sky == _hullSkyShown) return;
            _hullSkyShown = sky;
            Shader.SetGlobalColor(HullSkyId, sky);
        }

        private static void SetLook(Material m, float ambient, float rim)
        {
            if (m == null) return;
            m.SetFloat(AmbientId, ambient);
            m.SetFloat(RimStrengthId, rim);
        }

        /// <summary>The station's own material (a copy of the ship material with the station's tiling and paint). Rebuild.</summary>
        private Material NewStationMaterial()
        {
            if (_stationMat != null) Destroy(_stationMat);
            _stationMat = new Material(_shipMat);
            _stationMat.SetFloat(HullTileId, HullTileStation);
            _stationMat.SetFloat(WindowCellId, WindowCellStation);
            ApplyHullProfile(true);
            PaintFor((ulong)_app.Game.State.UniverseSeed * 31UL + 7UL, out _stationPaintA, out _stationPaintB);
            // The landmarks wear the station's paint (WorldView.Mega).
            if (_megaMat != null)
            {
                _megaMat.SetColor(PaintAId, _stationPaintA);
                _megaMat.SetColor(PaintBId, _stationPaintB);
            }
            return _stationMat;
        }

        // ------------------------------------------------------------------ per-owner materials (tune 1)
        //
        // Paint, ground light and night windows used to go on every hull renderer as a
        // MaterialPropertyBlock, and a renderer with a block leaves the SRP Batcher: every building,
        // slab, rover and ship was then drawn on the old path, each change of material between them
        // a SetPass call. They are all per world, per ship or per station, so each world and each
        // ship now has its own copy of the shared material with them set on it, and every hull draw
        // stays in the SRP Batcher (one SetPass call for a run of them, whatever their material).
        // Only a building going up keeps a block, for its construction cut (LongOrbit/ToonCut).

        /// <summary>This world's copy of the site material (slabs, buildings, scaffolds, platforms, rovers), made on first use.</summary>
        private Material SiteMat(BodyView bv)
        {
            if (bv.HullMat == null) bv.HullMat = new Material(_siteMat) { name = "Sites " + bv.Layout.Name };
            return bv.HullMat;
        }

        /// <summary>This world's copy of the working-glow material (producing buildings), made on first use.</summary>
        private Material SiteWorkMat(BodyView bv)
        {
            if (bv.WorkMat == null) bv.WorkMat = new Material(_siteWorkMat) { name = "Sites working " + bv.Layout.Name };
            return bv.WorkMat;
        }

        /// <summary>This world's dust apron material, made on first use; its colour follows the world's type and daylight.</summary>
        private Material WorldApronMat(BodyView bv)
        {
            if (bv.ApronMat == null)
            {
                bv.ApronMat = new Material(ApronMat(bv.ShownType)) { name = "Aprons " + bv.Layout.Name };
                bv.ApronDay = -1f;
            }
            return bv.ApronMat;
        }

        /// <summary>Destroys the per-world and per-ship materials (Rebuild: the objects using them go with the old root).</summary>
        private void ReleaseOwnerMaterials()
        {
            foreach (var bv in _bodies)
            {
                if (bv.HullMat != null) Destroy(bv.HullMat);
                if (bv.WorkMat != null) Destroy(bv.WorkMat);
                if (bv.ApronMat != null) Destroy(bv.ApronMat);
                bv.HullMat = bv.WorkMat = bv.ApronMat = null;
            }
            foreach (var view in _ships.Values)
                if (view.Mat != null) Destroy(view.Mat);
        }

        /// <summary>Paint, ground light and night windows on a per-owner hull material.</summary>
        private static void WriteLook(Material m, Color paintA, Color paintB, Color ground, Vector4 groundPos, float boost)
        {
            if (m == null) return;
            m.SetColor(PaintAId, paintA);
            m.SetColor(PaintBId, paintB);
            m.SetColor(GroundColorId, ground);
            m.SetVector(GroundPosId, groundPos);
            m.SetFloat(WindowBoostId, boost);
        }

        private Material FlareMat(int role)
        {
            int i = Mathf.Clamp(role, 0, 3);
            if (_flareMats[i] == null) _flareMats[i] = NewFlareMaterial(EngineColor((ShipRole)role));
            return _flareMats[i];
        }

        private Material StreakMat(int role)
        {
            int i = Mathf.Clamp(role, 0, 3);
            if (_streakMats[i] == null) _streakMats[i] = NewStreakMaterial(EngineColor((ShipRole)role));
            return _streakMats[i];
        }

        private Material PlumeMat(int role)
        {
            int i = Mathf.Clamp(role, 0, 3);
            if (_plumeMats[i] == null) _plumeMats[i] = NewPlumeMaterial(EngineColor((ShipRole)role));
            return _plumeMats[i];
        }

        private Material NewFlareMaterial(Color engine) { return NearFade(Glow(Additive(Color.Lerp(engine, Color.white, 0.55f), FlareIntensity, 2.5f))); }
        private Material NewStreakMaterial(Color engine) { return NearFade(Glow(Additive(Color.Lerp(engine, Color.white, 0.25f), StreakIntensity, 1.4f))); }

        /// <summary>Engine effects skimming the camera fade out instead of crossing the view as a beam.</summary>
        private static Material NearFade(Material m) { m.SetVector("_DepthFade", new Vector4(0.6f, 1.5f, 0f, 0f)); return m; }

        private Material NewPlumeMaterial(Color engine)
        {
            var m = Glow(Additive(engine, PlumeIntensity, 0f));
            m.SetFloat("_EdgeSoft", 1f);
            m.SetFloat("_Cull", 0f);
            return NearFade(m);
        }

        /// <summary>
        /// Puts one of the hardware's additive glows (engines, site rings, headlights, the selection
        /// ring, completion pulses) in <see cref="GlowQueue"/>, so they draw together in one run
        /// after the opaque world instead of scattered through the transparent queue.
        /// </summary>
        private static Material Glow(Material m)
        {
            m.renderQueue = GlowQueue;
            return m;
        }

        private Material NewApronMaterial(BodyType type)
        {
            var m = new Material(_app.AlphaMaterial);
            m.SetColor(BaseColorId, DustColor(type));
            m.SetFloat("_Cull", 0f);
            m.renderQueue = ApronQueue;
            return m;
        }

        private Material ApronMat(BodyType type)
        {
            Material m;
            if (!_apronMats.TryGetValue(type, out m) || m == null)
            {
                m = NewApronMaterial(type);
                _apronMats[type] = m;
            }
            return m;
        }

        private Material NewSiteRingMaterial()
        {
            var m = Glow(Additive(RingColor, RingIntensity, 0f));
            m.SetFloat("_Cull", 0f);
            return m;
        }

        private Material SiteRingMat()
        {
            if (_siteRingMat == null) _siteRingMat = NewSiteRingMaterial();
            return _siteRingMat;
        }

        private Material NewHeadlightMaterial() { return Glow(Additive(new Color(1f, 0.93f, 0.78f, 1f), HeadlightIntensity, 2.2f)); }

        private Material HeadlightMat()
        {
            if (_headlightMat == null) _headlightMat = NewHeadlightMaterial();
            return _headlightMat;
        }

        private static Color EngineColor(ShipRole role)
        {
            return role == ShipRole.Hauler ? EngineHauler : role == ShipRole.Research ? EngineResearch : EngineScout;
        }

        /// <summary>Dust of a world type: the apron under the buildings and the ground light on their undersides.</summary>
        private static Color DustColor(BodyType type)
        {
            switch (type)
            {
                case BodyType.Rocky: return new Color(0.42f, 0.36f, 0.31f, 0.6f);
                case BodyType.Desert: return new Color(0.66f, 0.50f, 0.33f, 0.6f);
                case BodyType.Frozen: return new Color(0.74f, 0.80f, 0.86f, 0.55f);
                case BodyType.Ocean: return new Color(0.40f, 0.42f, 0.36f, 0.55f);
                case BodyType.Volcanic: return new Color(0.20f, 0.15f, 0.14f, 0.65f);
                case BodyType.GasGiant: return new Color(0.62f, 0.52f, 0.42f, 0.5f);
                default: return new Color(0.42f, 0.40f, 0.38f, 0.55f);
            }
        }

        // ------------------------------------------------------------------ paint

        /// <summary>
        /// Two paint colours from a seed: a light main colour and a darker trim, both desaturated
        /// (value 0.45-0.65), so every colony and ship differs while all stay in one style. The
        /// trim sits near the main hue or, one time in four, opposite it.
        /// </summary>
        private static void PaintFor(ulong seed, out Color a, out Color b)
        {
            ulong h = Mix(seed);
            float hue = (h & 0xFFFF) / 65535f;
            float satA = Mathf.Lerp(0.04f, 0.18f, ((h >> 16) & 0xFF) / 255f);
            float valA = Mathf.Lerp(0.52f, 0.65f, ((h >> 24) & 0xFF) / 255f);
            ulong g = Mix(h ^ 0x9E3779B97F4A7C15UL);
            float shift = ((g >> 8) & 3) == 0 ? 0.5f : Mathf.Lerp(-0.1f, 0.1f, (g & 0xFF) / 255f);
            float hueB = Mathf.Repeat(hue + shift, 1f);
            float satB = Mathf.Lerp(0.10f, 0.28f, ((g >> 16) & 0xFF) / 255f);
            float valB = Mathf.Lerp(0.45f, 0.56f, ((g >> 24) & 0xFF) / 255f);
            a = Color.HSVToRGB(hue, satA, valA);
            b = Color.HSVToRGB(hueB, satB, valB);
        }

        /// <summary>SplitMix64 finaliser: a well-spread 64-bit hash.</summary>
        private static ulong Mix(ulong z)
        {
            z += 0x9E3779B97F4A7C15UL;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }

        private static void ColonyPaint(BodyView bv, out Color a, out Color b)
        {
            PaintFor((ulong)bv.Layout.VisualSeed * 2654435761UL + 0x51UL, out a, out b);
        }

        private void ShipPaint(int shipId, out Color a, out Color b)
        {
            PaintFor(((ulong)_app.Game.State.UniverseSeed << 20) ^ ((ulong)(uint)shipId * 40503UL + 0x5Bu), out a, out b);
        }

        /// <summary>The fallback look's block: the construction cut alone (LongOrbit/ToonCut reads it on both paths).</summary>
        private void WriteCutBlock(Renderer r, float cut)
        {
            if (r == null) return;
            _block.Clear();
            _block.SetFloat(BuildCutId, cut);
            r.SetPropertyBlock(_block);
        }

        /// <summary>Writes one renderer's block: paint, the ground below, the window boost and the construction cut.</summary>
        private void WriteBlock(Renderer r, Color paintA, Color paintB, Color ground, Vector4 groundPos, float boost, float cut)
        {
            if (r == null) return;
            _block.Clear();
            _block.SetColor(PaintAId, paintA);
            _block.SetColor(PaintBId, paintB);
            _block.SetColor(GroundColorId, ground);
            _block.SetVector(GroundPosId, groundPos);
            _block.SetFloat(WindowBoostId, boost);
            _block.SetFloat(BuildCutId, cut);
            r.SetPropertyBlock(_block);
        }

        // ------------------------------------------------------------------ sites

        /// <summary>
        /// True when this world's site furniture is drawn at far detail (see <see cref="UpdateSiteDetail"/>).
        /// Part of the site signature, so the sites are re-seated when it changes.
        /// </summary>
        private static bool SiteFar(BodyView bv)
        {
            return !bv.SitesNear;
        }

        /// <summary>
        /// Per frame, before the sites are seated: full detail on the focused world and on any world
        /// the camera is close to (a scripted or story shot framed near it: buildings over about 80 px
        /// tall), far detail everywhere else, so the system view keeps within its triangle budget.
        /// Between <see cref="SiteNearRadii"/> and <see cref="SiteFarRadii"/> world radii the detail
        /// stays as it was, so a slow zoom does not flip it back and forth.
        /// </summary>
        private void UpdateSiteDetail(BodyView bv, Camera cam)
        {
            bool near = _app != null && _app.FocusedBody == bv.Layout.Id;
            if (!near && cam != null)
            {
                float d = Vector3.Distance(cam.transform.position, bv.Root.position);
                near = d < (bv.SitesNear ? SiteFarRadii : SiteNearRadii) * ViewRadius(bv.Layout);
            }
            bv.SitesNear = near;
        }

        /// <summary>
        /// The furniture of one surface site: survey stakes on a locked site, a slab with a dust apron
        /// under a building (built or under construction), and only a pulsing ring on an empty site.
        /// </summary>
        private void AddSiteBase(BodyView bv, SiteView site, bool locked, bool hasFacility)
        {
            bool far = SiteFar(bv);
            if (locked)
            {
                var stakes = NewObject("Pad", site.Root, MeshFactory.Pad(true, far), SiteMat(bv));
                bv.Parts.Add(new HullPart { Renderer = stakes.GetComponent<MeshRenderer>() });
                return;
            }
            if (hasFacility)
            {
                site.HasPad = true;
                var pad = NewObject("Pad", site.Root, MeshFactory.Pad(false, far), SiteMat(bv));
                bv.Parts.Add(new HullPart { Renderer = pad.GetComponent<MeshRenderer>() });
                var apron = NewObject("Apron", site.Root, ApronMesh(far), WorldApronMat(bv));
                apron.transform.localPosition = new Vector3(0f, SiteSink + ApronLift, 0f);
                bv.Aprons.Add(apron.GetComponent<MeshRenderer>());
                return;
            }
            var ring = NewObject("Ring", site.Root, SiteRingMesh(), SiteRingMat());
            ring.transform.localPosition = new Vector3(0f, SiteSink + RingLift, 0f);
            site.Ring = ring.transform;
        }

        /// <summary>
        /// The facility on a site (surface slab or platform deck), standing on the deck, with its
        /// scaffold while it is built or upgraded. A first construction shows the finished model
        /// revealed from the ground up (the Toon shader's _BuildCut), so the cut follows the build
        /// time; an upgrade shows the current model in its scaffold.
        /// </summary>
        private void AddSiteModel(BodyView bv, SiteView site, Game game, Facility f)
        {
            bool building = f.Level == 0;
            int tier = building ? 1 : FacilityTierShown(f.Level);
            var mesh = MeshFactory.Facility(f.Type, tier, SiteFar(bv));
            // A building going up draws with LongOrbit/ToonCut (the reveal); the rest never clip.
            var model = NewObject("Model", site.Root, mesh, building && _siteCutMat != null ? _siteCutMat : SiteMat(bv));
            model.transform.localPosition = new Vector3(0f, DeckTop, 0f);
            // v0.31.0: tiers 4-6 stand a little larger (1.05, 1.10, 1.15 of the tier 3 model).
            model.transform.localScale = Vector3.one * (0.82f * MeshFactory.FacilityTierScale(tier));
            var renderer = model.GetComponent<MeshRenderer>();
            var part = new HullPart { Renderer = renderer };
            if (building)
            {
                Bounds b = mesh.bounds;
                part.Building = true;
                part.EndMs = f.UpgradeEndMs;
                part.StartMs = BuildStart(bv, site.Slot, game, f);
                part.CutMin = b.min.y;
                part.CutMax = b.max.y;
            }
            bv.Parts.Add(part);
            if (building || f.UpgradeEndMs > 0)
            {
                var scaffold = NewObject("Scaffold", model.transform, MeshFactory.UpgradeScaffold(SiteFar(bv)), SiteMat(bv));
                bv.Parts.Add(new HullPart { Renderer = scaffold.GetComponent<MeshRenderer>() });
            }
            if (f.Level > 0) site.Model = renderer;
        }

        /// <summary>
        /// When the first construction on a site began, for its reveal. The facility keeps only its
        /// end time, so the start is the end less the build time under today's research, taken the
        /// first time the build is seen and kept for the session: research that shortens builds and
        /// finishes during this one then cannot move the reveal back on a later re-seat. Never later
        /// than now, so a build seen for the first time after such research is never hidden.
        /// </summary>
        private long BuildStart(BodyView bv, int slot, Game game, Facility f)
        {
            long key = ((long)bv.Layout.Id << 8) | (uint)(slot & 0xFF);
            long start, end;
            if (_buildEnds.TryGetValue(key, out end) && end == f.UpgradeEndMs && _buildStarts.TryGetValue(key, out start)) return start;
            FacilityDef def;
            long length = game.Config.Facilities.TryGetValue(f.Type, out def) ? game.BuildMs(def, 1) : 0L;
            start = System.Math.Min(f.UpgradeEndMs - System.Math.Max(1L, length), _app.NowMs);
            _buildEnds[key] = f.UpgradeEndMs;
            _buildStarts[key] = start;
            return start;
        }

        /// <summary>
        /// Writes the footprints of the slabs on this world to its planet material, for the planet
        /// shader's contact shadows: exactly 8 entries (object-space unit direction, footprint radius
        /// in radians), unused ones zero, and the count. Only sites with a slab (a building) count:
        /// an empty or locked site has nothing standing on it. Orbital platforms have none.
        /// </summary>
        private static void WriteSiteData(BodyView bv)
        {
            int n = 0;
            for (int i = 0; i < SiteDataBuffer.Length; i++) SiteDataBuffer[i] = Vector4.zero;
            foreach (var site in bv.Sites)
            {
                if (n >= SiteDataBuffer.Length) break;
                if (site.Orbital || !site.HasPad) continue;
                Vector3 d = site.LocalDir.normalized;
                SiteDataBuffer[n++] = new Vector4(d.x, d.y, d.z, 0.5f * SiteScale + 0.005f);
            }
            if (bv.Mat == null) return;
            bv.Mat.SetVectorArray(SiteDataId, SiteDataBuffer);
            bv.Mat.SetFloat(SiteCountId, n);
        }

        /// <summary>Cosine of the sun's angle above the horizon at the colony centre: 1 noon, 0 the terminator, below 0 night.</summary>
        private static float SunDot(BodyView bv)
        {
            Vector3 n = bv.Globe.rotation * bv.ColonyDir;
            Vector3 toSun = -bv.Root.position;
            if (toSun.sqrMagnitude < 1e-8f) return 1f;
            return Vector3.Dot(n, toSun.normalized);
        }

        /// <summary>How far the sun is at the colony, for the scripted day and night shots: see <see cref="SunDot"/>. 0 when the world is not shown.</summary>
        public float SunAtColony(int bodyId)
        {
            var v = FindView(bodyId);
            return v != null ? SunDot(v) : 0f;
        }

        /// <summary>
        /// Per frame: the blocks of every hull renderer on this world (sites, platforms, rovers),
        /// and the aprons' daylight. On the fallback look (Low quality, no art) only the buildings
        /// going up get a block, with their cut: the rest have none and stay SRP-batched.
        /// </summary>
        private void UpdateHullBlocks(BodyView bv, long nowMs)
        {
            if (bv.Parts.Count == 0) return;
            float sun = SunDot(bv);
            UpdateAprons(bv, sun);
            // The working glow breathes on this world's copy as on the shared material.
            if (bv.WorkMat != null) bv.WorkMat.SetFloat(EmissionId, _workEmission);
            if (_hullProfile != 1)
            {
                foreach (var part in bv.Parts)
                    if (part.Building) WriteCutBlock(part.Renderer, BuildCutAt(part, nowMs));
                return;
            }
            if (!bv.PaintKnown)
            {
                ColonyPaint(bv, out bv.PaintA, out bv.PaintB);
                bv.PaintKnown = true;
            }
            Vector3 c = bv.Root.position;
            // Surface parts also lose the sun below their horizon; platforms in orbit do not.
            var groundPos = new Vector4(c.x, c.y, c.z, bv.Orbital ? GroundNear : GroundSurface);
            Color ground = DustColor(bv.ShownType);
            ground.a = 1f;
            float night = Smooth(Mathf.InverseLerp(0.15f, -0.25f, sun));
            float boost = Mathf.Lerp(1f, WindowBoostNight, night);
            // On the world's own materials (no blocks: the SRP Batcher keeps them), and in the
            // block of a building going up, with its cut.
            WriteLook(bv.HullMat, bv.PaintA, bv.PaintB, ground, groundPos, boost);
            WriteLook(bv.WorkMat, bv.PaintA, bv.PaintB, ground, groundPos, boost);
            foreach (var part in bv.Parts)
                if (part.Building) WriteBlock(part.Renderer, bv.PaintA, bv.PaintB, ground, groundPos, boost, BuildCutAt(part, nowMs));
        }

        /// <summary>The reveal height of a building going up, from its build progress (WorldView.Progress).</summary>
        private static float BuildCutAt(HullPart part, long nowMs)
        {
            return Mathf.Lerp(part.CutMin, part.CutMax, Progress(part.StartMs, part.EndMs, nowMs));
        }

        /// <summary>
        /// The dust aprons follow the colony's daylight (the apron material is unlit): full colour by
        /// day, down to <see cref="ApronNight"/> at night, so no lit disc sits round a building in the
        /// dark. Written only when the light has moved on (the world turns slowly). Both quality levels.
        /// </summary>
        private void UpdateAprons(BodyView bv, float sun)
        {
            if (bv.Aprons.Count == 0 || bv.ApronMat == null) return;
            float day = Smooth(Mathf.InverseLerp(-0.25f, 0.3f, sun));
            if (bv.ApronDay >= 0f && Mathf.Abs(day - bv.ApronDay) < 0.01f) return;
            bv.ApronDay = day;
            // On the world's own apron material (a block would take the aprons off the SRP Batcher).
            bv.ApronMat.SetColor(BaseColorId, ApronColor(bv.ShownType, day));
        }

        private static Color ApronColor(BodyType type, float day)
        {
            Color c = DustColor(type);
            float k = Mathf.Lerp(ApronNight, 1f, day);
            return new Color(c.r * k, c.g * k, c.b * k, c.a);
        }

        /// <summary>Per frame: the empty-site rings breathe (steady under Reduced motion).</summary>
        private void UpdateSiteRings()
        {
            if (_siteRingMat == null) return;
            float wave = Settings.ReducedMotion ? 0f : Mathf.Sin(Time.unscaledTime * Mathf.PI * 2f / RingPulseSeconds);
            _siteRingMat.SetFloat(IntensityId, RingIntensity + RingSwing * wave);
        }

        // ------------------------------------------------------------------ ships and the station

        /// <summary>Frozen nozzle exits per ship role (mesh units, before the ship's scale): centre xyz, radius w.</summary>
        private static Vector4[] Nozzles(ShipRole role)
        {
            switch (role)
            {
                case ShipRole.Hauler: return new[] { new Vector4(0.10f, 0f, -0.60f, 0.05f), new Vector4(-0.10f, 0f, -0.60f, 0.05f) };
                case ShipRole.Research: return new[] { new Vector4(0f, 0f, -0.52f, 0.07f) };
                default: return new[] { new Vector4(0f, 0f, -0.45f, 0.09f) };
            }
        }

        /// <summary>Adds the engine flares, streaks and plumes at the ship's nozzles. They are children of the ship, so its scale applies.</summary>
        private List<EngineFx> AddEngines(Transform ship, ShipRole role, Material flare, Material streak, Material plume)
        {
            var list = new List<EngineFx>();
            foreach (var n in Nozzles(role))
            {
                var at = new Vector3(n.x, n.y, n.z);
                var fx = new EngineFx { Radius = n.w };
                fx.Flare = NewObject("Flare", ship, MeshFactory.GlowQuad(), flare).transform;
                fx.Flare.localPosition = at;
                fx.Flare.localScale = Vector3.one * (n.w * FlareSize);
                fx.Streak = NewObject("Streak", ship, StreakMesh(), streak).transform;
                fx.Streak.localPosition = at;
                fx.Streak.localScale = Vector3.one * (n.w * StreakSize);
                fx.Plume = NewObject("Plume", ship, PlumeMesh(), plume).transform;
                fx.Plume.localPosition = at;
                fx.Plume.localScale = new Vector3(n.w * PlumeWidth, n.w * PlumeWidth, PlumeMin);
                list.Add(fx);
            }
            return list;
        }

        /// <summary>
        /// Per frame: engines show while they fire. Flares and streaks face the camera; the plume
        /// (High quality only) lengthens with speed and flickers unless motion is reduced.
        /// </summary>
        private void TickEngines(ShipView view, bool firing, Vector3 move, Camera cam)
        {
            if (view.Engines == null) return;
            float dt = Time.unscaledDeltaTime;
            float dist = move.magnitude;
            if (dt > 0f && dist <= EngineJump) view.Speed = Mathf.Lerp(view.Speed, dist / dt, 0.1f);
            bool plume = firing && !(Shader.GetGlobalFloat(ArtCatalog.QualityId) < 0.5f);
            float motion = Settings.ReducedMotion ? 0f : 1f;
            float length = Mathf.Lerp(PlumeMin, PlumeMax, Mathf.Clamp01(view.Speed / PlumeFullSpeed));
            length *= 1f + PlumeFlicker * motion * Mathf.Sin(Time.unscaledTime * 31f + view.ShipId * 1.7f);
            Quaternion face = cam != null ? cam.transform.rotation : Quaternion.identity;
            foreach (var fx in view.Engines)
            {
                SetShown(fx.Flare, firing);
                SetShown(fx.Streak, firing);
                SetShown(fx.Plume, plume);
                if (!firing) continue;
                fx.Flare.rotation = face;
                fx.Streak.rotation = face;
                if (plume) fx.Plume.localScale = new Vector3(fx.Radius * PlumeWidth, fx.Radius * PlumeWidth, length);
            }
        }

        private static void SetShown(Transform t, bool show)
        {
            if (t != null && t.gameObject.activeSelf != show) t.gameObject.SetActive(show);
        }

        /// <summary>
        /// Per frame: a ship far from the camera (the system view) is drawn with its far-detail mesh,
        /// a close one with the full model; between the two distances it keeps the one it has.
        /// </summary>
        private void UpdateShipDetail(ShipView view, Camera cam)
        {
            if (view.Filter == null || cam == null) return;
            float d = Vector3.Distance(cam.transform.position, view.Root.position);
            bool far = d > (view.Far ? ShipNearDistance : ShipFarDistance);
            if (far == view.Far && view.Filter.sharedMesh != null) return;
            view.Far = far;
            view.Filter.sharedMesh = MeshFactory.Ship(view.Role, far);
        }

        /// <summary>Per frame: a ship's block, with the nearest world below it for the ground light when one is close.</summary>
        private void UpdateShipBlock(ShipView view)
        {
            if (view.Mat == null || _hullProfile != 1) return;   // the fallback reads nothing from it
            Vector3 p = view.Root.position;
            BodyView near = null;
            float best = float.MaxValue;
            foreach (var bv in _bodies)
            {
                float r = ViewRadius(bv.Layout);
                float gap = Vector3.Distance(p, bv.Root.position) - r;
                if (gap < r * 3f + 0.8f && gap < best) { best = gap; near = bv; }
            }
            Color ground = new Color(0.08f, 0.07f, 0.06f, 0f);
            Vector4 groundPos = Vector4.zero;
            if (near != null)
            {
                ground = DustColor(near.ShownType);
                ground.a = 1f;
                Vector3 c = near.Root.position;
                groundPos = new Vector4(c.x, c.y, c.z, GroundNear);
            }
            // On the ship's own material: a block would take it off the SRP Batcher.
            WriteLook(view.Mat, view.PaintA, view.PaintB, ground, groundPos, 1f);
        }

        /// <summary>
        /// The station's paint on its material (model and scaffold share it; set once per build: it
        /// never changes ground or night). The fallback look reads none of it.
        /// </summary>
        private void ApplyStationBlocks()
        {
            WriteLook(_stationMat, _stationPaintA, _stationPaintB, new Color(0.08f, 0.07f, 0.06f, 0f), Vector4.zero, 1f);
        }

        /// <summary>Where a ship is drawn and which way it points, for the scripted close-up; false when it is not shown.</summary>
        public bool ShipWorld(int shipId, out Vector3 position, out Vector3 forward)
        {
            ShipView view;
            if (_ships.TryGetValue(shipId, out view) && view.Root != null && view.Root.gameObject.activeInHierarchy)
            {
                position = view.Root.position;
                forward = view.Root.forward;
                return true;
            }
            position = Vector3.zero;
            forward = Vector3.forward;
            return false;
        }

        /// <summary>Scripted art shots only: show the station at this tier (1-5), or 0 for its real tier.</summary>
        public void ShowStationTier(int tier)
        {
            _stationTierOverride = Mathf.Clamp(tier, 0, MeshFactory.StationTierMax);
            if (_stationFilter == null) return;
            _stationTier = 0;   // the next UpdateStationLook puts the right mesh on
        }

        /// <summary>
        /// Scripted art shots only (v0.31.0): show every built facility at this tier (1-6), or 0 for
        /// its own. The site signature carries it, so the sites are re-seated at once.
        /// </summary>
        public void ShowFacilityTier(int tier)
        {
            _facilityTierOverride = Mathf.Clamp(tier, 0, MeshFactory.FacilityTierMax);
            foreach (var bv in _bodies) bv.SiteSignature = null;
        }

        /// <summary>
        /// For the scripted checks (v0.31.0, facility tiers 4-6): true when no two built models on a
        /// surface world stand over each other. Each model's footprint is the circle round its mesh's
        /// x-z bounds at its drawn scale, in radians of the unit globe; two sites are clear when the
        /// angle between them is more than the two radii. <paramref name="detail"/> names the closest
        /// pair and the largest footprint.
        /// </summary>
        public bool SiteFootprintsClear(int bodyId, out string detail)
        {
            detail = "world not drawn";
            var bv = FindView(bodyId);
            if (bv == null || bv.Orbital) return false;
            var dirs = new List<Vector3>();
            var radii = new List<float>();
            var slots = new List<int>();
            foreach (var site in bv.Sites)
            {
                if (site.Model == null) continue;
                var filter = site.Model.GetComponent<MeshFilter>();
                if (filter == null || filter.sharedMesh == null) continue;
                Bounds b = filter.sharedMesh.bounds;
                float half = Mathf.Sqrt(Mathf.Max(Mathf.Abs(b.min.x), Mathf.Abs(b.max.x)) * Mathf.Max(Mathf.Abs(b.min.x), Mathf.Abs(b.max.x))
                                      + Mathf.Max(Mathf.Abs(b.min.z), Mathf.Abs(b.max.z)) * Mathf.Max(Mathf.Abs(b.min.z), Mathf.Abs(b.max.z)));
                radii.Add(half * site.Model.transform.localScale.x * site.Root.localScale.x);
                dirs.Add(site.LocalDir.normalized);
                slots.Add(site.Slot);
            }
            if (dirs.Count < 2) { detail = dirs.Count + " built models"; return dirs.Count > 0; }
            float worstGap = float.MaxValue, largest = 0f;
            string pair = "";
            foreach (float r in radii) largest = Mathf.Max(largest, r);
            for (int i = 0; i < dirs.Count; i++)
                for (int j = i + 1; j < dirs.Count; j++)
                {
                    float angle = Mathf.Acos(Mathf.Clamp(Vector3.Dot(dirs[i], dirs[j]), -1f, 1f));
                    float gap = angle - radii[i] - radii[j];
                    if (gap < worstGap) { worstGap = gap; pair = "sites " + (slots[i] + 1) + " and " + (slots[j] + 1); }
                }
            detail = dirs.Count + " models, closest " + pair + " with " + worstGap.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture)
                     + " rad to spare, largest footprint " + largest.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture) + " rad";
            return worstGap > 0f;
        }

        /// <summary>The visual tier a built facility at <paramref name="level"/> is drawn at: its level's, unless an art shot asked for another.</summary>
        private int FacilityTierShown(int level)
        {
            return _facilityTierOverride > 0 ? _facilityTierOverride : MeshFactory.FacilityTier(level);
        }

        /// <summary>The headlights at the front of a rover (camera-facing sprites, turned in PlaceRover).</summary>
        private Transform[] AddHeadlights(Transform rover, Material mat)
        {
            var lights = new Transform[HeadlightPoints.Length];
            for (int i = 0; i < lights.Length; i++)
            {
                lights[i] = NewObject("Headlight", rover, MeshFactory.GlowQuad(), mat).transform;
                lights[i].localPosition = HeadlightPoints[i];
                lights[i].localScale = Vector3.one * HeadlightSize;
            }
            return lights;
        }

        // ------------------------------------------------------------------ colony close-up framing

        /// <summary>
        /// Centre of the colony's ring of sites (slots 0-4; the outer site of a terraformed world is
        /// left out) as a unit direction in the globe frame.
        /// </summary>
        private static Vector3 SiteCentroid(BodyView bv, int count)
        {
            Vector3 sum = Vector3.zero;
            int ring = Mathf.Clamp(count, 1, 5);
            for (int s = 0; s < ring; s++) sum += SlotDir(bv.ColonyDir, s);
            return sum.sqrMagnitude > 1e-8f ? sum.normalized : bv.ColonyDir;
        }

        /// <summary>A frame on the globe at <paramref name="normal"/>: up is the normal, forward points north along the ground.</summary>
        private static Quaternion SurfaceBasis(Vector3 normal)
        {
            Vector3 north = Vector3.ProjectOnPlane(Vector3.up, normal);
            if (north.sqrMagnitude < 1e-4f) north = Vector3.ProjectOnPlane(Vector3.forward, normal);
            return Quaternion.LookRotation(north.normalized, normal);
        }

        /// <summary>
        /// The band the HUD leaves free (Hud.FreeBandPixels) in viewport units: +1 the top of the
        /// screen, -1 the bottom. A default band until the HUD has a layout, or when what it reports
        /// is the whole screen or a sliver (an overlay is up).
        /// </summary>
        private void BandNdc(out float top, out float bottom)
        {
            float h = Screen.height;
            var hud = _app.Hud;
            Vector2 band = hud != null && h > 1f ? hud.FreeBandPixels() : new Vector2(0f, h);
            bool usable = h > 1f && band.y - band.x >= MinBandShare * h && !(band.x <= 0.5f && band.y >= h - 0.5f);
            if (!usable) band = new Vector2(DefaultBandTop * h, DefaultBandBottom * h);
            float hh = Mathf.Max(h, 1f);
            top = 1f - 2f * band.x / hh;
            bottom = 1f - 2f * band.y / hh;
        }

        /// <summary>
        /// The camera distance at which <paramref name="points"/> (world space), seen from
        /// <paramref name="target"/> along <paramref name="rot"/> as CameraRig.Apply places the
        /// camera, span <see cref="BandFill"/> of the band's height and no more than
        /// <see cref="BandWidthFill"/> of the screen's half-width, and the lift that centres them
        /// in the band. Iterated on the perspective projection: a few passes converge.
        /// </summary>
        private float FitToBand(Vector3 target, Quaternion rot, List<Vector3> points, float start, float bandTop, float bandBottom, out float lift)
        {
            var cam = _app.Cam;
            float tanHalf = Mathf.Tan((cam != null ? cam.fieldOfView : 50f) * 0.5f * Mathf.Deg2Rad);
            float aspect = cam != null && cam.aspect > 0.01f ? cam.aspect : 0.5625f;
            float bandHeight = Mathf.Max(0.05f, bandTop - bandBottom);
            float bandMid = (bandTop + bandBottom) * 0.5f;
            // Distance and lift together: the lift moves the camera, not just the picture, so the
            // perspective (and the span) changes with it.
            float d = Mathf.Max(start, 0.01f), lo, hi, wide;
            lift = bandMid;
            for (int i = 0; i < 10; i++)
            {
                BandExtent(target, rot, points, d, lift, tanHalf, aspect, out lo, out hi, out wide);
                float grow = Mathf.Max((hi - lo) / (BandFill * bandHeight), wide / BandWidthFill);
                if (float.IsNaN(grow) || float.IsInfinity(grow) || grow <= 0f) break;
                d *= Mathf.Clamp(grow, 0.5f, 2f);
                BandExtent(target, rot, points, d, lift, tanHalf, aspect, out lo, out hi, out wide);
                lift += bandMid - (lo + hi) * 0.5f;
            }
            if (float.IsNaN(lift) || float.IsInfinity(lift)) lift = bandMid;
            return d;
        }

        /// <summary>Vertical range (viewport units) and widest |x| (share of the half-width) of the points for a camera placed as CameraRig.Apply places it.</summary>
        private static void BandExtent(Vector3 target, Quaternion rot, List<Vector3> points, float d, float lift, float tanHalf, float aspect,
                                       out float lo, out float hi, out float wide)
        {
            Vector3 f = rot * Vector3.forward, u = rot * Vector3.up, r = rot * Vector3.right;
            Vector3 eye = target - f * d - u * (d * tanHalf * lift);
            lo = float.MaxValue; hi = float.MinValue; wide = 0f;
            foreach (var p in points)
            {
                Vector3 v = p - eye;
                // A point at or behind the camera counts as very large, which pushes the camera back.
                float z = Mathf.Max(Vector3.Dot(v, f), d * 0.05f);
                float y = Vector3.Dot(v, u) / (z * tanHalf);
                lo = Mathf.Min(lo, y);
                hi = Mathf.Max(hi, y);
                wide = Mathf.Max(wide, Mathf.Abs(Vector3.Dot(v, r)) / (z * tanHalf * aspect));
            }
            if (points.Count == 0) { lo = hi = 0f; }
        }

        /// <summary>
        /// Points the colony close-up keeps in the band (world space): every site on the ground and
        /// at the top of the tallest building, the rims of the pads, and the top of the globe's limb
        /// as the camera will see it, so its curve shows against space.
        /// </summary>
        private void SurfaceFitPoints(BodyView view, int count, Quaternion rot, float distance)
        {
            _fitPoints.Clear();
            float r = ViewRadius(view.Layout);
            float pad = 0.5f * SiteScale;
            for (int s = 0; s < count; s++)
            {
                Vector3 dir = SlotDir(view.ColonyDir, s);
                float ground = MeshFactory.SurfaceRadius(view.ShownType, view.Layout.VisualSeed, dir);
                Vector3 east = Vector3.Cross(Vector3.up, dir);
                east = east.sqrMagnitude > 1e-6f ? east.normalized : Vector3.right;
                Vector3 north = Vector3.Cross(dir, east);
                _fitPoints.Add(view.Globe.TransformPoint(dir * (ground + SurfaceFitHeight * SiteScale)));
                _fitPoints.Add(view.Globe.TransformPoint(dir * ground + east * pad));
                _fitPoints.Add(view.Globe.TransformPoint(dir * ground - east * pad));
                _fitPoints.Add(view.Globe.TransformPoint(dir * ground + north * pad));
                _fitPoints.Add(view.Globe.TransformPoint(dir * ground - north * pad));
            }
            // The limb's highest point from where the camera will stand (orthographic estimate).
            Vector3 centre = view.Root.position;
            Vector3 toEye = -(rot * Vector3.forward);
            Vector3 up = rot * Vector3.up;
            Vector3 limbDir = up - toEye * Vector3.Dot(up, toEye);
            if (limbDir.sqrMagnitude > 1e-6f)
            {
                float eye = Mathf.Max(distance + r, r * 1.05f);
                float a = Mathf.Acos(Mathf.Clamp(r / eye, -1f, 1f));
                _fitPoints.Add(centre + (toEye * Mathf.Cos(a) + limbDir.normalized * Mathf.Sin(a)) * r);
            }
        }

        /// <summary>
        /// Fits the focused world's view to the band: the colony close-up (its sites, building
        /// heights and the limb) or the orbital platforms (their whole orbit). Sets the rig's
        /// distance and limits and remembers the fit for <see cref="FollowBand"/>.
        /// </summary>
        private void FitView(BodyView view, float bandTop, float bandBottom)
        {
            var rig = _app.Rig;
            float r = ViewRadius(view.Layout);
            float lift;
            if (view.Orbital || Game.IsOrbital(_app.Game.FindBody(view.Layout.Id)))
            {
                Quaternion rot = Quaternion.Euler(rig.Pitch, rig.Yaw, 0f);
                PlatformFitPoints(view);
                _fitDistance = Mathf.Clamp(FitToBand(view.Root.position, rot, _fitPoints, r * 11f, bandTop, bandBottom, out lift), r * 6f, r * 30f);
                rig.Distance = _fitDistance;
                rig.MinDistance = Mathf.Min(r * 3.2f, _fitDistance);
                rig.MaxDistance = Mathf.Max(r * 11f, _fitDistance * 1.4f);
            }
            else
            {
                var colony = _app.Game.FindColonyOnBody(view.Layout.Id);
                int count = colony != null ? _app.Game.ColonySites(colony) : 5;
                float ground = MeshFactory.SurfaceRadius(view.ShownType, view.Layout.VisualSeed, _surfaceDir);
                Vector3 target = view.Globe.TransformPoint(_surfaceDir * (ground + SurfaceTargetLift * SiteScale));
                Quaternion rot = view.Globe.rotation * _surfaceBasis * Quaternion.Euler(rig.Pitch, rig.Yaw, 0f);
                // Two passes: the limb point depends on the distance.
                float d = r * 4.5f;
                for (int pass = 0; pass < 2; pass++)
                {
                    SurfaceFitPoints(view, count, rot, d);
                    d = FitToBand(target, rot, _fitPoints, d, bandTop, bandBottom, out lift);
                }
                SurfaceFitPoints(view, count, rot, d);
                _fitDistance = Mathf.Clamp(FitToBand(target, rot, _fitPoints, d, bandTop, bandBottom, out lift), r * 1.6f, r * 12f);
                // The fitted distance is the close-up: up to it the view is the surface framing.
                rig.SurfaceDistance = _fitDistance;
                rig.Distance = _fitDistance;
                rig.MinDistance = _fitDistance * 0.55f;
                rig.MaxDistance = Mathf.Max(r * 11f, _fitDistance * 2f);
            }
            _fitBody = view.Layout.Id;
            _fitBandHeight = bandTop - bandBottom;
            lift = Mathf.Clamp(lift, -0.4f, 0.9f);
            _fitOffset = (bandTop + bandBottom) * 0.5f - lift;
            rig.Lift = lift;
        }

        /// <summary>
        /// Per frame on a focused world: the lift keeps the fitted view centred in the band as the
        /// HUD changes (a site menu, a hint, a toast); for <see cref="RefitSeconds"/> after the focus,
        /// while the player has not zoomed, a band of another height refits the distance too (the
        /// colony sheet is laid out a frame or two after the focus).
        /// </summary>
        private void FollowBand(BodyView view)
        {
            var rig = _app.Rig;
            float top, bottom;
            BandNdc(out top, out bottom);
            if (_fitBody != view.Layout.Id) { FitView(view, top, bottom); return; }
            bool untouched = Mathf.Abs(rig.Distance - _fitDistance) <= 1e-4f * Mathf.Max(1f, _fitDistance);
            if (untouched && Time.realtimeSinceStartup < _fitUntil && Mathf.Abs((top - bottom) - _fitBandHeight) > 0.01f)
            {
                FitView(view, top, bottom);
                return;
            }
            rig.Lift = Mathf.Clamp((top + bottom) * 0.5f - _fitOffset, -0.4f, 0.9f);
        }

        /// <summary>Starts a new band fit of a world (OnFocusChanged): fitted now and followed for <see cref="RefitSeconds"/>.</summary>
        private void BeginFit(BodyView view)
        {
            _fitBody = -1;
            _fitUntil = Time.realtimeSinceStartup + RefitSeconds;
            float top, bottom;
            BandNdc(out top, out bottom);
            FitView(view, top, bottom);
        }

        /// <summary>
        /// Default yaw in the surface frame: the camera stands with the sun <see cref="SunSideAngle"/>
        /// degrees to one side of it (which side comes from the world's seed), looking away from the
        /// sun, so the buildings are lit three-quarters on and the night side shows beyond them.
        /// </summary>
        private float SurfaceYaw(BodyView bv, Quaternion basis)
        {
            Vector3 toSun = -bv.Root.position;
            if (toSun.sqrMagnitude < 1e-8f) toSun = Vector3.forward;
            Vector3 local = Quaternion.Inverse(bv.Globe.rotation * basis) * toSun.normalized;
            float sunAzimuth = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg;
            float side = (bv.Layout.VisualSeed & 1) == 0 ? 1f : -1f;
            return sunAzimuth + side * SunSideAngle - 180f;
        }

        /// <summary>Sets up the surface framing over a colony (OnFocusChanged).</summary>
        private void FrameSurface(BodyView view)
        {
            var rig = _app.Rig;
            var game = _app.Game;
            var colony = game.FindColonyOnBody(view.Layout.Id);
            int count = colony != null ? game.ColonySites(colony) : 5;
            _surfaceBody = view.Layout.Id;
            _surfaceDir = SiteCentroid(view, count);
            _surfaceBasis = SurfaceBasis(_surfaceDir);
            rig.Surface = true;
            rig.GlobePitch = SurfaceGlobePitch;
            rig.MinPitch = 15f; rig.MaxPitch = 75f;
            rig.Pitch = SurfacePitch;
            rig.Yaw = SurfaceYaw(view, _surfaceBasis);
            PlaceSurfaceTarget(view);
            BeginFit(view);   // distance, limits and lift from the band the HUD leaves free
        }

        /// <summary>Per frame in the surface framing: target, frame and globe follow the spinning world; distance and lift follow the HUD's band.</summary>
        private void UpdateSurfaceCamera(BodyView view)
        {
            PlaceSurfaceTarget(view);
            FollowBand(view);
        }

        /// <summary>The surface framing's target, frame and globe centre for this moment of the world's spin.</summary>
        private void PlaceSurfaceTarget(BodyView view)
        {
            var rig = _app.Rig;
            float ground = MeshFactory.SurfaceRadius(view.ShownType, view.Layout.VisualSeed, _surfaceDir);
            rig.Target = view.Globe.TransformPoint(_surfaceDir * (ground + SurfaceTargetLift * SiteScale));
            rig.GlobeCentre = view.Root.position;
            rig.SurfaceFrame = view.Globe.rotation * _surfaceBasis;
            rig.FrameYaw = view.Globe.localRotation.eulerAngles.y;
        }

        // ------------------------------------------------------------------ meshes

        private static Mesh HardwareMesh(string key, System.Func<Mesh> build)
        {
            Mesh m;
            if (HardwareMeshes.TryGetValue(key, out m) && m != null) return m;
            m = build();
            HardwareMeshes[key] = m;
            return m;
        }

        /// <summary>
        /// Engine plume: two crossed quads from the nozzle (origin) back to z = -1, half-width 1
        /// tapering to 0.2, fading out along the length. White: the material tints it. Unit size,
        /// scaled per nozzle (width) and per frame (length).
        /// </summary>
        private static Mesh PlumeMesh()
        {
            return HardwareMesh("plume", () =>
            {
                const int segments = 4;
                var mb = new MeshBuilder();
                for (int k = 0; k < segments; k++)
                {
                    float z0 = -(float)k / segments, z1 = -(float)(k + 1) / segments;
                    var centre = new Vector3(0f, 0f, (z0 + z1) * 0.5f);
                    var along = new Vector3(0f, 0f, (z1 - z0) * 0.5f);
                    mb.UvQuad(centre, along, Vector3.right, Color.white);
                    mb.UvQuad(centre, along, Vector3.up, Color.white);
                }
                var mesh = mb.ToMesh("Engine plume");
                var v = mesh.vertices;
                var c = new Color[v.Length];
                for (int i = 0; i < v.Length; i++)
                {
                    float t = Mathf.Clamp01(-v[i].z);
                    float w = Mathf.Lerp(1f, 0.2f, t);
                    v[i].x *= w;
                    v[i].y *= w;
                    c[i] = new Color(1f, 1f, 1f, 0.9f * Mathf.Pow(1f - t, 1.5f));
                }
                mesh.vertices = v;
                mesh.colors = c;
                mesh.RecalculateBounds();
                return mesh;
            });
        }

        /// <summary>A long thin quad for the anamorphic streak through an engine flare (1 by 0.08, 0..1 UVs, soft-disc material).</summary>
        private static Mesh StreakMesh()
        {
            return HardwareMesh("streak", () =>
            {
                var mb = new MeshBuilder();
                mb.UvQuad(Vector3.zero, Vector3.right * 0.5f, Vector3.up * 0.04f, Color.white);
                return mb.ToMesh("Engine streak");
            });
        }

        /// <summary>
        /// Dust apron round a slab, radius 1 site unit before scaling: opaque-ish in the middle
        /// (hidden under the slab), fading to nothing at the rim, dished to follow the globe's curve
        /// (the unit globe has radius 1 / SiteScale in site units). 112 triangles; 32 at far detail.
        /// </summary>
        private static Mesh ApronMesh(bool far)
        {
            return HardwareMesh(far ? "apron:far" : "apron", () =>
            {
                var mb = new MeshBuilder();
                Color mid = new Color(1f, 1f, 1f, 0.85f), edge = new Color(1f, 1f, 1f, 0f);
                int segments = far ? 8 : 28;
                mb.Annulus(0f, 0.6f * ApronRadius, segments, mid, mid);
                mb.Annulus(0.6f * ApronRadius, ApronRadius, segments, mid, edge);
                var mesh = mb.ToMesh("Site apron");
                var v = mesh.vertices;
                for (int i = 0; i < v.Length; i++) v[i].y -= (v[i].x * v[i].x + v[i].z * v[i].z) * SiteScale * 0.5f;
                mesh.vertices = v;
                mesh.RecalculateBounds();
                return mesh;
            });
        }

        /// <summary>
        /// The ring that marks an empty building site: a thin line round where the pad will stand
        /// (radius 0.4 site units, 0.06 wide, fading in from its inner edge), not a wide band.
        /// </summary>
        private static Mesh SiteRingMesh()
        {
            return MeshFactory.Ring(0.34f, 0.4f, new Color(1f, 1f, 1f, 0f), Color.white);
        }

        // ------------------------------------------------------------------ hull mesh pre-bake

        private int _prebakeNext;

        /// <summary>
        /// After Ready, one hull mesh per frame, so none of them bakes its occlusion in the frame that
        /// first needs it (a system switch seats every colony at once; an upgrade swaps a model in):
        /// every facility type and tier at both details, the station tiers, platforms, pads, rovers,
        /// ships and scaffolds. A mesh already made costs a lookup. About 70 frames, once per run.
        /// </summary>
        private void PrebakeHullMeshes()
        {
            if (_prebakeNext < 0 || _app == null || !_app.Ready || WarmingUp) return;
            if (!PrebakeOne(_prebakeNext++)) _prebakeNext = -1;
        }

        /// <summary>Makes hull mesh number <paramref name="i"/> of the pre-bake list; false past its end.</summary>
        private static bool PrebakeOne(int i)
        {
            // Facilities: 7 types (the construction site is FacilityType.None) x 3 tiers x 2 details,
            // tier 1 first (new buildings), far before near (the system view comes first).
            const int types = 7, facilities = types * 3 * 2;
            if (i < facilities)
            {
                int tier = 1 + i / (types * 2), rest = i % (types * 2);
                var type = (FacilityType)(rest % types);
                if (type == FacilityType.None && tier > 1) return true;   // one look: tier 1 only
                MeshFactory.Facility(type, tier, rest < types);
                return true;
            }
            i -= facilities;
            switch (i)
            {
                case 0: MeshFactory.Pad(false, true); return true;
                case 1: MeshFactory.Pad(true, true); return true;
                case 2: MeshFactory.Pad(false, false); return true;
                case 3: MeshFactory.Pad(true, false); return true;
                case 4: MeshFactory.Rover(true); return true;
                case 5: MeshFactory.Rover(false); return true;
                case 6: MeshFactory.OrbitalPlatform(false, true); return true;
                case 7: MeshFactory.OrbitalPlatform(true, true); return true;
                case 8: MeshFactory.OrbitalPlatform(false, false); return true;
                case 9: MeshFactory.OrbitalPlatform(true, false); return true;
                case 10: MeshFactory.UpgradeScaffold(true); MeshFactory.UpgradeScaffold(false); return true;
                case 11: MeshFactory.StationScaffold(); return true;
                case 12: MeshFactory.Station(1); return true;
                case 13: MeshFactory.Station(2); return true;
                case 14: MeshFactory.Station(3); return true;
                case 15: MeshFactory.Ship(ShipRole.Scout, true); MeshFactory.Ship(ShipRole.Scout, false); return true;
                case 16: MeshFactory.Ship(ShipRole.Hauler, true); MeshFactory.Ship(ShipRole.Hauler, false); return true;
                case 17: MeshFactory.Ship(ShipRole.Research, true); MeshFactory.Ship(ShipRole.Research, false); return true;
                default: return false;
            }
        }

        // ------------------------------------------------------------------ warm-up

        /// <summary>
        /// Warm-up objects for the hardware look (called at the end of BeginWarmup): a ship with its
        /// engine flare, streak and plume, buildings with solar panels and window bands, a slab with
        /// its apron and an empty-site ring, a building half revealed by the construction cut, and a
        /// station, drawn as the game draws them: per-owner material copies, and a property block
        /// only on the building going up (so its LongOrbit/ToonCut draw off the SRP Batcher is
        /// compiled too). New materials go into <paramref name="mats"/>, which EndWarmup destroys.
        /// </summary>
        partial void WarmHardware(Transform root, List<Material> mats)
        {
            if (root == null || _shipMat == null || _siteMat == null) return;
            int slot = 10;
            var ground = new Color(0.42f, 0.36f, 0.31f, 1f);
            var groundPos = new Vector4(root.position.x, root.position.y - 50f, root.position.z, 1f);
            Color paintA, paintB;
            PaintFor(12345UL, out paintA, out paintB);
            // Per-owner copies as the game makes them (paint and ground light on the material, no block).
            var shipMat = new Material(_shipMat);
            var siteMat = new Material(_siteMat);
            mats.Add(shipMat); mats.Add(siteMat);
            WriteLook(shipMat, paintA, paintB, ground, groundPos, 1f);
            WriteLook(siteMat, paintA, paintB, ground, groundPos, WindowBoostNight);

            // A ship with every engine effect, plume included whatever the quality.
            var flare = NewFlareMaterial(EngineHauler);
            var streak = NewStreakMaterial(EngineHauler);
            var plume = NewPlumeMaterial(EngineHauler);
            mats.Add(flare); mats.Add(streak); mats.Add(plume);
            var ship = NewObject("Ship hull", root, MeshFactory.Ship(ShipRole.Hauler), shipMat).transform;
            Place(ship, slot++);
            foreach (var fx in AddEngines(ship, ShipRole.Hauler, flare, streak, plume))
            {
                fx.Plume.localScale = new Vector3(fx.Radius * PlumeWidth, fx.Radius * PlumeWidth, PlumeMax);
                fx.Flare.rotation = root.rotation;
                fx.Streak.rotation = root.rotation;
            }

            // Buildings: solar panels (Generator), window bands (Laboratory, Depot), plating and grilles.
            foreach (var type in new[] { FacilityType.Generator, FacilityType.Laboratory, FacilityType.Depot, FacilityType.Refinery })
            {
                var building = NewObject("Building " + type, root, MeshFactory.Facility(type, 3), siteMat).transform;
                Place(building, slot++);
            }

            // A slab with its apron, and an empty site's ring.
            var apronMat = NewApronMaterial(BodyType.Rocky);
            var ringMat = NewSiteRingMaterial();
            mats.Add(apronMat); mats.Add(ringMat);
            var pad = NewObject("Slab", root, MeshFactory.Pad(false), siteMat).transform;
            Place(pad, slot++);
            var apron = NewObject("Apron", pad, ApronMesh(false), apronMat);
            apron.transform.localPosition = new Vector3(0f, 0.02f, 0f);
            apronMat.SetColor(BaseColorId, ApronColor(BodyType.Rocky, 0.5f));
            NewObject("Ring", pad, SiteRingMesh(), ringMat).transform.localPosition = new Vector3(0f, 0.12f, 0f);

            // A building under construction (LongOrbit/ToonCut): the cut halfway up, with its glowing band.
            var mesh = MeshFactory.Facility(FacilityType.Extractor, 1);
            var site = NewObject("Construction", root, mesh, _siteCutMat != null ? _siteCutMat : _siteMat).transform;
            Place(site, slot++);
            WriteBlock(site.GetComponent<MeshRenderer>(), paintA, paintB, ground, groundPos, 1f, Mathf.Lerp(mesh.bounds.min.y, mesh.bounds.max.y, 0.5f));
            NewObject("Scaffold", site, MeshFactory.UpgradeScaffold(), siteMat);

            // A station, with its own material copy, and a rover with headlights.
            var stationMat = new Material(_shipMat);
            mats.Add(stationMat);
            var station = NewObject("Station", root, MeshFactory.Station(1), stationMat).transform;
            Place(station, slot++);
            station.localScale *= 0.5f;
            WriteLook(stationMat, paintA, paintB, new Color(0.08f, 0.07f, 0.06f, 0f), Vector4.zero, 1f);
            var headlight = NewHeadlightMaterial();
            mats.Add(headlight);
            var rover = NewObject("Rover", root, MeshFactory.Rover(), siteMat).transform;
            Place(rover, slot++);
            rover.localScale *= 3f;
            foreach (var light in AddHeadlights(rover, headlight)) light.rotation = root.rotation;
        }
    }
}
