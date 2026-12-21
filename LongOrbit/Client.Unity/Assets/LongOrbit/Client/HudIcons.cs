using System;
using LongOrbit.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace LongOrbit.Client
{
    /// <summary>Every HUD icon. Order is part of the contract.</summary>
    public enum IconId { Credits, Ore, Alloy, Data, Map, Colonies, Fleet, Research, Command, Survey, Outpost, Colony, Alert, Locked, Check, Ready, Chevron, Info, Timer, Power, Ship, Station, Star, Planet, Anomaly, Megaproject, Event, Queue, Terraform, Settings, Reward, Close, Comet, Overdrive, Cache }

    /// <summary>
    /// Two-tone vector icons drawn in code with Painter2D (no files), so they are sharp at every
    /// panel scale and can be re-tinted live. Colour a is the main body, colour b the accent.
    /// Each icon is drawn on a 24 x 24 grid scaled to the element's content box.
    ///
    /// The seven status icons (Survey, Outpost, Colony, Alert, Locked, Check, Ready) differ by
    /// silhouette (magnifier, flag, house, triangle, padlock, ticked disc, four-point spark), so a
    /// status never depends on colour alone.
    ///
    /// High contrast (Settings.HighContrast at draw time): every part is white with a dark outline
    /// of up to 3 units, and inner details (a keyhole, a tick, an exclamation mark) become dark
    /// cut-outs. The HUD calls <see cref="RepaintAll"/> when the setting flips.
    /// Drawing happens only when an icon is dirty and allocates nothing.
    /// </summary>
    public static class HudIcons
    {
        /// <summary>Class of every icon element.</summary>
        public const string IconClass = "icon";

        private const float Grid = 24f;
        private static readonly Color Outline = new Color(0.016f, 0.02f, 0.07f, 1f);
        private static readonly Action<MeshGenerationContext> DrawCallback = Draw;
        private static readonly Action<VisualElement> RepaintOne = e => e.MarkDirtyRepaint();

        /// <summary>The element behind every icon: its id and colours, read when it is drawn.</summary>
        private sealed class IconElement : VisualElement
        {
            public IconId Id;
            public Color A, B;

            public IconElement()
            {
                generateVisualContent += DrawCallback;
            }
        }

        /// <summary>
        /// A new icon: class "icon", never picked, <paramref name="px"/> panel units square and
        /// never shrunk by flex layout.
        /// </summary>
        public static VisualElement Make(IconId id, float px, Color a, Color b)
        {
            var e = new IconElement { Id = id, A = a, B = b, pickingMode = PickingMode.Ignore };
            e.AddToClassList(IconClass);
            e.style.width = px;
            e.style.height = px;
            e.style.flexShrink = 0;
            e.style.flexGrow = 0;
            return e;
        }

        /// <summary>Changes an icon's shape and colours in place and repaints it. Ignores anything not made by <see cref="Make"/>.</summary>
        public static void Set(VisualElement icon, IconId id, Color a, Color b)
        {
            var e = icon as IconElement;
            if (e == null) return;
            if (e.Id == id && e.A == a && e.B == b) return;
            e.Id = id;
            e.A = a;
            e.B = b;
            e.MarkDirtyRepaint();
        }

        /// <summary>The icon of a tab.</summary>
        public static IconId ForTab(Tab tab)
        {
            switch (tab)
            {
                case Tab.Map: return IconId.Map;
                case Tab.Colonies: return IconId.Colonies;
                case Tab.Fleet: return IconId.Fleet;
                case Tab.Research: return IconId.Research;
                case Tab.Command: return IconId.Command;
                default: return IconId.Info;
            }
        }

        /// <summary>The icon of a resource.</summary>
        public static IconId ForRes(Res res)
        {
            switch (res)
            {
                case Res.Credits: return IconId.Credits;
                case Res.Ore: return IconId.Ore;
                case Res.Alloy: return IconId.Alloy;
                case Res.Data: return IconId.Data;
                default: return IconId.Info;
            }
        }

        /// <summary>Repaints every icon under <paramref name="root"/> (after the high-contrast setting changes).</summary>
        public static void RepaintAll(VisualElement root)
        {
            if (root == null) return;
            root.Query(className: IconClass).ForEach(RepaintOne);
        }

        // ------------------------------------------------------------------ the pen

        private static Painter2D _p;
        private static Vector2 _origin;
        private static float _k, _outline;
        private static bool _hc;
        private static Color _a, _b;

        private static Vector2 V(float x, float y)
        {
            return new Vector2(_origin.x + x * _k, _origin.y + y * _k);
        }

        private static void Begin() { _p.BeginPath(); }
        private static void M(float x, float y) { _p.MoveTo(V(x, y)); }
        private static void L(float x, float y) { _p.LineTo(V(x, y)); }
        private static void Q(float cx, float cy, float x, float y) { _p.QuadraticCurveTo(V(cx, cy), V(x, y)); }
        private static void C(float c1x, float c1y, float c2x, float c2y, float x, float y) { _p.BezierCurveTo(V(c1x, c1y), V(c2x, c2y), V(x, y)); }
        private static void Z() { _p.ClosePath(); }

        /// <summary>Adds a closed circle to the current path.</summary>
        private static void Circle(float cx, float cy, float r)
        {
            M(cx + r, cy);
            _p.Arc(V(cx, cy), r * _k, Angle.Degrees(0f), Angle.Degrees(360f), ArcDirection.Clockwise);
            Z();
        }

        /// <summary>Adds an open arc (degrees, 0 = right, clockwise on screen) to the current path.</summary>
        private static void ArcPath(float cx, float cy, float r, float from, float to)
        {
            float rad = from * Mathf.Deg2Rad;
            M(cx + Mathf.Cos(rad) * r, cy + Mathf.Sin(rad) * r);
            _p.Arc(V(cx, cy), r * _k, Angle.Degrees(from), Angle.Degrees(to), ArcDirection.Clockwise);
        }

        /// <summary>Adds a closed rectangle to the current path.</summary>
        private static void Box(float x0, float y0, float x1, float y1)
        {
            M(x0, y0); L(x1, y0); L(x1, y1); L(x0, y1); Z();
        }

        /// <summary>Adds a closed rounded rectangle to the current path.</summary>
        private static void Round(float x0, float y0, float x1, float y1, float r)
        {
            M(x0 + r, y0);
            _p.ArcTo(V(x1, y0), V(x1, y1), r * _k);
            _p.ArcTo(V(x1, y1), V(x0, y1), r * _k);
            _p.ArcTo(V(x0, y1), V(x0, y0), r * _k);
            _p.ArcTo(V(x0, y0), V(x1, y0), r * _k);
            Z();
        }

        /// <summary>Adds a closed regular polygon (or star when inner &gt; 0) to the current path.</summary>
        private static void Poly(float cx, float cy, int points, float outer, float inner, float startDeg)
        {
            int n = inner > 0f ? points * 2 : points;
            float step = 360f / n;
            for (int i = 0; i < n; i++)
            {
                float r = inner > 0f && (i & 1) == 1 ? inner : outer;
                float rad = (startDeg + step * i) * Mathf.Deg2Rad;
                float x = cx + Mathf.Cos(rad) * r, y = cy + Mathf.Sin(rad) * r;
                if (i == 0) M(x, y); else L(x, y);
            }
            Z();
        }

        /// <summary>Fills the current path with the main colour (high contrast: white, dark outline).</summary>
        private static void FillA(FillRule rule = FillRule.NonZero) { Paint(_a, rule, false); }

        /// <summary>Fills the current path with the accent colour as a separate part (high contrast: white, dark outline).</summary>
        private static void FillB(FillRule rule = FillRule.NonZero) { Paint(_b, rule, false); }

        /// <summary>Fills the current path with the accent colour as a detail inside the body (high contrast: a dark cut-out).</summary>
        private static void CutB(FillRule rule = FillRule.NonZero) { Paint(_b, rule, true); }

        private static void Paint(Color c, FillRule rule, bool cut)
        {
            if (_hc)
            {
                if (cut)
                {
                    _p.fillColor = Outline;
                    _p.Fill(rule);
                    return;
                }
                _p.strokeColor = Outline;
                _p.lineWidth = _outline * 2f;
                _p.lineJoin = LineJoin.Round;
                _p.Stroke();
                c = Color.white;
            }
            _p.fillColor = c;
            _p.Fill(rule);
        }

        /// <summary>Strokes the current path, width in grid units, main colour.</summary>
        private static void LineA(float width) { StrokeWith(_a, width, false); }

        /// <summary>Strokes the current path as a separate accent part.</summary>
        private static void LineB(float width) { StrokeWith(_b, width, false); }

        /// <summary>Strokes the current path as an accent detail inside the body (high contrast: dark).</summary>
        private static void CutLineB(float width) { StrokeWith(_b, width, true); }

        private static void StrokeWith(Color c, float width, bool cut)
        {
            _p.lineCap = LineCap.Round;
            _p.lineJoin = LineJoin.Round;
            if (_hc)
            {
                if (cut)
                {
                    _p.strokeColor = Outline;
                    _p.lineWidth = width * _k;
                    _p.Stroke();
                    return;
                }
                _p.strokeColor = Outline;
                _p.lineWidth = width * _k + _outline * 2f;
                _p.Stroke();
                c = Color.white;
            }
            _p.strokeColor = c;
            _p.lineWidth = width * _k;
            _p.Stroke();
        }

        // ------------------------------------------------------------------ drawing

        private static void Draw(MeshGenerationContext ctx)
        {
            var e = ctx.visualElement as IconElement;
            if (e == null) return;
            DrawInto(ctx, e.contentRect, e.Id, e.A, e.B);
        }

        /// <summary>
        /// Draws an icon into another element's own visual content (from its generateVisualContent),
        /// centred in <paramref name="r"/> (the element's local space), with the same pen and the
        /// same high-contrast look as an icon element. Lets a text element show an icon without
        /// holding a child, which would stop it sizing to its text.
        /// </summary>
        public static void DrawInto(MeshGenerationContext ctx, Rect r, IconId id, Color a, Color b)
        {
            if (ctx == null) return;
            float size = Mathf.Min(r.width, r.height);
            if (!(size > 0.5f)) return;
            _p = ctx.painter2D;
            _k = size / Grid;
            _origin = new Vector2(r.x + (r.width - size) * 0.5f, r.y + (r.height - size) * 0.5f);
            _hc = Settings.HighContrast;
            _outline = Mathf.Min(3f, size * 0.08f);
            _a = a;
            _b = b;
            _p.lineCap = LineCap.Round;
            _p.lineJoin = LineJoin.Round;
            DrawShape(id);
            _p = null;
        }

        private static void DrawShape(IconId id)
        {
            switch (id)
            {
                case IconId.Credits:
                    // A coin: rim, face and a minted bar.
                    Begin(); Circle(12f, 12f, 9.5f); FillA();
                    Begin(); Circle(12f, 12f, 6.8f); CutB();
                    Begin(); Round(10.6f, 7.6f, 13.4f, 16.4f, 1.2f); FillA();
                    break;
                case IconId.Ore:
                    // A rough chunk with a lit facet and a speck.
                    Begin(); M(4.5f, 15f); L(7f, 7f); L(13f, 3.5f); L(19.5f, 7f); L(20.5f, 15.5f); L(14f, 20.5f); L(7.5f, 19.5f); Z(); FillA();
                    Begin(); M(7f, 7f); L(13f, 3.5f); L(19.5f, 7f); L(12.5f, 11f); Z(); CutB();
                    Begin(); M(8.5f, 15.5f); L(11f, 13f); L(12.5f, 16.5f); Z(); CutB();
                    break;
                case IconId.Alloy:
                    // An ingot: lit top face over a trapezoid body.
                    Begin(); M(3.5f, 19.5f); L(20.5f, 19.5f); L(17.5f, 10f); L(6.5f, 10f); Z(); FillA();
                    Begin(); M(6.5f, 10f); L(17.5f, 10f); L(15.5f, 5.5f); L(8.5f, 5.5f); Z(); FillB();
                    break;
                case IconId.Data:
                    // A cut crystal: crown and pavilion.
                    Begin(); M(12f, 2f); L(20f, 8.5f); L(12f, 22f); L(4f, 8.5f); Z(); FillA();
                    Begin(); M(4f, 8.5f); L(8.5f, 3.6f); L(15.5f, 3.6f); L(20f, 8.5f); Z(); CutB();
                    Begin(); M(12f, 8.5f); L(12f, 20f); CutLineB(1.2f);
                    break;
                case IconId.Map:
                    // A folded chart with a darker middle panel.
                    Begin(); M(3f, 6f); L(9f, 3.5f); L(15f, 6f); L(21f, 3.5f); L(21f, 18f); L(15f, 20.5f); L(9f, 18f); L(3f, 20.5f); Z(); FillA();
                    Begin(); M(9f, 3.5f); L(15f, 6f); L(15f, 20.5f); L(9f, 18f); Z(); CutB();
                    break;
                case IconId.Colonies:
                    // A dome on a ground plate, with a door.
                    Begin(); M(4.5f, 16f); _p.Arc(V(12f, 16f), 7.5f * _k, Angle.Degrees(180f), Angle.Degrees(360f), ArcDirection.Clockwise); Z(); FillA();
                    Begin(); Round(2.5f, 16f, 21.5f, 19.5f, 1.2f); FillB();
                    Begin(); Round(10.6f, 11.8f, 13.4f, 16f, 1f); CutB();
                    break;
                case IconId.Fleet:
                    // A rocket climbing, with a port and an exhaust flame.
                    Begin(); M(12f, 18f); L(14.2f, 18f); L(12f, 22.5f); L(9.8f, 18f); Z(); FillB();
                    Begin(); M(12f, 1.5f); C(15.5f, 4.5f, 17f, 9f, 16.5f, 14f); L(19f, 17f); L(19f, 19.5f); L(15f, 17.8f); L(9f, 17.8f); L(5f, 19.5f); L(5f, 17f); L(7.5f, 14f); C(7f, 9f, 8.5f, 4.5f, 12f, 1.5f); Z(); FillA();
                    Begin(); Circle(12f, 9f, 2.1f); CutB();
                    break;
                case IconId.Research:
                    // A flask with liquid.
                    Begin(); M(9.5f, 2.5f); L(14.5f, 2.5f); L(14.5f, 4f); L(13.8f, 4f); L(13.8f, 9f); L(20.5f, 19f); Q(21.5f, 21.5f, 18.5f, 21.5f); L(5.5f, 21.5f); Q(2.5f, 21.5f, 3.5f, 19f); L(10.2f, 9f); L(10.2f, 4f); L(9.5f, 4f); Z(); FillA();
                    Begin(); M(7.3f, 14.5f); L(16.7f, 14.5f); L(19f, 18.2f); Q(19.6f, 19.6f, 18f, 19.6f); L(6f, 19.6f); Q(4.4f, 19.6f, 5f, 18.2f); Z(); CutB();
                    break;
                case IconId.Command:
                    // A shield with a chevron insignia.
                    Begin(); M(12f, 2f); L(20f, 5f); L(20f, 11f); C(20f, 16f, 16.5f, 20f, 12f, 22f); C(7.5f, 20f, 4f, 16f, 4f, 11f); L(4f, 5f); Z(); FillA();
                    Begin(); M(7.8f, 9.5f); L(12f, 12.5f); L(16.2f, 9.5f); L(16.2f, 12.6f); L(12f, 15.6f); L(7.8f, 12.6f); Z(); CutB();
                    break;
                case IconId.Survey:
                    // Status: a magnifier.
                    Begin(); M(14.8f, 14.8f); L(20.5f, 20.5f); LineA(3.6f);
                    Begin(); Circle(10f, 10f, 7.5f); FillA();
                    Begin(); Circle(10f, 10f, 4.8f); CutB();
                    break;
                case IconId.Outpost:
                    // Status: a flag on a pole with a foot.
                    Begin(); M(8f, 4f); L(19.5f, 7.7f); L(8f, 11.5f); Z(); FillB();
                    Begin(); Round(5.8f, 2.5f, 8.2f, 20.5f, 1f); FillA();
                    Begin(); Round(3.5f, 19.5f, 12.5f, 22f, 1f); FillA();
                    break;
                case IconId.Colony:
                    // Status: a house with a door.
                    Begin(); M(3.5f, 11f); L(12f, 3.5f); L(20.5f, 11f); L(20.5f, 20.5f); L(3.5f, 20.5f); Z(); FillA();
                    Begin(); Round(9.8f, 13.5f, 14.2f, 20.5f, 1f); CutB();
                    break;
                case IconId.Alert:
                    // Status: a warning triangle with an exclamation mark.
                    Begin(); M(12f, 2.5f); L(22.5f, 20.5f); L(1.5f, 20.5f); Z(); FillA();
                    Begin(); Round(10.8f, 8.5f, 13.2f, 14.8f, 1f); CutB();
                    Begin(); Circle(12f, 17.4f, 1.4f); CutB();
                    break;
                case IconId.Locked:
                    // Status: a padlock with a keyhole.
                    Begin(); M(8f, 11f); L(8f, 8f); _p.Arc(V(12f, 8f), 4f * _k, Angle.Degrees(180f), Angle.Degrees(360f), ArcDirection.Clockwise); L(16f, 11f); LineA(2.6f);
                    Begin(); Round(4.5f, 10.5f, 19.5f, 21.5f, 2f); FillA();
                    Begin(); Circle(12f, 15f, 1.8f); CutB();
                    Begin(); Box(11.2f, 15f, 12.8f, 18.8f); CutB();
                    break;
                case IconId.Check:
                    // Status: a disc with a tick.
                    Begin(); Circle(12f, 12f, 10f); FillA();
                    Begin(); M(7f, 12.5f); L(10.5f, 16f); L(17f, 8.5f); CutLineB(2.8f);
                    break;
                case IconId.Ready:
                    // Status: a four-point spark with a small companion.
                    Begin(); M(11f, 2f); Q(12.2f, 10.8f, 20f, 12f); Q(12.2f, 13.2f, 11f, 22f); Q(9.8f, 13.2f, 2f, 12f); Q(9.8f, 10.8f, 11f, 2f); Z(); FillA();
                    Begin(); M(19f, 2f); Q(19.4f, 4.6f, 22f, 5f); Q(19.4f, 5.4f, 19f, 8f); Q(18.6f, 5.4f, 16f, 5f); Q(18.6f, 4.6f, 19f, 2f); Z(); FillB();
                    break;
                case IconId.Chevron:
                    Begin(); M(9f, 5f); L(16f, 12f); L(9f, 19f); LineA(3f);
                    break;
                case IconId.Info:
                    Begin(); Circle(12f, 12f, 10f); FillA();
                    Begin(); Circle(12f, 7.3f, 1.6f); CutB();
                    Begin(); Round(10.8f, 10.2f, 13.2f, 17.8f, 1f); CutB();
                    break;
                case IconId.Timer:
                    // A stopwatch: crown, ring and an elapsed wedge.
                    Begin(); Round(10.2f, 1.5f, 13.8f, 4f, 0.8f); FillA();
                    Begin(); Circle(12f, 13.5f, 8.7f); Circle(12f, 13.5f, 6.4f); FillA(FillRule.OddEven);
                    Begin(); M(12f, 13.5f); L(12f, 8.2f); _p.Arc(V(12f, 13.5f), 5.3f * _k, Angle.Degrees(270f), Angle.Degrees(360f), ArcDirection.Clockwise); Z(); FillB();
                    break;
                case IconId.Power:
                    // A lightning bolt with a spark.
                    Begin(); M(14f, 1.5f); L(4.5f, 13.5f); L(10.8f, 13.5f); L(9f, 22.5f); L(19.5f, 9.8f); L(13.2f, 9.8f); L(15.5f, 1.5f); Z(); FillA();
                    Begin(); Circle(19.5f, 18.5f, 1.8f); FillB();
                    break;
                case IconId.Ship:
                    // A hull flying right, with swept wings.
                    Begin(); M(8.5f, 9f); L(11.5f, 3f); L(15.5f, 9.3f); Z(); FillB();
                    Begin(); M(8.5f, 15f); L(11.5f, 21f); L(15.5f, 14.7f); Z(); FillB();
                    Begin(); M(2.5f, 12f); L(7.5f, 8.3f); L(17.5f, 9f); Q(21.5f, 10f, 22.5f, 12f); Q(21.5f, 14f, 17.5f, 15f); L(7.5f, 15.7f); Z(); FillA();
                    Begin(); M(15.5f, 10.8f); Q(18.5f, 11.2f, 19.5f, 12f); Q(18.5f, 12.8f, 15.5f, 13.2f); Z(); CutB();
                    break;
                case IconId.Station:
                    // A ring station: spokes, ring and hub.
                    Begin(); Box(11.2f, 3.5f, 12.8f, 20.5f); Box(3.5f, 11.2f, 20.5f, 12.8f); FillB();
                    Begin(); Circle(12f, 12f, 9.8f); Circle(12f, 12f, 6.8f); FillA(FillRule.OddEven);
                    Begin(); Circle(12f, 12f, 3f); FillA();
                    break;
                case IconId.Star:
                    Begin(); Poly(12f, 12.8f, 5, 10.5f, 4.4f, -90f); FillA();
                    Begin(); Circle(12f, 12.8f, 2.2f); CutB();
                    break;
                case IconId.Planet:
                    // A ringed planet: back of the ring, globe, front of the ring.
                    Begin(); Ellipse(12f, 12f, 10.8f, 3.4f, -20f, 0f, 360f); LineB(1.7f);
                    Begin(); Circle(12f, 12f, 6.8f); FillA();
                    Begin(); Ellipse(12f, 12f, 10.8f, 3.4f, -20f, 0f, 180f); LineB(1.7f);
                    break;
                case IconId.Anomaly:
                    // Broken rings swirling around a core.
                    Begin(); ArcPath(12f, 12f, 9.5f, -40f, 200f); LineA(2.2f);
                    Begin(); ArcPath(12f, 12f, 6.2f, 140f, 380f); LineA(2.2f);
                    Begin(); Circle(12f, 12f, 2.6f); FillB();
                    break;
                case IconId.Megaproject:
                    // A hexagonal construct with a core.
                    Begin(); Poly(12f, 12f, 6, 10.5f, 0f, -90f); Poly(12f, 12f, 6, 6.6f, 0f, -90f); FillA(FillRule.OddEven);
                    Begin(); Poly(12f, 12f, 6, 3.6f, 0f, -90f); FillB();
                    break;
                case IconId.Event:
                    // An eight-point burst with a centre.
                    Begin(); Poly(12f, 12f, 8, 10.8f, 6.4f, -90f); FillA();
                    Begin(); Circle(12f, 12f, 3.4f); CutB();
                    break;
                case IconId.Queue:
                    // A list of jobs, the last one waiting.
                    Begin(); Round(3.5f, 4f, 20.5f, 7.6f, 1.4f); Round(3.5f, 10.2f, 20.5f, 13.8f, 1.4f); FillA();
                    Begin(); Round(3.5f, 16.4f, 14f, 20f, 1.4f); FillB();
                    break;
                case IconId.Terraform:
                    // A drop with a sprouting leaf.
                    Begin(); M(12f, 2f); C(14f, 5f, 19f, 10f, 19f, 15f); C(19f, 19f, 15.9f, 22f, 12f, 22f); C(8.1f, 22f, 5f, 19f, 5f, 15f); C(5f, 10f, 10f, 5f, 12f, 2f); Z(); FillA();
                    Begin(); M(8.8f, 18.4f); Q(8.6f, 12f, 15.4f, 11.6f); Q(15.6f, 18f, 8.8f, 18.4f); Z(); CutB();
                    break;
                case IconId.Settings:
                    // A gear with a hub.
                    Begin(); Gear(12f, 12f, 10.5f, 7.6f, 8); FillA();
                    Begin(); Circle(12f, 12f, 3.2f); CutB();
                    break;
                case IconId.Reward:
                    // A gift box: bow, lid, box and ribbon.
                    Begin(); M(12f, 7.2f); L(7.2f, 3f); L(6.5f, 7.2f); Z(); M(12f, 7.2f); L(16.8f, 3f); L(17.5f, 7.2f); Z(); FillB();
                    Begin(); Round(4.5f, 11f, 19.5f, 21.5f, 1.2f); Round(3f, 7f, 21f, 11.2f, 1.2f); FillA();
                    Begin(); Box(10.8f, 7f, 13.2f, 21.5f); CutB();
                    break;
                case IconId.Close:
                    Begin(); M(6f, 6f); L(18f, 18f); M(18f, 6f); L(6f, 18f); LineA(3f);
                    break;
                case IconId.Comet:
                    // v0.30.0, a Transient: a bright head with three tapering tail strokes behind it.
                    Begin(); M(12.6f, 7.4f); L(2.5f, 15.5f); L(14.4f, 10.4f); Z(); FillB();
                    Begin(); M(14.2f, 9.6f); L(5.5f, 21f); L(16.6f, 12.2f); Z(); FillB();
                    Begin(); M(15.8f, 11.6f); L(11f, 22f); L(18.2f, 13.6f); Z(); FillB();
                    Begin(); Circle(16.5f, 7.5f, 5.2f); FillA();
                    Begin(); Circle(15.2f, 6.2f, 1.8f); CutB();
                    break;
                case IconId.Overdrive:
                    // v0.30.0, Overdrive: a ring with a lightning chevron through it.
                    Begin(); Circle(12f, 12f, 10f); Circle(12f, 12f, 7.2f); FillA(FillRule.OddEven);
                    Begin(); M(13.6f, 3.5f); L(7f, 13.2f); L(11.4f, 13.2f); L(10.2f, 20.5f); L(17f, 10.6f); L(12.6f, 10.6f); Z(); FillB();
                    break;
                case IconId.Cache:
                    // v0.30.0, a Drift Cache: a hexagonal crate with its bands.
                    Begin(); Poly(12f, 12f, 6, 10f, 0f, 30f); FillA();
                    Begin(); M(12f, 12f); L(12f, 21.5f); M(12f, 12f); L(3.6f, 7.2f); M(12f, 12f); L(20.4f, 7.2f); CutLineB(1.6f);
                    break;
            }
        }

        /// <summary>
        /// Adds part of a rotated ellipse (degrees along the ellipse, clockwise on screen) to the
        /// current path, as short line segments.
        /// </summary>
        private static void Ellipse(float cx, float cy, float rx, float ry, float rotDeg, float from, float to)
        {
            const int segments = 24;
            float rot = rotDeg * Mathf.Deg2Rad, cr = Mathf.Cos(rot), sr = Mathf.Sin(rot);
            for (int i = 0; i <= segments; i++)
            {
                float t = (from + (to - from) * i / segments) * Mathf.Deg2Rad;
                float ex = Mathf.Cos(t) * rx, ey = Mathf.Sin(t) * ry;
                float x = cx + ex * cr - ey * sr, y = cy + ex * sr + ey * cr;
                if (i == 0) M(x, y); else L(x, y);
            }
        }

        /// <summary>Adds a closed gear outline with square-ish teeth to the current path.</summary>
        private static void Gear(float cx, float cy, float outer, float inner, int teeth)
        {
            float step = 360f / teeth;
            bool first = true;
            for (int i = 0; i < teeth; i++)
            {
                float a = i * step;
                // Each tooth: root, rise, top, top, fall (fractions of the tooth step).
                GearPoint(cx, cy, inner, a - step * 0.5f, ref first);
                GearPoint(cx, cy, inner, a - step * 0.22f, ref first);
                GearPoint(cx, cy, outer, a - step * 0.15f, ref first);
                GearPoint(cx, cy, outer, a + step * 0.15f, ref first);
                GearPoint(cx, cy, inner, a + step * 0.22f, ref first);
            }
            Z();
        }

        private static void GearPoint(float cx, float cy, float r, float deg, ref bool first)
        {
            float rad = deg * Mathf.Deg2Rad;
            float x = cx + Mathf.Cos(rad) * r, y = cy + Mathf.Sin(rad) * r;
            if (first) { M(x, y); first = false; }
            else L(x, y);
        }
    }
}
