using System;
using System.Collections.Generic;
using LongOrbit.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace LongOrbit.Client
{
    /// <summary>
    /// Accessibility in the HUD (v0.15.0):
    ///   - Text size scales the whole panel (text, buttons and world labels together) through the
    ///     panel's scale, so layouts keep their proportions; the sheet and the toast stack get
    ///     a lower cap at Larger so a 9:16 screen still fits everything.
    ///   - High contrast puts the "hc" class on the root (rules at the end of LongOrbit.uss).
    ///   - Status is never told by colour alone: world labels that need an action or show a good
    ///     state carry an icon (a teal cross, v0.29.1, or a tick), and rated values an up or down
    ///     arrow. Since v0.28.0 the text marks (a mark before those labels and "high"/"low" after
    ///     coloured values) are an opt-in setting, off by default ("Text marks").
    ///   - Calm mode (v0.28.0 groundwork) softens the feedback of Hud.Feel and the docking chime.
    ///   - Greyed-out buttons get a reason line saying why, and a lock icon.
    ///   - Reduced motion puts "reduced-motion" on the root (USS transitions off); HudMotion
    ///     checks the setting itself for the HUD's entrances, slides, flares and count-ups.
    /// Settings apply at once through Settings.Changed; nothing needs a restart.
    /// </summary>
    public sealed partial class Hud
    {
        /// <summary>The panel asset's own scale, put back when the HUD goes (the asset is shared in the Editor).</summary>
        private float _panelScale0 = -1f;
        private TextSize _appliedTextSize = (TextSize)(-1);
        private int _maxToasts = 3;

        /// <summary>The text size the HUD has applied.</summary>
        public TextSize TextSizeApplied { get { return _appliedTextSize; } }

        /// <summary>Panel scale the text size setting applied (1, 1.15 or 1.3 times the asset's scale).</summary>
        public float TextScaleApplied { get; private set; }

        /// <summary>True while the high-contrast class is on the HUD root.</summary>
        public bool HighContrastShown { get { return _root != null && _root.ClassListContains("hc"); } }

        /// <summary>Called once at the end of Init.</summary>
        private void InitAccessibility()
        {
            var panel = _app.Document.panelSettings;
            if (panel != null) _panelScale0 = panel.scale;
            ApplyAccessibility();
            Settings.Changed += ApplyAccessibility;
        }

        private void OnDestroy()
        {
            Settings.Changed -= ApplyAccessibility;
            var panel = _app != null && _app.Document != null ? _app.Document.panelSettings : null;
            if (panel != null && _panelScale0 > 0f) panel.scale = _panelScale0;
        }

        /// <summary>Applies text size and contrast. Runs on every settings change; does work only when a value differs.</summary>
        private void ApplyAccessibility()
        {
            if (_root == null) return;
            bool contrast = Settings.HighContrast;
            if (_root.ClassListContains("hc") != contrast)
            {
                _root.EnableInClassList("hc", contrast);
                // The icons draw white with a dark outline in high contrast: redraw them all.
                HudIcons.RepaintAll(_root);
                // The padlocks of greyed-out buttons are drawn by the buttons themselves (Hud.DrawLock).
                _root.Query<Button>(className: "btn").ForEach(RepaintButton);
            }
            // USS transitions (button press, tab lift) stop with Reduced motion; HudMotion checks it itself.
            bool reduced = Settings.ReducedMotion;
            if (_root.ClassListContains("reduced-motion") != reduced) _root.EnableInClassList("reduced-motion", reduced);

            var size = Settings.TextSize;
            if (size == _appliedTextSize) return;
            _appliedTextSize = size;
            float scale = (_panelScale0 > 0f ? _panelScale0 : 1f) * Settings.TextScale(size);
            var panel = _app.Document.panelSettings;
            if (panel != null) panel.scale = scale;
            TextScaleApplied = scale;
            // Larger text makes the top area (resources, contract, hint, toasts) taller in panel
            // units, so the sheet (which scrolls) gives up some of its share of the screen.
            _sheetHost.style.maxHeight = Length.Percent(size == TextSize.Larger ? 42 : size == TextSize.Large ? 48 : 52);
            _maxToasts = size == TextSize.Normal ? 3 : 2;
        }

        // ------------------------------------------------------------------ settings card buttons

        /// <summary>Text size, high contrast, text mark and calm mode buttons for the Settings card; they update in place.</summary>
        private void AccessibilityButtons(VisualElement card)
        {
            Button size = null, contrast = null, markers = null, calm = null;
            Action refresh = () =>
            {
                SetToggle(size, Strings.F("hud.settings.text_size", TextSizeName(Settings.TextSize)), Settings.TextSize != TextSize.Normal);
                SetToggle(contrast, Strings.F("hud.settings.contrast", OnOff(Settings.HighContrast)), Settings.HighContrast);
                SetToggle(markers, Strings.F("hud.settings.markers", OnOff(Settings.StatusMarkers)), Settings.StatusMarkers);
                SetToggle(calm, Strings.F("hud.settings.calm", OnOff(Settings.CalmMode)), Settings.CalmMode);
            };
            size = Btn(card, "set-text-size", "", "btn-small", () =>
            {
                Settings.TextSize = Settings.TextSize == TextSize.Normal ? TextSize.Large : Settings.TextSize == TextSize.Large ? TextSize.Larger : TextSize.Normal;
                refresh();
            });
            contrast = Btn(card, "set-contrast", "", "btn-small", () => { Settings.HighContrast = !Settings.HighContrast; refresh(); });
            markers = Btn(card, "set-markers", "", "btn-small", () => { Settings.StatusMarkers = !Settings.StatusMarkers; refresh(); });
            Text(card, Strings.T("hud.settings.markers_note"), "sub");
            calm = Btn(card, "set-calm", "", "btn-small", () => { Settings.CalmMode = !Settings.CalmMode; refresh(); });
            Text(card, Strings.T("hud.settings.calm_note"), "sub");
            refresh();
            CreditsButton(card);   // Hud.Credits
        }

        private static string TextSizeName(TextSize size)
        {
            return Strings.T(size == TextSize.Larger ? "hud.settings.size.larger" : size == TextSize.Large ? "hud.settings.size.large" : "hud.settings.size.normal");
        }

        // ------------------------------------------------------------------ world labels

        /// <summary>
        /// Shows a world label's lines with the status mark on the line that carries the tone (the
        /// sub-line if there is one, else the title). The texts are rebuilt only when the raw text,
        /// the tone or the setting changes, so a steady label costs no allocation per frame.
        /// </summary>
        private static void ShowLabel(LabelView view, string title, string sub, int tone)
        {
            bool markers = Settings.StatusMarkers;
            if (view.Shown && view.Tone == tone && view.Markers == markers && view.RawTitle == title && view.RawSub == sub) return;
            view.Shown = true;
            view.RawTitle = title;
            view.RawSub = sub;
            view.Tone = tone;
            view.Markers = markers;

            string mark = markers ? Marker(tone) : null;
            bool onSub = sub.Length > 0;
            string titleText = mark != null && !onSub && title.Length > 0 ? mark + title : title;
            string subText = mark != null && onSub ? mark + sub : sub;
            if (view.Title.text != titleText) view.Title.text = titleText;
            if (view.Sub.text != subText) view.Sub.text = subText;
            view.Sub.style.display = onSub ? DisplayStyle.Flex : DisplayStyle.None;
            SetTone(view.Title, onSub ? 0 : tone);
            SetTone(view.Sub, tone);
            // The plate's pictogram: a teal cross for "action needed", a check for "good", none
            // otherwise. The shapes differ, so the status is never told by colour alone. Every
            // action label is an opportunity ("Build here", "Survey ready", the guide's "Tap to
            // send your scout"), so since v0.29.1 it wears the cross, not the warning triangle,
            // which no longer reads as an error; the triangle stays for something that is stuck.
            if (view.Icon != null)
            {
                bool icon = tone == 1 || tone == 2;
                if (icon)
                {
                    if (tone == 1) HudIcons.Set(view.Icon, IconId.Plus, HudSkin.Teal, HudSkin.Gold);
                    else HudIcons.Set(view.Icon, IconId.Check, HudSkin.Teal, HudSkin.Surface0);
                }
                view.Icon.style.display = icon ? DisplayStyle.Flex : DisplayStyle.None;
            }
            // A label with no text at all keeps its place but draws no plate.
            view.Root.EnableInClassList("wl-bare", title.Length == 0 && sub.Length == 0);
        }

        /// <summary>The mark for a tone: action needed and good get one; neutral and muted stay plain.</summary>
        private static string Marker(int tone)
        {
            return tone == 1 ? Strings.T("hud.marker.action") : tone == 2 ? Strings.T("hud.marker.good") : null;
        }

        /// <summary>
        /// World labels on screen with an action-needed or good tone, and how many of them show
        /// their status icon. Used by the scripted smoke run: with the text marks off, the icon
        /// alone must carry the status.
        /// </summary>
        public Vector2Int StatusIconLabels()
        {
            int toned = 0, iconed = 0;
            foreach (var kv in _labels)
            {
                var v = kv.Value;
                if (!v.Used || (v.Tone != 1 && v.Tone != 2)) continue;
                toned++;
                if (v.Icon != null && v.Icon.style.display != DisplayStyle.None) iconed++;
            }
            return new Vector2Int(toned, iconed);
        }

        /// <summary>World labels on screen whose text starts with a status mark. Used by the scripted smoke run.</summary>
        public int MarkedLabelCount()
        {
            string action = Strings.T("hud.marker.action"), good = Strings.T("hud.marker.good");
            int count = 0;
            foreach (var kv in _labels)
            {
                if (!kv.Value.Used) continue;
                string t = kv.Value.Title.text ?? "", s = kv.Value.Sub.text ?? "";
                if (t.StartsWith(action, StringComparison.Ordinal) || t.StartsWith(good, StringComparison.Ordinal)
                    || s.StartsWith(action, StringComparison.Ordinal) || s.StartsWith(good, StringComparison.Ordinal)) count++;
            }
            return count;
        }

        // ------------------------------------------------------------------ values told by colour

        /// <summary>
        /// A stat row for a permille rating (ore richness, sunlight): teal with an up arrow when rich,
        /// amber with a down arrow when poor, so the colour is never the only sign; with the text
        /// marks on, "(high)" or "(low)" follows the value as well.
        /// </summary>
        private static void RatedRow(VisualElement parent, string name, int permille)
        {
            bool high = permille >= 1200, low = permille < 800;
            string value = Format.Percent(permille);
            if (Settings.StatusMarkers && (high || low)) value = Strings.F(high ? "hud.value.high" : "hud.value.low", value);
            if (!high && !low)
            {
                StatRow(parent, name, value, null);
                return;
            }
            var row = Add(parent, "stat-row");
            Text(row, name, "sub");
            var right = Add(row, null);
            right.pickingMode = PickingMode.Ignore;
            right.style.flexDirection = FlexDirection.Row;
            right.style.alignItems = Align.Center;
            // The chevron points right; turned a quarter it points up (high) or down (low).
            bool contrast = Settings.HighContrast;
            Color tint = contrast ? Color.white : high ? HudSkin.Teal : new Color32(255, 182, 64, 255);
            var arrow = HudIcons.Make(IconId.Chevron, 22f, tint, tint);
            arrow.name = high ? "rated-high" : "rated-low";
            arrow.style.rotate = new StyleRotate(new Rotate(new Angle(high ? -90f : 90f, AngleUnit.Degree)));
            arrow.style.marginRight = 6f;
            right.Add(arrow);
            Text(right, value, "body " + (high ? "good" : "warn"));
        }

        // ------------------------------------------------------------------ why a button is greyed out

        /// <summary>
        /// Why a price cannot be paid yet, or "" when it can. Always a plain table string, never a
        /// formatted one, so calling it every frame allocates nothing.
        /// </summary>
        private string NeedText(long credits, long alloy, long data)
        {
            bool c = G.State.Credits < credits * Units.Credits;
            bool a = G.State.Station.Alloy < alloy * Units.Alloy;
            bool d = G.State.ResearchData < data * Units.Data;
            if (c) return Strings.T(a || d ? "hud.reason.credits_alloy" : "hud.reason.credits");
            if (a) return Strings.T(d ? "hud.reason.alloy_data" : "hud.reason.alloy");
            return d ? Strings.T("hud.reason.data") : "";
        }

        /// <summary>A warning line, hidden while the reason is empty, kept current every frame.</summary>
        private Label ReasonLine(VisualElement parent, Func<string> reason)
        {
            var line = Text(parent, "", "sub warn");
            line.AddToClassList("reason");
            line.style.display = DisplayStyle.None;
            _live.Add(() =>
            {
                string text = reason() ?? "";
                if (line.text != text) line.text = text;
                var show = text.Length == 0 ? DisplayStyle.None : DisplayStyle.Flex;
                if (line.style.display != show) line.style.display = show;
            });
            return line;
        }

        /// <summary>The reason line for a button greyed out only by its price.</summary>
        private void PayReason(VisualElement parent, long credits, long alloy, long data)
        {
            ReasonLine(parent, () => NeedText(credits, alloy, data));
        }

        /// <summary>One line under the build menu when any choice is greyed out by its price (prices are credits, alloy).</summary>
        private void BuildMenuReason(VisualElement sheet, List<long> prices)
        {
            if (prices.Count == 0) return;
            ReasonLine(sheet, () =>
            {
                for (int i = 0; i + 1 < prices.Count; i += 2)
                    if (!CanPay(prices[i], prices[i + 1], 0)) return Strings.T("hud.reason.build_menu");
                return "";
            });
        }

        // ------------------------------------------------------------------ layout check

        /// <summary>
        /// True when the top area (resources, contract card, hint) ends above the bottom sheet, the
        /// sheet ends above the tab bar and the tab bar is on screen. Used by the scripted smoke run.
        /// </summary>
        public bool LayoutFits()
        {
            if (_root.panel == null) return false;
            Rect root = _root.worldBound, tabs = _tabbar.worldBound, sheet = _sheetHost.worldBound;
            float topEnd = _contractHost.worldBound.yMax;
            if (_guideHint != null && _guideHint.resolvedStyle.display != DisplayStyle.None) topEnd = Mathf.Max(topEnd, _guideHint.worldBound.yMax);
            if (_toastHost.childCount > 0) topEnd = Mathf.Max(topEnd, _toastHost.worldBound.yMax);
            bool sheetShown = _sheetHost.childCount > 0 && sheet.height > 1f;
            return !float.IsNaN(topEnd) && tabs.yMax <= root.yMax + 2f && tabs.yMin >= root.yMin
                   && (!sheetShown || (topEnd <= sheet.yMin + 2f && sheet.yMax <= tabs.yMin + 2f));
        }

        /// <summary>Width of the HUD root in panel units: 1080 at Normal on a 1080-wide reference, less at larger text sizes.</summary>
        public float PanelWidth { get { return _root.resolvedStyle.width; } }

        /// <summary>
        /// Heights of the resource bar (x) and tab bar (y) in panel units. Their content never wraps, so
        /// they stay the same at every text size unless the column is overfull and squashes them.
        /// </summary>
        public Vector2 FixedBarHeights()
        {
            var resbar = _root.Q(className: "resbar");
            return new Vector2(resbar != null ? resbar.layout.height : 0f, _tabbar.layout.height);
        }

        /// <summary>Layout facts for the accessibility smoke check message.</summary>
        public string LayoutSummary()
        {
            Rect tabs = _tabbar.worldBound, sheet = _sheetHost.worldBound;
            float topEnd = Mathf.Max(_contractHost.worldBound.yMax, _toastHost.childCount > 0 ? _toastHost.worldBound.yMax : 0f);
            return "root " + _root.worldBound.height.ToString("0") + ", top ends " + topEnd.ToString("0")
                   + ", sheet " + sheet.yMin.ToString("0") + "-" + sheet.yMax.ToString("0") + ", tabs " + tabs.yMin.ToString("0") + "-" + tabs.yMax.ToString("0");
        }
    }
}
