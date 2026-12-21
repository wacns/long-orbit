using System.Collections.Generic;
using LongOrbit.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace LongOrbit.Client
{
    /// <summary>
    /// Feedback over the 3D view (v0.28.0 "Feel it"), on a layer of its own ("fx-layer", right above
    /// the world labels, never picked), so it never blocks a tap:
    ///   - Docking pops: "+120" floats up from the station when a hauler delivers (WorldView.Feel
    ///     notices the docking and works out the amount; the chime is played there too). In the
    ///     system overview of the home system it rises from the station; in every other view (a
    ///     colony close-up, another system, the galaxy map) it rises a little at the top of the free
    ///     band, under the income readout, so the chime always has something to see. None while an
    ///     overlay is up. Dockings within
    ///     <see cref="FeelPopMergeSeconds"/> of each other add up in one pop, which then swells a
    ///     little (a burst). At most 4 pops on Low quality, 8 on High; the oldest goes first.
    ///     Reduced motion: a pop fades in and out where it is, without rising or swelling. High
    ///     contrast: opaque white text with a black outline. Calm mode: plain, quieter pops with
    ///     no burst.
    ///   - The survey name plate: when a world's survey comes in, its name plate (an eyebrow, the
    ///     name and its type) stands over it for <see cref="FeelPlateSeconds"/> (shorter in calm
    ///     mode), fading in and out (at once under Reduced motion).
    ///   - v0.30.0: station pops of any text (<see cref="ShowStationPop"/>, the catch payouts: gold,
    ///     bigger, with a line under them, never merged); while Overdrive or a Trade Window boosts
    ///     sales a credits pop is amber ("pop-boost") and sends a short spark to the Overdrive ring
    ///     (none in Calm mode, under Reduced motion, on Low quality or in a scripted run); each
    ///     docking pop is a light vibration (Haptics).
    /// Everything here is presentation: it reads the game and the view, and writes nothing.
    /// </summary>
    public sealed partial class Hud
    {
        private const float FeelPopSeconds = 1.6f, FeelPopRise = 110f, FeelPopMergeSeconds = 0.5f;
        private const float FeelPopSize = 34f, FeelPopBurstSize = 44f;
        private const float FeelPlateSeconds = 2.2f, FeelPlateCalmSeconds = 1.4f, FeelPlateFade = 0.3f;

        private sealed class FeelPop
        {
            public Label Label;
            /// <summary>What is placed and faded: the label itself, or a station pop's column (label and line).</summary>
            public VisualElement Root;
            public Label Sub;
            public WorldView.FeelKind Kind;
            public long Amount;
            public float Start, LastMerge;
            public int Dockings;
            /// <summary>A station pop (ShowStationPop): its own text, never merged, longer, bigger.</summary>
            public bool Custom;
            public float Scale = 1f, Seconds = FeelPopSeconds;
            /// <summary>A credits pop made while sales were boosted: amber.</summary>
            public bool Boost;
        }

        private sealed class FeelSpark
        {
            public VisualElement Dot;
            public float Start;
            public Vector2 From;
        }

        private readonly List<FeelSpark> _feelSparks = new List<FeelSpark>();
        private const float StationPopSeconds = 2.4f;
        private static readonly Color FeelBoostColor = new Color32(255, 182, 64, 255);

        private VisualElement _fxLayer;
        private readonly List<FeelPop> _feelPops = new List<FeelPop>();
        private VisualElement _feelPlate;
        private int _feelPlateBody = -1;
        private float _feelPlateStart, _feelPlateSeconds;

        private static readonly Color FeelOreColor = new Color32(255, 182, 64, 255);
        private static readonly Color FeelAlloyColor = new Color32(150, 205, 255, 255);

        /// <summary>Pops on screen now. Used by the scripted smoke run.</summary>
        public int FeelPopCount
        {
            get
            {
                int n = 0;
                foreach (var p in _feelPops) if (p.Root.panel != null && p.Root.style.display != DisplayStyle.None) n++;
                return n;
            }
        }

        /// <summary>The text of the newest pop, or "". Used by the scripted smoke run.</summary>
        public string FeelNewestPopText { get { return _feelPops.Count > 0 ? _feelPops[_feelPops.Count - 1].Label.text : ""; } }

        /// <summary>The world whose survey name plate is up, or -1. Used by the scripted smoke run.</summary>
        public int FeelPlateBody { get { return _feelPlate != null && _feelPlate.panel != null ? _feelPlateBody : -1; } }

        /// <summary>The effects layer, or null before the first frame. Used by the scripted smoke run.</summary>
        public VisualElement FeelLayer { get { return _fxLayer; } }

        /// <summary>Per frame, from UpdateStory (before anything there can return).</summary>
        private void UpdateFeel()
        {
            if (_app == null || _root == null || _app.World == null || _app.Game == null) return;
            FeelEnsureLayer();
            var world = _app.World;
            // In the overview of the home system pops rise from the station; elsewhere under the income readout.
            bool overview = _app.FocusedBody < 0 && !_app.GalaxyOpen && !OverlayOpen && _app.ViewSystem == 0 && _root.panel != null;
            bool underIncome = !overview && !OverlayOpen && _root.panel != null && FeelIncomeAnchor() != null;
            WorldView.FeelDock dock;
            while (world.TakeFeelDock(out dock))
                if (overview || underIncome) FeelAddPop(dock);
            int body;
            while (world.TakeFeelReveal(out body)) FeelShowPlate(body);
            FeelAnimatePops(overview);
            FeelAnimatePlate();
        }

        /// <summary>The layer for pops and the name plate: right above the world labels, under the panels. Made once (again if it was taken out).</summary>
        private void FeelEnsureLayer()
        {
            if (_fxLayer != null && _fxLayer.parent == _root) return;
            _fxLayer = new VisualElement { name = "fx-layer", pickingMode = PickingMode.Ignore };
            _fxLayer.AddToClassList("fill");
            int at = _labelLayer != null ? _root.IndexOf(_labelLayer) : -1;
            _root.Insert(at >= 0 ? at + 1 : _root.childCount, _fxLayer);
            _feelPops.Clear();
            _feelSparks.Clear();
            _feelPlate = null;
        }

        // ------------------------------------------------------------------ docking pops

        private void FeelAddPop(WorldView.FeelDock dock)
        {
            if (dock.Amount <= 0) return;
            float now = Time.unscaledTime;
            Haptics.Light();   // v0.30.0: a docking is felt (throttled and gated by Haptics itself)
            bool boost = dock.Kind == WorldView.FeelKind.Credits && G.SaleBoostPermille() > 1000;
            if (boost) StartFeelSpark();
            // A docking soon after the last one of the same kind adds to its pop.
            for (int i = _feelPops.Count - 1; i >= 0; i--)
            {
                var p = _feelPops[i];
                if (p.Custom || p.Kind != dock.Kind || p.Boost != boost || now - p.LastMerge > FeelPopMergeSeconds) continue;
                p.Amount += dock.Amount;
                p.Dockings++;
                p.LastMerge = now;
                p.Start = now;   // it stays up for the whole of its time again
                p.Label.text = FeelPopText(p.Kind, p.Amount);
                FeelStylePop(p);
                return;
            }
            FeelMakeRoom();
            var label = Text(_fxLayer, FeelPopText(dock.Kind, dock.Amount), "wl wl-title");
            label.name = "feel-pop";
            label.pickingMode = PickingMode.Ignore;
            label.style.opacity = 0f;
            if (boost) label.AddToClassList("pop-boost");
            var pop = new FeelPop { Label = label, Root = label, Kind = dock.Kind, Amount = dock.Amount, Start = now, LastMerge = now, Dockings = 1, Boost = boost };
            FeelStylePop(pop);
            _feelPops.Add(pop);
        }

        /// <summary>At most 4 pops on Low quality, 8 on High: the oldest goes first.</summary>
        private void FeelMakeRoom()
        {
            int cap = Settings.Quality == GraphicsQuality.Low ? 4 : 8;
            while (_feelPops.Count >= cap)
            {
                _feelPops[0].Root.RemoveFromHierarchy();
                _feelPops.RemoveAt(0);
            }
        }

        /// <summary>
        /// A pop of any text at the station (v0.30.0: catch payouts), with an optional line under it,
        /// on the same path as the docking pops (the station in the home overview, else under the
        /// income readout). Classes: "pop-catch" pops gold at 1.3x, "pop-catch--tier3" at 1.6x. Never merged.
        /// </summary>
        public void ShowStationPop(string text, string cssClass, string sub = null)
        {
            if (string.IsNullOrEmpty(text) || _root == null) return;
            FeelEnsureLayer();
            FeelMakeRoom();
            float now = Time.unscaledTime;
            var col = new VisualElement { name = "station-pop", pickingMode = PickingMode.Ignore };
            col.AddToClassList("wl");
            col.AddToClassList("station-pop");
            AddClasses(col, cssClass);
            var label = Text(col, text, "wl-title");
            label.name = "feel-pop";
            label.pickingMode = PickingMode.Ignore;
            Label line = null;
            if (!string.IsNullOrEmpty(sub))
            {
                line = Text(col, sub, "wl-sub station-pop-sub");
                line.pickingMode = PickingMode.Ignore;
            }
            col.style.opacity = 0f;
            _fxLayer.Add(col);
            float scale = col.ClassListContains("pop-catch--tier3") ? 1.6f : col.ClassListContains("pop-catch") ? 1.3f : 1f;
            var pop = new FeelPop { Label = label, Root = col, Sub = line, Kind = WorldView.FeelKind.Credits, Start = now, LastMerge = now, Dockings = 1,
                                    Custom = true, Scale = scale, Seconds = StationPopSeconds };
            FeelStylePop(pop);
            _feelPops.Add(pop);
        }

        /// <summary>A 0.3 s spark from the station's pop to the Overdrive ring (cosmetic).</summary>
        private void StartFeelSpark()
        {
            if (Settings.CalmMode || Settings.ReducedMotion || Still || Settings.Quality == GraphicsQuality.Low || !OverdriveRingShown || _fxLayer == null) return;
            var dot = new VisualElement { name = "od-spark", pickingMode = PickingMode.Ignore };
            dot.AddToClassList("od-spark");
            dot.style.display = DisplayStyle.None;
            _fxLayer.Add(dot);
            _feelSparks.Add(new FeelSpark { Dot = dot, Start = Time.unscaledTime, From = new Vector2(float.NaN, float.NaN) });
        }

        private void FeelAnimateSparks(Vector2 from, bool anchor)
        {
            if (_feelSparks.Count == 0) return;
            float now = Time.unscaledTime;
            bool ring = OverdriveRingShown && _fxLayer != null;
            Vector2 to = ring ? _fxLayer.WorldToLocal(_odRing.worldBound.center) : Vector2.zero;
            for (int i = _feelSparks.Count - 1; i >= 0; i--)
            {
                var s = _feelSparks[i];
                float u = (now - s.Start) / SparkSeconds;
                if (u >= 1f || !ring || s.Dot.panel == null)
                {
                    s.Dot.RemoveFromHierarchy();
                    _feelSparks.RemoveAt(i);
                    continue;
                }
                if (float.IsNaN(s.From.x))
                {
                    if (!anchor) continue;
                    s.From = from - new Vector2(0f, 24f);
                }
                float e = u * u * (3f - 2f * u);
                Vector2 at = Vector2.Lerp(s.From, to, e);
                if (s.Dot.style.display != DisplayStyle.Flex) s.Dot.style.display = DisplayStyle.Flex;
                s.Dot.style.left = at.x;
                s.Dot.style.top = at.y;
                s.Dot.style.opacity = 1f - u * 0.6f;
            }
        }

        private static string FeelPopText(WorldView.FeelKind kind, long amount)
        {
            switch (kind)
            {
                case WorldView.FeelKind.Ore: return Strings.F("feel.pop.ore", Format.Amount(amount, Res.Ore));
                case WorldView.FeelKind.Alloy: return Strings.F("feel.pop.alloy", Format.Amount(amount, Res.Alloy));
                default: return Strings.F("feel.pop.credits", Format.Amount(amount, Res.Credits));
            }
        }

        /// <summary>Colour, size and outline of a pop, from its kind and the accessibility settings at the time.</summary>
        private static void FeelStylePop(FeelPop p)
        {
            var l = p.Label;
            bool contrast = Settings.HighContrast, calm = Settings.CalmMode;
            if (p.Custom)
            {
                // A catch: gold (white in high contrast), bigger, its line under it in white.
                l.style.fontSize = FeelPopSize * p.Scale * (calm ? 0.85f : 1f);
                l.style.color = contrast ? Color.white : HudSkin.Gold;
                l.style.unityTextOutlineColor = contrast ? Color.black : new Color(0f, 0f, 0f, 0.85f);
                l.style.unityTextOutlineWidth = contrast ? 2f : 1f;
                if (p.Sub != null)
                {
                    p.Sub.style.fontSize = Mathf.Max(22f, FeelPopSize * 0.7f * Mathf.Min(p.Scale, 1.3f));
                    p.Sub.style.color = contrast ? Color.white : (Color)new Color32(255, 236, 190, 255);
                }
                return;
            }
            bool burst = p.Dockings > 1 && !calm;
            l.style.fontSize = burst ? FeelPopBurstSize : calm ? FeelPopSize * 0.85f : FeelPopSize;
            if (contrast)
            {
                l.style.color = Color.white;
                l.style.unityTextOutlineColor = Color.black;
                l.style.unityTextOutlineWidth = 2f;
            }
            else
            {
                l.style.color = p.Boost ? FeelBoostColor : p.Kind == WorldView.FeelKind.Ore ? FeelOreColor : p.Kind == WorldView.FeelKind.Alloy ? FeelAlloyColor : HudSkin.Gold;
                l.style.unityTextOutlineColor = new Color(0f, 0f, 0f, 0.85f);
                l.style.unityTextOutlineWidth = 1f;
            }
        }

        /// <summary>The credits' income readout when it is drawn, as the anchor of pops away from the station's view; else null.</summary>
        private Label FeelIncomeAnchor()
        {
            var rate = _stripIncomeRate;
            if (rate == null || rate.panel == null || rate.resolvedStyle.visibility == Visibility.Hidden) return null;
            Rect r = rate.worldBound;
            return float.IsNaN(r.width) || r.width <= 0f ? null : rate;
        }

        private void FeelAnimatePops(bool overview)
        {
            if (_feelPops.Count == 0 && _feelSparks.Count == 0) return;
            var cam = _app.Cam;
            Vector3 station = _app.World.StationWorld();
            bool anchor = overview && cam != null && _root.panel != null && station != Vector3.zero
                          && cam.WorldToViewportPoint(station).z > 0f;
            Vector2 at = anchor ? RuntimePanelUtils.CameraTransformWorldToPanel(_root.panel, station, cam) : Vector2.zero;
            // Away from the station's view: under the income readout, at the top of the band the HUD
            // leaves free (the effects layer is drawn under the panels), rising less.
            float riseShare = 1f;
            var income = !overview && !OverlayOpen && _root.panel != null ? FeelIncomeAnchor() : null;
            if (!anchor && income != null)
            {
                float height = _root.worldBound.height;
                if (!float.IsNaN(height) && height > 1f)
                {
                    float bandTop = FreeBandPixels().x * height / Mathf.Max(1f, Screen.height);
                    at = new Vector2(income.worldBound.center.x, bandTop + 24f + FeelPopRise * 0.4f);
                    anchor = true;
                    riseShare = 0.4f;
                }
            }
            FeelAnimateSparks(at, anchor);
            bool reduced = Settings.ReducedMotion, calm = Settings.CalmMode, contrast = Settings.HighContrast;
            float now = Time.unscaledTime;
            for (int i = _feelPops.Count - 1; i >= 0; i--)
            {
                var p = _feelPops[i];
                var root = p.Root;
                float age = now - p.Start;
                if (age >= p.Seconds || root.panel == null)
                {
                    root.RemoveFromHierarchy();
                    _feelPops.RemoveAt(i);
                    continue;
                }
                var show = anchor ? DisplayStyle.Flex : DisplayStyle.None;
                if (root.style.display != show) root.style.display = show;
                if (!anchor) continue;
                float u = age / p.Seconds;
                // Rise fast, then drift (ease out); none with Reduced motion.
                float rise = reduced ? 0f : FeelPopRise * riseShare * (calm ? 0.6f : 1f) * (1f - (1f - u) * (1f - u));
                // In over the first tenth, out over the last third; high contrast stays opaque until then.
                float alpha = Mathf.Clamp01(u / 0.1f) * Mathf.Clamp01((1f - u) / 0.35f);
                if (calm && !contrast) alpha *= 0.8f;
                root.style.opacity = alpha;
                root.style.left = at.x;
                // A station pop stands a little higher, so a docking pop under it stays readable.
                root.style.top = at.y - 24f - rise - (p.Custom ? 40f : 0f);
                // A merged pop swells for a moment when it grows (not in calm mode or with Reduced motion).
                float swell = !reduced && !calm && p.Dockings > 1 ? 1f + 0.22f * Mathf.Clamp01(1f - (now - p.LastMerge) / 0.25f) : 1f;
                root.style.scale = new StyleScale(new Scale(new Vector2(swell, swell)));
            }
        }

        // ------------------------------------------------------------------ survey name plate

        private void FeelShowPlate(int bodyId)
        {
            var body = G.FindBody(bodyId);
            if (body == null || !body.Surveyed) return;
            if (_feelPlate != null) _feelPlate.RemoveFromHierarchy();
            var plate = Add(_fxLayer, "wl wl-plate");
            plate.name = "feel-plate";
            plate.pickingMode = PickingMode.Ignore;
            plate.style.paddingLeft = 16f;
            plate.style.paddingRight = 22f;
            plate.style.paddingTop = 10f;
            plate.style.paddingBottom = 12f;
            bool contrast = Settings.HighContrast;
            var icon = HudIcons.Make(IconId.Planet, 44f, contrast ? Color.white : HudSkin.Gold, contrast ? Color.white : HudSkin.Teal);
            icon.AddToClassList("wl-icon");
            plate.Add(icon);
            var col = Add(plate, "wl-col");
            col.pickingMode = PickingMode.Ignore;
            Text(col, Strings.T("feel.reveal.eyebrow"), "eyebrow");
            Text(col, G.BodyName(bodyId), "h1");
            Text(col, WorldView.TypeName(body.Type), "sub");
            plate.style.opacity = Settings.ReducedMotion ? 1f : 0f;
            _feelPlate = plate;
            _feelPlateBody = bodyId;
            _feelPlateStart = Time.unscaledTime;
            _feelPlateSeconds = Settings.CalmMode ? FeelPlateCalmSeconds : FeelPlateSeconds;
        }

        private void FeelAnimatePlate()
        {
            if (_feelPlate == null) return;
            float age = Time.unscaledTime - _feelPlateStart;
            if (age >= _feelPlateSeconds || _feelPlate.panel == null)
            {
                _feelPlate.RemoveFromHierarchy();
                _feelPlate = null;
                _feelPlateBody = -1;
                return;
            }
            var cam = _app.Cam;
            bool shown = !OverlayOpen && !_app.GalaxyOpen && cam != null && _root.panel != null;
            var display = shown ? DisplayStyle.Flex : DisplayStyle.None;
            if (_feelPlate.style.display != display) _feelPlate.style.display = display;
            if (!shown) return;

            // Over the world, kept inside the band the HUD leaves free and inside the screen's width.
            Rect root = _root.worldBound;
            float width = _root.resolvedStyle.width, height = root.height;
            if (float.IsNaN(width) || width <= 0f) width = 1080f;
            if (float.IsNaN(height) || height <= 1f) return;
            Vector2 band = FreeBandPixels();
            float toPanel = height / Mathf.Max(1f, Screen.height);
            float bandTop = band.x * toPanel, bandBottom = band.y * toPanel;
            Rect size = _feelPlate.layout;
            float w = float.IsNaN(size.width) ? 0f : size.width, h = float.IsNaN(size.height) ? 0f : size.height;
            Vector3 world = _app.World.BodyPosition(_feelPlateBody) + Vector3.up * (_app.World.BodyRadius(_feelPlateBody) * 1.5f);
            float x = width * 0.5f, y = bandTop + h + 12f;
            if (_app.FocusedBody < 0 && cam.WorldToViewportPoint(world).z > 0f)
            {
                Vector2 p = RuntimePanelUtils.CameraTransformWorldToPanel(_root.panel, world, cam);
                x = p.x;
                y = p.y;
            }
            x = Mathf.Clamp(x, Mathf.Min(12f + w * 0.5f, width * 0.5f), Mathf.Max(width - 12f - w * 0.5f, width * 0.5f));
            y = Mathf.Clamp(y, bandTop + h + 8f, Mathf.Max(bandTop + h + 8f, bandBottom - 8f));
            bool reduced = Settings.ReducedMotion;
            float fadeIn = reduced ? 1f : Mathf.Clamp01(age / FeelPlateFade);
            float fadeOut = reduced ? 1f : Mathf.Clamp01((_feelPlateSeconds - age) / FeelPlateFade);
            float settle = reduced ? 0f : 14f * (1f - fadeIn) * (1f - fadeIn);
            _feelPlate.style.left = x;
            _feelPlate.style.top = y + settle;
            _feelPlate.style.opacity = Mathf.Min(fadeIn, fadeOut) * (Settings.CalmMode && !Settings.HighContrast ? 0.9f : 1f);
        }
    }
}
