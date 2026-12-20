using System.Collections.Generic;
using LongOrbit.Core;
using UnityEngine;

namespace LongOrbit.Client
{
    /// <summary>
    /// The per-world surface cubes of the planet look (v0.27.0). Every world bound through
    /// <see cref="PlanetLook.Bind"/> gets a small cube baked on the GPU (128 a face, 64 at Low) by the
    /// shader "Hidden/LongOrbit/PlanetBake" (Resources "LongOrbitPlanetBake"); the one world that
    /// fills most of the screen (the HERO) also gets a large one (512, 256 at Low), baked one face a
    /// frame and swapped in when complete, so the planet sharpens rather than pops. The frame shader
    /// (LongOrbit/Planet) reads the cube by object-space direction when <c>_Baked</c> is 1.
    ///
    /// Inputs to a bake are only the world's type and visual seed (<c>_BkType</c>, <c>_BkSeed</c>):
    /// the bake shader hashes every shape parameter from them, so nothing is random at bake time and
    /// every world of the endless galaxy is its own. Terraforming never re-bakes (sea level,
    /// moisture and temperature live in the frame shader and the biome LUT).
    ///
    /// Sets only <c>_PlanetCube</c>, <c>_PlanetCubeSize</c> and <c>_Baked</c> on the frame materials.
    /// Without the bake shader (or where it is not supported) nothing is baked and the worlds keep
    /// the procedural look (<c>_Baked</c> stays 0). Created on first use on a hidden object.
    /// </summary>
    public sealed class PlanetBaker : MonoBehaviour
    {
        /// <summary>The bake shader, loaded from Resources (so Release builds that skip Setup have it).</summary>
        public const string BakeShaderResource = "LongOrbitPlanetBake";

        /// <summary>Hero cubes kept at once (least recently used goes first).</summary>
        public const int HeroCacheSize = 2;

        /// <summary>
        /// A world becomes the hero once its disc is more than this many pixels in radius on a screen
        /// 1920 pixels high (scaled with the camera's pixel height): there the small cube is magnified
        /// about two times.
        /// </summary>
        public const float HeroRadiusPixels = 180f;
        public const float HeroReferenceHeight = 1920f;

        /// <summary>
        /// Small cubes baked in one Update at most (12 faces of 128^2, under one hero face of
        /// texels), the largest visible world first, so a system switch never bakes a whole system
        /// in one frame. The rest keep the procedural look a few frames longer. The warm-up
        /// (<see cref="FlushSmall"/>) still bakes everything at once, under the loading screen.
        /// </summary>
        public const int SmallWorldsPerFrame = 2;

        private static readonly int PlanetCubeId = Shader.PropertyToID("_PlanetCube");
        private static readonly int PlanetCubeSizeId = Shader.PropertyToID("_PlanetCubeSize");
        private static readonly int BakedId = Shader.PropertyToID("_Baked");
        private static readonly int BkTypeId = Shader.PropertyToID("_BkType");
        private static readonly int BkSeedId = Shader.PropertyToID("_BkSeed");

        private sealed class Entry
        {
            public Renderer Renderer;
            public Material Mat;
            public BodyType Type;
            public long Seed;
            public bool Pending;           // the small cube for (Type, Seed) is still to bake
            public RenderTexture Small;    // the latest small cube (may still be of an older key while Pending)
            public int SmallSize;
            public BodyType SmallType;
            public long SmallSeed;
            public Texture Bound;          // the cube on Mat right now (null: procedural)
        }

        private sealed class HeroCube
        {
            public BodyType Type;
            public long Seed;
            public RenderTexture Cube;
            public int Size;
            public int Faces;              // faces drawn so far, 0 to 6
            public int PickFrame;          // frame the bake began (for LastHeroBakeFrames)
            public int LastUsed;           // frame it was last the hero (least recently used goes first)
            public bool Complete { get { return Faces >= 6; } }
        }

        private static PlanetBaker _instance;
        private static Shader _shader;
        private static bool _shaderLoaded;

