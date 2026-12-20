using System;
using System.Collections.Generic;
using LongOrbit.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace LongOrbit.Client
{
    /// <summary>
    /// The loading screen shown from the first frame after Unity's own splash until the game is
    /// ready: the planet over a deep indigo sky gradient, the name as a glowing wordmark in the
    /// display face, a progress bar with a bright leading edge and a whole-number percentage, and
    /// one short line naming the current startup step. GameApp owns it and drives it (GameApp.Startup).
    ///
    /// It is built in the HUD's UIDocument before the HUD exists, with inline styles only, so it
    /// needs neither the HUD root's classes nor the style sheet. Its fonts come from HudFonts and its
    /// bar textures and colours from HudSkin; when either is missing it falls back to Unity's font
    /// and flat colours. It covers the whole screen, is opaque (the deep indigo fill stays under the
    /// gradient) and takes every pointer event, so whatever is built or drawn beneath it stays
    /// unseen and untouched until it has faded away.
    ///
    /// Settings (read once, Settings.Load runs first): the text size scales the panel exactly as
    /// the HUD does and is handed over to the HUD when that is created; high contrast drops the
    /// glow, the star dust and the bar textures for flat, brighter colours; reduced motion makes the
    /// bar jump instead of glide and removes the fade. The content keeps inside the device safe area.
    ///
    /// <see cref="OpenPreview"/> draws the same screen, complete, over a running HUD (the scripted
    /// art shots); a preview takes neither the panel scale nor the root.
    /// </summary>
    public sealed class LoadingScreen
    {
        /// <summary>The game's deep indigo: the camera's clear colour and the splash colour (IconRenderer.DeepIndigo).</summary>
        public static readonly Color DeepIndigo = new Color(0.027f, 0.035f, 0.115f, 1f);

        /// <summary>The screen stays at least this long once it can be seen, so it never just flashes by.</summary>
        public const float MinimumSeconds = 0.6f;
        /// <summary>Length of the fade into the game (the HUD's overlay fade). Reduced motion removes the screen at once instead.</summary>
        public const float FadeSeconds = HudMotion.OverlayFadeSeconds;
        /// <summary>The bar glides to a new value at this many bar lengths per second at most (never backwards).</summary>
        private const float FillPerSecond = 2.5f;

        public const string OverlayName = "loading";

        private const float BarHeight = 20f, TipSize = 48f;

        private static readonly Color MutedColorContrast = new Color32(228, 232, 255, 255);
        private static readonly Color FillColorFlat = new Color32(53, 208, 200, 255);
        private static readonly Color FillColorContrast = new Color32(130, 255, 246, 255);
        private static readonly Color WarnColor = new Color32(255, 182, 64, 255);
        private static readonly Color WarnColorContrast = new Color32(255, 200, 110, 255);
        private static readonly Color ActTextColor = new Color32(4, 32, 31, 255);

        private readonly UIDocument _document;
        private readonly VisualElement _overlay, _backdrop, _content, _barHost, _track, _fill, _tip, _errorBox;
        private readonly Label _title, _percent, _step, _errorLine;
        private readonly Button _retry;
        private readonly List<string> _missing = new List<string>();
        private readonly bool _preview;
        private VisualElement _root;
        private PanelSettings _panel;
        private Action _onRetry;
        /// <summary>High contrast as the screen was last styled: the backdrop leaves out its glow and star dust.</summary>
        private bool _flatBackdrop;

        /// <summary>The panel asset's own scale while this screen has multiplied it by the text size; see HandOverToHud.</summary>
        private float _panelScale0 = 1f;
        private bool _holdsPanel, _holdsRoot;

        private float _target, _shown;
        private bool _fading;
        private float _fadeStart;

        private Rect _appliedSafeArea;
        private Vector2 _appliedScreen;
        private float _appliedPanelWidth;

        /// <summary>True once the screen has been taken away for good.</summary>
        public bool Removed { get; private set; }

        /// <summary>True while the screen is in the panel (fading counts as visible).</summary>
        public bool Visible { get { return !Removed && _overlay.panel != null; } }

        public bool Fading { get { return _fading && !Removed; } }

        /// <summary>The whole-number percentage on screen now.</summary>
        public int Percent { get; private set; }

        /// <summary>The highest percentage that was ever on screen.</summary>
        public int PeakPercent { get; private set; }

        /// <summary>True when the bar has caught up with the progress the startup has reported.</summary>
        public bool CaughtUp { get { return _shown >= _target - 0.0005f; } }

        /// <summary>The step line on screen now.</summary>
        public string StepText { get { return _step.text ?? ""; } }

        /// <summary>
        /// Seconds this screen has been in view: counted only once Unity's splash has finished, and
        /// from the moment its first frame had been drawn (see Tick).
        /// </summary>
        public float SecondsInView { get; private set; }

        /// <summary>Frames this screen has been in view (same rule as <see cref="SecondsInView"/>).</summary>
        public int FramesInView { get; private set; }

        /// <summary>True while the screen is the last child of the document root: the one drawn over all the others.</summary>
        public bool OnTop
        {
            get { return Visible && _root != null && _overlay.parent == _root && _root[_root.childCount - 1] == _overlay; }
        }

        /// <summary>True while the error line and the Retry button are shown.</summary>
        public bool ErrorShown { get; private set; }

        /// <summary>
        /// True while the planet above the name is the rendered logo texture and that texture is still
        /// alive; false when the plain fallback planet is drawn (no logo in the scene, or a destroyed one).
        /// </summary>
        public bool UsesLogo { get { return _usesLogo && _logo != null; } }

        private readonly Texture2D _logo;
        private readonly bool _usesLogo;

        /// <summary>Every text this screen has shown that was a missing string-table key ("[loading.x]"). Empty when all is well.</summary>
        public IList<string> MissingKeys { get { return _missing; } }

        public LoadingScreen(UIDocument document, Texture2D logo) : this(document, logo, false) { }

        private LoadingScreen(UIDocument document, Texture2D logo, bool preview)
        {
            _document = document;
            _logo = logo;
            _usesLogo = logo != null;
            _preview = preview;
            // Both are lazy and idempotent; the fonts are small and loaded synchronously, so the
            // first painted frame already has them.
            HudFonts.Init();
            HudSkin.Init();

            _overlay = new VisualElement { name = OverlayName };
            _overlay.style.position = Position.Absolute;
            _overlay.style.left = 0; _overlay.style.top = 0; _overlay.style.right = 0; _overlay.style.bottom = 0;
            // The opaque fill stays under the gradient, so the screen is opaque whatever the gradient's alpha.
            _overlay.style.backgroundColor = DeepIndigo;
            _overlay.style.color = Color.white;
            // The same choice as the HUD root makes (see Hud.Init): the standard generator has never scrambled text.
            _overlay.style.unityTextGenerator = TextGeneratorType.Standard;
            // Nothing beneath the screen can be pressed while it is up.
            _overlay.pickingMode = PickingMode.Position;

            // The sky: a vertical gradient with two soft glows and a dusting of faint stars, drawn as
            // one mesh (no texture), regenerated only when its size changes.
            _backdrop = new VisualElement { name = "loading-backdrop" };
            _backdrop.style.position = Position.Absolute;
            _backdrop.style.left = 0; _backdrop.style.top = 0; _backdrop.style.right = 0; _backdrop.style.bottom = 0;
            _backdrop.pickingMode = PickingMode.Ignore;
            _backdrop.generateVisualContent += DrawBackdrop;
            _overlay.Add(_backdrop);

            _content = new VisualElement();
            _content.style.flexGrow = 1;
            _content.style.alignItems = Align.Center;
            _content.style.justifyContent = Justify.Center;
            _content.pickingMode = PickingMode.Ignore;
            _overlay.Add(_content);

            _content.Add(BuildEmblem(logo));

            // On a short window only the planet gives way; the texts and the bar keep their size.
            // The name and the percentage stay pure white: the scripted check counts their bright pixels.
            _title = NewLabel(76f, Color.white, true);
            _title.name = "loading-title";
            _title.style.letterSpacing = 6f;
            _title.style.marginBottom = 56f;
            _content.Add(_title);

            // The bar: a track with the fill inside (clipped to its rounded ends), and the glowing
            // tip beside it in the same host, so the glow is not clipped.
            _barHost = new VisualElement();
            _barHost.style.width = 600f;
            _barHost.style.maxWidth = Length.Percent(78f);
            _barHost.style.height = BarHeight;
            _barHost.style.flexShrink = 0;
            _barHost.pickingMode = PickingMode.Ignore;
            _content.Add(_barHost);

            _track = new VisualElement { name = "loading-bar" };
            _track.style.width = Length.Percent(100f);
            _track.style.height = Length.Percent(100f);
            _track.style.overflow = Overflow.Hidden;
            Round(_track, BarHeight * 0.5f);
            _track.pickingMode = PickingMode.Ignore;
            _barHost.Add(_track);

            _fill = new VisualElement();
            _fill.style.height = Length.Percent(100f);
            _fill.style.width = Length.Percent(0f);
            Round(_fill, BarHeight * 0.5f);
            _fill.pickingMode = PickingMode.Ignore;
            _track.Add(_fill);

            _tip = new VisualElement { name = "loading-bar-tip" };
            _tip.style.position = Position.Absolute;
            _tip.style.width = TipSize;
            _tip.style.height = TipSize;
            _tip.style.top = (BarHeight - TipSize) * 0.5f;
            _tip.style.marginLeft = -TipSize * 0.5f;
            _tip.style.left = Length.Percent(0f);
            _tip.pickingMode = PickingMode.Ignore;
            _barHost.Add(_tip);

            _percent = NewLabel(36f, Color.white, true);
            _percent.style.marginTop = 22f;
            _content.Add(_percent);

            _step = NewLabel(28f, MutedColor(), false);
            _step.style.marginTop = 6f;
            _step.style.minHeight = 40f;
            _step.style.maxWidth = Length.Percent(86f);
            _content.Add(_step);

            _errorBox = new VisualElement();
            _errorBox.style.alignItems = Align.Center;
            _errorBox.style.marginTop = 26f;
            _errorBox.style.maxWidth = Length.Percent(86f);
            _errorBox.style.display = DisplayStyle.None;
            _errorBox.style.flexShrink = 0;
            _content.Add(_errorBox);

            _errorLine = NewLabel(28f, WarnColor, false);
            _errorBox.Add(_errorLine);

            _retry = new Button(() => { if (_onRetry != null) _onRetry(); }) { name = "loading-retry" };
            _retry.style.marginTop = 20f; _retry.style.marginBottom = 0; _retry.style.marginLeft = 0; _retry.style.marginRight = 0;
            _retry.style.paddingTop = 18f; _retry.style.paddingBottom = 18f; _retry.style.paddingLeft = 56f; _retry.style.paddingRight = 56f;
            _retry.style.minHeight = 88f;   // the HUD's touch target (LongOrbit.uss, .btn)
            _retry.style.minWidth = 320f;
            _retry.style.fontSize = 29f;
            _retry.style.unityFontStyleAndWeight = FontStyle.Bold;
            Round(_retry, 20f);
            Border(_retry, 0f, Color.clear);
            _errorBox.Add(_retry);

            SetText(_title, Strings.T("loading.title"));
            ApplyFonts();
            ApplyLook();
            ShowProgress();
            _overlay.RegisterCallback<GeometryChangedEvent>(e => ApplySafeArea());
            if (preview) AttachPreview();
            else Attach();
        }

        // ------------------------------------------------------------------ preview (scripted art shots)

        /// <summary>
        /// Draws the loading screen over the running HUD, complete at once: the bar at
        /// <paramref name="progress"/> (0 to 1) with no glide, the step line, and no fade in. It
        /// takes neither the panel scale nor the root's size (the HUD keeps both), sits on top of
        /// everything in the document root and catches taps until <see cref="ClosePreview"/>. A null
        /// <paramref name="logo"/> draws the plain planet. Used by the scripted art shots.
        /// </summary>
        public static LoadingScreen OpenPreview(UIDocument document, Texture2D logo, float progress, string stepLine)
        {
            var screen = new LoadingScreen(document, logo, true);
            screen._target = Mathf.Clamp01(progress);
            screen._shown = screen._target;
            screen.ShowProgress();
            screen.SetStep(stepLine);
            return screen;
        }

        /// <summary>Takes a preview away at once. Removed is true afterwards.</summary>
        public void ClosePreview()
        {
            Remove();
        }

        /// <summary>A preview's place in the panel: on top of the document root, nothing else taken.</summary>
        private void AttachPreview()
        {
            _root = _document != null ? _document.rootVisualElement : null;
            if (_root == null) return;
            PutOnTop();
            ApplySafeArea();
        }

        // ------------------------------------------------------------------ building blocks

        private static Label NewLabel(float size, Color color, bool bold)
        {
            var l = new Label();
            l.style.fontSize = size;
            l.style.color = color;
            l.style.unityFontStyleAndWeight = bold ? FontStyle.Bold : FontStyle.Normal;
            l.style.unityTextAlign = TextAnchor.MiddleCenter;
            l.style.whiteSpace = WhiteSpace.Normal;
            l.style.marginLeft = 0; l.style.marginRight = 0; l.style.marginTop = 0; l.style.marginBottom = 0;
            l.style.paddingLeft = 0; l.style.paddingRight = 0; l.style.paddingTop = 0; l.style.paddingBottom = 0;
            l.style.flexShrink = 0;
            l.pickingMode = PickingMode.Ignore;
            return l;
        }

        private static void Round(VisualElement e, float radius)
        {
            e.style.borderTopLeftRadius = radius; e.style.borderTopRightRadius = radius;
            e.style.borderBottomLeftRadius = radius; e.style.borderBottomRightRadius = radius;
        }

        private static void Round(VisualElement e, Length radius)
        {
            e.style.borderTopLeftRadius = radius; e.style.borderTopRightRadius = radius;
            e.style.borderBottomLeftRadius = radius; e.style.borderBottomRightRadius = radius;
        }

        private static void Border(VisualElement e, float width, Color color)
        {
            e.style.borderLeftWidth = width; e.style.borderRightWidth = width; e.style.borderTopWidth = width; e.style.borderBottomWidth = width;
            e.style.borderLeftColor = color; e.style.borderRightColor = color; e.style.borderTopColor = color; e.style.borderBottomColor = color;
        }

        /// <summary>
        /// The planet above the name: the splash logo texture when the scene has it (GameApp.Logo, set by
        /// LongOrbit > Setup Project), otherwise a plain ringed planet drawn with two rounded elements.
        /// </summary>
        private static VisualElement BuildEmblem(Texture2D logo)
        {
            var emblem = new VisualElement { name = "loading-emblem" };
            emblem.style.width = 420f;
            emblem.style.height = 420f;
            emblem.style.maxWidth = Length.Percent(60f);
            emblem.style.flexShrink = 1;
            emblem.style.minHeight = 0;
            emblem.style.marginBottom = 8f;
            emblem.pickingMode = PickingMode.Ignore;
            if (logo != null)
            {
                emblem.style.backgroundImage = new StyleBackground(logo);
                emblem.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Contain);
                emblem.style.backgroundRepeat = new BackgroundRepeat(Repeat.NoRepeat, Repeat.NoRepeat);
                emblem.style.backgroundPositionX = new BackgroundPosition(BackgroundPositionKeyword.Center);
                emblem.style.backgroundPositionY = new BackgroundPosition(BackgroundPositionKeyword.Center);
                return emblem;
            }

            var ring = new VisualElement();
            ring.style.position = Position.Absolute;
            ring.style.left = Length.Percent(6f); ring.style.right = Length.Percent(6f);
            ring.style.top = Length.Percent(37f); ring.style.bottom = Length.Percent(37f);
            Round(ring, Length.Percent(50f));
            Border(ring, 9f, new Color32(255, 214, 107, 230));
            ring.style.rotate = new Rotate(new Angle(-16f, AngleUnit.Degree));
            ring.pickingMode = PickingMode.Ignore;
            emblem.Add(ring);

            var planet = new VisualElement();
            planet.style.position = Position.Absolute;
            planet.style.left = Length.Percent(28f); planet.style.right = Length.Percent(28f);
            planet.style.top = Length.Percent(28f); planet.style.bottom = Length.Percent(28f);
            Round(planet, Length.Percent(50f));
            planet.style.backgroundColor = (Color)new Color32(236, 206, 160, 255);
            Border(planet, 6f, new Color32(190, 120, 70, 255));
            planet.pickingMode = PickingMode.Ignore;
            emblem.Add(planet);
            return emblem;
        }

        /// <summary>A HudSkin colour, or <paramref name="fallback"/> when the skin has none (the kit not there yet).</summary>
        private static Color SkinColor(Color skin, Color fallback) { return skin.a > 0f ? skin : fallback; }

        private static Color MutedColor() { return SkinColor(HudSkin.TextMid, new Color32(154, 163, 214, 255)); }
        private static Color ActColor() { return SkinColor(HudSkin.Teal, FillColorFlat); }

        /// <summary>
        /// The faces: body on the whole overlay, the display face (bold) for the name, the percentage
        /// and the Retry button. A face that the font files did not provide stays Unity's own, in
        /// bold as before. Safe to call again: HudFonts re-creates its fonts after a Release (a
        /// restart of the startup tears the HUD down).
        /// </summary>
        private void ApplyFonts()
        {
            HudFonts.Init();
            HudFonts.ApplyBody(_overlay);
            bool loaded = HudFonts.Loaded;
            foreach (TextElement e in new TextElement[] { _title, _percent, _retry })
            {
                // The bold face carries its own weight: no synthetic bold on top of it.
                e.style.unityFontStyleAndWeight = loaded ? FontStyle.Normal : FontStyle.Bold;
                HudFonts.ApplyDisplayBold(e);
            }
        }

        /// <summary>
        /// Colours, glows and bar textures that follow the high-contrast setting: high contrast is flat
        /// and brighter (no glow, no star dust, no textures), as every HUD skin is under high contrast.
        /// </summary>
        private void ApplyLook()
        {
            HudSkin.Init();
            bool contrast = Settings.HighContrast;
            Color act = ActColor();
            _step.style.color = contrast ? MutedColorContrast : MutedColor();
            _errorLine.style.color = contrast ? WarnColorContrast : WarnColor;

            // The wordmark's glow: a soft teal halo, or a tight dark edge under high contrast. The
            // shadow is drawn from the glyph's distance field, which reaches only the atlas padding
            // (9 of 90 sampling points, about a tenth of the font size) past the outline: a wider
            // blur is cut off there and shows as a hard, stepped teal rim. So the halo stays small.
            _title.style.textShadow = contrast
                ? new TextShadow { offset = new Vector2(0f, 2f), blurRadius = 2f, color = new Color(0f, 0f, 0f, 0.9f) }
                : new TextShadow { offset = Vector2.zero, blurRadius = 5f, color = new Color(act.r, act.g, act.b, 0.55f) };
            _percent.style.textShadow = contrast
                ? new TextShadow { offset = new Vector2(0f, 2f), blurRadius = 2f, color = new Color(0f, 0f, 0f, 0.9f) }
                : new TextShadow { offset = new Vector2(0f, 1f), blurRadius = 2f, color = new Color(0f, 0f, 0.02f, 0.6f) };

            // Track: the raised surface tone (lighter than the sky, so the part still to fill is seen)
            // with a hairline; under high contrast a light track with a solid edge.
            Color surface = SkinColor(HudSkin.Surface2, new Color(0.118f, 0.149f, 0.361f, 0.92f));
            _track.style.backgroundColor = contrast ? new Color(1f, 1f, 1f, 0.28f) : new Color(surface.r, surface.g, surface.b, 1f);
            Border(_track, contrast ? 3f : 1f, contrast ? new Color32(200, 210, 255, 230) : (Color)SkinColor(HudSkin.Border, new Color32(120, 150, 255, 90)));

            Texture2D fill = contrast ? null : HudSkin.Get(SkinPart.BarFill);
            Texture2D tip = contrast ? null : HudSkin.Get(SkinPart.BarTip);
            if (fill != null)
            {
                _fill.style.backgroundImage = new StyleBackground(fill);
                _fill.style.unityBackgroundImageTintColor = act;
                _fill.style.backgroundColor = Color.clear;
                // 9-slice the rounded ends, so they keep their shape at every fill width.
                _fill.style.unitySliceLeft = HudSkin.BarEndSlice;
                _fill.style.unitySliceRight = HudSkin.BarEndSlice;
                _fill.style.unitySliceScale = 1f;
            }
            else
            {
                _fill.style.unitySliceLeft = 0;
                _fill.style.unitySliceRight = 0;
                _fill.style.backgroundImage = StyleKeyword.None;
                _fill.style.backgroundColor = contrast ? FillColorContrast : act;
            }
            if (tip != null)
            {
                _tip.style.backgroundImage = new StyleBackground(tip);
                _tip.style.unityBackgroundImageTintColor = Color.Lerp(act, Color.white, 0.55f);
                _tip.style.display = DisplayStyle.Flex;
            }
            else
            {
                _tip.style.backgroundImage = StyleKeyword.None;
                _tip.style.display = DisplayStyle.None;
            }

            // Retry is the screen's one action: teal with dark text, outlined under high contrast.
            _retry.style.backgroundColor = contrast ? FillColorContrast : act;
            _retry.style.color = ActTextColor;
            Border(_retry, contrast ? 3f : 0f, Color.white);

            if (_flatBackdrop != contrast)
            {
                _flatBackdrop = contrast;
                _backdrop.MarkDirtyRepaint();
            }
        }

        // ------------------------------------------------------------------ the sky behind it

        private const int BackdropStars = 64, GlowSegments = 28;

        /// <summary>
        /// The backdrop mesh: a top-to-bottom gradient from the raised surface tone through the
        /// game's deep indigo to the deepest surface tone; unless high contrast is on, two soft glows
        /// (teal above the planet, violet low down) and faint fixed stars. Every colour stays well
        /// below the bright-pixel threshold of the scripted check, which looks for the name, the
        /// planet and the percentage.
        /// </summary>
        private void DrawBackdrop(MeshGenerationContext mgc)
        {
            Rect r = _backdrop.contentRect;
            if (float.IsNaN(r.width) || r.width < 1f || r.height < 1f) return;
            bool flat = _flatBackdrop;
            Color top = Opaque(SkinColor(HudSkin.Surface1, new Color(0.078f, 0.102f, 0.267f, 1f)));
            Color bottom = Opaque(SkinColor(HudSkin.Surface0, new Color(0.031f, 0.043f, 0.125f, 1f)));
            Color mid = DeepIndigo;

            int glows = flat ? 0 : 2, stars = flat ? 0 : BackdropStars;
            int vertices = 6 + glows * (GlowSegments + 1) + stars * 4;
            int indices = 12 + glows * GlowSegments * 3 + stars * 6;
            MeshWriteData mesh = mgc.Allocate(vertices, indices);

            // Gradient: two bands, top to the indigo at 55%, then down to the deep surface.
            float y1 = r.yMin + r.height * 0.55f;
            WriteBand(mesh, 0, r.xMin, r.xMax, r.yMin, y1, top, mid);
            WriteBand(mesh, 3, r.xMin, r.xMax, y1, r.yMax, mid, bottom);
            mesh.SetNextIndex(0); mesh.SetNextIndex(1); mesh.SetNextIndex(2);
            mesh.SetNextIndex(2); mesh.SetNextIndex(3); mesh.SetNextIndex(0);
            mesh.SetNextIndex(5); mesh.SetNextIndex(0); mesh.SetNextIndex(3);
            mesh.SetNextIndex(3); mesh.SetNextIndex(4); mesh.SetNextIndex(5);
            if (flat) return;

            ushort next = 6;
            Color act = ActColor();
            float span = Mathf.Max(r.width, r.height);
            next = WriteGlow(mesh, next, new Vector2(r.center.x, r.yMin + r.height * 0.36f), span * 0.42f, new Color(act.r * 0.5f, act.g * 0.5f, act.b * 0.5f, 0.22f));
            next = WriteGlow(mesh, next, new Vector2(r.xMin + r.width * 0.2f, r.yMin + r.height * 0.86f), span * 0.38f, new Color(0.36f, 0.22f, 0.62f, 0.2f));

            // Fixed stars from a small hash, so every launch shows the same sky; dim and tiny. Each is
            // a small diamond (a square turned 45 degrees), not an axis-aligned square: at these
            // sizes a square reads as a dead pixel, a diamond as a point of light.
            for (int i = 0; i < stars; i++)
            {
                float x = r.xMin + Hash01(i * 3 + 1) * r.width;
                float y = r.yMin + Hash01(i * 3 + 2) * r.height;
                float h = Hash01(i * 3 + 3);
                float size = 1.4f + h * 2.2f;   // half the diagonal, in panel units
                float level = 0.28f + h * 0.3f;   // at most about 150 of 255
                var c = new Color(level * 0.9f, level * 0.95f, level, 1f);
                var c32 = (Color32)c;
                // Same winding as the square it replaces: left, top, right, bottom.
                mesh.SetNextVertex(new Vertex { position = new Vector3(x - size, y, Vertex.nearZ), tint = c32 });
                mesh.SetNextVertex(new Vertex { position = new Vector3(x, y - size, Vertex.nearZ), tint = c32 });
                mesh.SetNextVertex(new Vertex { position = new Vector3(x + size, y, Vertex.nearZ), tint = c32 });
                mesh.SetNextVertex(new Vertex { position = new Vector3(x, y + size, Vertex.nearZ), tint = c32 });
                mesh.SetNextIndex(next); mesh.SetNextIndex((ushort)(next + 1)); mesh.SetNextIndex((ushort)(next + 2));
                mesh.SetNextIndex((ushort)(next + 2)); mesh.SetNextIndex((ushort)(next + 3)); mesh.SetNextIndex(next);
                next += 4;
            }
        }

        private static Color Opaque(Color c) { return new Color(c.r, c.g, c.b, 1f); }

        /// <summary>
        /// The gradient's vertices. The first band writes four (0 bottom-left, 1 top-left, 2 top-right,
        /// 3 bottom-right); the second shares the first one's bottom edge (0 and 3) and adds its own
        /// bottom edge (4 bottom-right, 5 bottom-left). Same clockwise order as Unity's examples.
        /// </summary>
        private static void WriteBand(MeshWriteData mesh, int first, float x0, float x1, float yTop, float yBottom, Color topColor, Color bottomColor)
        {
            if (first == 0)
            {
                // 0 bottom-left, 1 top-left, 2 top-right, 3 bottom-right
                mesh.SetNextVertex(new Vertex { position = new Vector3(x0, yBottom, Vertex.nearZ), tint = bottomColor });
                mesh.SetNextVertex(new Vertex { position = new Vector3(x0, yTop, Vertex.nearZ), tint = topColor });
                mesh.SetNextVertex(new Vertex { position = new Vector3(x1, yTop, Vertex.nearZ), tint = topColor });
                mesh.SetNextVertex(new Vertex { position = new Vector3(x1, yBottom, Vertex.nearZ), tint = bottomColor });
            }
            else
            {
                // The second band shares the first one's bottom edge (vertices 0 and 3): 4 bottom-right, 5 bottom-left.
                mesh.SetNextVertex(new Vertex { position = new Vector3(x1, yBottom, Vertex.nearZ), tint = bottomColor });
                mesh.SetNextVertex(new Vertex { position = new Vector3(x0, yBottom, Vertex.nearZ), tint = bottomColor });
            }
        }

        /// <summary>A soft round glow: a fan from a tinted centre to a transparent rim.</summary>
        private static ushort WriteGlow(MeshWriteData mesh, ushort first, Vector2 centre, float radius, Color color)
        {
            var rim = new Color(color.r, color.g, color.b, 0f);
            mesh.SetNextVertex(new Vertex { position = new Vector3(centre.x, centre.y, Vertex.nearZ), tint = color });
            for (int i = 0; i < GlowSegments; i++)
            {
                float a = i * Mathf.PI * 2f / GlowSegments;
                mesh.SetNextVertex(new Vertex { position = new Vector3(centre.x + Mathf.Cos(a) * radius, centre.y + Mathf.Sin(a) * radius, Vertex.nearZ), tint = rim });
            }
            for (int i = 0; i < GlowSegments; i++)
            {
                mesh.SetNextIndex(first);
                mesh.SetNextIndex((ushort)(first + 1 + i));
                mesh.SetNextIndex((ushort)(first + 1 + (i + 1) % GlowSegments));
            }
            return (ushort)(first + 1 + GlowSegments);
        }

        /// <summary>A fixed pseudo-random number in [0, 1) for star <paramref name="n"/>.</summary>
        private static float Hash01(int n)
        {
            unchecked
            {
                uint h = (uint)n * 0x9E3779B1u;
                h ^= h >> 15; h *= 0x85EBCA77u; h ^= h >> 13; h *= 0xC2B2AE3Du; h ^= h >> 16;
                return (h & 0xFFFFFF) / 16777216f;
            }
        }

        private void SetText(TextElement element, string text)
        {
            if (StringTable.IsMissing(text) && !_missing.Contains(text)) _missing.Add(text);
            if (element.text != text) element.text = text;
        }

        // ------------------------------------------------------------------ the panel it lives in

        /// <summary>
        /// Puts the screen into the document root and takes the two things the HUD normally provides:
        /// a root that fills the panel, and the panel scale for the text size setting.
        /// </summary>
        private void Attach()
        {
            _root = _document != null ? _document.rootVisualElement : null;
            if (_root == null || Removed) return;
            if (!_holdsRoot)
            {
                // Before the HUD gives the root its "root" class nothing makes it fill the panel.
                _root.style.flexGrow = 1;
                _holdsRoot = true;
            }
            _panel = _document.panelSettings;
            if (_panel != null)
            {
                if (!_holdsPanel) { _panelScale0 = _panel.scale; _holdsPanel = true; }
                _panel.scale = _panelScale0 * Settings.TextScale(Settings.TextSize);
            }
            PutOnTop();
            ApplySafeArea();
        }

        /// <summary>Makes the screen the last child of the root, which is the one drawn over all the others.</summary>
        private void PutOnTop()
        {
            if (_overlay.parent == _root) _overlay.BringToFront();
            else _root.Add(_overlay);
        }

        /// <summary>
        /// Call immediately before Hud.Init, in the same frame. Gives the panel scale and the root's
        /// own style back exactly as the scene had them, because the HUD records the panel scale as
        /// its base and then applies the text size itself (to the same value, so nothing moves).
        /// Hud.Init also empties the root: call <see cref="BringToFront"/> right after it.
        /// </summary>
        public void HandOverToHud()
        {
            if (_holdsPanel)
            {
                // The asset itself is kept, so this also works while the scene is being destroyed.
                if (_panel != null) _panel.scale = _panelScale0;
                _holdsPanel = false;
            }
            if (_holdsRoot)
            {
                if (_root != null) _root.style.flexGrow = StyleKeyword.Null;
                _holdsRoot = false;
            }
        }

        /// <summary>
        /// Puts the screen (back) on top of everything in the document root. Call right after Hud.Init,
        /// and after adding anything else that should stay hidden until the screen has faded.
        /// </summary>
        public void BringToFront()
        {
            if (Removed) return;
            if (_root == null) _root = _document != null ? _document.rootVisualElement : null;
            if (_root == null) return;
            PutOnTop();
            ApplySafeArea();
        }

        /// <summary>
        /// For a restart of the startup after an error: takes the root and the panel scale again (the HUD
        /// that held them is gone), puts the screen back and starts the bar from nothing.
        /// </summary>
        public void Restart()
        {
            if (Removed || _preview) return;
            _fading = false;
            _overlay.style.opacity = 1f;
            _target = 0f;
            _shown = 0f;
            ShowProgress();
            ApplyFonts();   // the HUD that was torn down may have released the fonts and the skin
            ApplyLook();
            Attach();
        }

        /// <summary>
        /// Keeps the content inside the device safe area (notch, rounded corners, gesture bar); the
        /// indigo background still fills the whole screen. Same arithmetic as Hud.ApplySafeArea.
        /// </summary>
        private void ApplySafeArea()
        {
            if (Removed) return;
            Rect safe = Screen.safeArea;
            var screen = new Vector2(Screen.width, Screen.height);
            float panelWidth = _overlay.resolvedStyle.width;
            if (float.IsNaN(panelWidth) || panelWidth <= 0 || screen.x <= 0) return;
            if (safe == _appliedSafeArea && screen == _appliedScreen && panelWidth == _appliedPanelWidth) return;
            _appliedSafeArea = safe;
            _appliedScreen = screen;
            _appliedPanelWidth = panelWidth;
            float k = panelWidth / screen.x;   // screen pixels to panel units
            _content.style.paddingLeft = Mathf.Max(0, safe.xMin) * k;
            _content.style.paddingRight = Mathf.Max(0, screen.x - safe.xMax) * k;
            _content.style.paddingTop = Mathf.Max(0, screen.y - safe.yMax) * k;
            _content.style.paddingBottom = Mathf.Max(0, safe.yMin) * k;
        }

        // ------------------------------------------------------------------ progress

        /// <summary>Names the step now running.</summary>
        public void SetStep(string line)
        {
            SetText(_step, line ?? "");
        }

        /// <summary>
        /// Reports progress, 0 to 1. A lower value than before is ignored, so the percentage never goes
        /// backwards. The bar glides there over the next frames (Tick), or jumps with reduced motion.
        /// </summary>
        public void SetProgress(float value)
        {
            value = Mathf.Clamp01(value);
            if (value <= _target) return;
            _target = value;
            if (Settings.ReducedMotion)
            {
                _shown = _target;
                ShowProgress();
            }
        }

        /// <summary>Puts the bar at 100% now, without the glide. The startup calls it last, so the screen never leaves at less.</summary>
        public void ShowFull()
        {
            _target = 1f;
            _shown = 1f;
            ShowProgress();
        }

        private void ShowProgress()
        {
            int percent = _shown >= 0.9995f ? 100 : Mathf.Clamp(Mathf.FloorToInt(_shown * 100f + 0.0001f), 0, 99);
            // Never lower than what has been on screen, whatever rounding does.
            if (percent < Percent && _shown > 0f) percent = Percent;
            Percent = percent;
            if (percent > PeakPercent) PeakPercent = percent;
            _fill.style.width = Length.Percent(Mathf.Clamp01(_shown) * 100f);
            _tip.style.left = Length.Percent(Mathf.Clamp01(_shown) * 100f);
            SetText(_percent, Strings.F("loading.percent", percent));
        }

        /// <summary>Once a frame while the screen exists: safe area, the bar's glide, time in view and the fade.</summary>
        public void Tick(float deltaSeconds)
        {
            if (Removed) return;
            ApplySafeArea();
            if (Visible && UnityEngine.Rendering.SplashScreen.isFinished)
            {
                // A frame's delta is the time from the start of the frame before to the start of
                // this one. The screen is on the display once its first frame has been drawn, which
                // is where the second starts, so the third delta is the first that is time in view.
                // The first is no such time at all: it holds everything since launch, splash included.
                if (FramesInView >= 2) SecondsInView += Mathf.Max(0f, deltaSeconds);
                FramesInView++;
            }
            if (_shown < _target)
            {
                _shown = Settings.ReducedMotion ? _target : Mathf.MoveTowards(_shown, _target, FillPerSecond * Mathf.Max(0f, deltaSeconds));
                ShowProgress();
            }
            if (_fading)
            {
                float t = (Time.unscaledTime - _fadeStart) / FadeSeconds;
                if (t >= 1f) Remove();
                else _overlay.style.opacity = 1f - Mathf.Clamp01(t);
            }
        }

        // ------------------------------------------------------------------ error

        /// <summary>Shows a plain line and a Retry button under the bar. <paramref name="retry"/> runs when the button is pressed.</summary>
        public void ShowError(Action retry)
        {
            _onRetry = retry;
            ApplyFonts();
            SetText(_errorLine, Strings.T("loading.error"));
            SetText(_retry, Strings.T("loading.retry"));
            _errorBox.style.display = DisplayStyle.Flex;
            ErrorShown = true;
        }

        public void HideError()
        {
            _onRetry = null;
            _errorBox.style.display = DisplayStyle.None;
            ErrorShown = false;
        }

        /// <summary>Presses Retry the way a tap would. False when no error is shown. Used by tests.</summary>
        public bool PressRetry()
        {
            if (!ErrorShown || _onRetry == null) return false;
            _onRetry();
            return true;
        }

        // ------------------------------------------------------------------ leaving

        /// <summary>Starts the fade into the game; with reduced motion the screen goes at once. Tick finishes the fade.</summary>
        public void BeginFade()
        {
            if (Removed || _fading) return;
            if (Settings.ReducedMotion) { Remove(); return; }
            _fading = true;
            _fadeStart = Time.unscaledTime;
        }

        /// <summary>Takes the screen out of the panel for good. Its figures (PeakPercent, MissingKeys) stay readable.</summary>
        public void Remove()
        {
            if (Removed) return;
            HandOverToHud();   // a no-op when the HUD has taken over; otherwise the scene gets its values back
            _overlay.RemoveFromHierarchy();
            _fading = false;
            Removed = true;
        }

        // ------------------------------------------------------------------ checks

        /// <summary>Texts on the screen right now that show a missing string-table key. Used by the scripted smoke run.</summary>
        public List<string> FindMissingKeys()
        {
            var missing = new List<string>();
            _overlay.Query<TextElement>().ForEach(e =>
            {
                if (StringTable.IsMissing(e.text) && !missing.Contains(e.text)) missing.Add(e.text);
            });
            return missing;
        }

        /// <summary>True when the screen covers the panel and the bar and its texts have a size. Used by the scripted smoke run.</summary>
        public bool LayoutLooksValid()
        {
            if (!Visible || _root == null) return false;
            Rect all = _overlay.worldBound, root = _root.worldBound, bar = _track.worldBound;
            return all.width > 100 && all.height > 100 && Mathf.Abs(all.width - root.width) < 2f && Mathf.Abs(all.height - root.height) < 2f
                   && bar.width > 50 && bar.height > 4 && bar.xMin >= all.xMin && bar.xMax <= all.xMax
                   && _title.worldBound.height > 10 && _percent.worldBound.height > 10 && _title.worldBound.yMax <= bar.yMin + 2f;
        }

        /// <summary>Layout facts for the smoke result.</summary>
        public string Diagnostics()
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            return "visible=" + Visible + " percent=" + Percent + " peak=" + PeakPercent + " step='" + StepText + "'"
                   + " overlay=" + _overlay.worldBound + " bar=" + _track.worldBound
                   + " inView=" + SecondsInView.ToString("0.00", inv) + "s/" + FramesInView + "f";
        }
    }
}
