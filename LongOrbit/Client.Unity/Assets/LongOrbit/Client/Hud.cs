using System;
using System.Collections.Generic;
using LongOrbit.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace LongOrbit.Client
{
    /// <summary>
    /// Portrait HUD built in code with UI Toolkit. Panels are rebuilt only when the structure
    /// changes (a command, a finished job, a new selection); numbers and progress bars are kept
    /// current every frame by small updater callbacks, so buttons never vanish mid-press.
    /// Every player-facing text comes from the string table (LongOrbit.Core.Strings); English is the
    /// only table in this release. Arabic text and the mirrored layout are milestone M7.
    /// </summary>
    public sealed partial class Hud : MonoBehaviour
    {
        private sealed class LabelView
        {
            public VisualElement Root, Icon;
            public Label Title, Sub;
            public bool Used;
            // What ShowLabel last drew, so an unchanged label is not rebuilt (Hud.Accessibility).
            public bool Shown, Markers;
            public string RawTitle, RawSub;
            public int Tone;
            // The label solver (UpdateLabels): where the label wants to be (its bottom centre, in
            // panel units), where it was put, its measured size, and whether it is hidden.
            public float AnchorX, AnchorY, X, Y, W, H;
            public bool Placed, Hidden;
            /// <summary>The solver's placing order this frame (WorldLabel.Priority, the guide's target above all).</summary>
            public int Priority;
        }

        private sealed class ToastView
        {
            public VisualElement Root;
            public float Until;
        }

        private GameApp _app;
        private VisualElement _root, _worldInput, _labelLayer, _contractHost, _toastHost, _sheetHost, _tabbar, _modalHost;
        private readonly List<Action> _live = new List<Action>();
        private readonly Dictionary<string, LabelView> _labels = new Dictionary<string, LabelView>();
        private readonly List<ToastView> _toasts = new List<ToastView>();
        private readonly List<string> _pendingToasts = new List<string>();
        private readonly Dictionary<int, Vector2> _pointers = new Dictionary<int, Vector2>();
        private int _builtVersion = -1;

        // gesture state
        private Vector2 _downPos;
        private float _downTime, _travel, _pinchDistance;
        private Vector2 _pinchCenter;

        // small bits of panel state
        private int _routeShip = -1, _routeFrom, _routeTo;
        private Res _routeRes = Res.Ore;
        private bool _confirmReset;
        private int _confirmDemolishSlot = -1;

        private Game G { get { return _app.Game; } }
        private long Now { get { return _app.NowMs; } }

        public void Init(GameApp app)
        {
            _app = app;
            // The scripted checks pin their screens: no introduction, story card or note appears by itself there.
            StoryAuto = !app.SmokeMode;
            // The scripted checks read text and take screenshots a few frames after a tap: there
            // text appears at once and the HUD's own transitions are skipped (see Still).
            HudMotion.InstantText = app.SmokeMode;
            // The display and body faces (synchronous, small) and the generated panel textures.
            // Both stay loaded for the whole run: OnDestroy does not release them.
            HudFonts.Init();
            HudSkin.Init();
            _root = app.Document.rootVisualElement;
            _root.Clear();
            if (app.Style != null) _root.styleSheets.Add(app.Style);
            _root.AddToClassList("root");
            // Unity 6.7 defaults UI text to its Advanced Text Generator. On this project it has
            // drawn HUD text scrambled or not at all in roughly one launch in ten. The standard
            // generator is the long-established path. Arabic shaping (milestone M7) needs the
            // advanced one, so revisit this choice, with this test, when Arabic is added.
            _root.style.unityTextGenerator = TextGeneratorType.Standard;
            // The body face for everything; Text and Btn put the display face on titles, values and buttons.
            HudFonts.ApplyBody(_root);
            _root.pickingMode = PickingMode.Ignore;
            HookLaunchHold(_root);   // Hud.Buy: a lifted finger anywhere ends a launch hold

            _worldInput = Add(_root, "fill");
            _worldInput.pickingMode = PickingMode.Position;
            _worldInput.RegisterCallback<PointerDownEvent>(OnPointerDown);
            _worldInput.RegisterCallback<PointerMoveEvent>(OnPointerMove);
            _worldInput.RegisterCallback<PointerUpEvent>(OnPointerUp);
            _worldInput.RegisterCallback<PointerCancelEvent>(OnPointerCancel);
            _worldInput.RegisterCallback<WheelEvent>(OnWheel);

            _labelLayer = Add(_root, "fill");
            _labelLayer.pickingMode = PickingMode.Ignore;

            var top = Add(_root, "top");
            top.pickingMode = PickingMode.Ignore;
            // v0.32.0: the resource bar and, at its right, the gear that opens Settings (Hud.Settings).
            var topRow = Add(top, "top-row");
            topRow.pickingMode = PickingMode.Ignore;
            BuildResourceBar(topRow);
            BuildSettingsGear(topRow);
            // The milestone banner (Hud.Banner) sits under the resource bar, above the contract, so
            // every reading of the top area's end already covers it.
            _bannerHost = Add(top, "banner-host");
            _bannerHost.pickingMode = PickingMode.Ignore;
            _contractHost = Add(top, null);
            _guideHint = GuideHintLine(top);
            _toastHost = Add(top, "toasts");
            _toastHost.pickingMode = PickingMode.Ignore;

            var spacer = Add(_root, "spacer");
            spacer.pickingMode = PickingMode.Ignore;
            _spacer = spacer;

            _sheetHost = Add(_root, "sheet-host");
            _sheetHost.pickingMode = PickingMode.Ignore;
            // The limit lives on the host (a child of the full-height root) so the percentage resolves.
            _sheetHost.style.maxHeight = Length.Percent(52);
            _sheetHost.style.flexShrink = 0;
            // The peek strip (Hud.Peek): income and the Next goals, always in view above the tab bar.
            BuildPeek();
            _tabbar = Add(_root, "tabbar");

            _modalHost = Add(_root, "fill");
            _modalHost.pickingMode = PickingMode.Ignore;
            InitAccessibility();
            // v0.28.0: staged reveals, the sheet's peek/half/full state and the milestone banner, every frame.
            _always.Add(UpdateReveals);
            _always.Add(UpdatePeek);
            _always.Add(UpdateBanner);
            // v0.29.1: the Upgrades view's row set and the guide's colony target (Hud.Upgrades).
            _always.Add(UpdateUpgradesView);
            // v0.30.0: the verb dock (Hud.Verbs) at the bottom right of the free space, built once.
            _verbDock = Add(spacer, "verb-dock");
            BuildVerbDock();
            _always.Add(UpdateVerbs);
        }

        /// <summary>
        /// The band of the screen the HUD leaves free for the 3D view, in screen pixels from the top
        /// (x the top of the band, y its bottom): from the bottom of the top area (resource bar,
        /// milestone banner, contract card, hint and toasts) to the top of the bottom sheet if one is
        /// shown, else of the peek strip if it is shown, else of the tab bar. The whole screen height
        /// until the HUD has a layout. Used to frame the camera on what the HUD does not cover.
        /// </summary>
        public Vector2 FreeBandPixels()
        {
            float screenHeight = Screen.height;
            if (_root == null || _root.panel == null) return new Vector2(0f, screenHeight);
            Rect root = _root.worldBound;
            if (float.IsNaN(root.height) || root.height <= 1f) return new Vector2(0f, screenHeight);
            float topEnd = _contractHost.worldBound.yMax;
            if (_guideHint != null && _guideHint.resolvedStyle.display != DisplayStyle.None) topEnd = Mathf.Max(topEnd, _guideHint.worldBound.yMax);
            if (_toastHost.childCount > 0) topEnd = Mathf.Max(topEnd, _toastHost.worldBound.yMax);
            float bottom = BottomHudTop();
            if (float.IsNaN(topEnd) || float.IsNaN(bottom)) return new Vector2(0f, screenHeight);
            // Panel units to pixels: the root fills the screen.
            float toPixels = screenHeight / root.height;
            float top = Mathf.Clamp((topEnd - root.yMin) * toPixels, 0f, screenHeight);
            float end = Mathf.Clamp((bottom - root.yMin) * toPixels, top, screenHeight);
            return new Vector2(top, end);
        }

        // ------------------------------------------------------------------ element helpers

        private static VisualElement Add(VisualElement parent, string classes)
        {
            var e = new VisualElement();
            AddClasses(e, classes);
            // Every card in a sheet or overlay gets the panel frame (a lit top edge on its rounded
            // corners, inside its own border); high contrast hides it and draws a solid 3-unit border instead.
            if (e.ClassListContains("inner")) HudSkin.Decorate(e, SkinPart.Frame, CardFrameTint);
            // Every overlay card (story, introduction, Handbook, credits, welcome back) gets it too.
            else if (e.ClassListContains("modal")) HudSkin.Decorate(e, SkinPart.Frame, ModalFrameTint);
            parent.Add(e);
            return e;
        }

        private static readonly Color CardFrameTint = new Color(0.47f, 0.59f, 1f, 0.55f);

        /// <summary>Sheen ramps (HudSkin GradientSurface): surface colours at full strength, top of the ramp.</summary>
        private static readonly Color PanelSheen = new Color32(22, 29, 74, 240);
        private static readonly Color SheetSheen = new Color32(16, 21, 56, 245);
        private static readonly Color ModalSheen = new Color32(16, 21, 56, 245);   // below the .inner cards it holds

        /// <summary>
        /// Icon accents. On a teal body: a deep teal-blue that still parts from the teal (3:1) and
        /// from the dark card behind (about 3:1), since some icons use the accent as a separate part.
        /// On a pale (TextMid) body: an opaque mid indigo. A pure cut-out (the tick) uses the dark one.
        /// </summary>
        private static readonly Color IconTealAccent = new Color32(40, 110, 140, 255);
        private static readonly Color IconMidAccent = new Color32(70, 82, 150, 255);
        private static readonly Color IconCutDark = new Color32(10, 40, 52, 255);
        private static readonly Color ModalFrameTint = new Color(0.85f, 0.88f, 1f, 0.60f);

        private static void AddClasses(VisualElement e, string classes)
        {
            if (string.IsNullOrEmpty(classes)) return;
            foreach (string c in classes.Split(' ')) if (c.Length > 0) e.AddToClassList(c);
        }

        private static Label Text(VisualElement parent, string text, string classes)
        {
            var l = new Label(text);
            AddClasses(l, classes);
            l.pickingMode = PickingMode.Ignore;
            // Eyebrows are tracked capitals (USS has no text-transform). Scripts without case are unchanged.
            if (!string.IsNullOrEmpty(text) && l.ClassListContains("eyebrow")) l.text = text.ToUpperInvariant();
            ApplyFace(l, parent);
            parent.Add(l);
            return l;
        }

        /// <summary>
        /// The typeface of a new element, from its classes: the display face (bold) for titles,
        /// resource values, buttons, tabs and world name plates, the display face for eyebrows and
        /// chip amounts, and the body face
        /// again for plain text inside a button (which would otherwise inherit the display face).
        /// With the fonts loaded, the bold display face is drawn without the synthetic bold the
        /// USS asks for; without them, Unity's default font keeps today's bold.
        /// </summary>
        private static void ApplyFace(VisualElement e, VisualElement parent)
        {
            if (e.ClassListContains("h1") || e.ClassListContains("h2") || e.ClassListContains("res-val") || e.ClassListContains("btn")
                || e.ClassListContains("tab") || e.ClassListContains("opt-title") || e.ClassListContains("wl-title"))
            {
                HudFonts.ApplyDisplayBold(e);
                if (HudFonts.Loaded) e.style.unityFontStyleAndWeight = FontStyle.Normal;
            }
            else if (e.ClassListContains("eyebrow") || e.ClassListContains("chip-val"))
            {
                HudFonts.ApplyDisplay(e);
                if (HudFonts.Loaded) e.style.unityFontStyleAndWeight = FontStyle.Normal;
            }
            else if (parent != null && (parent is Button || parent.GetFirstAncestorOfType<Button>() != null))
            {
                HudFonts.ApplyBody(e);
            }
        }

        /// <summary>
        /// True in the scripted checks: they measure layouts and take screenshots a few frames after a
        /// tap, so the HUD's entrances, toast slides, flares and count-ups are skipped there.
        /// </summary>
        private bool Still { get { return _app == null || _app.SmokeMode; } }

        private Button Btn(VisualElement parent, string name, string text, string classes, Action onClick)
        {
            var b = new Button(() => { AudioDirector.Fx(Sfx.Tap); onClick(); }) { text = text, name = name };
            b.AddToClassList("btn");
            AddClasses(b, classes);
            ApplyFace(b, null);
            // A lock at the right end of every greyed-out button, so a disabled button is told by
            // shape as well as by its grey fill. The button draws it itself: a child element would
            // stop a text button sizing to its text.
            b.generateVisualContent += DrawLockCallback;
            HudMotion.Pressable(b);
            parent.Add(b);
            return b;
        }

        private const float LockSize = 30f, LockInset = 16f;
        private static readonly Action<MeshGenerationContext> DrawLockCallback = DrawLock;
        private static readonly Action<Button> RepaintButton = b => b.MarkDirtyRepaint();

        /// <summary>
        /// The padlock of a disabled button, in the right padding the style sheet gives it
        /// (.btn:disabled padding-right). None on the small inline buttons (the value beside them
        /// says why) or on a selected choice (.btn-on, disabled but not locked).
        /// </summary>
        private static void DrawLock(MeshGenerationContext ctx)
        {
            var e = ctx.visualElement;
            if (e == null || e.enabledInHierarchy || e.ClassListContains("btn-inline") || e.ClassListContains("btn-on")) return;
            Rect box = e.layout;
            if (float.IsNaN(box.width) || float.IsNaN(box.height) || box.width < LockSize * 2f || box.height < LockSize) return;
            float x = box.width - e.resolvedStyle.borderRightWidth - LockInset - LockSize;
            float y = (box.height - LockSize) * 0.5f;
            HudIcons.DrawInto(ctx, new Rect(x, y, LockSize, LockSize), IconId.Locked, HudSkin.DisabledText, HudSkin.DisabledFill);
        }

        /// <summary>A button with a title line and a smaller detail line.</summary>
        private Button Option(VisualElement parent, string name, string title, string detail, string classes, Action onClick)
        {
            var b = Btn(parent, name, "", "btn-option " + classes, onClick);
            Text(b, title, "opt-title");
            if (!string.IsNullOrEmpty(detail)) Text(b, detail, "opt-sub");
            return b;
        }

        /// <summary>
        /// An option row: an icon, the title with its price chips (and build time, when
        /// <paramref name="ms"/> is above 0) beside it, one line of detail, and a longer description
        /// shown only while the sheet's Details disclosure is open (DetailsToggle).
        /// </summary>
        private Button Option(VisualElement parent, string name, IconId icon, string title, long credits, long alloy, long data, long ms,
                              string detail, string more, string classes, Action onClick)
        {
            var b = Btn(parent, name, "", "btn-option btn-row " + classes, onClick);
            var glyph = HudIcons.Make(icon, 52f, IconTone(classes), IconShade(classes));
            glyph.AddToClassList("opt-icon");
            b.Add(glyph);
            var col = Add(b, "opt-col");
            Text(col, title, "opt-title");
            if (credits > 0 || alloy > 0 || data > 0 || ms > 0)
            {
                var chips = credits > 0 || alloy > 0 || data > 0 ? CostChips(col, credits, alloy, data) : Add(col, "chips");
                if (ms > 0) TimeChip(chips, ms);
            }
            if (!string.IsNullOrEmpty(detail)) Text(col, detail, "opt-sub");
            if (!string.IsNullOrEmpty(more)) Text(col, more, "opt-sub details");
            return b;
        }

        /// <summary>
        /// A button whose title has its price chips under it (and the time it takes, when
        /// <paramref name="ms"/> is above 0); the chips turn red while that amount cannot be paid.
        /// </summary>
        private Button CostButton(VisualElement parent, string name, string title, long credits, long alloy, long data, long ms, string classes, Action onClick)
        {
            var b = Btn(parent, name, "", "btn-option " + classes, onClick);
            Text(b, title, "opt-title");
            var chips = CostChips(b, credits, alloy, data);
            if (ms > 0) TimeChip(chips, ms);
            return b;
        }

        /// <summary>
        /// A buy button drawn from a quote that can move while it is on screen (v0.29.1, Audit 6):
        /// its title, price chips (credits, alloy and, with <see cref="QuoteView.Time"/>, the build
        /// time) and their red "cannot pay" state are updated in place (ShowQuote, UpdateQuoteShort),
        /// so a moving price never rebuilds the sheet under the player's thumb. Every chip is built
        /// once and hidden while its amount is 0; nothing here adds to the per-frame list, so the
        /// caller's one callback per button drives it.
        /// </summary>
        private sealed class QuoteView
        {
            public Button Button;
            public Label Title;
            public VisualElement CreditsChip, AlloyChip, TimeChip, FreeChip;
            public Label CreditsVal, AlloyVal, TimeVal, FreeVal;
            public bool Time;
            public long Credits = -1, Alloy = -1, Ms = -1;
            public bool CreditsShort, AlloyShort;
        }

        private QuoteView QuoteButton(VisualElement parent, string name, string classes, bool withTime, Action onClick)
        {
            var v = new QuoteView { Time = withTime };
            v.Button = Btn(parent, name, "", "btn-option " + classes, onClick);
            v.Title = Text(v.Button, "", "opt-title");
            var row = Add(v.Button, "chips");
            row.pickingMode = PickingMode.Ignore;
            v.CreditsChip = Chip(row, Res.Credits, 0, "chip-cost");
            v.CreditsVal = v.CreditsChip.Q<Label>(className: "chip-val");
            v.AlloyChip = Chip(row, Res.Alloy, 0, "chip-cost");
            v.AlloyVal = v.AlloyChip.Q<Label>(className: "chip-val");
            if (withTime)
            {
                v.TimeChip = Add(row, "chip-cost chip-time");
                v.TimeChip.pickingMode = PickingMode.Ignore;
                var icon = HudIcons.Make(IconId.Timer, 28f, HudSkin.TextMid, IconMidAccent);
                icon.AddToClassList("chip-icon");
                v.TimeChip.Add(icon);
                v.TimeVal = Text(v.TimeChip, "", "chip-val");
            }
            v.FreeChip = Add(row, "chip-cost");
            v.FreeChip.pickingMode = PickingMode.Ignore;
            v.FreeVal = Text(v.FreeChip, Strings.T("hud.cost.free"), "chip-val");
            ChipShown(v.CreditsChip, v.CreditsVal, false);
            ChipShown(v.AlloyChip, v.AlloyVal, false);
            if (v.TimeChip != null) ChipShown(v.TimeChip, v.TimeVal, false);
            ChipShown(v.FreeChip, v.FreeVal, false);
            return v;
        }

        private static void ShowQuote(QuoteView v, string title, Game.BuyQuote q) { ShowQuote(v, title, q.Credits, q.Alloy, q.Ms); }

        /// <summary>Draws a title and a price on a QuoteButton; only what changed is touched.</summary>
        private static void ShowQuote(QuoteView v, string title, long credits, long alloy, long ms)
        {
            if (v.Title.text != title) v.Title.text = title;
            if (credits != v.Credits)
            {
                v.Credits = credits;
                if (credits > 0) v.CreditsVal.text = Format.Compact(credits, 1);
                ChipShown(v.CreditsChip, v.CreditsVal, credits > 0);
            }
            if (alloy != v.Alloy)
            {
                v.Alloy = alloy;
                if (alloy > 0) v.AlloyVal.text = Format.Compact(alloy, 1);
                ChipShown(v.AlloyChip, v.AlloyVal, alloy > 0);
            }
            if (v.TimeChip != null && ms != v.Ms)
            {
                v.Ms = ms;
                if (ms > 0) v.TimeVal.text = Format.Duration(ms);
                ChipShown(v.TimeChip, v.TimeVal, ms > 0);
            }
            ChipShown(v.FreeChip, v.FreeVal, credits <= 0 && alloy <= 0);
        }

        /// <summary>Shows or hides a chip and its value (the value too, so a hidden chip's text never counts as shown).</summary>
        private static void ChipShown(VisualElement chip, Label value, bool shown)
        {
            var display = shown ? DisplayStyle.Flex : DisplayStyle.None;
            if (chip.style.display != display) chip.style.display = display;
            if (value != null && value.style.display != display) value.style.display = display;
        }

        /// <summary>Per frame: the price chips of a QuoteButton turn red while that amount cannot be paid (as CostChips).</summary>
        private void UpdateQuoteShort(QuoteView v)
        {
            bool c = v.Credits > 0 && G.State.Credits < v.Credits * Units.Credits;
            if (c != v.CreditsShort) { v.CreditsShort = c; v.CreditsChip.EnableInClassList("chip-short", c); }
            bool a = v.Alloy > 0 && G.State.Station.Alloy < v.Alloy * Units.Alloy;
            if (a != v.AlloyShort) { v.AlloyShort = a; v.AlloyChip.EnableInClassList("chip-short", a); }
        }

        /// <summary>The icon colours for a row on a button of these classes: dark on the filled buttons, light elsewhere.</summary>
        private static Color IconTone(string classes)
        {
            if (classes != null && (classes.Contains("btn-primary") || classes.Contains("btn-gold"))) return new Color(0.02f, 0.10f, 0.12f, 1f);
            return HudSkin.Teal;
        }

        private static Color IconShade(string classes)
        {
            if (classes != null && (classes.Contains("btn-primary") || classes.Contains("btn-gold"))) return new Color(0.02f, 0.10f, 0.12f, 0.55f);
            return IconTealAccent;
        }

        /// <summary>
        /// One Details button for the sheet: it shows or hides every ".details" line in place (no
        /// rebuild, so the scroll position stays) and remembers the choice for the next sheets.
        /// </summary>
        private void DetailsToggle(VisualElement sheet)
        {
            Button toggle = null;
            toggle = Btn(sheet, "details-toggle", Strings.T(_detailsOpen ? "hud.common.hide_details" : "hud.common.details"), "btn-small btn-ghost details-toggle", () =>
            {
                _detailsOpen = !_detailsOpen;
                // Shown in place, no rebuild: the next rebuild of this sheet keeps its scroll.
                _sheetKeyDetails = _detailsOpen;
                if (_sheetBody != null) _sheetBody.EnableInClassList("details-open", _detailsOpen);
                toggle.text = Strings.T(_detailsOpen ? "hud.common.hide_details" : "hud.common.details");
            });
            toggle.style.alignSelf = Align.FlexStart;
        }

        private bool _detailsOpen;

        /// <summary>
        /// A card's details toggle (v0.32.0, audit 18): an (i) button "info-&lt;cardKey&gt;" at the end of
        /// the card's header row (an 88 x 88 target, "Details" as its text alternative), and the body
        /// "info-body-&lt;cardKey&gt;" right under the header, shown only while open (with the text marks
        /// on, the button shows the word beside the icon). The explanations go
        /// in the body; the card itself keeps icon, number and verb rows. Open or closed is kept per
        /// card key for the session (not saved) and changes in place, so the sheet keeps its scroll.
        /// </summary>
        private VisualElement InfoToggle(VisualElement header, string cardKey)
        {
            bool open = InfoOpen(cardKey);
            var body = new VisualElement { name = "info-body-" + cardKey };
            body.AddToClassList("info-body");
            body.pickingMode = PickingMode.Ignore;
            body.style.display = open ? DisplayStyle.Flex : DisplayStyle.None;
            var parent = header.parent;
            if (parent != null) parent.Insert(parent.IndexOf(header) + 1, body);
            Button toggle = null;
            VisualElement icon = null;
            toggle = new Button(() => { AudioDirector.Fx(Sfx.Tap); ToggleInfo(cardKey, toggle, icon, body); }) { name = "info-" + cardKey, text = "" };
            toggle.AddToClassList("info-toggle");
            toggle.EnableInClassList("info-on", open);
            toggle.tooltip = Strings.T("hud.card.info");
            icon = HudIcons.Make(open ? IconId.Close : IconId.Info, 40f, HudSkin.Teal, IconTealAccent);
            icon.pickingMode = PickingMode.Ignore;
            toggle.Add(icon);
            // With the text marks on, the word too ("Details"), so the button is never an icon alone.
            if (Settings.StatusMarkers)
            {
                toggle.AddToClassList("info-toggle-words");
                var words = new Label(Strings.T("hud.card.info"));
                words.AddToClassList("info-toggle-label");
                words.pickingMode = PickingMode.Ignore;
                toggle.Add(words);
            }
            HudMotion.Pressable(toggle);
            header.Add(toggle);
            return body;
        }

        /// <summary>A card header row: the title on the left (h2), room for the (i) and other buttons on the right.</summary>
        private static VisualElement CardHead(VisualElement card, string title)
        {
            var head = Add(card, "row card-head");
            Text(head, title, "h2 grow");
            return head;
        }

        /// <summary>The colour of a bar's fill class, for its gradient and glowing tip.</summary>
        private static Color BarTint(string fillClass)
        {
            if (fillClass == null) return HudSkin.Teal;
            if (fillClass.Contains("bar-amber")) return HudSkin.Amber;
            if (fillClass.Contains("bar-gold")) return HudSkin.Gold;
            if (fillClass.Contains("bar-steel")) return new Color(0.55f, 0.75f, 1f, 1f);
            return HudSkin.Teal;
        }

        private VisualElement Bar(VisualElement parent, string fillClass, Func<float> value)
        {
            return Bar(parent, fillClass, value, 0);
        }

        /// <summary>
        /// A progress bar: a gradient fill with a glowing leading edge. With <paramref name="segments"/>
        /// above 1, ticks split it into that many equal parts (tiers and stages).
        /// </summary>
        private VisualElement Bar(VisualElement parent, string fillClass, Func<float> value, int segments)
        {
            var bar = Add(parent, "bar");
            var fill = Add(bar, "bar-fill " + fillClass);
            Color tint = BarTint(fillClass);
            // The tip is a whiter spark than the fill (as on the loading bar), so it reads as a glow.
            var tip = HudSkin.Decorate(fill, SkinPart.BarTip, Color.Lerp(tint, Color.white, 0.55f));
            tip.style.left = StyleKeyword.Auto;
            tip.style.right = -12f;
            tip.style.width = 24f;
            tip.style.top = 0f;
            tip.style.bottom = 0f;
            HudSkin.Decorate(fill, SkinPart.BarFill, tint);
            for (int i = 1; i < segments; i++)
            {
                var tick = Add(bar, "bar-tick");
                tick.pickingMode = PickingMode.Ignore;
                tick.style.left = Length.Percent(100f * i / segments);
            }
            float shown = -1f;
            _live.Add(() =>
            {
                float v = Mathf.Clamp01(value());
                if (Mathf.Abs(v - shown) < 0.0005f) return;
                shown = v;
                fill.style.width = Length.Percent(v * 100f);
                tip.style.opacity = v > 0.005f && v < 0.999f ? 1f : 0f;
            });
            return bar;
        }

        /// <summary>
        /// A row of price chips (an icon and an amount for each of credits, alloy and data above 0,
        /// or one "free" chip). Each chip turns red, live, while that amount cannot be paid.
        /// </summary>
        private VisualElement CostChips(VisualElement parent, long credits, long alloy, long data)
        {
            var row = Add(parent, "chips");
            row.pickingMode = PickingMode.Ignore;
            VisualElement c = credits > 0 ? Chip(row, Res.Credits, credits, "chip-cost") : null;
            VisualElement a = alloy > 0 ? Chip(row, Res.Alloy, alloy, "chip-cost") : null;
            VisualElement d = data > 0 ? Chip(row, Res.Data, data, "chip-cost") : null;
            if (c == null && a == null && d == null)
            {
                var free = Add(row, "chip-cost");
                free.pickingMode = PickingMode.Ignore;
                Text(free, Strings.T("hud.cost.free"), "chip-val");
                return row;
            }
            bool cShort = false, aShort = false, dShort = false;
            _live.Add(() =>
            {
                if (c != null) { bool s = G.State.Credits < credits * Units.Credits; if (s != cShort) { cShort = s; c.EnableInClassList("chip-short", s); } }
                if (a != null) { bool s = G.State.Station.Alloy < alloy * Units.Alloy; if (s != aShort) { aShort = s; a.EnableInClassList("chip-short", s); } }
                if (d != null) { bool s = G.State.ResearchData < data * Units.Data; if (s != dShort) { dShort = s; d.EnableInClassList("chip-short", s); } }
            });
            return row;
        }

        /// <summary>A row of chips for an amount already paid: no live colour.</summary>
        private VisualElement PlainChips(VisualElement parent, long credits, long alloy, long data)
        {
            var row = Add(parent, "chips");
            row.pickingMode = PickingMode.Ignore;
            if (credits > 0) Chip(row, Res.Credits, credits, "chip-cost");
            if (alloy > 0) Chip(row, Res.Alloy, alloy, "chip-cost");
            if (data > 0) Chip(row, Res.Data, data, "chip-cost");
            return row;
        }

        /// <summary>A row of reward chips: the same icons and amounts as a price, in gold, never red.</summary>
        private VisualElement RewardChips(VisualElement parent, long credits, long alloy, long data)
        {
            var row = Add(parent, "chips");
            row.pickingMode = PickingMode.Ignore;
            if (credits > 0) Chip(row, Res.Credits, credits, "chip-cost chip-reward");
            if (alloy > 0) Chip(row, Res.Alloy, alloy, "chip-cost chip-reward");
            if (data > 0) Chip(row, Res.Data, data, "chip-cost chip-reward");
            return row;
        }

        private VisualElement Chip(VisualElement row, Res res, long amount, string classes)
        {
            var chip = Add(row, classes);
            chip.pickingMode = PickingMode.Ignore;
            Color a, b;
            ResColors(res, out a, out b);
            var icon = HudIcons.Make(HudIcons.ForRes(res), 28f, a, b);
            icon.AddToClassList("chip-icon");
            chip.Add(icon);
            // Compact leaves amounts up to 9999 as they were and shortens the large ones (131072 data reads 131K).
            Text(chip, Format.Compact(amount, 1), "chip-val");
            return chip;
        }

        /// <summary>A chip with the timer icon and a duration, added to a chips row.</summary>
        private void TimeChip(VisualElement row, long ms)
        {
            var chip = Add(row, "chip-cost chip-time");
            chip.pickingMode = PickingMode.Ignore;
            var icon = HudIcons.Make(IconId.Timer, 28f, HudSkin.TextMid, IconMidAccent);
            icon.AddToClassList("chip-icon");
            chip.Add(icon);
            Text(chip, Format.Duration(ms), "chip-val");
        }

        /// <summary>The two tones of a resource icon.</summary>
        private static void ResColors(Res res, out Color a, out Color b)
        {
            switch (res)
            {
                case Res.Credits: a = new Color(1f, 0.84f, 0.42f, 1f); b = new Color(0.72f, 0.48f, 0.12f, 1f); return;
                case Res.Ore: a = new Color(0.96f, 0.65f, 0.14f, 1f); b = new Color(0.55f, 0.32f, 0.12f, 1f); return;
                case Res.Alloy: a = new Color(0.62f, 0.80f, 1f, 1f); b = new Color(0.30f, 0.42f, 0.70f, 1f); return;
                default: a = new Color(0.21f, 0.86f, 0.82f, 1f); b = new Color(0.10f, 0.42f, 0.62f, 1f); return;
            }
        }

        private void Live(Label label, Func<string> text) { _live.Add(() => { string t = text(); if (label.text != t) label.text = t; }); }

        private void EnableWhen(Button b, Func<bool> condition) { _live.Add(() => SetEnabledLive(b, condition())); }

        /// <summary>Enables or disables a button only when that changes, and redraws it (its padlock, DrawLock).</summary>
        private static void SetEnabledLive(Button b, bool on)
        {
            if (b.enabledSelf == on) return;
            b.SetEnabled(on);
            b.MarkDirtyRepaint();
        }

        private static void StatRow(VisualElement parent, string name, string value, string valueClass = null)
        {
            var row = Add(parent, "stat-row");
            Text(row, name, "sub");
            Text(row, value, "body " + valueClass);
        }

        private string Cost(long credits, long alloy, long data)
        {
            var parts = new List<string>();
            if (credits > 0) parts.Add(Strings.F("hud.cost.credits", Format.Compact(credits, 1)));
            // Compact leaves amounts up to 9999 as they were and shortens the megaproject and late
            // research prices (131072 data reads 131K).
            if (alloy > 0) parts.Add(Strings.F("hud.cost.alloy", Format.Compact(alloy, 1)));
            if (data > 0) parts.Add(Strings.F("hud.cost.data", Format.Compact(data, 1)));
            return parts.Count == 0 ? Strings.T("hud.cost.free") : string.Join(Strings.T("hud.cost.join"), parts);
        }

        private bool CanPay(long credits, long alloy, long data)
        {
            return G.State.Credits >= credits * Units.Credits && G.State.Station.Alloy >= alloy * Units.Alloy && G.State.ResearchData >= data * Units.Data;
        }

        // ------------------------------------------------------------------ static parts

        /// <summary>The resource bar: built once, kept for the whole run (claims flare on it).</summary>
        private VisualElement _resbar;

        private void BuildResourceBar(VisualElement top)
        {
            var bar = Add(top, "resbar");
            _resbar = bar;
            ShadowUnder(top, bar);
            // The glass sheen and the frame over it (HudSkin stacks decorations in a fixed order).
            // The ramp is tinted with a surface colour at full strength, so it replaces the fill:
            // a light tint at low alpha, blended in linear space, would lift the indigo to slate.
            HudSkin.Decorate(bar, SkinPart.Frame, HudSkin.Border);
            HudSkin.Decorate(bar, SkinPart.GradientSurface, PanelSheen);
            Resource(bar, Res.Credits, "credits", Strings.T("res.credits"), () => G.State.Credits);
            Resource(bar, Res.Ore, "ore", Strings.T("res.ore"), () => G.State.Station.Ore);
            Resource(bar, Res.Alloy, "alloy", Strings.T("res.alloy"), () => G.State.Station.Alloy);
            Resource(bar, Res.Data, "data", Strings.T("res.data"), () => G.State.ResearchData);
        }

        private readonly List<Action> _always = new List<Action>();

        /// <summary>
        /// A soft shadow behind <paramref name="target"/>, a direct child of <paramref name="container"/>:
        /// the shadow is the container's first child (so it is drawn before the target) and follows the
        /// target's rectangle. Hidden in high contrast with the other generated textures. The shadow
        /// reaches exactly <see cref="HudSkin.ShadowOutset"/> past the target on every side: the
        /// texture's drop is baked in and it is clear under the target only at that size.
        /// </summary>
        private static void ShadowUnder(VisualElement container, VisualElement target)
        {
            const float spread = HudSkin.ShadowOutset;
            var shadow = HudSkin.Decorate(container, SkinPart.Shadow, new Color(0f, 0f, 0.02f, 0.65f));
            shadow.style.right = StyleKeyword.Auto;
            shadow.style.bottom = StyleKeyword.Auto;
            shadow.style.width = 0f;
            shadow.style.height = 0f;
            target.RegisterCallback<GeometryChangedEvent>(e =>
            {
                Rect r = target.layout;
                if (float.IsNaN(r.width) || float.IsNaN(r.height)) return;
                shadow.style.left = r.x - spread;
                shadow.style.top = r.y - spread;
                shadow.style.width = r.width + spread * 2f;
                shadow.style.height = r.height + spread * 2f;
            });
        }

        /// <summary>
        /// One balance: its icon ("res-icon-ore"), then the value ("res-val-ore") in pure white over
        /// its caption ("res-cap-ore"), both left-aligned right beside the icon, in a box a quarter of
        /// the bar wide that the icon holds the left of, so a changing number never moves its icon or
        /// the others. The value rolls to each new amount (it snaps with Reduced motion). Ore and
        /// alloy sell when they dock, so their stock is mostly 0: while it is, and something makes
        /// them, the slot shows how fast instead (FlowSlot, v0.29.1).
        /// </summary>
        private void Resource(VisualElement bar, Res res, string id, string caption, Func<long> value)
        {
            var item = Add(bar, "res");
            Color a, b;
            ResColors(res, out a, out b);
            var icon = HudIcons.Make(HudIcons.ForRes(res), 40f, a, b);
            icon.name = "res-icon-" + id;
            icon.AddToClassList("res-icon");
            item.Add(icon);
            var col = Add(item, "res-col");
            var val = Text(col, "0", "res-val");
            val.name = "res-val-" + id;
            if (res == Res.Credits || res == Res.Alloy)
            {
                // The rate under the credits (per second) and the alloy (per minute), v0.28.0. The HUD's
                // Next part fills it and shows or hides it with visibility, so the line is always there
                // and the bar keeps one height whether income runs or not. Starts hidden, with a
                // placeholder of the real text's height.
                var rate = Text(col, Strings.F(res == Res.Credits ? "income.rate" : "income.rate_min", "0"), "res-rate");
                rate.name = res == Res.Credits ? "income-rate" : "alloy-rate";
                rate.style.visibility = Visibility.Hidden;
            }
            var cap = Text(col, caption, "res-cap");
            cap.name = "res-cap-" + id;
            if (res == Res.Ore || res == Res.Alloy) _always.Add(FlowSlot(res, val, cap, caption, value));
            else _always.Add(HudMotion.Roll(val, value, v => Format.Amount(v, res)));
        }

        /// <summary>
        /// The per-frame updater of the ore or alloy slot. While the station holds none of it and any
        /// finished Extractor (ore) or Refinery (alloy) runs, the value reads the empire's rate,
        /// "+1.2/s" (or "+12/min" when the rate per second rounds to 0), over "mined" or "refined":
        /// the sum over the colonies of what the colony cards show (ColonyPlan.LastExtract or
        /// LastRefineOut, the last tick's work). Otherwise the stock rolls as before. A switch back to
        /// the stock starts a fresh roller, so it never keeps the rate's text. While the alloy slot
        /// shows its rate, the per-minute alloy line under it (Hud.Next) is hidden: it would say the
        /// same thing again in other units.
        /// </summary>
        private Action FlowSlot(Res res, Label val, Label cap, string stockCaption, Func<long> stock)
        {
            string flowCaption = Strings.T(res == Res.Ore ? "hud.res.mined" : "hud.res.refined");
            Action roll = null;
            bool flow = false, first = true;
            long shownRate = -1;
            return () =>
            {
                long rate;
                bool showFlow = FlowPerSecond(res, out rate) && stock() == 0;
                if (first || showFlow != flow)
                {
                    first = false;
                    flow = showFlow;
                    if (res == Res.Alloy) _alloySlotFlow = flow;
                    cap.text = flow ? flowCaption : stockCaption;
                    val.EnableInClassList("res-val-flow", flow);
                    shownRate = -1;
                    if (!flow)
                    {
                        // A fresh roller shows the stock at once (it writes over an empty label).
                        val.text = "";
                        roll = HudMotion.Roll(val, stock, v => Format.Amount(v, res));
                    }
                }
                if (!flow) { roll(); return; }
                if (rate == shownRate) return;
                shownRate = rate;
                string text = FlowText(rate, res);
                if (val.text != text) val.text = text;
            };
        }

        /// <summary>True while the alloy slot shows the refined rate instead of the stock (FlowSlot).</summary>
        private bool _alloySlotFlow;

        /// <summary>
        /// Internal ore (or alloy) per second the colonies made in the last tick, and whether any
        /// finished Extractor (or Refinery) runs at all. Reads the economy plan; allocates nothing.
        /// </summary>
        private bool FlowPerSecond(Res res, out long perSecond)
        {
            perSecond = 0;
            bool runs = false;
            var plan = G.Plan;
            if (plan == null) return false;
            foreach (var c in G.State.Colonies)
            {
                var p = plan.FindColony(c.Id);
                if (p == null) continue;
                if (res == Res.Ore)
                {
                    if (p.ExtractRate > 0) runs = true;
                    perSecond += p.LastExtract;
                }
                else
                {
                    if (p.RefineOutRate > 0) runs = true;
                    perSecond += p.LastRefineOut;
                }
            }
            perSecond = perSecond * 1000 / Units.TickMs;
            return runs;
        }

        /// <summary>"+1.2/s", or "+12/min" when the rate per second would read 0.</summary>
        private static string FlowText(long perSecond, Res res)
        {
            long scale = Units.Scale(res);
            // Format.Compact shows tenths: below a tenth of a unit a second it would read 0.
            if (perSecond * 10 >= scale) return Strings.F("hud.res.flow", Format.Compact(perSecond, scale));
            long perMinute = perSecond > long.MaxValue / 60 ? long.MaxValue : perSecond * 60;
            return Strings.F("hud.res.flow_min", Format.Compact(perMinute, scale));
        }

        // ------------------------------------------------------------------ frame loop

        private Rect _appliedSafeArea;
        private Vector2 _appliedScreen;
        private float _appliedPanelWidth;

        /// <summary>
        /// Insets the HUD by the device safe area (notch, rounded corners, gesture bar). The
        /// full-screen layers are absolutely positioned, so the 3D view still fills the screen.
        /// </summary>
        private void ApplySafeArea()
        {
            Rect safe = Screen.safeArea;
            var screen = new Vector2(Screen.width, Screen.height);
            float panelWidth = _root.resolvedStyle.width;
            // The panel width changes with the text size setting (the panel scale), not only with the screen.
            if (safe == _appliedSafeArea && screen == _appliedScreen && panelWidth == _appliedPanelWidth) return;
            if (float.IsNaN(panelWidth) || panelWidth <= 0 || screen.x <= 0) return;
            _appliedSafeArea = safe;
            _appliedScreen = screen;
            _appliedPanelWidth = panelWidth;
            float k = panelWidth / screen.x;   // screen pixels to panel units
            _safeInsets = new Vector4(Mathf.Max(0, safe.xMin) * k, Mathf.Max(0, screen.y - safe.yMax) * k,
                                      Mathf.Max(0, screen.x - safe.xMax) * k, Mathf.Max(0, safe.yMin) * k);
            _root.style.paddingLeft = _safeInsets.x;
            _root.style.paddingRight = _safeInsets.z;
            _root.style.paddingTop = _safeInsets.y;
            _root.style.paddingBottom = _safeInsets.w;
            ApplyOverlayInsets();   // Hud.Story: the full-screen overlays are not inside the root's padding
        }

        private void Update()
        {
            if (_app == null || _root == null) return;
            ApplySafeArea();
            UpdateBack();    // Hud.Settings: Escape or Android back closes the top overlay
            UpdateStory();   // Hud.Story: the introduction, its camera, story cards and briefing notes
            if (_builtVersion != _app.StructureVersion)
            {
                _builtVersion = _app.StructureVersion;
                Rebuild();
            }
            UpdateGuide();
            foreach (var a in _always) a();
            foreach (var a in _live) a();
            UpdateTabBadges();
            UpdateToasts();
        }

        private void LateUpdate()
        {
            if (_app == null || _root == null) return;
            UpdateLabels();
        }

        private void Rebuild()
        {
            _live.Clear();
            BuildContract();
            BuildTabs();
            BuildSheet();
            BuildModal();
        }

        public void Toast(string message)
        {
            _pendingToasts.Add(message);
        }

        private void UpdateToasts()
        {
            // Messages wait while an overlay covers the HUD (the introduction hides the top area),
            // so a save-recovery message or a finished job is still seen once it closes. With
            // Settings on top they show inside it instead (Hud.Settings, v0.32.0).
            if (OverlayOpen) { UpdateSettingsToast(); ExpireToasts(); return; }
            foreach (string message in _pendingToasts)
            {
                var t = new ToastView { Root = Add(_toastHost, "toast"), Until = Time.unscaledTime + 3.2f };
                t.Root.pickingMode = PickingMode.Ignore;
                HudSkin.Decorate(t.Root, SkinPart.Frame, new Color(0.37f, 0.94f, 0.90f, 0.55f));
                Text(t.Root, message, null);
                if (!Still) HudMotion.ToastIn(t.Root);
                _toasts.Add(t);
                // Past the limit the oldest goes at once (no slide), so the stack never grows.
                while (_toasts.Count > _maxToasts)
                {
                    _toasts[0].Root.RemoveFromHierarchy();
                    _toasts.RemoveAt(0);
                }
            }
            _pendingToasts.Clear();
            ExpireToasts();
        }

        private void ExpireToasts()
        {
            for (int i = _toasts.Count - 1; i >= 0; i--)
            {
                if (Time.unscaledTime < _toasts[i].Until) continue;
                var root = _toasts[i].Root;
                // Out of the list at once, so it slides out exactly once; it leaves the stack when the slide ends.
                _toasts.RemoveAt(i);
                if (Still) root.RemoveFromHierarchy();
                else HudMotion.ToastOut(root, () => root.RemoveFromHierarchy());
            }
        }

        /// <summary>Layout facts for the smoke report, so an invisible or collapsed HUD is caught automatically.</summary>
        public string Diagnostics()
        {
            var doc = _app.Document;
            var sb = new System.Text.StringBuilder();
            sb.Append("docEnabled=").Append(doc.enabled && doc.gameObject.activeInHierarchy);
            sb.Append(" sameRoot=").Append(ReferenceEquals(doc.rootVisualElement, _root));
            sb.Append(" panel=").Append(_root.panel != null);
            sb.Append(" root=").Append(_root.worldBound);
            sb.Append(" rootDisplay=").Append(_root.resolvedStyle.display).Append("/").Append(_root.resolvedStyle.visibility).Append("/").Append(_root.resolvedStyle.opacity);
            sb.Append(" sheets=").Append(_root.styleSheets.count);
            sb.Append(" tabbar=").Append(_tabbar.worldBound);
            sb.Append(" sheetHost=").Append(_sheetHost.worldBound);
            sb.Append(" contract=").Append(_contractHost.worldBound);
            sb.Append(" children=").Append(_root.childCount);
            if (_root.panel != null) sb.Append(" tree=").Append(_root.panel.visualTree.worldBound);
            sb.Append(" screen=").Append(Screen.width).Append("x").Append(Screen.height);
            // Display scale readings: scrambled HUD text has only been seen around display changes.
            sb.Append(" dpi=").Append(Screen.dpi);
            sb.Append(" system=").Append(Display.main.systemWidth).Append("x").Append(Display.main.systemHeight);
            sb.Append(" rendering=").Append(Display.main.renderingWidth).Append("x").Append(Display.main.renderingHeight);
            return sb.ToString();
        }

        /// <summary>True when the main HUD regions have a sane on-screen size.</summary>
        public bool LayoutLooksValid()
        {
            Rect root = _root.worldBound, tabs = _tabbar.worldBound;
            return _root.panel != null && root.width > 100 && root.height > 100 && tabs.height > 20 && tabs.yMax <= root.yMax + 2 && !float.IsNaN(tabs.y);
        }

        /// <summary>
        /// Texts of every label and button in the HUD (world labels and toasts included) that show a
        /// missing string-table key ("[hud.something]"). Used by the scripted smoke run; empty when all is well.
        /// </summary>
        public List<string> FindMissingKeys()
        {
            var missing = new List<string>();
            _root.Query<TextElement>().ForEach(e =>
            {
                if (StringTable.IsMissing(e.text) && !missing.Contains(e.text)) missing.Add(e.text);
            });
            return missing;
        }

        /// <summary>True if an element with this name is in the HUD. Used by the scripted smoke run.</summary>
        public bool Has(string name) { return _root.Q(name) != null; }

        /// <summary>Presses a named button the same way a tap would. Used by the scripted smoke run.</summary>
        public bool Click(string name)
        {
            var b = _root.Q<Button>(name);
            if (b == null || !b.enabledInHierarchy) return false;
            using (var e = NavigationSubmitEvent.GetPooled())
            {
                e.target = b;
                b.SendEvent(e);
            }
            return true;
        }

        // ------------------------------------------------------------------ contract card

        /// <summary>True while the player has the contract pill expanded (tap its title to toggle).</summary>
        private bool _contractOpen;

        /// <summary>
        /// The contract as a compact quest pill (about 88 units tall): an icon, the eyebrow with the
        /// live count beside it ("0 / 1"), the title, the reward chips and a thin progress line.
        /// Tapping the title shows the goal and the reward in words. When the contract is ready, the
        /// Claim button ("contract-claim", always in the pill, hidden until then) shows after the
        /// reward chips and the pill glows with a shimmer (a still streak with Reduced motion).
        /// </summary>
        private void BuildContract()
        {
            _contractHost.Clear();
            // After the authored contracts the commissions are carried by the Next strip's Soon slot,
            // which claims a ready commission when tapped (v0.28.0): the pill steps aside and gives the
            // scene its height back.
            if (G.InCommissions) return;
            var contract = G.CurrentContract();
            var pill = Add(_contractHost, "card card-gold quest-pill");
            pill.name = "quest-pill";
            HudSkin.Decorate(pill, SkinPart.Frame, new Color(1f, 0.84f, 0.42f, 0.75f));
            // Indigo glass like the resource bar: gold stays on the frame and border (a gold wash
            // over the dark fill turns olive-brown in linear blending).
            HudSkin.Decorate(pill, SkinPart.GradientSurface, PanelSheen);
            var main = Add(pill, "quest-main");
            var head = Add(main, "quest-head");
            head.AddManipulator(new Clickable(() =>
            {
                AudioDirector.Fx(Sfx.Tap);
                _contractOpen = !_contractOpen;
                _app.StructureVersion++;
            }));
            var icon = HudIcons.Make(contract == null ? IconId.Check : IconId.Event, 48f, HudSkin.Gold, new Color(0.55f, 0.38f, 0.08f, 1f));
            icon.AddToClassList("quest-icon");
            head.Add(icon);
            var words = Add(head, "quest-words");
            if (contract == null)
            {
                Text(words, Strings.T("hud.contract.all_done"), "eyebrow");
                if (_contractOpen) Text(pill, Strings.T("hud.contract.all_done_text"), "sub quest-more");
                return;
            }
            // The eyebrow line carries the live count, so the progress is read without opening the pill.
            var top = Add(words, "quest-top");
            Text(top, contract.IsCommission
                ? Strings.F("hud.contract.commission", contract.Index - G.Config.Contracts.Count + 1)
                : Strings.F("hud.contract.number", contract.Index + 1, G.Config.Contracts.Count), "eyebrow");
            var count = Text(top, "", "quest-count");
            HudFonts.ApplyDisplay(count);
            if (HudFonts.Loaded) count.style.unityFontStyleAndWeight = FontStyle.Normal;
            // Formatted only when the numbers change, so a steady count allocates nothing per frame.
            long shownDone = -1, shownGoal = -1;
            _live.Add(() =>
            {
                var p = contract.Progress(G);
                long done = Math.Min(p[0], p[1]), goal = p[1];
                if (done == shownDone && goal == shownGoal) return;
                shownDone = done;
                shownGoal = goal;
                count.text = Strings.F("hud.common.of_cap", Format.Compact(done, 1), Format.Compact(goal, 1));
            });
            Text(words, Strings.ContractTitle(contract), "h2 quest-title");
            // The reward stays in view, also beside the Claim button once the contract is ready.
            RewardChips(main, contract.RewardCredits, 0, contract.RewardData);

            // "Claim" beside the gold reward chips (the short label of every other Claim button): the
            // long "Claim reward" left the eyebrow and count too little room at Larger text.
            var claim = Btn(main, "contract-claim", Strings.T("hud.event.claim"), "btn-gold btn-small quest-claim", () =>
            {
                if (_app.Run(G.ClaimContract(Now), Sfx.Reward) && !Still) HudMotion.Flare(_resbar, HudSkin.Gold);
            });
            var bar = Bar(pill, "bar-gold", () => { var p = contract.Progress(G); return p[1] <= 0 ? 1f : (float)Math.Min(p[0], p[1]) / p[1]; });
            bar.AddToClassList("quest-bar");

            if (_contractOpen)
            {
                var more = Add(pill, "quest-more");
                Text(more, Strings.ContractGoal(contract), "sub");
                Text(more, Strings.F("hud.contract.reward", Cost(contract.RewardCredits, 0, contract.RewardData)), "sub gold");
            }

            bool shown = false, first = true;
            _live.Add(() =>
            {
                bool ready = G.ContractReady();
                if (!first && ready == shown) return;
                first = false;
                shown = ready;
                claim.style.display = ready ? DisplayStyle.Flex : DisplayStyle.None;
                pill.EnableInClassList("quest-ready", ready);
                HudIcons.Set(icon, ready ? IconId.Reward : IconId.Event, HudSkin.Gold, new Color(0.55f, 0.38f, 0.08f, 1f));
                HudMotion.Shimmer(pill, ready);
            });
        }

        // ------------------------------------------------------------------ tabs

        private void BuildTabs()
        {
            _tabbar.Clear();
            TabButton(Tab.Map, "map");
            TabButton(Tab.Colonies, "colonies");
            TabButton(Tab.Fleet, "fleet");
            TabButton(Tab.Research, "research");
            TabButton(Tab.Command, "command");
            // Staged reveals (Hud.Reveal): the Research tab keeps its button, hidden until it matters.
            ApplyTabVisibility(ResearchTabShown());
        }

        /// <summary>
        /// A bottom tab: a 56-unit icon ("tab-icon-map") over its caption. The open tab's icon lifts
        /// and glows, with the bar under it as well, so it is not told by colour alone. The element
        /// name ("tab-map") is fixed; only the caption is translated. Its count badge
        /// ("tab-badge-map") is in the tab only while the count is above 0 (UpdateTabBadges).
        /// </summary>
        private void TabButton(Tab tab, string id)
        {
            bool on = _app.Tab == tab;
            var b = new Button(() => { AudioDirector.Fx(Sfx.Tap); _app.SetTab(tab); }) { text = "", name = "tab-" + id };
            b.AddToClassList("tab");
            if (on) b.AddToClassList("tab-on");
            ApplyFace(b, null);
            // The open tab's glow: a teal sheen behind its lifted icon (hidden in high contrast, where the bar under it stays).
            // A deep teal ramp at full strength: a light teal wash would drown the teal icon and caption.
            if (on) HudSkin.Decorate(b, SkinPart.GradientTeal, new Color32(14, 64, 76, 255));
            var icon = HudIcons.Make(HudIcons.ForTab(tab), 56f, on ? HudSkin.Teal : HudSkin.TextMid, on ? new Color(0.10f, 0.45f, 0.50f, 1f) : IconMidAccent);
            icon.name = "tab-icon-" + id;
            icon.AddToClassList("tab-icon");
            b.Add(icon);
            var caption = new Label(Strings.T("hud.tab." + id));
            caption.AddToClassList("tab-label");
            caption.pickingMode = PickingMode.Ignore;
            b.Add(caption);
            HudMotion.Pressable(b);
            _tabbar.Add(b);

            var badge = new Label("") { name = "tab-badge-" + id };
            badge.AddToClassList("tab-badge");
            badge.pickingMode = PickingMode.Ignore;
            int slot = (int)tab;
            _tabButtons[slot] = b;
            _tabBadges[slot] = badge;
            _tabCounts[slot] = 0;
            _badgesAt = 0f;   // counted again on the next frame
        }

        private readonly Button[] _tabButtons = new Button[5];
        private readonly Label[] _tabBadges = new Label[5];
        private readonly int[] _tabCounts = new int[5];
        private float _badgesAt;

        /// <summary>
        /// Twice a second: the count badges of the tabs. Fleet counts scouts with results waiting and
        /// anomaly results ready to choose; Command counts milestones and weekly-event tiers waiting
        /// to be claimed (once their cards are on the tab). A badge is added to its tab when its count
        /// goes above 0 and taken out at 0; nothing is allocated while the counts stay the same.
        /// </summary>
        private void UpdateTabBadges()
        {
            if (Time.unscaledTime < _badgesAt) return;
            _badgesAt = Time.unscaledTime + 0.5f;
            int fleet = 0;
            foreach (var m in G.State.Missions) if (m.State != MissionState.Traveling) fleet++;
            foreach (var a in G.State.Anomalies) if (a.Status == AnomalyStatus.Ready) fleet++;
            ShowBadge(Tab.Fleet, fleet);
            ShowBadge(Tab.Command, CommandClaimables());
            // v0.29.1: upgrades affordable at x1 that add credits, past the count last seen there (Hud.Upgrades).
            ShowBadge(Tab.Colonies, ColoniesBadgeCount());
        }

        /// <summary>
        /// Rewards waiting on the Command tab: milestones and weekly-event tiers ready to claim, once
        /// their cards are on the tab. The Command badge and Collect all (Hud.Collect) both count this.
        /// </summary>
        private int CommandClaimables()
        {
            int command = 0;
            bool quiet = OpeningQuiet();   // Hud.Mega: the event and empire cards wait for the opening
            if (!quiet || G.State.MilestonesUnlocked.Count > 0) command += G.CountClaimableMilestones();
            if (!quiet)
            {
                command += EventClaimables(G.CurrentEvent());
                command += EventClaimables(G.LastEvent());
            }
            return command;
        }

        private static int EventClaimables(WeeklyEventState e)
        {
            if (e == null) return 0;
            int n = 0;
            for (int tier = 1; tier <= WeeklyEvents.Tiers; tier++) if (Game.EventTierClaimable(e, tier)) n++;
            return n;
        }

        private void ShowBadge(Tab tab, int count)
        {
            int slot = (int)tab;
            var badge = _tabBadges[slot];
            var button = _tabButtons[slot];
            if (badge == null || button == null || _tabCounts[slot] == count) return;
            _tabCounts[slot] = count;
            if (count <= 0)
            {
                badge.RemoveFromHierarchy();
                return;
            }
            badge.text = count > 99 ? "99" : count.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (badge.parent != button) button.Add(badge);
        }

        // ------------------------------------------------------------------ sheets

        private void BuildSheet()
        {
            _sheetHost.Clear();
            _tipBuilt = 0;
            // What the sheet shows: a different tab or selection plays the entrance (Sheet()).
            int a = (int)_app.Tab * 4 + (_app.GalaxyOpen ? 1 : 0), b = _app.SelectedStar, c = _app.FocusedBody, d = _app.SelectedAnomaly,
                e = _app.SelectedBody, f = _app.SelectedSlot;
            // v0.29.1: the Colonies tab opens on Upgrades when an upgrade can be paid (Hud.Upgrades), before the key is read.
            if (_app.Tab == Tab.Colonies && a != _sheetKey[0]) DefaultColoniesSegment();
            // v0.32.0: entering the Command tab picks its view (Hud.Settings), before the key is read.
            CommandViewOnBuild();
            _sheetNew = a != _sheetKey[0] || b != _sheetKey[1] || c != _sheetKey[2] || d != _sheetKey[3] || e != _sheetKey[4] || f != _sheetKey[5];
            _sheetKey[0] = a; _sheetKey[1] = b; _sheetKey[2] = c; _sheetKey[3] = d; _sheetKey[4] = e; _sheetKey[5] = f;
            // The scroll is kept when the same sheet is rebuilt (a buy, a finished job, an amount
            // chip): same tab and selection, same details state and the same Colonies segment or
            // Command view. The details, segment and view are not part of _sheetNew, which also
            // opens the sheet at Half: a view switch starts at the top, the same view keeps its scroll.
            int segment = _app.Tab == Tab.Colonies ? (int)_coloniesSegment : _app.Tab == Tab.Command ? 10 + (int)_commandView : -1;
            _sheetKeepScroll = !_sheetNew && _detailsOpen == _sheetKeyDetails && segment == _sheetKeySegment;
            _sheetKeyDetails = _detailsOpen;
            _sheetKeySegment = segment;
            // A new sheet opens with the default buy amount until the player has chosen one (Hud.Buy).
            DefaultBuyAmount(_sheetNew);
            switch (_app.Tab)
            {
                case Tab.Colonies: BuildColonies(Sheet()); break;
                case Tab.Fleet: BuildFleet(Sheet()); break;
                case Tab.Research: BuildResearch(Sheet()); break;
                case Tab.Command: BuildCommand(Sheet()); break;
                default:
                    if (_app.GalaxyOpen)
                    {
                        if (_app.SelectedStar >= 0) BuildStar(Sheet(), _app.SelectedStar);
                        else BuildGalaxyHint();
                    }
                    else if (_app.FocusedBody >= 0) BuildColonyView(Sheet(), _app.FocusedBody);
                    else if (_app.SelectedAnomaly >= 0) BuildAnomaly(Sheet(), _app.SelectedAnomaly);   // Hud.Anomaly
                    else if (_app.SelectedBody >= 0) BuildBody(Sheet(), _app.SelectedBody);
                    else BuildMapHint();
                    break;
            }
            AfterSheetBuilt();   // Hud.Peek: Peek with no sheet, and the state's size
        }

        private readonly int[] _sheetKey = { -1, -1, -1, -1, -1, -1 };
        private bool _sheetNew;
        /// <summary>The rest of the sheet key (v0.29.1): the details state and the Colonies segment (-1 off the Colonies tab).</summary>
        private bool _sheetKeyDetails;
        private int _sheetKeySegment = -2;
        /// <summary>This build is the same sheet as the last one: its scroll offset is kept.</summary>
        private bool _sheetKeepScroll;
        /// <summary>Counts sheet builds, so a scroll restore scheduled for an older build does nothing.</summary>
        private int _sheetBuildCount;
        /// <summary>
        /// The bottom sheet, kept for the whole run: its frame, scroll view and body stay, and only the
        /// body's content is rebuilt. It is taken out of the sheet host whenever no sheet is shown
        /// (the host's child count is how FreeBandPixels and LayoutFits tell).
        /// </summary>
        private VisualElement _sheet, _sheetBody;
        private ScrollView _sheetScroll;

        private VisualElement Sheet()
        {
            if (_sheet == null)
            {
                _sheet = new VisualElement();
                _sheet.AddToClassList("sheet");
                HudSkin.Decorate(_sheet, SkinPart.Frame, HudSkin.Border);
                HudSkin.Decorate(_sheet, SkinPart.GradientSurface, SheetSheen);
                _sheetScroll = new ScrollView(ScrollViewMode.Vertical);
                _sheetScroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
                _sheetScroll.verticalScrollerVisibility = ScrollerVisibility.Hidden;
                _sheetScroll.style.flexShrink = 1;
                _sheet.Add(_sheetScroll);
                // The body moves on its own for the entrance; the scroll view's content container
                // carries the scroll offset and is never animated.
                _sheetBody = new VisualElement();
                _sheetBody.AddToClassList("sheet-body");
                _sheetScroll.Add(_sheetBody);
            }
            // v0.29.1: the same sheet rebuilt (a buy, a finished job) keeps its scroll; a new tab,
            // selection, details state or Colonies segment starts at the top, as it always has.
            // Cards that want to stay in view (the guide's target) still scroll to themselves later.
            bool keep = _sheetKeepScroll;
            Vector2 saved = keep ? _sheetScroll.scrollOffset : Vector2.zero;
            _sheetBody.Clear();
            _sheetBody.EnableInClassList("details-open", _detailsOpen);
            int build = ++_sheetBuildCount;
            if (!keep || saved.sqrMagnitude <= 0f) _sheetScroll.scrollOffset = Vector2.zero;
            else
            {
                // Set again a frame later, after the new content's layout (a shorter body for one
                // frame must not clamp it); a newer build in between wins.
                var scroll = _sheetScroll;
                scroll.scrollOffset = saved;
                scroll.schedule.Execute(() => { if (build == _sheetBuildCount) scroll.scrollOffset = saved; }).ExecuteLater(0);
            }
            if (_sheet.parent != _sheetHost) _sheetHost.Add(_sheet);
            if (_sheetNew)
            {
                // A tab or selection that opens a sheet opens it at Half (Hud.Peek); a rebuild of the
                // same sheet keeps the state the player chose.
                _sheetState = SheetState.Half;
                if (!Still) HudMotion.Enter(_sheetBody);
            }
            _sheetNew = false;
            BuildTip(_sheetBody);   // Hud.Tips: a briefing note, when one is due here
            return _sheetBody;
        }

        private void BuildMapHint()
        {
            var host = Add(_sheetHost, null);
            host.pickingMode = PickingMode.Ignore;
            host.style.alignItems = Align.Center;
            var system = G.GetSystem(_app.ViewSystem);
            var hint = Text(host, Strings.F("hud.map.hint", G.SystemName(_app.ViewSystem)), "hint");
            hint.pickingMode = PickingMode.Ignore;
            var galaxy = Btn(host, "act-galaxy", Strings.T("hud.map.galaxy"), "btn-small btn-ghost", () => _app.OpenGalaxy());
            galaxy.style.marginBottom = 14;
        }

        // ---------- galaxy map

        private void BuildGalaxyHint()
        {
            var host = Add(_sheetHost, null);
            host.pickingMode = PickingMode.Ignore;
            host.style.alignItems = Align.Center;
            int open = G.State.Systems.Count, sectors = G.Galaxy.SectorCount;
            string key = (open == 1 ? "hud.galaxy.hint_one" : "hud.galaxy.hint_many") + (sectors > 1 ? "_sectors" : "");
            var hint = Text(host, Strings.F(key, open, sectors), "hint");
            hint.pickingMode = PickingMode.Ignore;
            var back = Btn(host, "act-galaxy-back", Strings.F("hud.galaxy.back", G.SystemName(_app.ViewSystem)), "btn-small btn-ghost", () => _app.CloseGalaxy());
            back.style.marginBottom = 14;
        }

        private void BuildStar(VisualElement sheet, int index)
        {
            var map = G.Galaxy;
            if (index < 0 || index >= map.Stars.Count) { _app.SelectedStar = -1; BuildGalaxyHint(); return; }
            var node = map.Stars[index];
            StarState state = WorldView.StateOf(G, index);

            var head = Add(sheet, "row");
            var title = Add(head, "row-left grow");
            Text(title, state == StarState.Uncharted ? Strings.T("hud.star.uncharted") : node.Name, "h1");
            Text(title, Strings.T(index == 0 ? "hud.star.home" : state == StarState.Open ? "hud.star.open" : state == StarState.Charted ? "hud.star.charted" : "hud.star.unknown"), "chip");
            Btn(head, "act-galaxy-close", Strings.T("hud.star.back"), "btn-ghost btn-small btn-inline", () => _app.CloseGalaxy());

            if (state == StarState.Uncharted)
            {
                Text(sheet, Strings.T("hud.star.uncharted_text"), "sub");
                return;
            }

            var system = G.GetSystem(index);
            Text(sheet, Strings.F(map.SectorCount > 1 ? "hud.star.summary_sector" : "hud.star.summary",
                WorldView.StarKindName(node.StarKind), system.Layout.Bodies.Count, map.SectorOf(index) + 1), "sub");

            if (state == StarState.Open)
            {
                int surveyed = 0, colonies = 0;
                foreach (var b in system.Layout.Bodies)
                {
                    var body = G.FindBody(b.Id);
                    if (body != null && body.Surveyed) surveyed++;
                    if (G.FindColonyOnBody(b.Id) != null) colonies++;
                }
                var stats = Add(sheet, "inner");
                StatRow(stats, Strings.T("hud.star.surveyed"), Strings.F("hud.star.surveyed_value", surveyed, system.Layout.Bodies.Count));
                StatRow(stats, Strings.T("hud.star.colonies"), colonies.ToString(System.Globalization.CultureInfo.InvariantCulture));
                Btn(sheet, "act-open-system", Strings.F("hud.common.open_named", node.Name), "btn-primary", () => _app.OpenSystem(index));
                return;
            }

            var mission = G.FindMissionForSystem(index);
            if (mission != null && mission.State == MissionState.Traveling)
            {
                var status = Text(sheet, "", "sub");
                Live(status, () => Strings.F("hud.star.jumping", Format.Duration(mission.EndMs - Now)));
                Bar(sheet, "", () => WorldView.Progress(mission.StartMs, mission.EndMs, Now));
                return;
            }
            if (mission != null)
            {
                Text(sheet, Strings.T("hud.star.charted_ready"), "sub");
                int missionId = mission.Id;
                Btn(sheet, "act-claim-jump", Strings.F("hud.common.open_named", node.Name), "btn-gold", () => _app.Run(G.ClaimMission(missionId, Now)));
                return;
            }
            if (!G.IsResearched(GameConfig.ResearchJumpDrive))
            {
                Text(sheet, Strings.T("hud.star.needs_jump_drive"), "sub warn");
                // Not while the Research tab is still held back (Hud.Reveal): it would open a tab with no button.
                if (ResearchTabShown())
                    Btn(sheet, "act-goto-research", Strings.T("hud.common.open_research"), "btn-ghost btn-small", () => _app.SetTab(Tab.Research));
                return;
            }

            bool gate = G.IsGateJump(index);
            int sectorNumber = map.SectorOf(index) + 1;
            if (gate && !G.HasSectorGates())
            {
                Text(sheet, Strings.F("hud.star.needs_gate", sectorNumber), "sub warn");
                Btn(sheet, "act-goto-research", Strings.T("hud.common.open_research"), "btn-ghost btn-small", () => _app.SetTab(Tab.Research));
                return;
            }

            long credits = G.JumpCostCredits(index), alloy = G.JumpCostAlloy(index);
            if (gate)
                Text(sheet, Strings.F("hud.star.gate_text", sectorNumber, G.Config.GateCostMultiplier, Format.Duration(G.Config.GateExtraSeconds * 1000L)), "sub");
            else
                Text(sheet, Strings.T("hud.star.jump_text"), "sub");
            var jump = CostButton(sheet, "act-jump", Strings.T(gate ? "hud.star.gate_title" : "hud.star.jump_title"), credits, alloy, 0, G.JumpSeconds(index) * 1000L, "btn-primary",
                () => _app.Run(G.StartJump(index, Now), Sfx.Launch));
            var reason = Text(sheet, "", "sub warn");
            _live.Add(() =>
            {
                Err why;
                bool allowed = G.CanJumpTo(index, out why);
                bool ok = allowed && CanPay(credits, alloy, 0);
                SetEnabledLive(jump, ok);
                string text = !allowed ? (why == Err.Busy ? Strings.T("hud.common.scouts_busy") : Format.ErrorText(why))
                    : !CanPay(credits, alloy, 0) ? Strings.T("hud.star.cannot_pay") : "";
                if (reason.text != text) reason.text = text;
            });
        }

        // ---------- world drawer

        private static string TypeBlurb(BodyType t)
        {
            switch (t)
            {
                case BodyType.Rocky: return Strings.T("body.blurb.rocky");
                case BodyType.Desert: return Strings.T("body.blurb.desert");
                case BodyType.Frozen: return Strings.T("body.blurb.frozen");
                case BodyType.Ocean: return Strings.T("body.blurb.ocean");
                case BodyType.Volcanic: return Strings.T("body.blurb.volcanic");
                case BodyType.GasGiant: return Strings.T("body.blurb.gasgiant");
                default: return Strings.T("body.blurb.unknown");
            }
        }

        private void BuildBody(VisualElement sheet, int bodyId)
        {
            var layout = G.GetBodyLayout(bodyId);
            var body = G.FindBody(bodyId);
            if (layout == null || body == null) { _app.SelectedBody = -1; BuildMapHint(); return; }
            var colony = G.FindColonyOnBody(bodyId);
            var mission = G.FindMissionForBody(bodyId);

            var head = Add(sheet, "row");
            Text(head, layout.Name, "h1");
            Text(head, body.Surveyed ? WorldView.TypeName(body.Type) : Strings.T("body.unsurveyed"), "chip");
            // v0.32.0: a gas giant's drawer keeps its words behind the (i) (Hud.Orbital).
            if (body.Surveyed && Game.IsOrbital(body))
            {
                var spacer = Add(head, "grow");
                spacer.pickingMode = PickingMode.Ignore;
                var orbitalInfo = InfoToggle(head, "orbital");
                Text(orbitalInfo, TypeBlurb(body.Type), "sub");
                BuildOrbitalBody(sheet, bodyId, body, colony, orbitalInfo);
                return;
            }

            if (!body.Surveyed)
            {
                if (mission == null)
                {
                    Text(sheet, Strings.T("hud.body.unknown_text"), "sub");
                    var send = Btn(sheet, "act-survey", Strings.F("hud.body.send_scout", G.SurveySeconds(bodyId)), "btn-primary", () => _app.Run(G.StartSurvey(bodyId, Now), Sfx.Launch));
                    EnableWhen(send, () => G.IdleScout() != null);
                    if (G.State.Stats.Surveys == 0) Text(sheet, Strings.T("hud.survey.first_quick"), "sub good");   // v0.29.0: the first survey is quick
                    var busy = Text(sheet, "", "sub warn");
                    Live(busy, () => G.IdleScout() == null ? Strings.T("hud.common.scouts_busy") : "");
                }
                else if (mission.State == MissionState.Traveling)
                {
                    var status = Text(sheet, "", "sub");
                    Live(status, () => Strings.F("hud.body.en_route", Format.Duration(mission.EndMs - Now)));
                    Bar(sheet, "", () => WorldView.Progress(mission.StartMs, mission.EndMs, Now));
                }
                else
                {
                    Text(sheet, Strings.T("hud.body.in_orbit"), "sub");
                    Btn(sheet, "act-claim-survey", Strings.T("hud.common.collect_survey"), "btn-gold", () => _app.Run(G.ClaimMission(mission.Id, Now)));
                }
                return;
            }

            Text(sheet, TypeBlurb(body.Type), "sub");
            if (body.Colonizable)
            {
                var stats = Add(sheet, "inner");
                RatedRow(stats, Strings.T("hud.body.ore_richness"), body.OreRichness);
                RatedRow(stats, Strings.T("hud.body.sunlight"), body.Solar);
                // A terraformed colony world counts the site terraforming opened (v0.21.0).
                int sites = colony != null ? G.ColonySites(colony) : body.Slots;
                StatRow(stats, Strings.T("hud.body.sites"), sites.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }

            if (colony != null)
            {
                Btn(sheet, "act-view-colony", Strings.T("hud.body.view_tier." + WorldView.TierKey(colony.Tier)), "btn-primary", () => _app.FocusBody(bodyId));
            }
            else if (body.Colonizable)
            {
                long credits = G.Config.OutpostCostCredits(G.State.Colonies.Count), alloy = G.Config.OutpostCostAlloy(G.State.Colonies.Count);
                if (G.State.Colonies.Count >= G.MaxColonies())
                    Text(sheet, Strings.F("hud.body.max_colonies", G.MaxColonies()), "sub warn");
                else
                {
                    var b = CostButton(sheet, "act-outpost", Strings.T("hud.body.establish_title"), credits, alloy, 0, 0, "btn-amber", () => _app.Run(G.EstablishOutpost(bodyId, Now), Sfx.Confirm));
                    EnableWhen(b, () => CanPay(credits, alloy, 0));
                    PayReason(sheet, credits, alloy, 0);
                }
            }
        }

        // ---------- colony close-up

        private string FacilityStat(FacilityType type, int level, BodyState body)
        {
            var def = G.Config.Facilities[type];
            long output = G.Config.Output(def, level);
            switch (type)
            {
                case FacilityType.Generator: return Strings.F("hud.stat.power", Format.Compact(output * G.GeneratorPermille(body) / 1000, 1000));
                case FacilityType.Harvester: return Strings.F("hud.stat.credits", Format.PerSecond(G.HarvestRate(def, level), Res.Credits));
                case FacilityType.Extractor: return Strings.F("hud.stat.ore", Format.PerSecond(output * body.OreRichness / 1000, Res.Ore));
                case FacilityType.Refinery: return Strings.F("hud.stat.alloy", Format.PerSecond(output * body.RefineBonus / 1000 * G.Config.RefineRatio, Res.Alloy));
                case FacilityType.Laboratory: return Strings.F("hud.stat.data", Format.PerSecond(output * body.LabBonus / 1000, Res.Data));
                default: return Strings.F("hud.stat.depot", Format.Compact(G.Config.DepotOrePerLevel * level, 1), Format.Compact(G.Config.DepotAlloyPerLevel * level, 1));
            }
        }

        private string PowerNeed(FacilityType type, int level, BodyState body)
        {
            long p = G.Config.Power(G.Config.Facilities[type], level) * body.PowerUpkeep / 1000;
            return p == 0 ? Strings.T("hud.stat.no_power") : Strings.F("hud.stat.uses_power", Format.Compact(p, 1000));
        }

        private void BuildColonyView(VisualElement sheet, int bodyId)
        {
            var colony = G.FindColonyOnBody(bodyId);
            var body = G.FindBody(bodyId);
            if (colony == null || body == null) { _app.BackToSystem(); return; }
            int colonyId = colony.Id;

            var head = Add(sheet, "row");
            var title = Add(head, "row-left grow");
            Text(title, G.BodyName(bodyId), "h1");
            Text(title, WorldView.TierName(colony.Tier), "chip");
            var back = Btn(head, "act-back", Strings.T("hud.colony.system_view"), "btn-ghost btn-small btn-inline", () => _app.BackToSystem());

            if (_app.SelectedSlot >= 0) { BuildSlot(sheet, colony, body, _app.SelectedSlot); return; }

            // v0.32.0: how the colony works is behind the (i) beside System view; the card shows numbers.
            bool orbital = Game.IsOrbital(body);
            var info = InfoToggle(head, "colony");
            var infoButton = head.Q("info-colony");
            if (infoButton != null) infoButton.PlaceBehind(back);
            Text(info, Strings.F(orbital ? "hud.colony.tap_platform" : "hud.colony.tap_site", WorldView.TypeName(body.Type)), "sub");
            Text(info, Strings.T("hud.colony.info"), "sub");
            if (FocusOffered())
                Text(info, Strings.F("hud.colony.focus_info", Strings.F("hud.colony.focus_rule", G.Config.FocusBonusPermille / 10, G.Config.FocusPenaltyPermille / 10)), "sub");

            // Power
            var power = Add(sheet, "inner");
            var powerRow = Add(power, "row");
            Text(powerRow, Strings.T("hud.colony.power"), "h2");
            var powerText = Text(powerRow, "", "sub");
            // Short of power is a real stall: amber. Enough power is plain.
            LiveTone(powerText, () =>
            {
                var p = G.Plan.FindColony(colonyId);
                if (p == null) return "";
                string made = Format.Compact(p.PowerSupply, 1000), needed = Format.Compact(p.PowerDemand, 1000);
                return p.PowerPermille < 1000 ? Strings.F("hud.colony.power_short", made, needed, Format.Percent(p.PowerPermille))
                                              : Strings.F("hud.colony.power_line", made, needed);
            }, () => { var p = G.Plan.FindColony(colonyId); return p != null && p.PowerPermille < 1000; });
            Bar(power, "bar-gold", () => { var p = G.Plan.FindColony(colonyId); return p == null || p.PowerDemand == 0 ? 1f : Mathf.Min(1f, (float)p.PowerSupply / p.PowerDemand); });

            // Production and storage, with the current bottleneck in plain words.
            var prod = Add(sheet, "inner");
            var oreRow = Add(prod, "row");
            Text(oreRow, Strings.T("res.ore"), "h2");
            var oreText = Text(oreRow, "", "sub");
            Live(oreText, () => Strings.F("hud.common.of_cap", Format.Stock(colony.Inv.Ore, Res.Ore), Format.Stock(G.LocCap(colonyId, Res.Ore), Res.Ore)));
            Bar(prod, "bar-amber", () => Ratio(colony.Inv.Ore, G.LocCap(colonyId, Res.Ore)));
            var oreStatus = Text(prod, "", "sub");
            // Full storage is the normal state of a working mine: a neutral line that says what clears it.
            Live(oreStatus, () =>
            {
                var p = G.Plan.FindColony(colonyId);
                if (p == null || p.ExtractRate == 0) return Strings.T(orbital ? "hud.colony.no_ore_orbital" : "hud.colony.no_extractor");
                if (p.ExtractLimit == LimitReason.StorageFull) return StorageFix(colonyId, Res.Ore, p.LastExtract, p.ExtractRate);
                return Strings.F("hud.colony.mining", Format.PerSecond(p.LastExtract, Res.Ore), Format.PerSecond(p.ExtractRate, Res.Ore));
            });

            var alloyRow = Add(prod, "row");
            alloyRow.style.marginTop = 10;
            Text(alloyRow, Strings.T("res.alloy"), "h2");
            var alloyText = Text(alloyRow, "", "sub");
            Live(alloyText, () => Strings.F("hud.common.of_cap", Format.Stock(colony.Inv.Alloy, Res.Alloy), Format.Stock(G.LocCap(colonyId, Res.Alloy), Res.Alloy)));
            Bar(prod, "bar-steel", () => Ratio(colony.Inv.Alloy, G.LocCap(colonyId, Res.Alloy)));
            var alloyStatus = Text(prod, "", "sub");
            // A refinery with no ore is a real stall (amber); full alloy storage is a neutral fix line.
            LiveTone(alloyStatus, () =>
            {
                var p = G.Plan.FindColony(colonyId);
                if (p == null || p.RefineOutRate == 0) return Strings.T("hud.colony.no_refinery");
                if (p.RefineLimit == LimitReason.OutputFull) return StorageFix(colonyId, Res.Alloy, p.LastRefineOut, p.RefineOutRate);
                string key = p.RefineLimit == LimitReason.NoInput ? "hud.colony.smelting_short" : "hud.colony.smelting";
                return Strings.F(key, Format.PerSecond(p.LastRefineOut, Res.Alloy), Format.PerSecond(p.RefineOutRate, Res.Alloy));
            }, () => { var p = G.Plan.FindColony(colonyId); return p != null && p.RefineOutRate > 0 && p.RefineLimit == LimitReason.NoInput; });
            var labStatus = Text(prod, "", "sub");
            Live(labStatus, () => { var p = G.Plan.FindColony(colonyId); return p != null && p.LabRate > 0 ? Strings.F("hud.colony.lab", Format.PerSecond(p.LabRate, Res.Data)) : ""; });
            if (orbital) HarvestLine(prod, colonyId);

            // Focus: held back until it means something, a second colony (Hud.Reveal).
            if (FocusOffered())
            {
                var focus = Add(sheet, "inner");
                Text(focus, Strings.T("hud.colony.focus"), "h2");
                // The rule in words is in the colony's (i); the card says what a pick costs.
                Text(focus, colony.Focus == Focus.None ? Strings.T("hud.colony.focus_free")
                                                       : Strings.F("hud.colony.focus_cost", Format.Compact(G.Config.FocusChangeCost, 1)), "sub");
                var focusRow = Add(focus, "row");
                FocusButton(focusRow, colony, Focus.Mining);
                FocusButton(focusRow, colony, Focus.Industry);
                FocusButton(focusRow, colony, Focus.Science);
            }

            // Grow: held back until the alloy it costs has started to arrive (Hud.Reveal).
            if (colony.Tier < G.Config.MaxTier && TierOffered(colony))
            {
                long credits = G.Config.TierCostCredits[colony.Tier + 1], alloy = G.Config.TierCostAlloy[colony.Tier + 1];
                int nextSlots = Math.Min(G.Config.TierSlots[colony.Tier + 1], G.SiteCount(body));
                string gain = Strings.T(nextSlots > G.UnlockedSlots(colony) ? "hud.colony.grow_site" : "hud.colony.grow_storage");
                var up = Option(sheet, "act-tier", IconId.Colony, Strings.F("hud.colony.grow_title", WorldView.TierName(colony.Tier + 1)), credits, alloy, 0, 0, gain, null, "btn-amber", () =>
                {
                    if (_app.Run(G.UpgradeTier(colonyId, Now), Sfx.TierUp) && !Still) HudMotion.Flare(_resbar, HudSkin.Teal);
                });
                EnableWhen(up, () => CanPay(credits, alloy, 0));
                PayReason(sheet, credits, alloy, 0);
            }

            BuildTerraformCard(sheet, colony, body);   // Hud.Terraform (v0.21.0)
        }

        /// <summary>"focus.mining", "focus.industry", "focus.science".</summary>
        private static string FocusKey(Focus focus) { return "focus." + focus.ToString().ToLowerInvariant(); }

        private static float Ratio(long value, long cap) { return cap <= 0 ? 0f : Mathf.Clamp01((float)((double)value / cap)); }

        /// <summary>A focus button. The element name ("focus-mining") comes from the enum; only the caption is translated.</summary>
        private void FocusButton(VisualElement row, Colony colony, Focus focus)
        {
            bool on = colony.Focus == focus;
            int id = colony.Id;
            var b = Btn(row, "focus-" + focus.ToString().ToLowerInvariant(), Strings.T(FocusKey(focus)), "btn-small btn-flex " + (on ? "btn-on" : "btn-ghost"), () => _app.Run(G.SetFocus(id, focus, Now)));
            b.SetEnabled(!on);
        }

        private void BuildSlot(VisualElement sheet, Colony colony, BodyState body, int slot)
        {
            int colonyId = colony.Id;
            if (_confirmDemolishSlot != slot) _confirmDemolishSlot = -1;
            var back = Btn(sheet, "act-slot-back", Strings.T("hud.slot.back"), "btn-ghost btn-small", () => _app.SelectSlot(-1));
            back.style.alignSelf = Align.FlexStart;

            bool orbital = G.IsOrbitalColony(colony);
            if (slot >= G.UnlockedSlots(colony))
            {
                Text(sheet, Strings.F(orbital ? "hud.slot.platform_locked" : "hud.slot.locked", slot + 1), "h2");
                Text(sheet, Strings.T("hud.slot.locked_text"), "sub");
                return;
            }

            var f = G.FindFacility(colony, slot);
            if (f == null)
            {
                Text(sheet, Strings.F(orbital ? "hud.slot.platform" : "hud.slot.choose", slot + 1), "h2");
                DetailsToggle(sheet);   // each choice's longer description, on demand
                var prices = new List<long>();   // credits, alloy of each priced choice, for the reason line
                var missing = OpeningKindsMissing(colony, orbital);
                bool reserve = missing.Count > 0 && FreeSites(colony) <= missing.Count;
                FacilityType suggested = missing.Count > 0 ? missing[0] : (orbital ? FacilityType.Harvester : FacilityType.Laboratory);
                bool held = false;
                foreach (var type in BuildOptions(orbital))
                {
                    var def = G.Config.Facilities[type];
                    long credits = G.FacilityCostCredits(def, 1), alloy = G.Config.CostAlloy(def, 1);
                    string name = Strings.FacilityName(type);
                    // One line of figures; the description waits behind the Details button.
                    string detail = Strings.F("hud.stat.line", FacilityStat(type, 1, body), PowerNeed(type, 1, body));
                    string blurb = Strings.FacilityBlurb(type);
                    long ms = G.BuildMs(def, 1);
                    var kind = type;
                    if (G.FacilityAllowed(colony, type) != Err.Ok) { UnavailableOption(sheet, type); continue; }
                    if (!G.IsFacilityUnlocked(type))
                    {
                        // Opening guard: only the two starter facilities until the first contracts are done.
                        // The opening guard lifts when the contract before StarterOnlyUntilContract ("Power Up") is claimed.
                        string unlockedBy = Strings.ContractTitle(G.Config.Contracts[Math.Max(0, Math.Min(G.Config.StarterOnlyUntilContract, G.Config.Contracts.Count) - 1)]);
                        var locked = Option(sheet, "build-" + type, FacilityIcon(type), Strings.F("hud.slot.option_locked", name), 0, 0, 0, 0,
                            Strings.F("hud.slot.option_locked_detail", unlockedBy, Strings.FacilityWithArticle(FacilityType.Generator), Strings.FacilityWithArticle(FacilityType.Extractor)), blurb, "btn-ghost", () => { });
                        locked.SetEnabled(false);
                        continue;
                    }
                    if (reserve && !missing.Contains(type))
                    {
                        // The opening's contracts still need this site for a building no colony has yet.
                        var kept = Option(sheet, "build-" + type, FacilityIcon(type), name, credits, alloy, 0, ms, detail, blurb, "btn-ghost", () => { });
                        kept.SetEnabled(false);
                        held = true;
                        continue;
                    }
                    var b = Option(sheet, "build-" + type, FacilityIcon(type), name, credits, alloy, 0, ms, detail, blurb,
                        type == suggested ? "btn-primary" : "", () => _app.Run(G.Build(colonyId, slot, kind, Now), Sfx.Buy));
                    EnableWhen(b, () => CanPay(credits, alloy, 0));
                    prices.Add(credits);
                    prices.Add(alloy);
                }
                if (held)
                {
                    var why = Text(sheet, Strings.F("hud.build.reserved", Strings.FacilityWithArticle(missing[0])), "sub warn");
                    why.AddToClassList("reason");
                }
                BuildMenuReason(sheet, prices);
                return;
            }

            var fdef = G.Config.Facilities[f.Type];
            // v0.32.0: the title row carries the (i) with the facility's description and the "..."
            // overflow that holds Demolish, so Demolish no longer weighs as much as Upgrade.
            if (_moreSlot != slot) _moreSlot = -1;
            var fhead = Add(sheet, "row card-head");
            Text(fhead, f.Level > 0 ? Strings.F("hud.slot.title_level", Strings.FacilityName(f.Type), f.Level) : Strings.FacilityName(f.Type), "h2 grow");
            var finfo = InfoToggle(fhead, "facility");
            Text(finfo, Strings.FacilityBlurb(f.Type), "sub");
            if (_confirmDemolishSlot != slot)
            {
                var more = Btn(fhead, "act-more", Strings.T("hud.card.more"), "btn-small btn-ghost btn-inline card-more", () =>
                {
                    _moreSlot = _moreSlot == slot ? -1 : slot;
                    _app.StructureVersion++;
                });
                more.tooltip = Strings.T("hud.card.more_tip");
                more.EnableInClassList("btn-on", _moreSlot == slot);
            }
            // v0.29.1: the ladder to the next breakpoint, at the top of the card (Hud.Upgrades).
            Ladder ladder;
            if (FacilityLadder(colonyId, slot, out ladder))
            {
                // The title already gives the level, so the ladder shows only the pips and the line.
                var ladderRow = BuildLadder(sheet, ladder, false);
                ladderRow.name = "facility-ladder";
                BuildFacilityLadderCost(ladderRow, colonyId, slot, _buyAmount);
            }
            if (f.UpgradeEndMs > 0)
            {
                long total = G.BuildMs(fdef, f.Level + 1);
                var status = Text(sheet, "", "sub warn");
                Live(status, () => f.Level == 0 ? Strings.F("hud.slot.constructing", Format.Duration(f.UpgradeEndMs - Now))
                                                : Strings.F("hud.common.upgrading", f.Level + 1, Format.Duration(f.UpgradeEndMs - Now)));
                Bar(sheet, "bar-amber", () => 1f - Mathf.Clamp01((float)(f.UpgradeEndMs - Now) / Mathf.Max(1, total)));
            }
            if (f.Level > 0)
            {
                var stats = Add(sheet, "inner");
                StatRow(stats, Strings.T("hud.slot.now"), Strings.F("hud.stat.line", FacilityStat(f.Type, f.Level, body), PowerNeed(f.Type, f.Level, body)));
                if (f.Level < fdef.MaxLevel)
                {
                    // v0.29.0: the gain in percent, and "good" only for a breakpoint or a gain worth having (5% or more).
                    int gain = G.FacilityGainPercent(f.Type, f.Level, f.Level + 1);
                    bool worth = G.IsFacilityBreakpoint(f.Type, f.Level + 1) || gain >= 5;
                    StatRow(stats, gain > 0 ? Strings.F("hud.slot.level_gain", f.Level + 1, gain) : Strings.F("hud.slot.level", f.Level + 1),
                            Strings.F("hud.stat.line", FacilityStat(f.Type, f.Level + 1, body), PowerNeed(f.Type, f.Level + 1, body)), worth ? "good" : null);
                }
            }
            if (f.Level < fdef.MaxLevel) BuildFacilityBuy(sheet, colonyId, slot, f, fdef);   // Hud.Buy: x1 / Next / Max, queued behind a running upgrade
            else if (f.Level >= fdef.MaxLevel) Text(sheet, Strings.T("hud.slot.max_level"), "sub good");

            if (_confirmDemolishSlot == slot)
            {
                Btn(sheet, "act-demolish-confirm", Strings.T("hud.slot.demolish_confirm"), "btn-ghost warn", () =>
                {
                    _confirmDemolishSlot = -1;
                    _moreSlot = -1;
                    _app.Run(G.Demolish(colonyId, slot, Now));
                });
            }
            else if (_moreSlot == slot)
            {
                // Only after the "..." overflow is pressed; the confirm that follows is unchanged.
                Btn(sheet, "act-demolish", Strings.T("hud.slot.demolish"), "btn-ghost btn-small", () => { _confirmDemolishSlot = slot; _moreSlot = -1; _app.StructureVersion++; });
            }
        }

        /// <summary>The site whose facility card has its "..." overflow open (Demolish shown), or -1.</summary>
        private int _moreSlot = -1;

        /// <summary>
        /// The opening keeps the first colony's last sites for the buildings its contracts need:
        /// while contracts up to Heavy Industry are open, the kinds among Generator, Extractor and
        /// Refinery that no colony has yet (built or under construction), in that order. Empty
        /// otherwise, and always for any other colony.
        /// </summary>
        private List<FacilityType> OpeningKindsMissing(Colony colony, bool orbital)
        {
            var missing = new List<FacilityType>();
            if (orbital || G.State.ContractIndex > 4 || G.State.Colonies.Count == 0 || G.State.Colonies[0] != colony) return missing;
            foreach (var kind in new[] { FacilityType.Generator, FacilityType.Extractor, FacilityType.Refinery })
            {
                bool had = false;
                foreach (var c in G.State.Colonies)
                    foreach (var f in c.Facilities)
                        if (f.Type == kind) had = true;
                if (!had) missing.Add(kind);
            }
            return missing;
        }

        /// <summary>Open building sites of a colony with nothing on them.</summary>
        private int FreeSites(Colony colony)
        {
            int unlocked = G.UnlockedSlots(colony), n = 0;
            for (int s = 0; s < unlocked; s++) if (G.FindFacility(colony, s) == null) n++;
            return n;
        }

        // ---------- colonies tab

        private void BuildColonies(VisualElement sheet)
        {
            // v0.29.1: Colonies or Upgrades (Hud.Upgrades), always at the top of the tab.
            BuildColoniesSegments(sheet);
            if (_coloniesSegment == ColoniesSegment.Upgrades)
            {
                BuildUpgradesView(sheet);
                return;
            }
            Text(sheet, Strings.T("hud.colonies.title"), "h1");
            Text(sheet, Strings.F("hud.colonies.slots", G.State.Colonies.Count, G.MaxColonies()), "sub");
            if (G.State.Colonies.Count == 0)
            {
                Text(sheet, Strings.T("hud.colonies.none"), "body");
                return;
            }
            foreach (var colony in G.State.Colonies)
            {
                int colonyId = colony.Id, bodyId = colony.BodyId;
                var body = G.FindBody(bodyId);
                // The whole card is the button ("colony-open-ID"): a type icon, the facts, and a chevron.
                var card = Btn(sheet, "colony-open-" + colonyId, "", "colony-card", () => _app.FocusBody(bodyId));
                var glyph = HudIcons.Make(colony.Tier > 1 ? IconId.Colony : IconId.Outpost, 56f, HudSkin.Teal, IconTealAccent);
                glyph.AddToClassList("colony-icon");
                card.Add(glyph);
                var col = Add(card, "colony-col");
                var head = Add(col, "row-left");
                Text(head, G.BodyName(bodyId), "h2");
                Text(head, WorldView.TierName(colony.Tier), "chip");
                if (colony.Focus != Focus.None) Text(head, Strings.T(FocusKey(colony.Focus)), "chip");
                Text(col, Strings.F("hud.colonies.where", WorldView.TypeName(body.Type), G.SystemName(WorldGenerator.SystemOf(bodyId))), "sub");
                var stock = Text(col, "", "body");
                Live(stock, () => Strings.F("hud.colonies.stock", Format.Stock(colony.Inv.Ore, Res.Ore), Format.Stock(G.LocCap(colonyId, Res.Ore), Res.Ore),
                                            Format.Stock(colony.Inv.Alloy, Res.Alloy), Format.Stock(G.LocCap(colonyId, Res.Alloy), Res.Alloy)));
                var status = Text(col, "", "sub");
                LiveTone(status, () => ColonyStatus(colonyId), () => ColonyStalled(colonyId));
                var chevron = HudIcons.Make(IconId.Chevron, 36f, HudSkin.TextMid, HudSkin.Border);
                chevron.AddToClassList("colony-chevron");
                card.Add(chevron);
            }
        }

        /// <summary>The icon of a facility in the build menu.</summary>
        private static IconId FacilityIcon(FacilityType type)
        {
            switch (type)
            {
                case FacilityType.Generator: return IconId.Power;
                case FacilityType.Extractor: return IconId.Ore;
                case FacilityType.Refinery: return IconId.Alloy;
                case FacilityType.Laboratory: return IconId.Data;
                case FacilityType.Harvester: return IconId.Credits;
                default: return IconId.Station;
            }
        }

        private string ColonyStatus(int colonyId)
        {
            var p = G.Plan.FindColony(colonyId);
            if (p == null) return "";
            var parts = new List<string>();
            if (p.PowerPermille < 1000) parts.Add(Strings.F("hud.status.short_power", Format.Percent(p.PowerPermille)));
            // Full storage is written as what clears it (v0.28.0), with the same choice of fix as the
            // facility lines (StorageFixFor); the line is amber only for a real stall (ColonyStalled).
            if (p.ExtractRate > 0) parts.Add(p.ExtractLimit == LimitReason.StorageFull ? StatusFix(colonyId, Res.Ore, p.ExtractRate) : Strings.F("hud.status.mining", Format.PerSecond(p.LastExtract, Res.Ore)));
            if (p.RefineOutRate > 0) parts.Add(p.RefineLimit == LimitReason.NoInput ? Strings.T("hud.status.refinery_short") : p.RefineLimit == LimitReason.OutputFull ? StatusFix(colonyId, Res.Alloy, p.RefineOutRate) : Strings.F("hud.status.smelting", Format.PerSecond(p.LastRefineOut, Res.Alloy)));
            if (p.LabRate > 0) parts.Add(Strings.F("hud.status.research", Format.PerSecond(p.LabRate, Res.Data)));
            if (p.HarvestRate > 0) parts.Add(Strings.F("hud.status.gas_sales", Format.PerSecond(p.HarvestRate, Res.Credits)));
            return parts.Count == 0 ? Strings.T("hud.status.nothing") : string.Join(Strings.T("hud.status.join"), parts);
        }

        /// <summary>A real stall at a colony: short of power, or a refinery with no ore. Full storage is not one.</summary>
        private bool ColonyStalled(int colonyId)
        {
            var p = G.Plan.FindColony(colonyId);
            return p != null && (p.PowerPermille < 1000 || (p.RefineOutRate > 0 && p.RefineLimit == LimitReason.NoInput));
        }

        /// <summary>
        /// Planned rate (internal per tick) of every route carrying <paramref name="res"/> away from a
        /// colony, and whether there is any. Read from the economy plan; allocates nothing.
        /// </summary>
        private long HaulRateFrom(int colonyId, Res res, out bool any)
        {
            long sum = 0;
            any = false;
            foreach (var r in G.State.Routes)
            {
                if (r.FromLoc != colonyId || r.Resource != res) continue;
                any = true;
                var rp = G.Plan.FindRouteByShip(r.ShipId);
                if (rp != null) sum += rp.Rate;
            }
            return sum;
        }

        /// <summary>What clears a colony's full ore or alloy storage.</summary>
        private enum HaulFix { NoRoute, MoreHaulers, FasterHauler, Pickup, Blocked }

        /// <summary>
        /// The fix for a colony's full ore or alloy storage, shared by the colony line, the facility
        /// line and the hauler line, so they never disagree: no route away yet; a route whose drop-off
        /// is full (a stall another hauler would not clear); haulers that carry less than the colony
        /// makes, with another hauler while a hauler bay is free and a faster hauler once every bay is
        /// taken; or storage that only fills between pickups. <paramref name="haul"/> is the planned
        /// rate of the routes away, per tick.
        /// </summary>
        private HaulFix StorageFixFor(int colonyId, Res res, long rate, out long haul)
        {
            bool any;
            haul = HaulRateFrom(colonyId, res, out any);
            if (!any) return HaulFix.NoRoute;
            foreach (var r in G.State.Routes)
            {
                if (r.FromLoc != colonyId || r.Resource != res) continue;
                var rp = G.Plan.FindRouteByShip(r.ShipId);
                if (rp != null && rp.Limit == LimitReason.DestinationFull) return HaulFix.Blocked;
            }
            if (haul >= rate) return HaulFix.Pickup;
            if (G.CountHaulers() < G.MaxHaulers()) return HaulFix.MoreHaulers;
            foreach (var r in G.State.Routes)
            {
                if (r.FromLoc != colonyId || r.Resource != res) continue;
                var ship = G.FindShip(r.ShipId);
                if (ship != null && ship.Level < G.Config.HaulerMaxLevel) return HaulFix.FasterHauler;
            }
            return HaulFix.Pickup;
        }

        /// <summary>The colony line's short form of the fix ("Ore waiting: buy another hauler").</summary>
        private string StatusFix(int colonyId, Res res, long rate)
        {
            long haul;
            bool ore = res == Res.Ore;
            switch (StorageFixFor(colonyId, res, rate, out haul))
            {
                case HaulFix.NoRoute: return Strings.T(ore ? "hud.fix.status_ore_no_route" : "hud.fix.status_alloy_no_route");
                case HaulFix.Blocked: return Strings.T(ore ? "hud.fix.status_ore_blocked" : "hud.fix.status_alloy_blocked");
                case HaulFix.MoreHaulers: return Strings.T(ore ? "hud.fix.status_ore_full" : "hud.fix.status_alloy_full");
                case HaulFix.FasterHauler: return Strings.T(ore ? "hud.fix.status_ore_faster" : "hud.fix.status_alloy_faster");
                default: return Strings.T(ore ? "hud.fix.status_ore_pickup" : "hud.fix.status_alloy_pickup");
            }
        }

        /// <summary>
        /// A colony's full ore or alloy storage, written as its fix (StorageFixFor), for example
        /// "Ore 0.8 of 1.3/s moved: buy a hauler".
        /// </summary>
        private string StorageFix(int colonyId, Res res, long last, long rate)
        {
            long haul;
            bool ore = res == Res.Ore;
            switch (StorageFixFor(colonyId, res, rate, out haul))
            {
                case HaulFix.NoRoute:
                    return Strings.F(ore ? "hud.fix.mining_no_route" : "hud.fix.smelting_no_route", Format.PerSecond(last, res), Format.PerSecond(rate, res));
                case HaulFix.Blocked:
                    return Strings.F(ore ? "hud.fix.mining_blocked" : "hud.fix.smelting_blocked", Format.PerSecond(last, res), Format.PerSecond(rate, res));
                case HaulFix.MoreHaulers:
                    return Strings.F(ore ? "hud.fix.mining_haulers" : "hud.fix.smelting_haulers", Format.PerSecondNumber(haul, res), Format.PerSecondNumber(rate, res));
                case HaulFix.FasterHauler:
                    return Strings.F(ore ? "hud.fix.mining_faster" : "hud.fix.smelting_faster", Format.PerSecondNumber(haul, res), Format.PerSecondNumber(rate, res));
                default:
                    return Strings.F(ore ? "hud.fix.mining_full" : "hud.fix.smelting_full", Format.PerSecond(last, res), Format.PerSecond(rate, res));
            }
        }

        /// <summary>
        /// A hauler's status line. Full loads are good news, so they are neutral: behind a colony
        /// that makes more than its haulers carry, the line names the fix (another hauler, or a faster
        /// one once every hauler bay is taken; StorageFixFor). A route
        /// with nothing to carry or nowhere to put it is a real stall and stays amber (RouteStalled).
        /// </summary>
        private string RouteStatus(int shipId, Route route, Res res)
        {
            var rp = G.Plan.FindRouteByShip(shipId);
            if (rp == null) return "";
            if (rp.Limit == LimitReason.HaulerCapacity)
            {
                var src = route != null && route.FromLoc != 0 ? G.Plan.FindColony(route.FromLoc) : null;
                bool full = src != null && (res == Res.Ore ? src.ExtractLimit == LimitReason.StorageFull : src.RefineLimit == LimitReason.OutputFull);
                long made = src == null ? 0 : res == Res.Ore ? src.ExtractRate : src.RefineOutRate;
                if (full && route != null)
                {
                    long haul;
                    var fix = StorageFixFor(route.FromLoc, res, made, out haul);
                    bool ore = res == Res.Ore;
                    if (fix == HaulFix.MoreHaulers)
                        return Strings.F(ore ? "hud.fix.route_behind" : "hud.fix.route_behind_alloy", Format.PerSecondNumber(haul, res), Format.PerSecondNumber(made, res));
                    if (fix == HaulFix.FasterHauler)
                        return Strings.F(ore ? "hud.fix.route_behind_faster" : "hud.fix.route_behind_alloy_faster", Format.PerSecondNumber(haul, res), Format.PerSecondNumber(made, res));
                }
                return Strings.F("hud.fix.route_full", Format.PerSecond(rp.LastMoved, res));
            }
            return Strings.F("hud.fleet.moving", Format.PerSecond(rp.LastMoved, res), Format.PerSecond(rp.Rate, res), Format.LimitText(rp.Limit));
        }

        private bool RouteStalled(int shipId)
        {
            var rp = G.Plan.FindRouteByShip(shipId);
            return rp != null && (rp.Limit == LimitReason.SourceEmpty || rp.Limit == LimitReason.DestinationFull);
        }

        /// <summary>A label kept current every frame, amber ("warn") only while <paramref name="warn"/> holds.</summary>
        private void LiveTone(Label label, Func<string> text, Func<bool> warn)
        {
            bool shown = false, first = true;
            _live.Add(() =>
            {
                string t = text();
                if (label.text != t) label.text = t;
                bool w = warn();
                if (!first && w == shown) return;
                first = false;
                shown = w;
                label.EnableInClassList("warn", w);
            });
        }

        // ---------- fleet tab

        private List<int> Locations()
        {
            var list = new List<int> { 0 };
            foreach (var c in G.State.Colonies) list.Add(c.Id);
            return list;
        }

        private int NextLocation(int current, int skip)
        {
            var list = Locations();
            int i = list.IndexOf(current);
            for (int step = 1; step <= list.Count; step++)
            {
                int candidate = list[(i + step + list.Count) % list.Count];
                if (candidate != skip) return candidate;
            }
            return current;
        }

        private void BuildFleet(VisualElement sheet)
        {
            var fleetHead = Add(sheet, "row card-head");
            Text(fleetHead, Strings.T("hud.fleet.title"), "h1 grow");
            // v0.32.0: how scouts, haulers and routes work is behind the tab's (i).
            var fleetInfo = InfoToggle(fleetHead, "fleet");
            Text(fleetInfo, Strings.T("hud.fleet.info"), "sub");
            if (G.HasJumpDrive()) Text(fleetInfo, Strings.T("hud.fleet.info_vessels"), "sub");
            // v0.29.0: while the starting hauler waits for its first launch, its card shows only the
            // launch, and the buy amounts wait too (nothing else on the tab buys levels yet).
            var launchable = G.LaunchableHauler();
            if (launchable == null) BuildBuyAmount(sheet);   // Hud.Buy
            int haulerNumber = 0, scoutNumber = 0, vesselNumber = 0;
            foreach (var ship in G.State.Ships)
            {
                int shipId = ship.Id;
                var card = Add(sheet, "inner");
                if (ship.Role == ShipRole.Research)
                {
                    BuildVesselCard(card, ship, ++vesselNumber);   // Hud.Anomaly
                    continue;
                }
                if (ship.Role == ShipRole.Scout)
                {
                    scoutNumber++;
                    Text(card, Strings.F("hud.fleet.scout", scoutNumber), "h2");
                    var mission = G.FindMissionByShip(shipId);
                    bool jump = mission != null && mission.Kind == MissionKind.Jump;
                    string target = mission == null ? "" : jump ? G.SystemName(mission.TargetSystem) : G.BodyName(mission.TargetBodyId);
                    if (mission == null) Text(card, Strings.T("hud.fleet.scout_idle"), "sub");
                    else if (mission.State == MissionState.Traveling)
                    {
                        var status = Text(card, "", "sub");
                        Live(status, () => Strings.F(jump ? "hud.fleet.jumping" : "hud.fleet.surveying", target, Format.Duration(mission.EndMs - Now)));
                        Bar(card, "", () => WorldView.Progress(mission.StartMs, mission.EndMs, Now));
                    }
                    else
                    {
                        Text(card, Strings.F(jump ? "hud.fleet.arrived" : "hud.fleet.in_orbit", target), "sub");
                        int missionId = mission.Id;
                        Btn(card, "fleet-claim-" + scoutNumber, jump ? Strings.F("hud.common.open_named", target) : Strings.T("hud.common.collect_survey"), "btn-gold", () => _app.Run(G.ClaimMission(missionId, Now)));
                    }
                    continue;
                }

                haulerNumber++;
                var head = Add(card, "row");
                Text(head, Strings.F("hud.fleet.hauler", haulerNumber), "h2");
                Text(head, Strings.F("hud.fleet.hauler_level", ship.Level, Format.Compact(G.Config.HaulerCapacity(ship.Level) * (1000 + G.Bonus(EffectKind.HaulPermille)) / 1000, 1)), "sub");
                var route = G.FindRouteByShip(shipId);
                if (launchable != null && launchable.Id == shipId)
                {
                    BuildLaunchControl(card, ship, haulerNumber);   // Hud.Buy: the launch alone, no route editor, upgrade or warning
                    continue;
                }
                // v0.29.1: the ladder to the hauler's next breakpoint, at the top of the card (Hud.Upgrades).
                Ladder ladder;
                if (HaulerLadder(shipId, out ladder))
                {
                    var ladderRow = BuildLadder(card, ladder, false);
                    ladderRow.name = "hauler-ladder-" + haulerNumber;
                    BuildHaulerLadderCost(ladderRow, shipId, _buyAmount);
                }
                if (route == null) Text(card, Strings.T("hud.fleet.no_route"), "sub warn");
                else
                {
                    Res res = route.Resource;
                    var routeNow = route;
                    Text(card, Strings.F("hud.fleet.route", G.LocName(route.FromLoc), G.LocName(route.ToLoc), Strings.T(res == Res.Ore ? "cargo.ore" : "cargo.alloy"), G.TravelSeconds(route.FromLoc, route.ToLoc)), "body");
                    var status = Text(card, "", "sub");
                    LiveTone(status, () => RouteStatus(shipId, routeNow, res), () => RouteStalled(shipId));
                    BuildRouteBonus(card, shipId);   // Hud.Buy: the pick-up's breakpoint cargo, at any hauler level
                }

                if (_routeShip == shipId) BuildRouteEditor(card, ship);
                else
                {
                    var buttons = Add(card, "row");
                    Btn(buttons, "route-edit-" + haulerNumber, Strings.T(route == null ? "hud.fleet.set_route" : "hud.fleet.change_route"), "btn-primary btn-small btn-flex", () =>
                    {
                        _routeShip = shipId;
                        var existing = G.FindRouteByShip(shipId);
                        var locations = Locations();
                        _routeFrom = existing != null ? existing.FromLoc : (locations.Count > 1 ? locations[1] : 0);
                        _routeTo = existing != null ? existing.ToLoc : 0;
                        _routeRes = existing != null ? existing.Resource : Res.Ore;
                        _app.StructureVersion++;
                    });
                    if (ship.Level < G.Config.HaulerMaxLevel)
                    {
                        BuildHaulerBuy(buttons, card, ship, haulerNumber);   // Hud.Buy
                    }
                }
            }

            int scouts = G.CountScouts();
            if (scouts < G.MaxScouts())
            {
                long credits = G.ScoutBuyCredits(), alloy = G.ScoutBuyAlloy();
                var buyScout = CostButton(sheet, "scout-buy", Strings.T("hud.fleet.buy_scout_title"), credits, alloy, 0, 0, "btn-amber", () => _app.Run(G.BuyScout(Now), Sfx.Buy));
                EnableWhen(buyScout, () => HasColony() && CanPay(credits, alloy, 0));
                PayReason(sheet, credits, alloy, 0);
            }

            int owned = G.CountHaulers();
            if (owned < G.MaxHaulers())
            {
                long credits = G.Config.HaulerBuyCredits(owned), alloy = G.Config.HaulerBuyAlloy(owned);
                var buy = CostButton(sheet, "hauler-buy", Strings.T("hud.fleet.buy_hauler_title"), credits, alloy, 0, 0, "btn-amber", () => _app.Run(G.BuyHauler(Now), Sfx.Buy));
                EnableWhen(buy, () => HasColony() && CanPay(credits, alloy, 0));
                PayReason(sheet, credits, alloy, 0);
            }
            // Before the first outpost a ship has nothing to do, and the credits are needed to found it.
            ReasonLine(sheet, () => HasColony() ? "" : Strings.T("hud.fleet.too_early"));

            BuildVesselBuy(sheet);     // Hud.Anomaly
            BuildDiscoveries(sheet);
        }

        private bool HasColony() { return G.State.Colonies.Count > 0; }

        private void BuildRouteEditor(VisualElement card, Ship ship)
        {
            int shipId = ship.Id;
            var locations = Locations();
            if (locations.Count < 2)
            {
                Text(card, Strings.T("hud.route.needs_colony"), "sub warn");
                Btn(card, "route-cancel", Strings.T("hud.common.close"), "btn-ghost btn-small", () => { _routeShip = -1; _app.StructureVersion++; });
                return;
            }
            if (!G.LocExists(_routeFrom)) _routeFrom = locations[1];
            if (!G.LocExists(_routeTo) || _routeTo == _routeFrom) _routeTo = NextLocation(_routeFrom, _routeFrom);

            var editor = Add(card, "inner");
            var editorHead = Add(editor, "row card-head");
            Text(editorHead, Strings.T("hud.route.tap_line"), "sub grow");
            var routeInfo = InfoToggle(editorHead, "route");
            Text(routeInfo, Strings.T("hud.route.info"), "sub");
            Btn(editor, "route-from", Strings.F("hud.route.from", G.LocName(_routeFrom)), "btn-ghost btn-small", () => { _routeFrom = NextLocation(_routeFrom, _routeTo); _app.StructureVersion++; });
            Btn(editor, "route-to", Strings.F("hud.route.to", G.LocName(_routeTo)), "btn-ghost btn-small", () => { _routeTo = NextLocation(_routeTo, _routeFrom); _app.StructureVersion++; });
            Btn(editor, "route-res", Strings.F("hud.route.cargo", Strings.T(_routeRes == Res.Ore ? "res.ore" : "res.alloy")), "btn-ghost btn-small", () => { _routeRes = _routeRes == Res.Ore ? Res.Alloy : Res.Ore; _app.StructureVersion++; });
            Text(editor, Strings.F("hud.route.carries", Format.PerSecond(G.RouteRate(ship.Level, _routeRes, _routeFrom, _routeTo), _routeRes), G.TravelSeconds(_routeFrom, _routeTo)), "sub good");

            var buttons = Add(editor, "row");
            Btn(buttons, "route-assign", Strings.T("hud.route.assign"), "btn-primary btn-small btn-flex", () =>
            {
                if (_app.Run(G.AssignRoute(shipId, _routeFrom, _routeTo, _routeRes, Now))) _routeShip = -1;
            });
            if (G.FindRouteByShip(shipId) != null)
                Btn(buttons, "route-clear", Strings.T("hud.route.stop"), "btn-ghost btn-small btn-flex", () => { if (_app.Run(G.ClearRoute(shipId, Now))) _routeShip = -1; });
            Btn(buttons, "route-cancel", Strings.T("hud.common.cancel"), "btn-ghost btn-small btn-flex", () => { _routeShip = -1; _app.StructureVersion++; });
        }

        // ---------- research tab

        private static readonly ResearchBranch[] Branches = { ResearchBranch.Propulsion, ResearchBranch.Industry, ResearchBranch.Development };

        /// <summary>"branch.propulsion", "branch.industry", "branch.development".</summary>
        private static string BranchKey(ResearchBranch branch) { return "branch." + branch.ToString().ToLowerInvariant(); }

        private void BuildResearch(VisualElement sheet)
        {
            var researchHead = Add(sheet, "row card-head");
            Text(researchHead, Strings.T("hud.research.title"), "h1 grow");
            var researchInfo = InfoToggle(researchHead, "research");
            Text(researchInfo, Strings.T("hud.research.info"), "sub");
            var balance = Text(sheet, "", "sub");
            Live(balance, () => Strings.F("hud.research.balance", Format.Amount(G.State.ResearchData, Res.Data)));
            ReasonLine(sheet, () => G.ActiveResearch() != null ? Strings.T("hud.reason.research_busy") : "");

            foreach (var branch in Branches)
            {
                var projects = G.Config.ResearchInBranch(branch);
                if (projects.Count == 0) continue;
                int done = 0;
                foreach (var def in projects) if (G.IsResearched(def.Id)) done++;
                Text(sheet, Strings.F("hud.research.branch", Strings.T(BranchKey(branch) + ".name").ToUpperInvariant(), done, projects.Count), "eyebrow");
                Text(sheet, Strings.T(BranchKey(branch) + ".blurb"), "sub");

                foreach (var def in projects) BuildResearchCard(sheet, def);
            }
        }

        private void BuildResearchCard(VisualElement sheet, ResearchDef def)
        {
            var state = G.FindResearch(def.Id);
            int id = def.Id;
            var card = Add(sheet, "inner");
            var head = Add(card, "row");
            Text(head, Strings.ResearchName(id), "h2 grow");
            if (state.Status == ResearchStatus.Done)
            {
                var done = Add(head, "row-left");
                var check = HudIcons.Make(IconId.Check, 30f, HudSkin.Teal, IconCutDark);
                check.AddToClassList("row-icon");
                done.Add(check);
                Text(done, Strings.T("hud.research.done"), "sub good");
            }
            else
            {
                // Price and time as chips; the price chips turn red while it cannot be paid.
                var chips = state.Status == ResearchStatus.NotStarted ? CostChips(card, 0, def.CostAlloy, def.CostData) : PlainChips(card, 0, def.CostAlloy, def.CostData);
                TimeChip(chips, def.Seconds * 1000L);
            }
            Text(card, Strings.ResearchBlurb(id), "sub");

            if (state.Status == ResearchStatus.InProgress)
            {
                var status = Text(card, "", "sub warn");
                Live(status, () => Strings.F("hud.research.in_progress", Format.Duration(state.EndMs - Now)));
                Bar(card, "", () => 1f - Mathf.Clamp01((float)(state.EndMs - Now) / (def.Seconds * 1000f)));
            }
            else if (state.Status == ResearchStatus.NotStarted)
            {
                if (!G.ResearchAvailable(def))
                {
                    var names = new List<string>();
                    foreach (int p in def.Prereqs) if (!G.IsResearched(p)) names.Add(Strings.ResearchName(p));
                    // One line: the first project it waits for, and how many more (each has its own card above).
                    Text(card, names.Count == 1 ? Strings.F("hud.research.needs", names[0]) : Strings.F("hud.research.needs_more", names[0], names.Count - 1), "sub warn");
                }
                else
                {
                    var b = Btn(card, "research-" + id, Strings.T("hud.research.start"), "btn-primary btn-small", () => _app.Run(G.StartResearch(id, Now), Sfx.Research));
                    EnableWhen(b, () => G.ActiveResearch() == null && CanPay(0, def.CostAlloy, def.CostData));
                    // While a project runs, one line at the top of the tab says why every Start is greyed out.
                    ReasonLine(card, () => G.ActiveResearch() != null ? "" : NeedText(0, def.CostAlloy, def.CostData));
                }
            }
        }

        // ---------- command tab

        /// <summary>
        /// The Command tab (v0.32.0): the title, the Station | Goals control (Hud.Settings), then the
        /// cards of the view shown. Settings, the Handbook and About live behind the gear now.
        /// Station: the station card, the stock (sell and keep), the megaprojects (with v0.31's
        /// Expansions inside that card), the build queue, the away rules and the star systems.
        /// Goals: Collect all, the weekly event, the commissions and the empire with its milestones.
        /// </summary>
        private void BuildCommand(VisualElement sheet)
        {
            Text(sheet, Strings.T("hud.command.title"), "h1");
            BuildCommandSegments(sheet);   // Hud.Settings
            if (_commandView == CommandView.Goals) BuildGoalsView(sheet);
            else BuildStationView(sheet);
        }

        private void BuildStationView(VisualElement sheet)
        {
            BuildStationCard(sheet);
            BuildStockCard(sheet);
            BuildMegaCard(sheet);    // Hud.Mega: v0.31's Expansions ride inside this card
            BuildQueueCard(sheet);   // Hud.Queue: the stages waiting behind those under way
            BuildAwayCard(sheet);
            BuildSystemsCard(sheet);
        }

        private void BuildGoalsView(VisualElement sheet)
        {
            CollectAllButton(sheet);   // Hud.Collect: every milestone and event tier waiting, in one press
            BuildEventCard(sheet);     // Hud.Event: this week's event first
            // v0.31.0 (after the rebase): the commission board's card call goes here.
            BuildEmpireCard(sheet);    // Hud.Empire: the empire and its milestones
            // v0.34.0: the Atlas row goes here.
            // In the opening the event and the empire are held back (Hud.Mega OpeningQuiet): say what comes here.
            if (OpeningQuiet() && G.State.MilestonesUnlocked.Count == 0)
            {
                var empty = Text(sheet, Strings.T("hud.command.goals_empty"), "sub");
                empty.name = "cmd-goals-empty";
            }
        }

        /// <summary>
        /// The station's ore and alloy ("cmd-stock-card"): each stock with its bar, Sell all and the
        /// amount kept; what the station does with deliveries is behind the card's (i).
        /// </summary>
        private void BuildStockCard(VisualElement sheet)
        {
            var stock = Add(sheet, "inner");
            stock.name = "cmd-stock-card";
            var head = Add(stock, "row card-head");
            Text(head, Strings.T("hud.command.stock_title"), "h2 grow");
            var info = InfoToggle(head, "command-stock");
            Text(info, Strings.T("hud.command.intro"), "sub");
            Text(info, Strings.T("hud.command.reserve_note"), "sub");

            StockLine(stock, Strings.T("res.ore"), Res.Ore, "bar-amber");
            var sellOre = Btn(stock, "sell-ore", "", "btn-small btn-amber", () => _app.Run(G.Sell(Res.Ore, -1, Now)));
            _live.Add(() => { sellOre.text = Strings.F("hud.command.sell_ore", Format.Compact(G.State.Station.Ore * G.MarketPrice(Res.Ore), Units.Credits)); SetEnabledLive(sellOre, G.State.Station.Ore > 0); });
            ReserveButton(stock, "auto-ore-reserve", Res.Ore);

            var gap = Add(stock, "card-gap");
            gap.pickingMode = PickingMode.Ignore;
            StockLine(stock, Strings.T("res.alloy"), Res.Alloy, "bar-steel");
            var sellAlloy = Btn(stock, "sell-alloy", "", "btn-small btn-amber", () => _app.Run(G.Sell(Res.Alloy, -1, Now)));
            _live.Add(() => { sellAlloy.text = Strings.F("hud.command.sell_alloy", Format.Compact(G.State.Station.Alloy * G.MarketPrice(Res.Alloy), Units.Credits)); SetEnabledLive(sellAlloy, G.State.Station.Alloy > 0); });
            ReserveButton(stock, "auto-alloy-reserve", Res.Alloy);
        }

        /// <summary>
        /// While you are away ("cmd-away-card"): how long work goes on and the market prices as rows;
        /// the rules in words (the away limit, the credit top-up) behind the card's (i).
        /// </summary>
        private void BuildAwayCard(VisualElement sheet)
        {
            int hours = (int)(G.AccrualCapTicks() / 3600);
            var away = Add(sheet, "inner");
            away.name = "cmd-away-card";
            var head = Add(away, "row card-head");
            Text(head, Strings.T("hud.command.away"), "h2 grow");
            var info = InfoToggle(head, "command-away");
            Text(info, Strings.F("hud.command.away_text", hours), "sub");
            Text(info, Strings.F("hud.command.relief", Format.Compact(G.Config.ReliefFloorCredits, 1)), "sub");
            StatRow(away, Strings.T("hud.command.away_limit"), Strings.F("hud.command.away_hours", hours));
            StatRow(away, Strings.T("hud.command.relief_row"), Strings.F("hud.command.relief_value", Format.Compact(G.Config.ReliefFloorCredits, 1)));
            StatRow(away, Strings.T("hud.command.market"), Strings.F("hud.command.market_value", Format.Compact(G.MarketPrice(Res.Ore) * Units.Ore, Units.Credits), Format.Compact(G.MarketPrice(Res.Alloy) * Units.Alloy, Units.Credits)));
        }

        /// <summary>The star systems ("cmd-systems-card"): the galaxy map and a button for each open system.</summary>
        private void BuildSystemsCard(VisualElement sheet)
        {
            var systems = Add(sheet, "inner");
            systems.name = "cmd-systems-card";
            Text(systems, Strings.T("hud.command.systems"), "h2");
            Btn(systems, "cmd-galaxy", Strings.T("hud.map.galaxy"), "btn-small btn-primary", () => _app.OpenGalaxy());
            foreach (var s in G.State.Systems)
            {
                int index = s.Index;
                Btn(systems, "cmd-system-" + index, Strings.F("hud.command.view_system", G.SystemName(index)), "btn-small " + (index == _app.ViewSystem ? "btn-on" : "btn-ghost"), () => { _app.SwitchSystem(index); _app.SetTab(Tab.Map); });
            }
        }

        /// <summary>
        /// Station upgrade card at the top of the Command tab: the level, what it gives now, what the
        /// next level adds (from the rules accessors), its price and time, and progress while upgrading.
        /// </summary>
        private void BuildStationCard(VisualElement sheet)
        {
            int level = G.StationLevel(), max = G.Config.StationMaxLevel;
            var card = Add(sheet, "inner");
            card.name = "station-card";
            var head = Add(card, "row");
            var title = Add(head, "row-left grow");
            Text(title, Strings.T("hud.station.title"), "h2");
            Text(title, Strings.F("hud.station.level", level, max), "chip");
            Text(card, Strings.F("hud.station.now", StationSummary(level)), "sub");

            if (level >= max)
            {
                Text(card, Strings.T("hud.station.full"), "sub good");
                return;
            }

            int target = level + 1;
            if (G.StationUpgrading())
            {
                long total = G.StationUpgradeMs(target);
                var status = Text(card, "", "sub warn");
                Live(status, () => Strings.F("hud.common.upgrading", target, Format.Duration(G.State.StationUpgradeEndMs - Now)));
                Bar(card, "bar-amber", () => 1f - Mathf.Clamp01((float)(G.State.StationUpgradeEndMs - Now) / Mathf.Max(1, total)));
            }

            Text(card, Strings.F(G.StationUpgrading() ? "hud.station.will_give" : "hud.station.gives", target), "body");
            foreach (string line in StationGains(level, target)) Text(card, line, "sub good");

            long credits = G.Config.StationUpgradeCredits(target), alloy = G.Config.StationUpgradeAlloy(target);
            var up = G.StationUpgrading()
                ? Btn(card, "act-station-upgrade", Strings.T("hud.station.under_way"), "btn-amber", () => _app.Run(G.UpgradeStation(Now)))
                : CostButton(card, "act-station-upgrade", Strings.F("hud.station.upgrade_title", target), credits, alloy, 0, G.StationUpgradeMs(target), "btn-amber",
                    () => _app.Run(G.UpgradeStation(Now), Sfx.Confirm));
            EnableWhen(up, () => !G.StationUpgrading() && CanPay(credits, alloy, 0));
            ReasonLine(card, () => G.StationUpgrading() ? "" : NeedText(credits, alloy, 0));
        }

        /// <summary>One line on what the station does at a level.</summary>
        private string StationSummary(int level)
        {
            return Strings.F(level > 1 ? "hud.station.summary_upgraded" : "hud.station.summary",
                Format.Amount(G.StationCap(Res.Ore, level), Res.Ore), Format.Amount(G.StationCap(Res.Alloy, level), Res.Alloy), G.MaxHaulers(),
                Format.Percent(G.StationRouteCutPermille(level)), Format.Percent(G.MarketBonusPermille(level)));
        }

        /// <summary>What going from one station level to the next adds, in plain words with numbers.</summary>
        private List<string> StationGains(int level, int target)
        {
            var lines = new List<string>();
            lines.Add(Strings.F("hud.station.gain_storage", Format.Amount(G.StationCap(Res.Ore, target), Res.Ore), Format.Amount(G.StationCap(Res.Ore, level), Res.Ore),
                                Format.Amount(G.StationCap(Res.Alloy, target), Res.Alloy), Format.Amount(G.StationCap(Res.Alloy, level), Res.Alloy)));
            lines.Add(Strings.F("hud.station.gain_docking", Format.Percent(G.StationRouteCutPermille(target)), Format.Percent(G.StationRouteCutPermille(level))));
            // Alloy is priced in whole internal units, so its price only moves every few levels.
            long alloyNow = G.MarketPriceAt(Res.Alloy, level) * Units.Alloy, alloyNext = G.MarketPriceAt(Res.Alloy, target) * Units.Alloy;
            lines.Add(Strings.F(alloyNext != alloyNow ? "hud.station.gain_market_alloy" : "hud.station.gain_market",
                                Format.Percent(G.MarketBonusPermille(target)), Format.Percent(G.MarketBonusPermille(level)),
                                Format.Compact(alloyNext, Units.Credits), Format.Compact(alloyNow, Units.Credits)));
            int bays = G.StationHaulerSlots(target) - G.StationHaulerSlots(level);
            if (bays > 0) lines.Add(Strings.F("hud.station.gain_bay", G.MaxHaulers() + bays, G.MaxHaulers()));
            else
            {
                int nextBay = level + 1;
                while (nextBay <= G.Config.StationMaxLevel && G.StationHaulerSlots(nextBay) == G.StationHaulerSlots(level)) nextBay++;
                if (nextBay <= G.Config.StationMaxLevel) lines.Add(Strings.F("hud.station.next_bay", nextBay));
            }
            return lines;
        }

        /// <summary>
        /// Device settings card (sound, motion, graphics, smooth frame rate, guidance, text size, contrast,
        /// markers), the first card of the Settings overlay (Hud.Settings, v0.32.0). Pressing a setting
        /// updates the card in place instead of rebuilding the overlay, so the scroll position stays where it is.
        /// </summary>
        private void BuildSettings(VisualElement sheet)
        {
            var card = Add(sheet, "inner");
            card.name = "settings-card";
            Text(card, Strings.T("hud.settings.title"), "h2");
            Text(card, Strings.T("hud.settings.text"), "sub");

            Action refresh = null;
            // The press that turns sound on was silent (Tap plays before the handler), so tap again after it.
            var sound = Btn(card, "set-sound", "", "btn-small", () => { Settings.Sound = !Settings.Sound; AudioDirector.Fx(Sfx.Tap); refresh(); });
            Label fxText, ambText;
            Button fxDown, fxUp, ambDown, ambUp;
            VolumeRow(card, "set-fx", out fxText, out fxDown, out fxUp,
                () => { Settings.EffectsVolume -= Settings.VolumeStep; refresh(); },
                () => { Settings.EffectsVolume += Settings.VolumeStep; refresh(); });
            VolumeRow(card, "set-amb", out ambText, out ambDown, out ambUp,
                () => { Settings.AmbienceVolume -= Settings.VolumeStep; refresh(); },
                () => { Settings.AmbienceVolume += Settings.VolumeStep; refresh(); });
            // v0.30.0: music (the generative bed and the Overdrive phrase), always shown.
            Label musicText;
            Button musicDown, musicUp;
            VolumeRow(card, "set-music", out musicText, out musicDown, out musicUp,
                () => { Settings.MusicVolume -= Settings.VolumeStep; refresh(); },
                () => { Settings.MusicVolume += Settings.VolumeStep; refresh(); });
            // Overdrive auto-fire, once Overdrive exists for this player (never in a scripted run's pinned shots).
            Button autoFire = null;
            if (VerbsShown && G.OverdriveUnlocked)
            {
                autoFire = Btn(card, "set-autofire", "", "btn-small", () => { Settings.OverdriveAutoFire = !Settings.OverdriveAutoFire; refresh(); });
                Text(card, Strings.T("hud.settings.autofire_note"), "sub");
            }
            // Haptics only where the game can vibrate (Android), so no screenshot of the card changes.
            // Calm mode turns haptics off, so the row then reads Off and cannot be pressed (Calm mode is
            // switched on the Accessibility card, so the row looks again four times a second).
            Button haptics = null;
            Action hapticsRefresh = null;
            if (Application.platform == RuntimePlatform.Android)
            {
                haptics = Btn(card, "set-haptics", "", "btn-small", () => { Settings.Haptics = !Settings.Haptics; refresh(); });
                // The note names catches only while the player can have them (v0.30.0 ships Transients off).
                bool catches = VerbsShown && G != null && G.Config.TransientsEnabled;
                Text(card, Strings.T(catches ? "hud.settings.haptics_note" : "hud.settings.haptics_note_plain"), "sub");
                var hapticsButton = haptics;
                int shown = -1;
                hapticsRefresh = () =>
                {
                    bool calm = Settings.CalmMode, on = Settings.Haptics && !calm;
                    int state = (calm ? 2 : 0) + (on ? 1 : 0);
                    if (state == shown) return;
                    shown = state;
                    SetToggle(hapticsButton, Strings.F("hud.settings.haptics", OnOff(on)), on);
                    hapticsButton.SetEnabled(!calm);
                };
                hapticsButton.schedule.Execute(() => hapticsRefresh()).Every(250);
            }
            var motion = Btn(card, "set-motion", "", "btn-small", () => { Settings.ReducedMotion = !Settings.ReducedMotion; refresh(); });
            var quality = Btn(card, "set-quality", "", "btn-small", () =>
            {
                Settings.Quality = Settings.Quality == GraphicsQuality.High ? GraphicsQuality.Low : GraphicsQuality.High;
                refresh();
            });
            var qualityNote = Text(card, "", "sub");
            // v0.32.0: Smooth (60 fps) while touching and for 2 s after (GameApp.TargetFrameRate). With
            // no choice stored it follows Graphics quality, so the quality press refreshes it too.
            var smooth = Btn(card, "set-smooth", "", "btn-small", () => { Settings.Smooth = !Settings.Smooth; refresh(); });
            Text(card, Strings.T("hud.settings.smooth_note"), "sub");
            GuidanceToggle(card);
            Btn(card, "intro-replay", Strings.T("hud.settings.replay_intro"), "btn-small btn-ghost", ReplayIntro);   // Hud.Story
            AccessibilityButtons(card);

            refresh = () =>
            {
                SetToggle(sound, Strings.F("hud.settings.sound", OnOff(Settings.Sound)), Settings.Sound);
                fxText.text = Strings.F("hud.settings.effects", Settings.EffectsVolume);
                ambText.text = Strings.F("hud.settings.ambience", Settings.AmbienceVolume);
                fxDown.SetEnabled(Settings.EffectsVolume > 0);
                fxUp.SetEnabled(Settings.EffectsVolume < 100);
                ambDown.SetEnabled(Settings.AmbienceVolume > 0);
                ambUp.SetEnabled(Settings.AmbienceVolume < 100);
                musicText.text = Strings.F("hud.settings.music", Settings.MusicVolume);
                musicDown.SetEnabled(Settings.MusicVolume > 0);
                musicUp.SetEnabled(Settings.MusicVolume < 100);
                if (autoFire != null) SetToggle(autoFire, Strings.F("hud.settings.autofire", OnOff(Settings.OverdriveAutoFire)), Settings.OverdriveAutoFire);
                if (hapticsRefresh != null) hapticsRefresh();
                SetToggle(motion, Strings.F("hud.settings.motion", OnOff(Settings.ReducedMotion)), Settings.ReducedMotion);
                bool high = Settings.Quality == GraphicsQuality.High;
                SetToggle(quality, Strings.F("hud.settings.quality", Strings.T(high ? "hud.settings.high" : "hud.settings.low")), high);
                qualityNote.text = Strings.T(high ? "hud.settings.high_note" : "hud.settings.low_note");
                SetToggle(smooth, Strings.F("hud.settings.smooth", OnOff(Settings.Smooth)), Settings.Smooth);
            };
            refresh();
        }

        private void VolumeRow(VisualElement card, string name, out Label text, out Button down, out Button up, Action onDown, Action onUp)
        {
            var row = Add(card, "row");
            text = Text(row, "", "body grow");
            down = Btn(row, name + "-down", "-", "btn-small btn-ghost btn-inline", onDown);
            up = Btn(row, name + "-up", "+", "btn-small btn-ghost btn-inline", onUp);
            // Square-ish touch targets of at least 88 px (about 44 pt) each way.
            down.style.minWidth = 88;
            up.style.minWidth = 88;
        }

        /// <summary>"ON" or "OFF" for a toggle caption.</summary>
        private static string OnOff(bool on) { return Strings.T(on ? "hud.common.on" : "hud.common.off"); }

        private static void SetToggle(Button b, string text, bool on)
        {
            b.text = text;
            b.EnableInClassList("btn-on", on);
            b.EnableInClassList("btn-ghost", !on);
            b.MarkDirtyRepaint();   // its padlock (DrawLock) depends on btn-on
        }

        private void StockLine(VisualElement parent, string name, Res res, string barClass)
        {
            var row = Add(parent, "row");
            Text(row, name, "h2");
            var text = Text(row, "", "sub");
            Live(text, () => Strings.F("hud.common.of_cap", Format.Stock(G.State.Station.Get(res), res), Format.Stock(G.LocCap(0, res), res)));
            Bar(parent, barClass, () => Ratio(G.State.Station.Get(res), G.LocCap(0, res)));
        }

        // ------------------------------------------------------------------ overlay slot

        /// <summary>
        /// The one overlay slot. When several want it: the introduction, then the welcome-back
        /// summary, then a story card, then the Handbook, then the credits (Hud.Story, Hud.Help, Hud.Credits),
        /// then the save-code confirm (Hud.SaveCode), then Settings (Hud.Settings), so the Handbook,
        /// the credits and the confirm opened from Settings cover it and closing them shows it again,
        /// and last a reveal card (Hud.Reveal), which waits for all of them.
        /// </summary>
        private void BuildModal()
        {
            KeepSettingsScroll();   // Hud.Settings: a rebuild of the overlay keeps its scroll
            _settingsToastLabel = null;
            _modalHost.Clear();
            _modalHost.pickingMode = OverlayOpen ? PickingMode.Position : PickingMode.Ignore;
            if (_introPage >= 0) BuildIntro();
            else if (_app.OfflineReport != null) BuildAway(_app.OfflineReport);
            else if (_storyCard >= 0) BuildStoryCard(_storyCard);
            else if (_helpOpen) BuildHelp();
            else if (_creditsOpen) BuildCredits();   // Hud.Credits
            else if (SaveCodeConfirmOpen) BuildSaveCodeConfirm();   // Hud.SaveCode
            else if (_settingsOpen) BuildSettingsOverlay();   // Hud.Settings
            else if (_revealShowing >= 0) BuildReveal(_revealShowing);   // Hud.Reveal
        }

        private void BuildAway(SettleReport report)
        {
            var bg = Add(_modalHost, "modal-bg");
            PadSafe(bg, 0f);
            var modal = Add(bg, "modal");
            ShadowUnder(bg, modal);
            // Add framed it; the glass sheen under the frame (gold stays on its eyebrow and chips).
            HudSkin.Decorate(modal, SkinPart.GradientSurface, ModalSheen);
            // The entrance and the count-up play once, when the summary first opens; a rebuild while
            // it is open (a job finishing) shows it as it is.
            bool first = !ReferenceEquals(_awayShown, report);
            _awayShown = report;
            if (first && !Still) HudMotion.Enter(modal);
            bool countUp = first && !Still;
            Text(modal, Strings.T("hud.away.eyebrow"), "eyebrow");
            Text(modal, Strings.F("hud.away.title", Format.Duration(report.ElapsedMs)), "h1");
            Text(modal, Strings.T("hud.away.text"), "sub");

            var stats = Add(modal, "inner");
            AwayRow(stats, Res.Credits, Strings.T("hud.away.credits"), report.CreditsEarned, "gold", countUp);
            AwayRow(stats, Res.Ore, Strings.T("hud.away.ore"), report.OreExtracted, null, countUp);
            AwayRow(stats, Res.Alloy, Strings.T("hud.away.alloy"), report.AlloyProduced, null, countUp);
            AwayRow(stats, Res.Data, Strings.T("hud.away.data"), report.DataProduced, null, countUp);

            if (report.Completed.Count > 0)
            {
                var done = Add(modal, "inner");
                Text(done, Strings.T("hud.away.finished"), "h2");
                int shown = 0;
                foreach (string line in report.Completed)
                {
                    if (shown++ == 5) { Text(done, Strings.F("hud.away.more", report.Completed.Count - 5), "sub"); break; }
                    Text(done, line, "sub good");
                }
            }
            AwayVerbRows(modal);   // Hud.Verbs (v0.30.0): drift caches waiting and Overdrive charges banked
            if (report.CapReached)
                Text(modal, Strings.F("hud.away.cap", Format.Duration(report.ProductionTicks * Units.TickMs)), "sub warn");
            // Once, on the first return where production did not pause (story beat 10).
            bool awayLine = StoryAuto && Story.AwayLineDue(G, report);
            if (awayLine) Text(modal, Strings.T("story.away"), "sub good");

            Btn(modal, "offline-ok", Strings.T("hud.away.continue"), "btn-primary", () =>
            {
                if (awayLine) G.MarkStory(Story.Away);
                _app.OfflineReport = null;
                _overlayClosedAt = Time.unscaledTime;
                _app.StructureVersion++;
            });
        }

        /// <summary>The welcome-back report last shown, so its entrance and count-up play only once.</summary>
        private SettleReport _awayShown;

        /// <summary>
        /// A welcome-back row: the resource's icon, what it is, and "+amount" counting up from 0 when
        /// <paramref name="countUp"/> (it snaps with Reduced motion).
        /// </summary>
        private void AwayRow(VisualElement parent, Res res, string name, long amount, string valueClass, bool countUp)
        {
            var row = Add(parent, "stat-row away-row");
            Color a, b;
            ResColors(res, out a, out b);
            var icon = HudIcons.Make(HudIcons.ForRes(res), 40f, a, b);
            icon.AddToClassList("row-icon");
            row.Add(icon);
            Text(row, name, "sub grow");
            var value = Text(row, Strings.F("hud.common.plus", Format.Amount(amount, res)), "body away-val " + valueClass);
            if (!countUp) return;
            bool started = false;
            _live.Add(HudMotion.Roll(value, () =>
            {
                // 0 on the first frame, then the amount: the value rolls up over HudMotion.RollSeconds.
                if (started) return amount;
                started = true;
                return 0L;
            }, v => Strings.F("hud.common.plus", Format.Amount(v, res))));
        }

        // ------------------------------------------------------------------ world labels

        /// <summary>The labels on screen this frame, reused every frame (the solver allocates nothing).</summary>
        private readonly List<LabelView> _labelOrder = new List<LabelView>(48);

        private void UpdateLabels()
        {
            foreach (var kv in _labels) kv.Value.Used = false;
            _labelOrder.Clear();
            var cam = _app.Cam;
            if (_root.panel != null)
            {
                // v0.32.0: the guide's world target, which shows even where its plate is otherwise ring-only.
                string guideLabel = _guide.IsWorld ? _guide.LabelId : null;
                foreach (var wl in _app.World.Labels)
                {
                    bool guided = guideLabel != null && wl.Id == guideLabel;
                    if (wl.OnlyWhenFocused && !guided) continue;
                    Vector3 vp = cam.WorldToViewportPoint(wl.World);
                    if (vp.z <= 0f) continue;
                    LabelView view;
                    if (!_labels.TryGetValue(wl.Id, out view))
                    {
                        // A name plate: a status pictogram, then the name over its status line.
                        view = new LabelView { Root = Add(_labelLayer, "wl wl-plate") };
                        view.Root.pickingMode = PickingMode.Ignore;
                        view.Icon = HudIcons.Make(IconId.Alert, 28f, HudSkin.Gold, HudSkin.Surface0);
                        view.Icon.AddToClassList("wl-icon");
                        view.Root.Add(view.Icon);
                        var col = Add(view.Root, "wl-col");
                        col.pickingMode = PickingMode.Ignore;
                        view.Title = Text(col, "", "wl-title");
                        view.Sub = Text(col, "", "wl-sub");
                        _labels[wl.Id] = view;
                    }
                    view.Used = true;
                    view.Priority = guided ? LabelPriority.Guide : wl.Priority;
                    Vector2 p = RuntimePanelUtils.CameraTransformWorldToPanel(_root.panel, wl.World, cam);
                    view.AnchorX = p.x;
                    view.AnchorY = p.y - wl.Lift;
                    string sub = wl.Sub ?? "";
                    int tone = wl.Tone;
                    GuideLabel(wl.Id, ref sub, ref tone);
                    ShowLabel(view, wl.Title ?? "", sub, tone);   // texts, status mark and tone colour
                    _labelOrder.Add(view);
                }
            }
            foreach (var kv in _labels)
            {
                var show = kv.Value.Used ? DisplayStyle.Flex : DisplayStyle.None;
                if (kv.Value.Root.style.display != show) kv.Value.Root.style.display = show;
            }
            PlaceLabels();
        }

        /// <summary>
        /// The label solver, once a frame with no allocation. Plates are placed by priority (v0.32.0:
        /// the guide's target, then the selected one, building or upgrading, facilities, worlds, the
        /// station, the rest), and within one priority from the lowest on screen up, so the most
        /// important plate sits at its anchor. One that would overlap a plate already placed is pushed
        /// up above it. Each is kept inside the screen's width and below the top area, and hidden (not
        /// removed) when its anchor lies under the top area or the bottom sheet, so a name never shows
        /// through a panel. Sizes are last frame's layout; a new plate is placed by its anchor until it has one.
        /// </summary>
        private void PlaceLabels()
        {
            int n = _labelOrder.Count;
            if (n == 0) return;
            // Higher priority first, then lowest anchor first (insertion sort: a handful of labels, no comparer allocation).
            for (int i = 1; i < n; i++)
            {
                var v = _labelOrder[i];
                int j = i - 1;
                while (j >= 0 && PlacedAfter(_labelOrder[j], v)) { _labelOrder[j + 1] = _labelOrder[j]; j--; }
                _labelOrder[j + 1] = v;
            }
            float width = _root.resolvedStyle.width;
            if (float.IsNaN(width) || width <= 0f) width = 1080f;
            float bandTop, bandBottom;
            FreeBandPanel(out bandTop, out bandBottom);
            const float gap = 4f, edge = 8f;
            for (int i = 0; i < n; i++)
            {
                var v = _labelOrder[i];
                Rect r = v.Root.layout;
                float w = float.IsNaN(r.width) ? 0f : r.width, h = float.IsNaN(r.height) ? 0f : r.height;
                float x = v.AnchorX, y = v.AnchorY;
                // A world beside the screen is not pinned to its edge: its plate is hidden.
                bool beside = v.AnchorX < 0f || v.AnchorX > width;
                if (w > 0f && !beside) x = Mathf.Clamp(x, Mathf.Min(edge + w * 0.5f, width * 0.5f), Mathf.Max(width - edge - w * 0.5f, width * 0.5f));
                // Push up past every plate already placed that this one would overlap.
                for (int pass = 0; pass < 4 && w > 0f && !beside; pass++)
                {
                    bool moved = false;
                    for (int j = 0; j < i; j++)
                    {
                        var u = _labelOrder[j];
                        if (!u.Placed) continue;
                        bool across = Mathf.Abs(x - u.X) < (w + u.W) * 0.5f + gap;
                        bool down = y > u.Y - u.H - gap && y - h < u.Y + gap;
                        if (!across || !down) continue;
                        // Above it, or level: pushed up over it. Below it (a plate of a lower priority
                        // under one placed first): nudged down under it instead of jumping over it.
                        if (y > u.Y && u.Priority > v.Priority) y = u.Y + h + gap;
                        else y = u.Y - u.H - gap;
                        moved = true;
                    }
                    if (!moved) break;
                }
                // Never above the top area; hidden when the anchor is under the top area or the sheet.
                if (y - h < bandTop) y = bandTop + h;
                bool hidden = beside || v.AnchorY < bandTop || v.AnchorY > bandBottom || y > bandBottom;
                v.X = x; v.Y = y; v.W = w; v.H = h;
                v.Placed = !hidden;
                if (v.Root.style.left.value.value != x) v.Root.style.left = x;
                if (v.Root.style.top.value.value != y) v.Root.style.top = y;
                if (v.Hidden != hidden)
                {
                    v.Hidden = hidden;
                    v.Root.style.visibility = hidden ? Visibility.Hidden : Visibility.Visible;
                }
            }
        }

        /// <summary>True when <paramref name="a"/> is placed after <paramref name="b"/>: lower priority, or the same and higher on screen.</summary>
        private static bool PlacedAfter(LabelView a, LabelView b)
        {
            if (a.Priority != b.Priority) return a.Priority < b.Priority;
            return a.AnchorY < b.AnchorY;
        }

        /// <summary>
        /// The free band (FreeBandPixels) in panel units, for the labels: from the bottom of the top
        /// area to the top of the sheet (or peek strip, or tab bar). The whole HUD while the introduction hides the
        /// top area and the tab bar, or before there is a layout.
        /// </summary>
        private void FreeBandPanel(out float top, out float bottom)
        {
            Rect root = _root.worldBound;
            top = root.yMin;
            bottom = root.yMax;
            if (float.IsNaN(root.height) || root.height <= 1f || _root.ClassListContains("intro-on")) { top = 0f; bottom = float.MaxValue; return; }
            float topEnd = _contractHost.worldBound.yMax;
            if (_guideHint != null && _guideHint.resolvedStyle.display != DisplayStyle.None) topEnd = Mathf.Max(topEnd, _guideHint.worldBound.yMax);
            if (_toastHost.childCount > 0) topEnd = Mathf.Max(topEnd, _toastHost.worldBound.yMax);
            float end = BottomHudTop();
            if (float.IsNaN(topEnd) || float.IsNaN(end) || end <= topEnd) { top = 0f; bottom = float.MaxValue; return; }
            top = topEnd;
            bottom = end;
        }

        private static void SetTone(Label label, int tone)
        {
            label.EnableInClassList("wl-action", tone == 1);
            label.EnableInClassList("wl-good", tone == 2);
            label.EnableInClassList("wl-muted", tone == 3);
        }

        // ------------------------------------------------------------------ world input

        private Vector2 PanelToScreen(Vector2 panel)
        {
            float w = _root.resolvedStyle.width, h = _root.resolvedStyle.height;
            if (w <= 0 || h <= 0) return panel;
            return new Vector2(panel.x * Screen.width / w, Screen.height - panel.y * Screen.height / h);
        }

        private float PanelScale()
        {
            float w = _root.resolvedStyle.width;
            return w <= 0 ? 1f : Screen.width / w;
        }

        private void OnPointerDown(PointerDownEvent e)
        {
            _worldInput.CapturePointer(e.pointerId);
            _pointers[e.pointerId] = e.position;
            if (_pointers.Count == 1)
            {
                _downPos = e.position;
                _downTime = Time.unscaledTime;
                _travel = 0f;
            }
            else if (_pointers.Count == 2) BeginPinch();
        }

        private void BeginPinch()
        {
            Vector2 a = default(Vector2), b = default(Vector2);
            int i = 0;
            foreach (var kv in _pointers) { if (i == 0) a = kv.Value; else if (i == 1) b = kv.Value; i++; }
            _pinchDistance = Vector2.Distance(a, b);
            _pinchCenter = (a + b) * 0.5f;
            _travel = 999f;   // a two-finger gesture is never a tap
        }

        private void OnPointerMove(PointerMoveEvent e)
        {
            Vector2 previous;
            if (!_pointers.TryGetValue(e.pointerId, out previous)) return;
            Vector2 current = e.position;
            _pointers[e.pointerId] = current;
            float scale = PanelScale();

            if (_pointers.Count == 1)
            {
                Vector2 delta = (current - previous) * scale;
                _travel += delta.magnitude;
                bool panButton = (e.pressedButtons & 2) != 0 || (e.pressedButtons & 4) != 0;
                if (panButton) _app.Rig.Pan(new Vector2(delta.x, -delta.y));
                else _app.Rig.Orbit(new Vector2(delta.x, delta.y));
            }
            else if (_pointers.Count == 2)
            {
                Vector2 a = default(Vector2), b = default(Vector2);
                int i = 0;
                foreach (var kv in _pointers) { if (i == 0) a = kv.Value; else if (i == 1) b = kv.Value; i++; }
                float distance = Vector2.Distance(a, b);
                Vector2 center = (a + b) * 0.5f;
                if (_pinchDistance > 1f && distance > 1f) _app.Rig.Zoom(_pinchDistance / distance);
                Vector2 pan = (center - _pinchCenter) * scale;
                _app.Rig.Pan(new Vector2(pan.x, -pan.y));
                _pinchDistance = distance;
                _pinchCenter = center;
            }
        }

        private void OnPointerUp(PointerUpEvent e)
        {
            bool tracked = _pointers.Remove(e.pointerId);
            if (_worldInput.HasPointerCapture(e.pointerId)) _worldInput.ReleasePointer(e.pointerId);
            if (!tracked) return;
            if (_pointers.Count == 0 && _travel < 14f && Time.unscaledTime - _downTime < 0.5f)
                _app.World.HandleTap(PanelToScreen(e.position));
        }

        private void OnPointerCancel(PointerCancelEvent e)
        {
            _pointers.Remove(e.pointerId);
            if (_worldInput.HasPointerCapture(e.pointerId)) _worldInput.ReleasePointer(e.pointerId);
        }

        private void OnWheel(WheelEvent e)
        {
            _app.Rig.Zoom(e.delta.y > 0 ? 1.12f : 0.89f);
            e.StopPropagation();
        }
    }
}