        private readonly List<Entry> _entries = new List<Entry>();
        private readonly List<HeroCube> _heroes = new List<HeroCube>();
        private Material _bakeMat;
        private GraphicsQuality _builtQuality;
        private bool _qualityDirty;
        private Renderer _hero;
        private int _lastHeroBakeFrames = -1;

        // ------------------------------------------------------------------ the static facade

        /// <summary>True when the bake shader is in the build and supported here: only then is anything baked.</summary>
        public static bool Available
        {
            get
            {
                if (!_shaderLoaded)
                {
                    _shaderLoaded = true;
                    _shader = Resources.Load<Shader>(BakeShaderResource);
                }
                return _shader != null && _shader.isSupported;
            }
        }

        /// <summary>Face size of the cube every bound world gets: 128, or 64 at Low quality.</summary>
        public static int SmallSize { get { return Settings.Quality == GraphicsQuality.Low ? 64 : 128; } }

        /// <summary>Face size of the hero's cube: 512, or 256 at Low quality.</summary>
        public static int HeroSize { get { return Settings.Quality == GraphicsQuality.Low ? 256 : 512; } }

        /// <summary>
        /// Gives <paramref name="r"/> (drawn with <paramref name="frame"/>) the baked surface of a world of
        /// this type and seed. The same key as now does nothing; a new key bakes the small cube on one of
        /// the next Updates (a few a frame; the old cube stays bound until then), and the hero cube again if it is the hero.
        /// Without <see cref="Available"/> the renderer is only recorded and _Baked is never set.
        /// </summary>
        public static void Bind(Renderer r, Material frame, BodyType type, long visualSeed)
        {
            if (r == null || frame == null) return;
            var baker = Instance();
            if (baker != null) baker.DoBind(r, frame, type, visualSeed);
        }

        /// <summary>Forgets a renderer and releases its small cube; its material goes back to the procedural look.</summary>
        public static void Unbind(Renderer r)
        {
            if (_instance == null || r == null) return;
            var e = _instance.Find(r);
            if (e == null) return;
            _instance.Drop(e, true);
            _instance._entries.Remove(e);
            _instance.ReleaseUnusedHeroes();
        }

        /// <summary>Bakes every pending small cube now, with no per-frame cap (the warm-up, under the loading screen: the system's cubes and the bake shader's compile).</summary>
        public static void FlushSmall()
        {
            if (_instance != null && Available) _instance.BakePendingSmall(int.MaxValue);
        }

        /// <summary>
        /// Bakes a hero cube of <paramref name="size"/> for a bound renderer now, all six faces in this
        /// call, and binds it (the warm-up's hero, so the large bake is compiled and run under the
        /// loading screen). Takes a hero place like any other.
        /// </summary>
        public static void BakeHeroNow(Renderer r, int size)
        {
            if (_instance != null && r != null && Available) _instance.DoBakeHeroNow(r, size);
        }

        /// <summary>The renderer picked as hero on the last LateUpdate, or null.</summary>
        public static Renderer Hero { get { return _instance != null ? _instance._hero : null; } }

        /// <summary>True when the hero shows its complete hero cube.</summary>
        public static bool HeroReady { get { return _instance != null && _instance.IsHeroReady(); } }

        /// <summary>Frames from the latest hero pick to its hero cube being swapped in (0 when it was cached); -1 before the first.</summary>
        public static int LastHeroBakeFrames { get { return _instance != null ? _instance._lastHeroBakeFrames : -1; } }

        /// <summary>GPU memory of the cubes alive, in bytes: size^2 * 4 * 6 * 4/3 each (RGBA8, six faces, mips).</summary>
        public static long TextureBytes() { return _instance != null ? _instance.Bytes() : 0; }

        /// <summary>Releases every cube; bound materials go back to the procedural look until bound again.</summary>
        public static void ReleaseAll()
        {
            if (_instance != null) _instance.DoReleaseAll();
        }

