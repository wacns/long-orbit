using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace LongOrbit.Client
{
    /// <summary>The generated HUD panel textures (see <see cref="HudSkin"/>). Order is part of the contract.</summary>
    public enum SkinPart { Frame, Shadow, GradientSurface, GradientTeal, GradientGold, BarFill, BarTip, Shimmer }

    /// <summary>
    /// The HUD's panel material: the palette and a handful of small textures generated in code
    /// (no files): a 9-slice frame (a lit top edge on rounded corners), a soft drop shadow, vertical gradient strips, a bar
    /// fill with a glowing tip, a shimmer streak and a radial flare (for HudMotion.Flare).
    ///
    /// Every texture is white (or a white-to-grey ramp) with alpha, so one texture serves every
    /// colour through the background tint. They are sRGB textures holding gamma-encoded values:
    /// the project renders in Linear and the panel does not force gamma, so this is what makes a
    /// texel look the same as the USS colour with the same numbers (and keeps them eligible for
    /// the panel's dynamic atlas). Clamp, bilinear, no mips, readable. About 150 KB in all.
    ///
    /// Decorations are children with the classes "skin skin-&lt;part&gt;", inserted first in their
    /// host so content draws over them. They never set style.display: the HUD style sheet hides
    /// every .skin in high contrast (.root.hc .skin), leaving the opaque high-contrast surfaces.
    /// </summary>
    public static class HudSkin
    {
        // ------------------------------------------------------------------ palette

        /// <summary>Deepest surface: sheets, the tab bar, modal backdrops.</summary>
        public static readonly Color Surface0 = new Color32(8, 11, 32, 240);
        /// <summary>Raised surface: cards.</summary>
        public static readonly Color Surface1 = new Color32(20, 26, 68, 235);
        /// <summary>Highlighted surface: inner boxes, selected rows.</summary>
        public static readonly Color Surface2 = new Color32(30, 38, 92, 235);
        /// <summary>Hairline borders and the frame tint.</summary>
        public static readonly Color Border = new Color32(120, 150, 255, 89);
        /// <summary>Act: primary buttons, progress, good state.</summary>
        public static readonly Color Teal = new Color32(53, 208, 200, 255);
        /// <summary>Reward only.</summary>
        public static readonly Color Gold = new Color32(255, 214, 107, 255);
        /// <summary>A problem that needs attention (always with an icon).</summary>
        public static readonly Color Amber = new Color32(245, 165, 36, 255);
        /// <summary>A blocking problem (always with an icon).</summary>
        public static readonly Color Red = new Color32(240, 84, 84, 255);
        /// <summary>Primary text and the resource values: pure white.</summary>
        public static readonly Color TextHi = new Color32(255, 255, 255, 255);
        /// <summary>Secondary text.</summary>
        public static readonly Color TextMid = new Color32(190, 198, 240, 255);
        /// <summary>Fill of a disabled button (replaces the old opacity 0.4).</summary>
        public static readonly Color DisabledFill = new Color32(40, 44, 70, 255);
        /// <summary>Text of a disabled button: 4.5:1 or better on <see cref="DisabledFill"/>.</summary>
        public static readonly Color DisabledText = new Color32(150, 156, 190, 255);

        /// <summary>Class of every decoration child (and of HudMotion's flare and shimmer).</summary>
        public const string SkinClass = "skin";

        /// <summary>
        /// How far a Shadow decoration must reach outside its caster on every side, in panel units.
        /// The texture is clear under the caster only when the element is exactly this much larger
        /// on each side (its drop is baked in), so code that places a shadow itself uses this.
        /// </summary>
        public const float ShadowOutset = ShadowReach;

        /// <summary>
        /// The BarFill texture's rounded ends, in texels: code that uses it as a plain
        /// backgroundImage (not through Decorate) sets -unity-slice-left/right to this.
        /// </summary>
        public const int BarEndSlice = BarSlice;

        // ------------------------------------------------------------------ geometry of the textures

        /// <summary>The frame's 9-slice and the corner radius drawn inside it, in texels.</summary>
        private const int FrameSlice = 16;
        private const float FrameRadius = 12f;
        /// <summary>How far the shadow element reaches outside its host on every side, in panel units, and its 9-slice size.</summary>
        private const int ShadowReach = 20;
        private const int ShadowSlice = 24;
        /// <summary>How far the shadow is dropped below its host (baked into the texture), in texels.</summary>
        private const int ShadowDrop = 4;
        /// <summary>Corner radius of the shadow's host and caster rectangles, in texels (inside the corner slices).</summary>
        private const float ShadowRadius = 4f;
        private const int BarSlice = 8;
        /// <summary>The glowing tip: its size and how far it hangs out past the end and edges of the fill.</summary>
        private const float TipWidth = 28f, TipOverhangY = 8f;

        private static readonly string[] PartClasses =
        {
            "skin-frame", "skin-shadow", "skin-gradientsurface", "skin-gradientteal", "skin-gradientgold", "skin-barfill", "skin-bartip", "skin-shimmer",
        };

        private static readonly Texture2D[] Textures = new Texture2D[PartClasses.Length];
        private static Texture2D _flare;
        private static bool _inited;
        private static readonly EventCallback<GeometryChangedEvent> MatchRadiusCallback = MatchHostRadius;
        private static readonly EventCallback<GeometryChangedEvent> FrameScaleCallback = FitFrameToHost;

        /// <summary>
        /// Builds every texture once. Idempotent and lazy (Get and Decorate call it); safe to call
        /// again after <see cref="Release"/>. Releases itself when the application quits.
        /// </summary>
        public static void Init()
        {
            if (_inited && Textures[0] != null) return;
            _inited = true;
            Textures[(int)SkinPart.Frame] = Build("LO_SkinFrame", 64, 64, FramePixel);
            Textures[(int)SkinPart.Shadow] = Build("LO_SkinShadow", 64, 64, ShadowPixel);
            Textures[(int)SkinPart.GradientSurface] = Build("LO_SkinGradientSurface", 1, 256, SurfacePixel);
            Textures[(int)SkinPart.GradientTeal] = Build("LO_SkinGradientTeal", 1, 256, GlossPixel);
            Textures[(int)SkinPart.GradientGold] = Build("LO_SkinGradientGold", 1, 256, GoldPixel);
            Textures[(int)SkinPart.BarFill] = Build("LO_SkinBarFill", 256, 32, BarPixel);
            Textures[(int)SkinPart.BarTip] = Build("LO_SkinBarTip", 32, 32, TipPixel);
            Textures[(int)SkinPart.Shimmer] = Build("LO_SkinShimmer", 64, 256, ShimmerPixel);
            _flare = Build("LO_SkinFlare", 64, 64, FlarePixel);
            Application.quitting -= Release;
            Application.quitting += Release;
        }

        /// <summary>The texture of a part (built on first use).</summary>
        public static Texture2D Get(SkinPart part)
        {
            Init();
            int i = (int)part;
            return i >= 0 && i < Textures.Length ? Textures[i] : null;
        }

        /// <summary>The radial flare HudMotion.Flare draws (white, soft edge).</summary>
        public static Texture2D FlareTexture()
        {
            Init();
            return _flare;
        }

        /// <summary>The USS class of a part's decoration: "skin-frame", "skin-shadow" and so on.</summary>
        public static string PartClass(SkinPart part)
        {
            int i = (int)part;
            return i >= 0 && i < PartClasses.Length ? PartClasses[i] : "skin-unknown";
        }

        /// <summary>
        /// Adds a decoration to a host: an absolute, unpickable child inserted ahead of the host's
        /// content (index 0 for the first one; several stack shadow, fills, tip and shimmer, frame), with the classes "skin skin-&lt;part&gt;", the part's texture,
        /// its 9-slice margins and the tint. Placement per part:
        /// - Frame: fills the host inside its border (9-slice, 16 texels): a lit top edge that follows
        ///   the host's rounded top corners (the slice is scaled to the host's inner radius) and a
        ///   faint glow under it. No outline of its own: the host's USS border is the one outline.
        /// - Shadow: reaches 20 units outside the host on every side (9-slice, 24 texels), dropped 4
        ///   units, and clear under the host itself. Tint it dark (for example Color.black).
        /// - GradientSurface / GradientTeal / GradientGold: fill the host and follow its corner radii.
        ///   These are neutral ramps coloured by the tint (Surface1, Teal, Gold); a white tint on
        ///   GradientTeal or GradientGold means the palette colour of that part.
        /// - BarFill: fills the host (put it in the bar's fill element; 9-slice ends, 8 texels).
        /// - BarTip: a 28-unit glow hanging over the right end of the host.
        /// - Shimmer: a static diagonal streak over the whole host (HudMotion.Shimmer animates one).
        /// The returned element can be restyled further. Never sets style.display.
        /// </summary>
        public static VisualElement Decorate(VisualElement host, SkinPart part, Color tint)
        {
            Init();
            var d = new VisualElement { pickingMode = PickingMode.Ignore };
            d.AddToClassList(SkinClass);
            d.AddToClassList(PartClass(part));
            var s = d.style;
            s.position = Position.Absolute;
            s.flexShrink = 0;
            s.backgroundImage = new StyleBackground(Get(part));
            if (tint == Color.white && part == SkinPart.GradientTeal) tint = Teal;
            if (tint == Color.white && part == SkinPart.GradientGold) tint = Gold;
            s.unityBackgroundImageTintColor = tint;
            switch (part)
            {
                case SkinPart.Frame:
                    Inset(s, 0f, 0f, 0f, 0f);
                    Slice(s, FrameSlice, FrameSlice, FrameSlice, FrameSlice);
                    d.RegisterCallback(FrameScaleCallback);
                    break;
                case SkinPart.Shadow:
                    Inset(s, -ShadowReach, -ShadowReach, -ShadowReach, -ShadowReach);
                    // The top slice also holds the dropped caster's rounded top corners.
                    Slice(s, ShadowSlice, ShadowSlice + ShadowDrop, ShadowSlice, ShadowSlice);
                    break;
                case SkinPart.BarFill:
                    Inset(s, 0f, 0f, 0f, 0f);
                    Slice(s, BarSlice, 0, BarSlice, 0);
                    d.RegisterCallback(MatchRadiusCallback);
                    break;
                case SkinPart.BarTip:
                    s.right = -TipWidth * 0.5f;
                    s.width = TipWidth;
                    s.top = -TipOverhangY;
                    s.bottom = -TipOverhangY;
                    break;
                default:
                    Inset(s, 0f, 0f, 0f, 0f);
                    if (part != SkinPart.Shimmer) d.RegisterCallback(MatchRadiusCallback);
                    break;
            }
            if (host != null) host.Insert(InsertIndex(host, Rank(part)), d);
            return d;
        }

        /// <summary>
        /// Stacking of decorations, back to front: shadow, fills (gradients, bar fill), bar tip and
        /// shimmer, frame. Decorations stay ahead of the host's content in that order whatever order
        /// they were added in.
        /// </summary>
        private static int Rank(SkinPart part)
        {
            switch (part)
            {
                case SkinPart.Shadow: return 0;
                case SkinPart.BarTip:
                case SkinPart.Shimmer: return 2;
                case SkinPart.Frame: return 3;
                default: return 1;
            }
        }

        private static int RankOf(VisualElement child)
        {
            for (int i = 0; i < PartClasses.Length; i++)
                if (child.ClassListContains(PartClasses[i])) return Rank((SkinPart)i);
            return 2;   // HudMotion's flare and shimmer
        }

        /// <summary>After the leading decorations of the same or a lower rank.</summary>
        private static int InsertIndex(VisualElement host, int rank)
        {
            int i = 0;
            while (i < host.childCount && host[i].ClassListContains(SkinClass) && RankOf(host[i]) <= rank) i++;
            return i;
        }

        /// <summary>Memory of the generated textures, in bytes (1 MB or less by design).</summary>
        public static long TextureBytes()
        {
            long total = 0;
            for (int i = 0; i < Textures.Length; i++) total += Bytes(Textures[i]);
            return total + Bytes(_flare);
        }

        /// <summary>Destroys the textures. The next Get or Decorate builds them again.</summary>
        public static void Release()
        {
            Application.quitting -= Release;
            for (int i = 0; i < Textures.Length; i++)
            {
                DestroyObject(Textures[i]);
                Textures[i] = null;
            }
            DestroyObject(_flare);
            _flare = null;
            _inited = false;
        }

        // ------------------------------------------------------------------ helpers

        private static void Inset(IStyle s, float left, float top, float right, float bottom)
        {
            s.left = left;
            s.top = top;
            s.right = right;
            s.bottom = bottom;
        }

        private static void Slice(IStyle s, int left, int top, int right, int bottom)
        {
            s.unitySliceLeft = left;
            s.unitySliceTop = top;
            s.unitySliceRight = right;
            s.unitySliceBottom = bottom;
            s.unitySliceScale = 1f;
        }

        /// <summary>Gives a fill decoration its host's rounded corners (a child is not clipped by them).</summary>
        private static void MatchHostRadius(GeometryChangedEvent evt)
        {
            var d = evt.currentTarget as VisualElement;
            var host = d != null ? d.parent : null;
            if (host == null) return;
            var h = host.resolvedStyle;
            var r = d.resolvedStyle;
            if (r.borderTopLeftRadius != h.borderTopLeftRadius) d.style.borderTopLeftRadius = h.borderTopLeftRadius;
            if (r.borderTopRightRadius != h.borderTopRightRadius) d.style.borderTopRightRadius = h.borderTopRightRadius;
            if (r.borderBottomLeftRadius != h.borderBottomLeftRadius) d.style.borderBottomLeftRadius = h.borderBottomLeftRadius;
            if (r.borderBottomRightRadius != h.borderBottomRightRadius) d.style.borderBottomRightRadius = h.borderBottomRightRadius;
        }

        /// <summary>
        /// Scales a frame's 9-slice so its drawn corner radius (12 texels) matches the host's inner
        /// top corner radius (the frame sits inside the border), and never past half the host.
        /// </summary>
        private static void FitFrameToHost(GeometryChangedEvent evt)
        {
            var d = evt.currentTarget as VisualElement;
            var host = d != null ? d.parent : null;
            if (host == null) return;
            var h = host.resolvedStyle;
            float inner = Mathf.Max(h.borderTopLeftRadius, h.borderTopRightRadius) - h.borderTopWidth;
            float scale = Mathf.Clamp(inner / FrameRadius, 0.25f, 2f);
            Rect r = d.layout;
            if (!float.IsNaN(r.width) && !float.IsNaN(r.height))
                scale = Mathf.Max(0.05f, Mathf.Min(scale, Mathf.Min(r.width, r.height) / (2f * FrameSlice)));
            if (Mathf.Abs(d.resolvedStyle.unitySliceScale - scale) > 0.001f) d.style.unitySliceScale = scale;
        }

        private static long Bytes(Texture2D t)
        {
            return t == null ? 0 : (long)t.width * t.height * 4;
        }

        private static void DestroyObject(UnityEngine.Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(o);
            else UnityEngine.Object.DestroyImmediate(o);
        }

        /// <summary>Returns (gamma luminance, alpha) for texel (x, y) counted from the TOP-left corner.</summary>
        private delegate Vector2 PixelFunc(int x, int y, int w, int h);

        private static Texture2D Build(string name, int w, int h, PixelFunc f)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false, false)
            {
                name = name,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.DontSave,
            };
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                // Texture rows run bottom-up; the functions think top-down.
                int row = (h - 1 - y) * w;
                for (int x = 0; x < w; x++)
                {
                    Vector2 la = f(x, y, w, h);
                    byte l = (byte)Mathf.RoundToInt(Mathf.Clamp01(la.x) * 255f);
                    byte a = (byte)Mathf.RoundToInt(Mathf.Clamp01(la.y) * 255f);
                    px[row + x] = new Color32(l, l, l, a);
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, false);   // stays readable: the dynamic atlas copies from it
            return tex;
        }

        private static float Coverage(float signedDistance)
        {
            return Mathf.Clamp01(0.5f - signedDistance);
        }

        // The frame: a lit 1.5-texel edge along the rounded outline, full at the top and fading out
        // down the corner arcs (gone by the end of the corner), and a faint inner glow under it.
        // Transparent elsewhere: nothing outside the rounded corners, no outline of its own.
        private static Vector2 FramePixel(int x, int y, int w, int h)
        {
            float px = x + 0.5f, py = y + 0.5f;
            float sd = RoundedBox(px, py, 0f, 0f, w, h, FrameRadius);
            float inside = Coverage(sd);
            float rim = inside - Coverage(sd + 1.5f);
            float top = Mathf.Clamp01(1f - py / FrameRadius);
            float alpha = rim * top;
            // Soft inner glow fading down from the top edge.
            if (py < FrameRadius) alpha = Mathf.Max(alpha, inside * 0.1f * (1f - py / FrameRadius));
            return new Vector2(1f, alpha);
        }

        // The shadow: cast by a rectangle the size of the host dropped by 4 texels, softening over
        // 16 texels. It is clear under the host itself (apart from a 2-texel overlap at its edge),
        // because the decoration draws over the host's own background colour.
        private static Vector2 ShadowPixel(int x, int y, int w, int h)
        {
            float px = x + 0.5f, py = y + 0.5f;
            float lo = ShadowReach, hiX = w - ShadowReach, hiY = h - ShadowReach;
            float cast = RoundedBox(px, py - ShadowDrop, lo, lo, hiX, hiY, ShadowRadius);
            float hostEdge = RoundedBox(px, py, lo, lo, hiX, hiY, ShadowRadius);
            float t = Mathf.Clamp01(cast / (ShadowReach - ShadowDrop));
            float fall = 1f - t * t * (3f - 2f * t);
            float clearUnderHost = Mathf.Clamp01((hostEdge + 2f) / 2f);
            return new Vector2(0f, 0.6f * fall * fall * clearUnderHost);
        }

        /// <summary>Signed distance (negative inside) to a rounded box.</summary>
        private static float RoundedBox(float px, float py, float x0, float y0, float x1, float y1, float radius)
        {
            float qx = Mathf.Max(x0 + radius - px, px - (x1 - radius));
            float qy = Mathf.Max(y0 + radius - py, py - (y1 - radius));
            float ox = Mathf.Max(qx, 0f), oy = Mathf.Max(qy, 0f);
            return Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(qx, qy), 0f) - radius;
        }

        // Neutral panel ramp: lighter at the top, a 1-texel sheen line, darker towards the bottom.
        private static Vector2 SurfacePixel(int x, int y, int w, int h)
        {
            float t = y / (float)(h - 1);
            float l = Mathf.Lerp(1f, 0.62f, Mathf.Sqrt(t));
            if (y < 2) l = 1f;
            return new Vector2(l, 1f);
        }

        // Glossy button ramp: a bright top band, a soft step at the middle and a deeper base.
        private static Vector2 GlossPixel(int x, int y, int w, int h)
        {
            float t = y / (float)(h - 1);
            float l = t < 0.5f ? Mathf.Lerp(1f, 0.9f, t * 2f) : Mathf.Lerp(0.82f, 0.66f, (t - 0.5f) * 2f);
            if (y < 3) l = 1f;
            return new Vector2(l, 1f);
        }

        // Reward ramp: like the gloss but brighter overall, so gold stays warm rather than brown.
        private static Vector2 GoldPixel(int x, int y, int w, int h)
        {
            float t = y / (float)(h - 1);
            float l = t < 0.45f ? Mathf.Lerp(1f, 0.95f, t / 0.45f) : Mathf.Lerp(0.88f, 0.74f, (t - 0.45f) / 0.55f);
            if (y < 3) l = 1f;
            return new Vector2(l, 1f);
        }

        // Bar fill: a bright core line above the middle, darker lower edge, rounded 8-texel ends,
        // and a gentle brightening towards the leading (right) end.
        private static Vector2 BarPixel(int x, int y, int w, int h)
        {
            float v = (y + 0.5f) / h;
            float core = Mathf.Exp(-Mathf.Pow((v - 0.32f) / 0.16f, 2f));
            float l = Mathf.Lerp(0.72f, 0.9f, 1f - v) + 0.12f * core;
            l *= Mathf.Lerp(0.88f, 1f, x / (float)(w - 1));
            if (y == 0) l = Mathf.Min(1f, l + 0.15f);
            // Rounded ends (radius = the slice), so a short fill still reads as a pill.
            float r = BarSlice;
            float cx = x + 0.5f < r ? r : (x + 0.5f > w - r ? w - r : x + 0.5f);
            float cy = Mathf.Clamp(y + 0.5f, r, h - r);
            float dx = x + 0.5f - cx, dy = y + 0.5f - cy;
            float alpha = Coverage(Mathf.Sqrt(dx * dx + dy * dy) - r);
            return new Vector2(Mathf.Clamp01(l), alpha);
        }

        // The tip: a white-hot core in a soft round glow.
        private static Vector2 TipPixel(int x, int y, int w, int h)
        {
            float dx = (x + 0.5f) / w * 2f - 1f, dy = (y + 0.5f) / h * 2f - 1f;
            float r = Mathf.Sqrt(dx * dx + dy * dy);
            float glow = Mathf.Clamp01(1f - r);
            glow = glow * glow;
            float core = Mathf.Clamp01(1f - r / 0.3f);
            return new Vector2(1f, Mathf.Clamp01(glow * 0.85f + core));
        }

        // The shimmer: a soft diagonal streak, strongest in the middle, fading at both ends.
        private static Vector2 ShimmerPixel(int x, int y, int w, int h)
        {
            float centre = w * 0.5f + (y - h * 0.5f) * 0.18f;
            float d = (x + 0.5f - centre) / (w * 0.16f);
            float streak = Mathf.Exp(-d * d);
            float v = (y + 0.5f) / h;
            float ends = Mathf.Sin(v * Mathf.PI);
            return new Vector2(1f, 0.55f * streak * ends);
        }

        // The flare: a bright ring with a soft inner glow.
        private static Vector2 FlarePixel(int x, int y, int w, int h)
        {
            float dx = (x + 0.5f) / w * 2f - 1f, dy = (y + 0.5f) / h * 2f - 1f;
            float r = Mathf.Sqrt(dx * dx + dy * dy);
            float ring = Mathf.Exp(-Mathf.Pow((r - 0.72f) / 0.12f, 2f));
            float fill = Mathf.Clamp01(1f - r) * 0.45f;
            float edge = Mathf.Clamp01((1f - r) * 8f);
            return new Vector2(1f, Mathf.Clamp01(ring + fill) * edge);
        }
    }
}
