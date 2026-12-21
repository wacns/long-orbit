using LongOrbit.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace LongOrbit.Client
{
    /// <summary>
    /// The scene first (v0.28.0): a peek strip between the bottom sheet and the tab bar, and three
    /// sheet states, so the colony and the system fill the screen until the player wants the panel.
    ///
    /// The strip ("peek", about 64 units tall at Normal text) holds the credits icon with the income
    /// readout ("peek-income"), the Next strip's host ("next-host", whose children belong to the
    /// HUD's Next part), the catch pill ("peek-catch", v0.30.0: a live Transient while the verb dock
    /// cannot show; it takes the Horizon slot's place) and the sheet toggle ("sheet-toggle"). It is built once in Init and never
    /// rebuilt, so the host and the label the Next part fills stay the same elements. It steps aside
    /// while an overlay or the introduction is up.
    ///
    /// Sheet states, sized on the sheet element itself (the sheet host's maximum height is the text
    /// size cap that Hud.Accessibility sets and only it writes):
    ///   - Peek: no sheet body. The Map tab with nothing selected has none anyway, so a game starts here.
    ///   - Half: about 32% of the screen, the state every tab or selection opens its sheet in.
    ///   - Full: the text size cap, less the strip, so the sheet and the strip together never take
    ///     more of the screen than the sheet alone did before.
    /// The toggle cycles Peek, Half, Full; a vertical swipe on the strip moves one state up or down.
    /// A guide target inside a sheet in Peek opens it to Half, unless the player put the sheet down
    /// by hand while the guide pointed at that same target. Reduced motion snaps between states;
    /// otherwise the sheet slides in briefly (HudMotion.SlideIn).
    /// </summary>
    public sealed partial class Hud
    {
        public enum SheetState { Peek = 0, Half = 1, Full = 2 }

        private const float HalfShare = 0.32f;
        private const float SwipeMin = 36f;

        private VisualElement _peek, _nextHost;
        private Label _peekIncome;
        private Button _sheetToggle;
        private SheetState _sheetState = SheetState.Peek;
        private float _sheetLimitApplied = -1f;
        private bool _sheetToggleShown = true;
        private SheetState _toggleCaptionFor = (SheetState)(-1);
        private string _peekGuideSeen;
        private int _peekGuideVersion = -1;
        /// <summary>The player put the sheet down to Peek by hand while the guide pointed at <see cref="_peekGuideSeen"/>: the guide does not open it again until its target changes.</summary>
        private bool _peekHeldDown;
        private Vector2 _swipeFrom;
        private int _swipePointer = -1;

        /// <summary>The bottom sheet's state (Peek, Half or Full).</summary>
        public SheetState SheetNow { get { return _sheetState; } }

        /// <summary>True while a sheet body is in the HUD and drawn (not in Peek, and a tab or selection has one).</summary>
        public bool SheetBodyShown
        {
            get { return _sheet != null && _sheet.parent == _sheetHost && _sheet.resolvedStyle.display != DisplayStyle.None && _sheet.layout.height > 1f; }
        }

        /// <summary>Height of the bottom sheet's body in panel units (0 when none is drawn). Used by the scripted smoke run.</summary>
        public float SheetHeight { get { return SheetBodyShown ? _sheet.layout.height : 0f; } }

        /// <summary>Called once from Init, between the sheet host and the tab bar.</summary>
        private void BuildPeek()
        {
            _peek = Add(_root, "peek");
            _peek.name = "peek";
            _peek.style.flexShrink = 0;
            HudSkin.Decorate(_peek, SkinPart.Frame, HudSkin.Border);
            HudSkin.Decorate(_peek, SkinPart.GradientSurface, SheetSheen);

            var income = Add(_peek, "peek-income-col");
            income.pickingMode = PickingMode.Ignore;
            Color a, b;
            ResColors(Res.Credits, out a, out b);
            var icon = HudIcons.Make(HudIcons.ForRes(Res.Credits), 32f, a, b);
            icon.AddToClassList("peek-icon");
            income.Add(icon);
            // Hidden (keeping its place) until there is income; Hud.Next fills and shows it.
            _peekIncome = Text(income, Strings.F("income.rate", "0"), "peek-income");
            _peekIncome.name = "peek-income";
            _peekIncome.style.visibility = Visibility.Hidden;

            // The Next part fills this; the HUD never adds or removes its children.
            _nextHost = Add(_peek, "next-strip");
            _nextHost.name = "next-host";

            // v0.30.0: the catch pill (Hud.Verbs), hidden until a live Transient cannot be caught from the dock.
            BuildPeekCatch();

            _sheetToggle = Btn(_peek, "sheet-toggle", Strings.T("hud.peek.open"), "btn-small btn-ghost btn-inline sheet-toggle", CycleSheet);

            // A vertical swipe anywhere on the strip moves the sheet a state up or down. Trickle-down,
            // because the slots are buttons and a button's Clickable stops the pointer events it handles.
            _peek.RegisterCallback<PointerDownEvent>(OnPeekDown, TrickleDown.TrickleDown);
            _peek.RegisterCallback<PointerUpEvent>(OnPeekUp, TrickleDown.TrickleDown);
            _peek.RegisterCallback<PointerCancelEvent>(e => { if (e.pointerId == _swipePointer) _swipePointer = -1; }, TrickleDown.TrickleDown);
        }

        private void OnPeekDown(PointerDownEvent e)
        {
            _swipePointer = e.pointerId;
            _swipeFrom = e.position;
            // On the strip's own background nothing captures the pointer, so capture it here and the
            // release still arrives if the finger ends above the strip.
            var target = e.target as VisualElement;
            if (target != null && target.GetFirstAncestorOfType<Button>() == null && !(target is Button)) _peek.CapturePointer(e.pointerId);
        }

        private void OnPeekUp(PointerUpEvent e)
        {
            if (e.pointerId != _swipePointer) return;
            _swipePointer = -1;
            if (_peek.HasPointerCapture(e.pointerId)) _peek.ReleasePointer(e.pointerId);
            Vector2 d = (Vector2)e.position - _swipeFrom;
            if (Mathf.Abs(d.y) < SwipeMin || Mathf.Abs(d.y) < Mathf.Abs(d.x) * 1.5f || !HasSheet()) return;
            // Up opens (Peek to Half to Full), down closes.
            int next = Mathf.Clamp((int)_sheetState + (d.y < 0f ? 1 : -1), 0, 2);
            if (next != (int)_sheetState)
            {
                AudioDirector.Fx(Sfx.Tap);
                SetSheetStateByHand((SheetState)next);
            }
        }

        /// <summary>True when the current tab or selection has a sheet to show (in any state).</summary>
        private bool HasSheet() { return _sheet != null && _sheet.parent == _sheetHost; }

        /// <summary>The toggle: Peek, Half, Full, then Peek again.</summary>
        private void CycleSheet()
        {
            if (!HasSheet()) return;
            SetSheetStateByHand(_sheetState == SheetState.Peek ? SheetState.Half : _sheetState == SheetState.Half ? SheetState.Full : SheetState.Peek);
        }

        /// <summary>The player's own choice (toggle or swipe): lowered to Peek, it stays there for the guide's current target.</summary>
        private void SetSheetStateByHand(SheetState state)
        {
            _peekHeldDown = state == SheetState.Peek;
            if (_peekHeldDown) _peekGuideSeen = GuideButtonNow;
            SetSheetState(state);
        }

        /// <summary>Puts the sheet in a state. Also used by the scripted smoke run.</summary>
        public void SetSheetState(SheetState state)
        {
            if (_sheetState == state) return;
            bool grows = state > _sheetState;
            _sheetState = state;
            ApplySheetState(grows);
        }

        /// <summary>
        /// Called after every sheet build (BuildSheet): a new tab or selection opened its sheet at Half
        /// (Sheet()); with no sheet at all the state is Peek.
        /// </summary>
        private void AfterSheetBuilt()
        {
            if (!HasSheet()) _sheetState = SheetState.Peek;
            ApplySheetState(false);
        }

        /// <summary>Shows or hides the sheet body for the state and sizes it; a sheet that grows slides in.</summary>
        private void ApplySheetState(bool animate)
        {
            if (_sheet == null) return;
            bool show = HasSheet() && _sheetState != SheetState.Peek;
            var display = show ? DisplayStyle.Flex : DisplayStyle.None;
            if (_sheet.style.display != display) _sheet.style.display = display;
            _sheetLimitApplied = -1f;
            SizeSheet();
            UpdateToggle();
            if (show && animate && !Still) HudMotion.SlideIn(_sheet);
        }

        /// <summary>
        /// The sheet's own maximum height for its state, in panel units: Half is 32% of the HUD,
        /// Full the text size cap less the peek strip. Written only when it changes.
        /// </summary>
        private void SizeSheet()
        {
            if (_sheet == null || _root == null) return;
            float rootH = _root.contentRect.height;
            if (float.IsNaN(rootH) || rootH <= 1f) return;
            float peekH = _peek != null && _peek.resolvedStyle.display != DisplayStyle.None && !float.IsNaN(_peek.layout.height) ? _peek.layout.height : 0f;
            // The same caps Hud.Accessibility puts on the sheet host (52, 48 or 42%), read from the size it applied.
            var size = TextSizeApplied;
            float cap = size == TextSize.Larger ? 0.42f : size == TextSize.Large ? 0.48f : 0.52f;
            float full = Mathf.Max(160f, rootH * cap - peekH);
            float limit = _sheetState == SheetState.Half ? Mathf.Min(full, rootH * HalfShare) : full;
            if (Mathf.Abs(limit - _sheetLimitApplied) < 0.5f) return;
            _sheetLimitApplied = limit;
            _sheet.style.maxHeight = limit;
        }

        /// <summary>The toggle's caption says what a tap does; it is hidden (keeping its place) when there is no sheet.</summary>
        private void UpdateToggle()
        {
            if (_sheetToggle == null) return;
            bool has = HasSheet();
            if (has != _sheetToggleShown)
            {
                _sheetToggleShown = has;
                _sheetToggle.style.visibility = has ? Visibility.Visible : Visibility.Hidden;
                _sheetToggle.SetEnabled(has);
            }
            if (_toggleCaptionFor == _sheetState) return;
            _toggleCaptionFor = _sheetState;
            _sheetToggle.text = Strings.T(_sheetState == SheetState.Peek ? "hud.peek.open" : _sheetState == SheetState.Half ? "hud.peek.more" : "hud.peek.hide");
        }

        /// <summary>One of the _always actions: the strip's visibility, the sheet's size, and the guide opening a sheet in Peek.</summary>
        private void UpdatePeek()
        {
            if (_peek == null) return;
            var display = OverlayOpen || IntroOpen ? DisplayStyle.None : DisplayStyle.Flex;
            if (_peek.style.display != display) _peek.style.display = display;
            SizeSheet();
            UpdateToggle();

            // A guided button inside a sheet left in Peek opens it to Half. Looked at again after every
            // build (the button may only arrive with one), but never against the player: a sheet they
            // put down themselves stays down until the guide moves to another target.
            string target = GuideButtonNow;
            if (target == _peekGuideSeen && _peekGuideVersion == _builtVersion) return;
            if (target != _peekGuideSeen) _peekHeldDown = false;
            _peekGuideSeen = target;
            _peekGuideVersion = _builtVersion;
            if (_peekHeldDown || _sheetState != SheetState.Peek || target == null || !HasSheet()) return;
            if (_sheet.Q(target) != null) SetSheetState(SheetState.Half);
        }

        /// <summary>
        /// True when the peek strip is drawn whole between the sheet and the tab bar: every child of
        /// the strip (income, each Next slot, the toggle) lies inside it across, and the strip is
        /// not squashed. Used by the scripted smoke run, also at Larger text.
        /// </summary>
        public bool PeekFits()
        {
            if (_peek == null || _peek.panel == null || _peek.resolvedStyle.display == DisplayStyle.None) return false;
            Rect strip = _peek.worldBound, tabs = _tabbar.worldBound;
            if (float.IsNaN(strip.height) || strip.height < 40f || strip.yMax > tabs.yMin + 2f) return false;
            if (!Inside(_sheetToggle, strip)) return false;
            // The income readout is hidden (visibility, keeping its place) while income is 0 (Hud.Next): nothing to fit then.
            bool incomeShown = _peekIncome.style.visibility != Visibility.Hidden && _peekIncome.resolvedStyle.visibility != Visibility.Hidden
                               && _peekIncome.resolvedStyle.display != DisplayStyle.None;
            if (incomeShown && !Inside(_peekIncome, strip)) return false;
            for (int i = 0; i < _nextHost.childCount; i++)
            {
                var slot = _nextHost[i];
                if (slot.resolvedStyle.display == DisplayStyle.None) continue;
                if (!Inside(slot, strip)) return false;
            }
            // v0.30.0: the catch pill, while it stands in for the Horizon slot.
            if (_peekCatch != null && _peekCatch.resolvedStyle.display != DisplayStyle.None && !Inside(_peekCatch, strip)) return false;
            return true;
        }

        private static bool Inside(VisualElement e, Rect strip)
        {
            Rect r = e.worldBound;
            return !float.IsNaN(r.width) && r.xMin >= strip.xMin - 1f && r.xMax <= strip.xMax + 1f && r.yMin >= strip.yMin - 1f && r.yMax <= strip.yMax + 1f;
        }

        /// <summary>The texts under the named element that carry a class, joined, or "" (the Next slots' titles). Used by the scripted smoke run.</summary>
        public string TextIn(string name, string className)
        {
            var e = _root.Q(name);
            if (e == null) return "";
            var sb = new System.Text.StringBuilder();
            if (e is TextElement self && (className == null || self.ClassListContains(className))) sb.Append(self.text);
            e.Query<TextElement>(className: className).ForEach(t => { if (t != e) sb.Append(t.text); });
            return sb.ToString();
        }

        /// <summary>
        /// The top of the bottom HUD in panel units: the sheet if one is drawn, else the peek strip if
        /// it is shown, else the tab bar. FreeBandPixels and the label solver end their band here.
        /// </summary>
        private float BottomHudTop()
        {
            Rect sheet = _sheetHost.worldBound;
            if (_sheetHost.childCount > 0 && sheet.height > 1f) return sheet.yMin;
            if (_peek != null && _peek.resolvedStyle.display != DisplayStyle.None)
            {
                Rect peek = _peek.worldBound;
                if (!float.IsNaN(peek.height) && peek.height > 1f) return peek.yMin;
            }
            return _tabbar.worldBound.yMin;
        }
    }
}
