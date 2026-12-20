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
    ///    drawn from a curated desaturated range, set per renderer with a MaterialPropertyBlock
    ///    together with the ground below (hemisphere ambient), the window boost at night and the
    ///    construction cut. No fixed global palette.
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
        private static readonly Color BuildCutColor = new Color(0.4f, 1.6f, 1.5f, 1f);
        /// <summary>_BuildCut when nothing is being built (the shader clips only from -0.5 up).</summary>
        private const float BuildCutOff = -1f;
        /// <summary>Window emission multiplier on the night side (1 by day).</summary>
        private const float WindowBoostNight = 2.5f;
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

        // Colony close-up framing.
        private const float SurfacePitch = 37f;          // degrees above the local ground
        private const float SurfaceGlobePitch = 80f;     // at the whole-globe end of the pinch
        private const float SurfaceRingShare = 0.85f;    // share of the screen width the site ring spans
        private const float SunSideAngle = 55f;          // the sun this far to one side of the camera: a 3/4 key light
        private const float SurfaceTargetLift = 0.12f;   // target this many site units above the ground: mid-building
        private const float SurfaceDefaultLift = 0.3f;   // until the HUD has a layout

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
            // The fallback reads nothing from the blocks but the construction cut, and a renderer
            // with a block leaves the SRP Batcher: take them off (the per-frame updates then write
            // only the cut), and put the station's back when the hull path returns.
            if (!hull && was == 1) ClearHullBlocks();
            if (hull && was == 0) ApplyStationBlocks();
        }

        /// <summary>Removes the property blocks of every hull renderer but the buildings going up (the fallback look).</summary>
        private void ClearHullBlocks()
        {
            foreach (var bv in _bodies)
                foreach (var part in bv.Parts)
                    if (!part.Building && part.Renderer != null) part.Renderer.SetPropertyBlock(null);
            foreach (var view in _ships.Values)
                if (view.Hull != null) view.Hull.SetPropertyBlock(null);
            if (_station != null)
                foreach (var r in _station.GetComponentsInChildren<MeshRenderer>(true)) r.SetPropertyBlock(null);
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

        /// <summary>The station's own material (a copy of the ship material with the station's tiling). Rebuild.</summary>
        private Material NewStationMaterial()
        {
            if (_stationMat != null) Destroy(_stationMat);
            _stationMat = new Material(_shipMat);
            _stationMat.SetFloat(HullTileId, HullTileStation);
            _stationMat.SetFloat(WindowCellId, WindowCellStation);
            ApplyHullProfile(true);
            PaintFor((ulong)_app.Game.State.UniverseSeed * 31UL + 7UL, out _stationPaintA, out _stationPaintB);
            return _stationMat;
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

        private Material NewFlareMaterial(Color engine) { return Additive(Color.Lerp(engine, Color.white, 0.55f), FlareIntensity, 2.5f); }
        private Material NewStreakMaterial(Color engine) { return Additive(Color.Lerp(engine, Color.white, 0.25f), StreakIntensity, 1.4f); }

        private Material NewPlumeMaterial(Color engine)
        {
            var m = Additive(engine, PlumeIntensity, 0f);
            m.SetFloat("_EdgeSoft", 1f);
            m.SetFloat("_Cull", 0f);
            return m;
        }

        private Material NewApronMaterial(BodyType type)
        {
            var m = new Material(_app.AlphaMaterial);
            m.SetColor(BaseColorId, DustColor(type));
            m.SetFloat("_Cull", 0f);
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
            var m = Additive(RingColor, RingIntensity, 0f);
            m.SetFloat("_Cull", 0f);
            return m;
        }

        private Material SiteRingMat()
        {
            if (_siteRingMat == null) _siteRingMat = NewSiteRingMaterial();
            return _siteRingMat;
        }

        private Material NewHeadlightMaterial() { return Additive(new Color(1f, 0.93f, 0.78f, 1f), HeadlightIntensity, 2.2f); }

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
                var stakes = NewObject("Pad", site.Root, MeshFactory.Pad(true, far), _siteMat);
                bv.Parts.Add(new HullPart { Renderer = stakes.GetComponent<MeshRenderer>() });
                return;
            }
            if (hasFacility)
            {
                site.HasPad = true;
                var pad = NewObject("Pad", site.Root, MeshFactory.Pad(false, far), _siteMat);
                bv.Parts.Add(new HullPart { Renderer = pad.GetComponent<MeshRenderer>() });
                var apron = NewObject("Apron", site.Root, ApronMesh(far), ApronMat(bv.ShownType));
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
            var mesh = MeshFactory.Facility(f.Type, building ? 1 : MeshFactory.FacilityTier(f.Level), SiteFar(bv));
            // A building going up draws with LongOrbit/ToonCut (the reveal); the rest never clip.
            var model = NewObject("Model", site.Root, mesh, building && _siteCutMat != null ? _siteCutMat : _siteMat);
            model.transform.localPosition = new Vector3(0f, DeckTop, 0f);
            model.transform.localScale = Vector3.one * 0.82f;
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
                var scaffold = NewObject("Scaffold", model.transform, MeshFactory.UpgradeScaffold(SiteFar(bv)), _siteMat);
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
            foreach (var part in bv.Parts)
                WriteBlock(part.Renderer, bv.PaintA, bv.PaintB, ground, groundPos, boost, part.Building ? BuildCutAt(part, nowMs) : BuildCutOff);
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
            if (bv.Aprons.Count == 0) return;
            float day = Smooth(Mathf.InverseLerp(-0.25f, 0.3f, sun));
            if (bv.ApronDay >= 0f && Mathf.Abs(day - bv.ApronDay) < 0.01f) return;
            bv.ApronDay = day;
            Color c = ApronColor(bv.ShownType, day);
            foreach (var r in bv.Aprons) WriteApronBlock(r, c);
        }

        private static Color ApronColor(BodyType type, float day)
        {
            Color c = DustColor(type);
            float k = Mathf.Lerp(ApronNight, 1f, day);
            return new Color(c.r * k, c.g * k, c.b * k, c.a);
        }

        private void WriteApronBlock(Renderer r, Color c)
        {
            if (r == null) return;
            _block.Clear();
            _block.SetColor(BaseColorId, c);
            r.SetPropertyBlock(_block);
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
            if (view.Hull == null || _hullProfile != 1) return;   // the fallback reads nothing from it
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
            WriteBlock(view.Hull, view.PaintA, view.PaintB, ground, groundPos, 1f, BuildCutOff);
        }

        /// <summary>
        /// The station's paint on its model and scaffold (set once per build: it never changes ground
        /// or night, and again when the hull path comes back). None on the fallback look.
        /// </summary>
        private void ApplyStationBlocks()
        {
            if (_station == null || _hullProfile != 1) return;
            var ground = new Color(0.08f, 0.07f, 0.06f, 0f);
            foreach (var r in _station.GetComponentsInChildren<MeshRenderer>(true))
                WriteBlock(r, _stationPaintA, _stationPaintB, ground, Vector4.zero, 1f, BuildCutOff);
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

        /// <summary>Scripted art shots only: show the station at this tier (1-3), or 0 for its real tier.</summary>
        public void ShowStationTier(int tier)
        {
            _stationTierOverride = Mathf.Clamp(tier, 0, 3);
            if (_stationFilter == null) return;
            _stationTier = 0;   // the next UpdateStationLook puts the right mesh on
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
        /// Camera distance at which the whole ring of sites, pads included, spans
        /// <see cref="SurfaceRingShare"/> of the screen width (its across-screen extent is its full
        /// diameter); on a wide screen, also no more than 60% of the height.
        /// </summary>
        private float SurfaceDistance(float radius)
        {
            float ring = radius * (Mathf.Sin(RingSpread) + 0.5f * SiteScale);
            var cam = _app.Cam;
            float tanHalf = Mathf.Tan((cam != null ? cam.fieldOfView : 50f) * 0.5f * Mathf.Deg2Rad);
            float aspect = cam != null && cam.aspect > 0.01f ? cam.aspect : 0.5625f;
            float byWidth = ring / (SurfaceRingShare * tanHalf * aspect);
            float byHeight = 2f * ring * Mathf.Sin(SurfacePitch * Mathf.Deg2Rad) / (0.6f * 2f * tanHalf);
            return Mathf.Max(byWidth, byHeight);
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

        /// <summary>
        /// Lift that centres the target in the band the HUD leaves free (Hud.FreeBandPixels), as a
        /// share of the half-height. Until the HUD has a layout, the old fixed lift.
        /// </summary>
        private float FreeBandLift()
        {
            var hud = _app.Hud;
            float h = Screen.height;
            if (hud == null || h <= 1f) return SurfaceDefaultLift;
            Vector2 band = hud.FreeBandPixels();
            if (band.y - band.x < 1f || (band.x <= 0.5f && band.y >= h - 0.5f)) return SurfaceDefaultLift;
            float centre = (band.x + band.y) * 0.5f;
            return Mathf.Clamp(1f - 2f * centre / h, 0f, 0.6f);
        }

        /// <summary>Sets up the surface framing over a colony (OnFocusChanged).</summary>
        private void FrameSurface(BodyView view)
        {
            var rig = _app.Rig;
            var game = _app.Game;
            var colony = game.FindColonyOnBody(view.Layout.Id);
            int count = colony != null ? game.ColonySites(colony) : 5;
            float r = ViewRadius(view.Layout);
            _surfaceBody = view.Layout.Id;
            _surfaceDir = SiteCentroid(view, count);
            _surfaceBasis = SurfaceBasis(_surfaceDir);
            float close = SurfaceDistance(r);
            rig.Surface = true;
            rig.SurfaceDistance = close;
            rig.GlobePitch = SurfaceGlobePitch;
            rig.MinDistance = close * 0.55f;
            rig.MaxDistance = Mathf.Max(r * 11f, close * 2f);
            rig.MinPitch = 15f; rig.MaxPitch = 75f;
            rig.Distance = close;
            rig.Pitch = SurfacePitch;
            rig.Yaw = SurfaceYaw(view, _surfaceBasis);
            UpdateSurfaceCamera(view);
        }

        /// <summary>Per frame in the surface framing: target, frame and globe follow the spinning world; lift follows the HUD.</summary>
        private void UpdateSurfaceCamera(BodyView view)
        {
            var rig = _app.Rig;
            float ground = MeshFactory.SurfaceRadius(view.ShownType, view.Layout.VisualSeed, _surfaceDir);
            rig.Target = view.Globe.TransformPoint(_surfaceDir * (ground + SurfaceTargetLift * SiteScale));
            rig.GlobeCentre = view.Root.position;
            rig.SurfaceFrame = view.Globe.rotation * _surfaceBasis;
            rig.FrameYaw = view.Globe.localRotation.eulerAngles.y;
            rig.Lift = FreeBandLift();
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

        /// <summary>The ring that marks an empty building site: a soft inner edge and a bright rim.</summary>
        private static Mesh SiteRingMesh()
        {
            return MeshFactory.Ring(0.3f, 0.4f, new Color(1f, 1f, 1f, 0.15f), Color.white);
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
        /// station. Every hull renderer gets a property block, so the variant drawn without the SRP
        /// Batcher is compiled too. New materials go into <paramref name="mats"/>, which EndWarmup destroys.
        /// </summary>
        partial void WarmHardware(Transform root, List<Material> mats)
        {
            if (root == null || _shipMat == null || _siteMat == null) return;
            int slot = 10;
            var ground = new Color(0.42f, 0.36f, 0.31f, 1f);
            var groundPos = new Vector4(root.position.x, root.position.y - 50f, root.position.z, 1f);
            Color paintA, paintB;
            PaintFor(12345UL, out paintA, out paintB);

            // A ship with every engine effect, plume included whatever the quality.
            var flare = NewFlareMaterial(EngineHauler);
            var streak = NewStreakMaterial(EngineHauler);
            var plume = NewPlumeMaterial(EngineHauler);
            mats.Add(flare); mats.Add(streak); mats.Add(plume);
            var ship = NewObject("Ship hull", root, MeshFactory.Ship(ShipRole.Hauler), _shipMat).transform;
            Place(ship, slot++);
            WriteBlock(ship.GetComponent<MeshRenderer>(), paintA, paintB, ground, groundPos, 1f, BuildCutOff);
            foreach (var fx in AddEngines(ship, ShipRole.Hauler, flare, streak, plume))
            {
                fx.Plume.localScale = new Vector3(fx.Radius * PlumeWidth, fx.Radius * PlumeWidth, PlumeMax);
                fx.Flare.rotation = root.rotation;
                fx.Streak.rotation = root.rotation;
            }

            // Buildings: solar panels (Generator), window bands (Laboratory, Depot), plating and grilles.
            foreach (var type in new[] { FacilityType.Generator, FacilityType.Laboratory, FacilityType.Depot, FacilityType.Refinery })
            {
                var building = NewObject("Building " + type, root, MeshFactory.Facility(type, 3), _siteMat).transform;
                Place(building, slot++);
                WriteBlock(building.GetComponent<MeshRenderer>(), paintA, paintB, ground, groundPos, WindowBoostNight, BuildCutOff);
            }

            // A slab with its apron, and an empty site's ring.
            var apronMat = NewApronMaterial(BodyType.Rocky);
            var ringMat = NewSiteRingMaterial();
            mats.Add(apronMat); mats.Add(ringMat);
            var pad = NewObject("Slab", root, MeshFactory.Pad(false), _siteMat).transform;
            Place(pad, slot++);
            WriteBlock(pad.GetComponent<MeshRenderer>(), paintA, paintB, ground, groundPos, 1f, BuildCutOff);
            var apron = NewObject("Apron", pad, ApronMesh(false), apronMat);
            apron.transform.localPosition = new Vector3(0f, 0.02f, 0f);
            WriteApronBlock(apron.GetComponent<MeshRenderer>(), ApronColor(BodyType.Rocky, 0.5f));
            NewObject("Ring", pad, SiteRingMesh(), ringMat).transform.localPosition = new Vector3(0f, 0.12f, 0f);

            // A building under construction (LongOrbit/ToonCut): the cut halfway up, with its glowing band.
            var mesh = MeshFactory.Facility(FacilityType.Extractor, 1);
            var site = NewObject("Construction", root, mesh, _siteCutMat != null ? _siteCutMat : _siteMat).transform;
            Place(site, slot++);
            WriteBlock(site.GetComponent<MeshRenderer>(), paintA, paintB, ground, groundPos, 1f, Mathf.Lerp(mesh.bounds.min.y, mesh.bounds.max.y, 0.5f));
            var scaffold = NewObject("Scaffold", site, MeshFactory.UpgradeScaffold(), _siteMat);
            WriteBlock(scaffold.GetComponent<MeshRenderer>(), paintA, paintB, ground, groundPos, 1f, BuildCutOff);

            // A station, with its own material copy, and a rover with headlights.
            var stationMat = new Material(_shipMat);
            mats.Add(stationMat);
            var station = NewObject("Station", root, MeshFactory.Station(1), stationMat).transform;
            Place(station, slot++);
            station.localScale *= 0.5f;
            WriteBlock(station.GetComponent<MeshRenderer>(), paintA, paintB, new Color(0.08f, 0.07f, 0.06f, 0f), Vector4.zero, 1f, BuildCutOff);
            var headlight = NewHeadlightMaterial();
            mats.Add(headlight);
            var rover = NewObject("Rover", root, MeshFactory.Rover(), _siteMat).transform;
            Place(rover, slot++);
            rover.localScale *= 3f;
            WriteBlock(rover.GetComponent<MeshRenderer>(), paintA, paintB, ground, groundPos, 1f, BuildCutOff);
            foreach (var light in AddHeadlights(rover, headlight)) light.rotation = root.rotation;
        }
    }
}