        /// <summary>True when <paramref name="r"/> shows a baked cube (small or hero).</summary>
        public static bool IsBaked(Renderer r)
        {
            if (_instance == null || r == null) return false;
            var e = _instance.Find(r);
            return e != null && e.Bound != null;
        }

        /// <summary>Scripted runs only: drops the hero cubes (worlds fall back to their small cube), so the next pick bakes afresh.</summary>
        internal static void ForgetHeroes()
        {
            if (_instance == null) return;
            while (_instance._heroes.Count > 0) _instance.ReleaseHero(_instance._heroes[0]);
            _instance._lastHeroBakeFrames = -1;
        }

        /// <summary>
        /// The bake seed of a visual seed: xyz a noise-space offset, w a hash in [0, 1). The bake
        /// shader derives every shape parameter from it and the type.
        /// </summary>
        public static Vector4 BakeSeed(long s)
        {
            if (s < 0) s = s == long.MinValue ? long.MaxValue : -s;
            return new Vector4((s % 977) * 1.37f, (s / 977 % 983) * 1.13f, (s / 960391 % 991) * 1.51f, ((s * 2654435761L) & 0xFFFF) / 65536f);
        }

        private static PlanetBaker Instance()
        {
            if (_instance != null) return _instance;
            if (!Application.isPlaying) return null;   // editor tools (IconRenderer) never bind
            var go = new GameObject("PlanetBaker") { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<PlanetBaker>();
            return _instance;
        }

        // ------------------------------------------------------------------ lifetime

        private void Awake()
        {
            _builtQuality = Settings.Quality;
            Settings.Changed += OnSettingsChanged;
        }

        private void OnDestroy()
        {
            Settings.Changed -= OnSettingsChanged;
            DoReleaseAll();
            if (_bakeMat != null) Destroy(_bakeMat);
            _bakeMat = null;
            if (_instance == this) _instance = null;
        }

        private void OnSettingsChanged()
        {
            if (Settings.Quality != _builtQuality) _qualityDirty = true;
        }

        private void Update()
        {
            PruneDead();
            PlanetLook.PruneLuts();
            if (!Available) return;
            RebakeLost();
            if (_qualityDirty) Requality();
            BakePendingSmall(SmallWorldsPerFrame);
        }

        /// <summary>
        /// Render textures can lose their contents (an Android context loss on resume, a D3D device
        /// reset, a resolution or fullscreen switch): Unity recreates them empty. A lost small cube
        /// bakes again; a lost hero cube is dropped, so the next pick bakes it again.
        /// </summary>
        private void RebakeLost()
        {
            foreach (var e in _entries)
                if (!e.Pending && e.Small != null && !e.Small.IsCreated()) e.Pending = true;
            for (int i = _heroes.Count - 1; i >= 0; i--)
            {
                var h = _heroes[i];
                if (h.Cube != null && h.Faces > 0 && !h.Cube.IsCreated()) ReleaseHero(h);
            }
        }

        private void LateUpdate()
        {
            if (!Available) { _hero = null; return; }
            UpdateHero();
        }

        // ------------------------------------------------------------------ binding

        private Entry Find(Renderer r)
        {
            foreach (var e in _entries) if (e.Renderer == r) return e;
            return null;
        }

        private void DoBind(Renderer r, Material frame, BodyType type, long seed)
        {
            var e = Find(r);
            if (e != null && e.Mat == frame && e.Type == type && e.Seed == seed) return;   // same key: nothing to do
            if (e == null)
            {
                e = new Entry { Renderer = r };
                _entries.Add(e);
            }
            else if (e.Mat != frame)
            {
                // A new material on the same renderer starts procedural; the bake below fills it.
                e.Bound = null;
            }
            e.Mat = frame;
            e.Type = type;
            e.Seed = seed;
            e.Pending = Available;
        }

        /// <summary>Puts the best cube this world has on its material: its hero cube when complete, else its current small cube.</summary>
        private void Rebind(Entry e)
        {
            if (e.Mat == null) return;
            Texture want = null;
            int size = 0;
            var h = FindHero(e.Type, e.Seed);
            if (h != null && h.Complete) { want = h.Cube; size = h.Size; }
            else if (e.Small != null && e.SmallType == e.Type && e.SmallSeed == e.Seed) { want = e.Small; size = e.SmallSize; }
            else return;   // nothing for the new key yet: the old cube stays until the new one is done
            if (want == e.Bound) return;
            e.Mat.SetTexture(PlanetCubeId, want);
            e.Mat.SetFloat(PlanetCubeSizeId, size);
            e.Mat.SetFloat(BakedId, 1f);
            e.Bound = want;
        }

        /// <summary>Takes <paramref name="cube"/> off every material showing it: each falls back to its small cube, or to the procedural look.</summary>
        private void Unbound(Texture cube)
        {
            foreach (var e in _entries)
            {
                if (e.Bound != cube) continue;
                e.Bound = null;
                if (e.Mat == null) continue;
                if (e.Small != null && e.Small != cube)
                {
                    e.Mat.SetTexture(PlanetCubeId, e.Small);
                    e.Mat.SetFloat(PlanetCubeSizeId, e.SmallSize);
                    e.Bound = e.Small;
                }
                else
                {
                    e.Mat.SetFloat(BakedId, 0f);
                    e.Mat.SetTexture(PlanetCubeId, null);
                }
            }
        }

        /// <summary>Releases an entry's small cube; with <paramref name="unbind"/> its material goes back to the procedural look first.</summary>
        private void Drop(Entry e, bool unbind)
        {
            if (unbind && e.Mat != null && e.Bound != null)
            {
                e.Mat.SetFloat(BakedId, 0f);
                e.Mat.SetTexture(PlanetCubeId, null);
            }
            e.Bound = null;
            if (e.Small != null) CubeBake.Release(e.Small);
            e.Small = null;
        }

        // ------------------------------------------------------------------ baking

        private bool EnsureBakeMaterial()
        {
            if (_bakeMat != null) return true;
            if (!Available) return false;
            _bakeMat = new Material(_shader) { name = "PlanetBake", hideFlags = HideFlags.HideAndDontSave };
            return true;
        }

        private void BakeFace(RenderTexture cube, int face, BodyType type, long seed)
        {
            // RenderFace runs at once, so one shared material with per-bake values is safe.
            _bakeMat.SetFloat(BkTypeId, (float)(int)type);
            _bakeMat.SetVector(BkSeedId, BakeSeed(seed));
            CubeBake.RenderFace(cube, face, _bakeMat, 0);
        }

        /// <summary>Bakes at most <paramref name="limit"/> pending small cubes, the largest visible world first (the hero candidate).</summary>
        private void BakePendingSmall(int limit)
        {
            if (!EnsureBakeMaterial()) return;
            int size = SmallSize;
            bool baked = false;
            var cam = Camera.main;
            for (int n = 0; n < limit; n++)
            {
                var e = NextPending(cam);
                if (e == null) break;
                baked = true;
                var cube = CubeBake.NewCube(size, true);
                cube.name = "Planet " + e.Type + " " + size;
                for (int face = 0; face < 6; face++) BakeFace(cube, face, e.Type, e.Seed);
                CubeBake.Finish(cube);
                var old = e.Small;
                e.Small = cube;
                e.SmallSize = size;
                e.SmallType = e.Type;
                e.SmallSeed = e.Seed;
                e.Pending = false;
                Rebind(e);
                if (old != null)
                {
                    if (e.Bound == old) Unbound(old);
                    CubeBake.Release(old);
                }
            }
            if (baked) ReleaseUnusedHeroes();   // a world that changed key leaves its old hero cube unused
        }

        /// <summary>The pending entry to bake next: visible worlds by projected size, then the rest in order.</summary>
        private Entry NextPending(Camera cam)
        {
            Entry best = null;
            float bestScore = -1f;
            foreach (var e in _entries)
            {
                if (!e.Pending || e.Renderer == null || e.Mat == null) continue;
                var r = e.Renderer;
                float score = 0f;
                if (cam != null && r.enabled && r.isVisible && r.gameObject.activeInHierarchy)
                    score = 1f + Mathf.Min(ProjectedRadius(cam, r.bounds), 1e6f);
                if (score > bestScore) { best = e; bestScore = score; }
            }
            return best;
        }

        /// <summary>The Graphics quality changed: everything again at the new sizes (smalls a few a frame, the hero on the next picks).</summary>
        private void Requality()
        {
            _qualityDirty = false;
            _builtQuality = Settings.Quality;
            while (_heroes.Count > 0) ReleaseHero(_heroes[0]);
            foreach (var e in _entries) if (e.Renderer != null && e.Mat != null) e.Pending = true;
        }

        // ------------------------------------------------------------------ the hero

        private HeroCube FindHero(BodyType type, long seed)
        {
            foreach (var h in _heroes) if (h.Type == type && h.Seed == seed) return h;
            return null;
        }

        private void ReleaseHero(HeroCube h)
        {
            _heroes.Remove(h);
            Unbound(h.Cube);
            CubeBake.Release(h.Cube);
            h.Cube = null;
        }

        private void MakeRoomForHero()
        {
            while (_heroes.Count >= HeroCacheSize)
            {
                HeroCube oldest = _heroes[0];
                foreach (var h in _heroes) if (h.LastUsed < oldest.LastUsed) oldest = h;
                ReleaseHero(oldest);
            }
        }

        private bool IsHeroReady()
        {
            if (_hero == null) return false;
            var e = Find(_hero);
            if (e == null || e.Bound == null) return false;
            var h = FindHero(e.Type, e.Seed);
            return h != null && h.Complete && e.Bound == h.Cube;
        }

        private void UpdateHero()
        {
            var cam = Camera.main;
            Entry best = null;
            if (cam != null)
            {
                float bestPx = HeroRadiusPixels * cam.pixelHeight / HeroReferenceHeight;
                foreach (var e in _entries)
                {
                    var r = e.Renderer;
                    if (r == null || e.Mat == null || !r.enabled || !r.isVisible || !r.gameObject.activeInHierarchy) continue;
                    float px = ProjectedRadius(cam, r.bounds);
                    if (px > bestPx) { best = e; bestPx = px; }
                }
            }
            var picked = best != null ? best.Renderer : null;
            bool newPick = picked != _hero;
            _hero = picked;
            if (best == null || best.Pending || !EnsureBakeMaterial()) return;   // small first

            var hero = FindHero(best.Type, best.Seed);
            if (hero != null && hero.Size != HeroSize)
            {
                ReleaseHero(hero);   // made at another size (the warm-up, a quality change)
                hero = null;
            }
            if (hero == null)
            {
                MakeRoomForHero();
                var cube = CubeBake.NewCube(HeroSize, true);
                cube.name = "Planet hero " + best.Type + " " + HeroSize;
                hero = new HeroCube { Type = best.Type, Seed = best.Seed, Cube = cube, Size = HeroSize, PickFrame = Time.frameCount };
                _heroes.Add(hero);
            }
            else if (newPick && !hero.Complete)
            {
                hero.PickFrame = Time.frameCount - hero.Faces;   // a paused bake resumes: count the faces already drawn
            }
            hero.LastUsed = Time.frameCount;

            if (!hero.Complete)
            {
                BakeFace(hero.Cube, hero.Faces, hero.Type, hero.Seed);
                hero.Faces++;
                if (!hero.Complete) return;
                CubeBake.Finish(hero.Cube);
                _lastHeroBakeFrames = Time.frameCount - hero.PickFrame;
                foreach (var e in _entries) if (e.Type == hero.Type && e.Seed == hero.Seed) Rebind(e);
                return;
            }
            if (best.Bound != hero.Cube)
            {
                Rebind(best);
                if (newPick) _lastHeroBakeFrames = 0;   // cached: swapped in at once
            }
        }

        private void DoBakeHeroNow(Renderer r, int size)
        {
            var e = Find(r);
            if (e == null || e.Mat == null || !EnsureBakeMaterial()) return;
            if (e.Pending) BakePendingSmall(int.MaxValue);
            var hero = FindHero(e.Type, e.Seed);
            if (hero != null && (!hero.Complete || hero.Size != size))
            {
                ReleaseHero(hero);
                hero = null;
            }
            if (hero == null)
            {
                MakeRoomForHero();
                var cube = CubeBake.NewCube(size, true);
                cube.name = "Planet hero " + e.Type + " " + size;
                hero = new HeroCube { Type = e.Type, Seed = e.Seed, Cube = cube, Size = size, PickFrame = Time.frameCount };
                for (int face = 0; face < 6; face++) BakeFace(cube, face, e.Type, e.Seed);
                hero.Faces = 6;
                CubeBake.Finish(cube);
                _heroes.Add(hero);
            }
            hero.LastUsed = Time.frameCount;
            Rebind(e);
        }

        /// <summary>
        /// Radius in pixels of a sphere-like renderer on <paramref name="cam"/>'s screen. The smallest
        /// extent of the world-space bounds is the sphere's radius (the globe only turns about Y).
        /// </summary>
        private static float ProjectedRadius(Camera cam, Bounds b)
        {
            float radius = Mathf.Min(b.extents.x, Mathf.Min(b.extents.y, b.extents.z));
            var t = cam.transform;
            Vector3 to = b.center - t.position;
            float d = to.magnitude;
            if (d <= radius * 1.001f) return float.MaxValue;   // the camera is inside it
            if (Vector3.Dot(to, t.forward) <= 0f) return 0f;     // behind the camera
            float half = cam.pixelHeight * 0.5f;
            if (cam.orthographic) return radius / Mathf.Max(1e-4f, cam.orthographicSize) * half;
            float s = radius / d;
            float tanA = s / Mathf.Sqrt(1f - s * s);
            return tanA / Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * half;
        }

        // ------------------------------------------------------------------ cleanup and accounting

        /// <summary>
        /// Forgets the worlds whose globe or material is gone (Rebuild and EndWarmup destroy them
        /// without telling) and releases their cubes, then the hero cubes no world uses any more.
        /// </summary>
        private void PruneDead()
        {
            bool removed = false;
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                var e = _entries[i];
                if (e.Renderer != null && e.Mat != null) continue;
                Drop(e, false);
                _entries.RemoveAt(i);
                removed = true;
            }
            if (_hero != null && Find(_hero) == null) _hero = null;
            if (removed) ReleaseUnusedHeroes();
        }

        private void ReleaseUnusedHeroes()
        {
            for (int i = _heroes.Count - 1; i >= 0; i--)
            {
                var h = _heroes[i];
                bool used = false;
                foreach (var e in _entries) if (e.Type == h.Type && e.Seed == h.Seed) { used = true; break; }
                if (!used) ReleaseHero(h);
            }
        }

        private void DoReleaseAll()
        {
            while (_heroes.Count > 0) ReleaseHero(_heroes[0]);
            foreach (var e in _entries) Drop(e, true);
            _entries.Clear();
            _hero = null;
        }

        /// <summary>GPU memory of one cube of <paramref name="size"/> a face: RGBA8, six faces, mips (4/3).</summary>
        public static long CubeBytes(int size) { return (long)size * size * 4L * 6L * 4L / 3L; }

        private long Bytes()
        {
            long bytes = 0;
            foreach (var e in _entries) if (e.Small != null) bytes += CubeBytes(e.SmallSize);
            foreach (var h in _heroes) if (h.Cube != null) bytes += CubeBytes(h.Size);
            return bytes;
        }
    }
}
