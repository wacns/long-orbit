using System;
using LongOrbit.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace LongOrbit.Client
{
    /// <summary>
    /// First-session guidance in the HUD (spec AC-15). Guide.Next decides the next tap; this part
    /// draws it: a pulsing gold ring over the target button, a hint line under the contract card,
    /// the hint under the target's world label, and the world ring (through WorldView.GuideFocus).
    /// The target is worked out again only when the HUD is rebuilt, the contract changes or
    /// becomes claimable, or the Guidance setting changes. Only the pulse runs every frame.
    /// </summary>
    public sealed partial class Hud
    {
        private const float GuidePulseSeconds = 0.6f;

        private GuideTarget _guide = GuideTarget.Nothing;
        private Label _guideHint;
        private VisualElement _guideButton, _guideRing;
        private int _guideVersion = -1, _guideContract = -1;
        private bool _guideReady, _guideOn, _guideEnabled;
        private float _guidePulseAt;
        private bool _guideDim;
        private Rect _guideRingRect;

        /// <summary>The current guidance target (GuideTarget.Nothing when there is none or guidance is off).</summary>
        public GuideTarget GuideNow { get { return _guide; } }

        /// <summary>True if any guidance is on screen: a highlighted button, the hint line or the world ring.</summary>
        public bool GuideShown()
        {
            return _root.Q(className: "guide-target") != null || _root.Q(className: "guide-ring") != null
                   || GuideHintShown() || (_app.World != null && _app.World.GuideShown);
        }

        /// <summary>
        /// True when the HUD element with this name carries the guidance highlight: it is the target
        /// and its ring is in the HUD beside it (the ring is the button's sibling, see RefreshGuide).
        /// </summary>
        public bool GuideHighlights(string name)
        {
            var e = _root.Q(name);
            return e != null && e == _guideButton && e.ClassListContains("guide-target")
                   && _guideRing != null && _guideRing.panel != null && _guideRing.parent == e.parent && _guideRing.ClassListContains("guide-ring");
        }

        public bool GuideHintShown()
        {
            return _guideHint != null && _guideHint.style.display != DisplayStyle.None && !string.IsNullOrEmpty(_guideHint.text);
        }

        /// <summary>The hint line under the contract card. Called once from Init.</summary>
        private Label GuideHintLine(VisualElement top)
        {
            var hint = Text(top, "", "guide-hint");
            hint.name = "guide-hint";
            hint.style.display = DisplayStyle.None;
            return hint;
        }

        /// <summary>
        /// Per frame: recompute the target if something it depends on changed, then pulse. Then the
        /// Next strip and the income readouts (Hud.Next), which share this per-frame call.
        /// </summary>
        private void UpdateGuide()
        {
            int contract = G.State.ContractIndex;
            bool on = Settings.Guidance;
            // Claimable only matters while guided; the check is the same one the claim button makes every frame.
            bool ready = on && contract < Guide.GuidedContracts && G.ContractReady();
            // A highlighted button that becomes usable (enough data, credits or a free scout) refreshes the hint.
            bool enabled = _guideButton != null && _guideButton.enabledSelf;
            // A tab that appears or hides (v0.28.0 reveals) changes where the guide may point.
            int hidden = GuideHiddenTabs();
            // v0.30.0: the scene launch ring coming and going moves the launch step between it and the Fleet tab.
            bool ring = GuideLaunchRingShown;
            if (_guideVersion != _builtVersion || _guideContract != contract || _guideReady != ready || _guideOn != on || _guideEnabled != enabled
                || _guideHiddenTabs != hidden || _guideLaunchRing != ring)
            {
                _guideLaunchRing = ring;
                _guideVersion = _builtVersion;
                _guideContract = contract;
                _guideReady = ready;
                _guideOn = on;
                _guideEnabled = enabled;
                _guideHiddenTabs = hidden;
                RefreshGuide();
            }
            PulseGuide();
            UpdateNextStrip();
        }

        private int _guideHiddenTabs;
        private bool _guideLaunchRing;
        private static readonly string[] GuideTabIds = { "map", "colonies", "fleet", "research", "command" };
        private readonly VisualElement[] _guideTabButtons = new VisualElement[5];

        /// <summary>
        /// True when the bottom tab with this id ("research") is shown: its button "tab-research"
        /// exists and is not display None. Both the inline style and the resolved style are read,
        /// so a tab hidden in the frame it was built (before layout) already counts as hidden.
        /// </summary>
        private bool GuideTabShown(string id)
        {
            int i = Array.IndexOf(GuideTabIds, id);
            VisualElement b;
            if (i >= 0)
            {
                b = _guideTabButtons[i];
                if (b == null || b.panel == null) _guideTabButtons[i] = b = _root.Q("tab-" + id);
            }
            else b = _root.Q("tab-" + id);
            if (b == null) return false;
            if (b.style.display.keyword == StyleKeyword.Undefined && b.style.display.value == DisplayStyle.None) return false;
            return b.resolvedStyle.display != DisplayStyle.None;
        }

        /// <summary>The hidden bottom tabs as GuideUi.HiddenTabs bits.</summary>
        private int GuideHiddenTabs()
        {
            int mask = 0;
            for (int i = 0; i < GuideTabIds.Length; i++)
                if (!GuideTabShown(GuideTabIds[i])) mask |= GuideUi.TabBit((GuideTab)i);
            // No tab bar at all (not built yet): nothing is known to be hidden.
            int all = (1 << GuideTabIds.Length) - 1;
            return mask == all ? 0 : mask;
        }

        private GuideUi GuideState()
        {
            GuideTab tab;
            switch (_app.Tab)
            {
                case Tab.Colonies: tab = GuideTab.Colonies; break;
                case Tab.Fleet: tab = GuideTab.Fleet; break;
                case Tab.Research: tab = GuideTab.Research; break;
                case Tab.Command: tab = GuideTab.Command; break;
                default: tab = GuideTab.Map; break;
            }
            return new GuideUi
            {
                Tab = tab,
                ViewSystem = _app.ViewSystem,
                SelectedBody = _app.SelectedBody,
                FocusedBody = _app.FocusedBody,
                SelectedSlot = _app.SelectedSlot,
                GalaxyOpen = _app.GalaxyOpen,
                SelectedStar = _app.SelectedStar,
                // Any overlay (introduction, welcome-back summary, story card, Handbook, Settings) covers the HUD.
                ModalOpen = OverlayOpen,
                RouteShip = _routeShip,
                RouteFrom = _routeFrom,
                RouteTo = _routeTo,
                RouteRes = _routeRes,
                HiddenTabs = GuideHiddenTabs(),
                LaunchRingShown = GuideLaunchRingShown,
                LaunchRingAvailable = LaunchRingAvailable,
            };
        }

        private void RefreshGuide()
        {
            var next = Settings.Guidance ? Guide.Next(G, GuideState()) : GuideTarget.Nothing;
            _guide = next;
            // v0.32.0: a target in the Command tab's Station view while Goals shows: switch, and the
            // rebuild that follows finds the button (Hud.Settings).
            GuideCommandView(next);

            // The button highlight: kept as it is when the same element is still the target.
            VisualElement element = next.Kind == GuideKind.Button ? _root.Q(next.Button) : null;
            if (element != null && element.parent == null) element = null;
            if (element != _guideButton || (element != null && (_guideRing == null || _guideRing.parent != element.parent)))
            {
                ClearGuideHighlight();
                if (element != null)
                {
                    element.AddToClassList("guide-target");
                    // The ring is the button's sibling, laid on the button's rectangle (PlaceGuideRing),
                    // not its child: a child would stop a text button sizing to its text, and the
                    // "Claim reward" button collapsed to a sliver with the ring inside it.
                    var ring = new VisualElement { name = "guide-ring" };
                    ring.AddToClassList("guide-ring");
                    if (element.ClassListContains("btn-gold")) ring.AddToClassList("guide-ring-light");
                    ring.pickingMode = PickingMode.Ignore;
                    ring.style.right = StyleKeyword.Auto;
                    ring.style.bottom = StyleKeyword.Auto;
                    ring.style.display = DisplayStyle.None;   // until the button has a layout
                    element.parent.Add(ring);
                    _guideButton = element;
                    _guideRing = ring;
                    _guideRingRect = new Rect(float.NaN, float.NaN, 0f, 0f);
                    _guideDim = false;
                    _guidePulseAt = Time.unscaledTime + GuidePulseSeconds;
                    PlaceGuideRing();
                    ScrollIntoView(element);
                }
                _guideEnabled = _guideButton != null && _guideButton.enabledSelf;
            }

            if (_guideHint != null)
            {
                string text = next.Hint == null ? "" : next.Kind == GuideKind.None ? next.Hint : Strings.F("hud.guide.next", LowerFirst(next.Hint));
                if (_guideHint.text != text) _guideHint.text = text;
                _guideHint.style.display = text.Length == 0 ? DisplayStyle.None : DisplayStyle.Flex;
            }

            if (_app.World != null) _app.World.GuideFocus = next.IsWorld ? next : null;
        }

        private void ClearGuideHighlight()
        {
            if (_guideButton != null) _guideButton.RemoveFromClassList("guide-target");
            if (_guideRing != null) _guideRing.RemoveFromHierarchy();
            _guideButton = null;
            _guideRing = null;
        }

        /// <summary>Sheets scroll; bring a target below the fold into view once it has a layout.</summary>
        private static void ScrollIntoView(VisualElement element)
        {
            var scroll = element.GetFirstAncestorOfType<ScrollView>();
            if (scroll == null) return;
            scroll.schedule.Execute(() =>
            {
                if (element.panel != null && scroll.panel != null) scroll.ScrollTo(element);
            }).StartingIn(80);
        }

        /// <summary>Fades the ring in and out through a USS opacity transition. Reduced motion keeps it steady.</summary>
        private void PulseGuide()
        {
            if (_guideRing == null) return;
            PlaceGuideRing();
            if (Settings.ReducedMotion)
            {
                if (_guideDim) { _guideDim = false; _guideRing.RemoveFromClassList("guide-ring-dim"); }
                return;
            }
            if (Time.unscaledTime < _guidePulseAt) return;
            _guidePulseAt = Time.unscaledTime + GuidePulseSeconds;
            _guideDim = !_guideDim;
            _guideRing.EnableInClassList("guide-ring-dim", _guideDim);
        }

        /// <summary>
        /// Lays the ring on the target button's rectangle, in the parent's padding box (where an
        /// absolute child's left and top are measured from), and hides it while the button is hidden
        /// or has no layout yet. Every frame, so it follows the button through scrolling, a sheet
        /// relayout or a text size change; styles are written only when something moved.
        /// </summary>
        private void PlaceGuideRing()
        {
            var target = _guideButton;
            var ring = _guideRing;
            if (target == null || ring == null) return;
            var parent = ring.parent;
            Rect r = target.layout;
            bool shown = parent != null && target.parent == parent
                         && target.resolvedStyle.display != DisplayStyle.None && target.resolvedStyle.visibility == Visibility.Visible
                         && !float.IsNaN(r.width) && !float.IsNaN(r.height) && r.width >= 1f && r.height >= 1f;
            if (shown)
            {
                float bx = parent.resolvedStyle.borderLeftWidth, by = parent.resolvedStyle.borderTopWidth;
                r.x -= float.IsNaN(bx) ? 0f : bx;
                r.y -= float.IsNaN(by) ? 0f : by;
                if (r != _guideRingRect)
                {
                    _guideRingRect = r;
                    ring.style.left = r.x;
                    ring.style.top = r.y;
                    ring.style.width = r.width;
                    ring.style.height = r.height;
                }
            }
            var display = shown ? DisplayStyle.Flex : DisplayStyle.None;
            if (ring.style.display != display) ring.style.display = display;
        }

        /// <summary>The guide's world target gets its hint as the label's sub-line, in the action tone.</summary>
        private void GuideLabel(string labelId, ref string sub, ref int tone)
        {
            if (!_guide.IsWorld || string.IsNullOrEmpty(_guide.LabelHint) || labelId != _guide.LabelId) return;
            sub = _guide.LabelHint;
            tone = 1;
        }

        /// <summary>The Guidance on/off button of the Settings card. Updates itself; the guide follows on the next frame.</summary>
        private void GuidanceToggle(VisualElement card)
        {
            Button toggle = null;
            toggle = Btn(card, "set-guidance", "", "btn-small", () =>
            {
                Settings.Guidance = !Settings.Guidance;
                SetToggle(toggle, Strings.F("hud.settings.guidance", OnOff(Settings.Guidance)), Settings.Guidance);
            });
            SetToggle(toggle, Strings.F("hud.settings.guidance", OnOff(Settings.Guidance)), Settings.Guidance);
        }

        /// <summary>Lower-cases the first letter of a hint after "Next: " (no effect on scripts without case, such as Arabic).</summary>
        private static string LowerFirst(string s)
        {
            return string.IsNullOrEmpty(s) ? s : char.ToLowerInvariant(s[0]) + s.Substring(1);
        }
    }
}
