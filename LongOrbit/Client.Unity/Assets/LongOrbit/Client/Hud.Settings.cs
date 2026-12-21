using System;
using System.Collections.Generic;
using LongOrbit.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace LongOrbit.Client
{
    /// <summary>The two views of the Command tab (v0.32.0): the station and its stock, or the goals to claim.</summary>
    public enum CommandView { Station = 0, Goals = 1 }

    /// <summary>
    /// v0.32.0 "Clean deck": the Settings overlay behind the gear in the top bar ("settings-open"),
    /// with the settings card, Help, Your game (the save code and Start over) and About, plus the
    /// Command tab's Station and Goals views, the per-card details toggles and the world-label
    /// checks. The overlay is built in BuildModal (after the save-code confirm, before the reveal)
    /// on a frame after it is opened.
    ///
    /// The overlay shares the one modal slot: the Handbook and the credits opened from it cover it,
    /// and closing them shows Settings again. The back gesture (Escape, Android back) closes the
    /// top-most of the save-code confirm, the credits or Handbook, and Settings. While Settings is
    /// the top overlay, toasts show inside it ("settings-toast"): the toast stack lies under it.
    /// </summary>
    public sealed partial class Hud
    {
        private bool _settingsOpen;
        private CommandView _commandView = CommandView.Station;
        /// <summary>A view asked for (ShowCommandView) before the Command tab was entered: it is kept on entry.</summary>
        private bool _commandViewPinned;
        /// <summary>The player (or a goal or check) chose the view since the tab was entered; the guide then leaves it alone.</summary>
        private bool _commandViewChosen;
        /// <summary>The last sheet built was the Command tab's (entering the tab is told by this).</summary>
        private bool _commandTabBuilt;
        /// <summary>Taps on the version line within 1.5 s of each other (7 flip the developer details).</summary>
        private int _versionTaps;
        private float _versionTapAt = -100f;
        /// <summary>The overlay's scroll view and its offset, kept across rebuilds of the overlay.</summary>
        private ScrollView _settingsScroll;
        private float _settingsScrollY;
        /// <summary>The message shown inside the overlay while it is on top, and until when.</summary>
        private string _settingsToast = "";
        private float _settingsToastUntil;
        private Label _settingsToastLabel;
        /// <summary>The cards whose details ("(i)") are open, by card key. HUD only: kept across tabs, never saved.</summary>
        private readonly HashSet<string> _infoOpen = new HashSet<string>(StringComparer.Ordinal);

        private const int VersionTapsToFlip = 7;
        private const float VersionTapGap = 1.5f;
        private const float GearIcon = 52f, SegmentBadgeSeconds = 0.5f;

        /// <summary>True while the Settings overlay is open.</summary>
        public bool SettingsOpen { get { return _settingsOpen; } }

        /// <summary>Opens the Settings overlay (the gear's handler). Does nothing while another overlay is up.</summary>
        public void OpenSettings()
        {
            if (_settingsOpen || OverlayOpen) return;
            _settingsOpen = true;
            _confirmReset = false;
            _versionTaps = 0;
            _settingsScrollY = 0f;
            _settingsToast = "";
            _overlayOpening++;
            _app.StructureVersion++;
        }

        /// <summary>
        /// For the scripted checks: opens the Settings overlay the way the gear does. The overlay is
        /// built on a later frame, so a check waits two frames before it clicks inside.
        /// </summary>
        public void OpenSettingsForCheck() { OpenSettings(); }

        /// <summary>Closes the Settings overlay (its Close button, the back gesture).</summary>
        public void CloseSettings()
        {
            if (!_settingsOpen) return;
            _settingsOpen = false;
            _confirmReset = false;
            _settingsToast = "";
            _settingsToastLabel = null;
            _settingsScroll = null;
            _overlayClosedAt = Time.unscaledTime;
            _app.StructureVersion++;
        }

        /// <summary>
        /// The back gesture (Escape, Android back): closes the top-most of the save-code confirm, the
        /// Handbook or Credits over Settings, and Settings. True when it closed something.
        /// </summary>
        public bool Back()
        {
            if (SaveCodeConfirmOpen) { CloseSaveCodeConfirm(); return true; }
            if (_creditsOpen)
            {
                // A licence text goes back to the list first, as its own Back button does.
                if (_creditsLicence != null) { _creditsLicence = null; _app.StructureVersion++; }
                else CloseCredits();
                return true;
            }
            if (_helpOpen) { CloseHandbook(); return true; }
            if (_settingsOpen) { CloseSettings(); return true; }
            return false;
        }

        /// <summary>Per frame: the back gesture. Android's back button arrives as the Escape key.</summary>
        private void UpdateBack()
        {
            var keyboard = UnityEngine.InputSystem.Keyboard.current;
            if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame) Back();
        }

        /// <summary>True while Settings is the overlay on top (nothing opened over it).</summary>
        private bool SettingsOnTop
        {
            get
            {
                return _settingsOpen && _introPage < 0 && (_app == null || _app.OfflineReport == null) && _storyCard < 0
                       && !_helpOpen && !_creditsOpen && !SaveCodeConfirmOpen;
            }
        }

        // ------------------------------------------------------------------ the gear

        /// <summary>
        /// The gear at the right of the resource bar: an 88 x 88 target (about 44 pt at Normal text,
        /// larger with the text size), the Settings icon with "Settings" as its text alternative.
        /// </summary>
        private void BuildSettingsGear(VisualElement row)
        {
            var gear = new Button(() =>
            {
                if (OverlayOpen) return;
                AudioDirector.Fx(Sfx.Tap);
                OpenSettings();
            }) { name = "settings-open", text = "" };
            gear.AddToClassList("settings-gear");
            gear.tooltip = Strings.T("hud.settings.open");
            var icon = HudIcons.Make(IconId.Settings, GearIcon, HudSkin.Teal, IconTealAccent);
            icon.pickingMode = PickingMode.Ignore;
            icon.AddToClassList("settings-gear-icon");
            gear.Add(icon);
            HudMotion.Pressable(gear);
            row.Add(gear);
        }

        // ------------------------------------------------------------------ the overlay

        /// <summary>
        /// The Settings overlay: a header with the gear icon, a scrolling column of the settings card
        /// (unchanged, with Smooth after Graphics quality), Help (the Handbook), Your game (the save
        /// code, then Start over) and About (the version, credits and licences, and the last start's
        /// timings while the developer details are on), the Editor tools in the Editor, and Close.
        /// </summary>
        private void BuildSettingsOverlay()
        {
            var bg = Add(_modalHost, "modal-bg");
            PadSafe(bg, 0f);
            var modal = Add(bg, "modal settings-modal");
            modal.name = "settings-overlay";

            var head = Add(modal, "row-left settings-head");
            head.pickingMode = PickingMode.Ignore;
            head.style.flexWrap = Wrap.NoWrap;
            OverlayIcon(head, IconId.Settings, HelpTitleIcon);
            Text(head, Strings.T("hud.settings.title"), "h1");

            _settingsToastLabel = Text(modal, "", "settings-toast");
            _settingsToastLabel.name = "settings-toast";
            ShowSettingsToast();

            var content = ModalScroll(modal);
            var scroll = content.GetFirstAncestorOfType<ScrollView>();
            _settingsScroll = scroll;

            BuildSettings(content);   // the settings card, its content and ids unchanged

            var help = Add(content, "inner");
            help.name = "help-card";
            Text(help, Strings.T("hud.settings.help_title"), "h2");
            HandbookButton(help);   // Hud.Help

            var game = Add(content, "inner");
            game.name = "game-card";
            Text(game, Strings.T("hud.settings.game_title"), "h2");
            SaveCodeRows(game);   // Hud.SaveCode (Part B): copy and load
            if (_confirmReset)
            {
                Btn(game, "reset-confirm", Strings.T("hud.about.reset_confirm"), "btn-ghost warn", () =>
                {
                    _confirmReset = false;
                    _settingsOpen = false;
                    _settingsScroll = null;
                    _settingsToastLabel = null;
                    Settings.ResetIntros();
                    _app.StartNewGame();
                    _app.StructureVersion++;
                });
                Btn(game, "reset-cancel", Strings.T("hud.about.keep"), "btn-small btn-primary", () => { _confirmReset = false; _app.StructureVersion++; });
            }
            else Btn(game, "reset", Strings.T("hud.about.reset"), "btn-ghost btn-small", () => { _confirmReset = true; _app.StructureVersion++; });

            BuildAboutCard(content);

            // Developer tools, shown only in the Editor: deliberately left out of the string table.
            if (_app.DebugTools)
            {
                var debug = Add(content, "inner");
                Text(debug, "Editor tools", "h2");
                Btn(debug, "debug-1h", "Pretend I was away for 1 hour", "btn-ghost btn-small", () => _app.DebugSkipAway(3600_000));
                Btn(debug, "debug-8h", "Pretend I was away for 8 hours", "btn-ghost btn-small", () => _app.DebugSkipAway(8 * 3600_000L));
            }

            Btn(modal, "settings-close", Strings.T("hud.common.close"), "btn-primary", CloseSettings);
            OverlayReveal(modal, null, null);   // the entrance once per opening (none in scripted runs or with Reduced motion)

            // A rebuild while it is open (a job finishing, a setting that rebuilds) keeps the scroll.
            float y = _settingsScrollY;
            if (scroll != null && y > 0f)
            {
                scroll.scrollOffset = new Vector2(0f, y);
                scroll.schedule.Execute(() => { if (_settingsScroll == scroll) scroll.scrollOffset = new Vector2(0f, y); }).ExecuteLater(0);
            }
        }

        /// <summary>BuildModal, before it clears the slot: remember where the overlay was scrolled to.</summary>
        private void KeepSettingsScroll()
        {
            if (_settingsOpen && _settingsScroll != null && _settingsScroll.panel != null) _settingsScrollY = _settingsScroll.scrollOffset.y;
        }

        /// <summary>
        /// About: the version line (a button: 7 taps within 1.5 s of each other flip the developer
        /// details), what the credits are, the Credits &amp; licences button, and the last start's
        /// timings only while the developer details are on.
        /// </summary>
        private void BuildAboutCard(VisualElement content)
        {
            var about = Add(content, "inner");
            about.name = "about-card";
            Text(about, Strings.T("hud.about.title"), "h2");
            var version = Btn(about, "about-version", Strings.F("hud.about.version", Application.version), "btn-small btn-ghost about-version", OnVersionTap);
            version.style.alignSelf = Align.FlexStart;
            Text(about, Strings.T("hud.about.text"), "sub");
            CreditsButton(about);   // Hud.Credits
            // How long this start took, step by step: the figures to tune the loading bar from a phone.
            if (Settings.Developer && _app.StartupTotalMs > 0f)
            {
                var startup = Text(about, Strings.F("hud.about.startup", _app.StartupSummary(),
                    (_app.StartupWallMs / 1000f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)), "sub");
                startup.name = "about-startup";
            }
        }

        private void OnVersionTap()
        {
            float now = Time.unscaledTime;
            if (now - _versionTapAt > VersionTapGap) _versionTaps = 0;
            _versionTapAt = now;
            if (++_versionTaps < VersionTapsToFlip) return;
            _versionTaps = 0;
            Settings.Developer = !Settings.Developer;
            Toast(Strings.T(Settings.Developer ? "hud.about.developer_on" : "hud.about.developer_off"));
            _app.StructureVersion++;
        }

        /// <summary>
        /// UpdateToasts while an overlay is up: with Settings on top, the newest waiting message shows
        /// inside it for the usual 3.2 s (the toast stack lies under the overlay).
        /// </summary>
        private void UpdateSettingsToast()
        {
            if (!SettingsOnTop) return;
            if (_pendingToasts.Count > 0)
            {
                _settingsToast = _pendingToasts[_pendingToasts.Count - 1];
                _settingsToastUntil = Time.unscaledTime + 3.2f;
                _pendingToasts.Clear();
            }
            else if (_settingsToast.Length > 0 && Time.unscaledTime >= _settingsToastUntil) _settingsToast = "";
            ShowSettingsToast();
        }

        private void ShowSettingsToast()
        {
            var label = _settingsToastLabel;
            if (label == null) return;
            if (label.text != _settingsToast) label.text = _settingsToast;
            var display = _settingsToast.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            if (label.style.display != display) label.style.display = display;
        }

        // ------------------------------------------------------------------ Command views

        /// <summary>The Command tab's view shown now.</summary>
        public CommandView CommandViewShown { get { return _commandView; } }

        /// <summary>
        /// Shows a view of the Command tab. It sticks until the tab is left; entering the tab again
        /// shows Goals when anything can be claimed, else Station. Asked for just before the tab is
        /// entered (a Next goal, a scripted check), it is the view the tab opens on.
        /// </summary>
        public void ShowCommandView(CommandView view)
        {
            _commandViewChosen = true;
            if (_app.Tab != Tab.Command || !_commandTabBuilt) _commandViewPinned = true;
            if (_commandView == view) return;
            _commandView = view;
            _app.StructureVersion++;
        }

        /// <summary>
        /// BuildSheet, before the sheet key is read: on entering the Command tab (from another tab, or
        /// at start) the view is Goals when anything can be claimed, else Station, unless a view was
        /// asked for just before.
        /// </summary>
        private void CommandViewOnBuild()
        {
            bool on = _app.Tab == Tab.Command;
            if (on && !_commandTabBuilt)
            {
                if (!_commandViewPinned)
                {
                    _commandView = CommandClaimables() > 0 ? CommandView.Goals : CommandView.Station;
                    _commandViewChosen = false;
                }
                _commandViewPinned = false;
            }
            _commandTabBuilt = on;
        }

        /// <summary>
        /// The guide points at a Station-view element ("cmd-galaxy", "cmd-system-N") while Goals is
        /// shown and nobody chose Goals since the tab was entered: show Station so the target exists.
        /// </summary>
        private void GuideCommandView(GuideTarget target)
        {
            if (target == null || target.Kind != GuideKind.Button || target.Button == null) return;
            if (_app.Tab != Tab.Command || _commandView != CommandView.Goals || _commandViewChosen) return;
            if (!StationViewElement(target.Button)) return;
            _commandView = CommandView.Station;
            _app.StructureVersion++;
        }

        /// <summary>True for the ids that live in the Command tab's Station view.</summary>
        private static bool StationViewElement(string name)
        {
            return name == "cmd-galaxy" || name.StartsWith("cmd-system-", StringComparison.Ordinal) || name == "station-card"
                   || name == "act-station-upgrade" || name == "sell-ore" || name == "sell-alloy" || name.StartsWith("mega-", StringComparison.Ordinal);
        }

        /// <summary>
        /// The Station | Goals control under the Command title ("cmd-seg"), built like the Colonies
        /// one: the shown view is marked by its class, its bold face (the other is regular) and, with
        /// the text marks on, in words. Goals carries the count of rewards waiting.
        /// </summary>
        private void BuildCommandSegments(VisualElement sheet)
        {
            var row = Add(sheet, "row seg-row cmd-seg");
            row.name = "cmd-seg";
            CommandSegmentButton(row, "cmd-seg-station", Strings.T("hud.command.seg_station"), CommandView.Station);
            var goals = CommandSegmentButton(row, "cmd-seg-goals", Strings.T("hud.command.seg_goals"), CommandView.Goals);
            var badge = new Label("") { name = "cmd-seg-goals-badge" };
            badge.AddToClassList("tab-badge");
            badge.AddToClassList("seg-badge");
            badge.pickingMode = PickingMode.Ignore;
            int shown = -1;
            float at = 0f;
            _live.Add(() =>
            {
                if (Time.unscaledTime < at) return;
                at = Time.unscaledTime + SegmentBadgeSeconds;
                int n = CommandClaimables();
                if (n == shown) return;
                shown = n;
                if (n <= 0) { badge.RemoveFromHierarchy(); return; }
                badge.text = n > 99 ? "99" : n.ToString(System.Globalization.CultureInfo.InvariantCulture);
                if (badge.parent != goals) goals.Add(badge);
            });
        }

        private Button CommandSegmentButton(VisualElement row, string name, string text, CommandView view)
        {
            bool selected = _commandView == view;
            string label = selected && Settings.StatusMarkers ? Strings.F("hud.buy.selected", text) : text;
            var b = Btn(row, name, label, (selected ? "btn-primary seg-on" : "btn-ghost seg-off") + " btn-small btn-flex seg", () =>
            {
                _commandViewChosen = true;
                if (_commandView == view) return;
                _commandView = view;
                _app.StructureVersion++;
            });
            b.EnableInClassList("seg-last", view == CommandView.Goals);
            // Not by colour alone: the shown view is bold, the other regular.
            if (!selected)
            {
                HudFonts.ApplyBody(b);
                b.style.unityFontStyleAndWeight = FontStyle.Normal;
            }
            return b;
        }

        // ------------------------------------------------------------------ card details

        /// <summary>True when the details ("(i)") of the card <paramref name="cardKey"/> are open.</summary>
        public bool InfoOpen(string cardKey) { return cardKey != null && _infoOpen.Contains(cardKey); }

        /// <summary>
        /// A line that shows only while the details of <paramref name="cardKey"/> are open, outside
        /// that card's body (the research blurbs under each project, for one (i) on the tab).
        /// </summary>
        private Label InfoLine(VisualElement parent, string cardKey, string text, string classes)
        {
            var line = Text(parent, text, classes);
            line.AddToClassList("info-of-" + cardKey);
            line.style.display = InfoOpen(cardKey) ? DisplayStyle.Flex : DisplayStyle.None;
            return line;
        }

        /// <summary>Opens or closes a card's details in place: no rebuild, so the sheet keeps its scroll.</summary>
        private void ToggleInfo(string cardKey, Button toggle, VisualElement icon, VisualElement body)
        {
            bool open = !_infoOpen.Contains(cardKey);
            if (open) _infoOpen.Add(cardKey);
            else _infoOpen.Remove(cardKey);
            var display = open ? DisplayStyle.Flex : DisplayStyle.None;
            body.style.display = display;
            _root.Query(className: "info-of-" + cardKey).ForEach(e => e.style.display = display);
            toggle.EnableInClassList("info-on", open);
            // The shape changes too (an i, then a cross), so the state is not told by colour alone.
            HudIcons.Set(icon, open ? IconId.Close : IconId.Info, HudSkin.Teal, IconTealAccent);
        }

        // ------------------------------------------------------------------ world labels

        /// <summary>
        /// True when the world label <paramref name="labelId"/> ("site&lt;bodyId&gt;_&lt;slot&gt;") is
        /// displayed this frame: in the label set, placed in the free band, and with a plate.
        /// </summary>
        public bool WorldLabelShown(string labelId)
        {
            LabelView view;
            if (labelId == null || !_labels.TryGetValue(labelId, out view)) return false;
            return view.Used && !view.Hidden && view.Root.style.display != DisplayStyle.None && !view.Root.ClassListContains("wl-bare");
        }
    }
}
