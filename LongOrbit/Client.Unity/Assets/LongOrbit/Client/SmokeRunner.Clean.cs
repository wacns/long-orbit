using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using LongOrbit.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace LongOrbit.Client
{
    /// <summary>
    /// v0.32.0 "Clean deck", in the full run after the closing checks and v0.30's RunVerbs, before the
    /// story's opening (RunClean):
    ///   a. the Command tab's two views: Goals when something can be claimed, Station when nothing
    ///      can; which cards each view holds; shots 39a_command_station and 39b_command_goals;
    ///   b. the gear in the top bar (at least 88 x 88 panel units at Normal text) and the Settings
    ///      overlay it opens: its cards, the Handbook over it, the back gesture and Close; shot
    ///      39c_settings_overlay; the overlay at Larger text with high contrast;
    ///   c. the developer details behind 7 taps on the version line (left on: smoke runs with them);
    ///   d. the details toggle "(i)" of the facility card and of the away rules card, the facility's
    ///      "..." overflow in front of Demolish, and per-second rates on the facility card;
    ///   e. the colony close-up's labels: an empty site shows its label only when it is selected;
    ///   f. the save code: copy, a new game, load the code back (the same game, field for field),
    ///      a damaged code and a code from a newer version refused, and no file written;
    ///   g. Smooth (60 fps): the frame rate rule and the setting's button;
    ///   h. no missing string keys and a valid layout at the end.
    /// Every setting, the tab, the Command view, the sheet and the selections are put back; the game
    /// itself ends as the save code put it back (step f), which is the late game RunStoryOpening expects.
    /// </summary>
    public sealed partial class SmokeRunner
    {
        /// <summary>The gear's least size in panel units at Normal text (a 44 pt hit target on a 1080-wide reference).</summary>
        private const float CleanGearMin = 88f;

        private IEnumerator RunClean()
        {
            var hud = _app.Hud;
            TakeSettings();
            var sheet0 = hud.SheetNow;
            int system0 = _app.ViewSystem;
            var tab0 = _app.Tab;
            var view0 = hud.CommandViewShown;
            try
            {
                // The gear's size and the overlay's first shot are judged at Normal text.
                Settings.TextSize = TextSize.Normal;
                Settings.HighContrast = false;
                Settings.ReducedMotion = false;
                // RunVerbs ends on a game it adopted: a welcome-back card left up would cover everything here.
                if (_app.OfflineReport != null)
                {
                    hud.Click("offline-ok");
                    _app.OfflineReport = null;
                }
                CleanHome();
                yield return Frames(3);

                yield return CleanCommandViews();   // a
                yield return CleanOverlay();        // b
                yield return CleanDeveloper();      // c
                yield return CleanCards();          // d
                yield return CleanLabels();         // e
                yield return CleanSaveCode();       // f
                yield return CleanSmooth();         // g
            }
            finally
            {
                hud.CloseSettings();
                RestoreSettings();
            }

            // h. what is left on screen, and everything put back
            CleanHome();
            if (_app.ViewSystem != system0) _app.SwitchSystem(system0);
            hud.SetSheetState(sheet0);
            if (tab0 == Tab.Command)
            {
                _app.SetTab(Tab.Command);
                yield return OnCommandView(view0);
            }
            else _app.SetTab(tab0);
            _app.World.OnFocusChanged();
            _app.StructureVersion++;
            yield return Frames(4);
            Check(!hud.SettingsOpen && !hud.SaveCodeConfirmShown && !hud.OverlayOpen, "after the v0.32.0 checks no overlay is left open");
            Check(Settings.TextSize == _textSize0 && Settings.HighContrast == _contrast0 && Settings.ReducedMotion == _motion0 && Settings.Smooth == _smooth0,
                  "text size, high contrast, reduced motion and Smooth are back as they were after the v0.32.0 checks");
            Check(Settings.Developer, "the developer details stay on for the rest of the scripted run");
            Check(hud.LayoutLooksValid(), "HUD has a valid layout after the v0.32.0 checks");
            CheckNoMissingKeys("after the v0.32.0 checks");
            // The story's first shots follow: the banners and toasts of this section (Collect all, the
            // developer details, the save code; toasts held under the overlay show once it closes) go first.
            yield return HandsOnBannersGone(10f);
            yield return new WaitForSecondsRealtime(3.5f);
        }

        /// <summary>The plain home-system overview on the Map tab, nothing selected, no overlay.</summary>
        private void CleanHome()
        {
            var hud = _app.Hud;
            hud.CloseSettings();
            if (_app.GalaxyOpen) _app.CloseGalaxy();
            if (_app.FocusedBody >= 0)
            {
                _app.SelectSlot(-1);
                _app.BackToSystem();
            }
            if (_app.ViewSystem != 0) _app.SwitchSystem(0);
            _app.SetTab(Tab.Map);
            _app.ClearSelection();
        }

        /// <summary>True when every one of <paramref name="names"/> is in the HUD (<paramref name="present"/>) or none of them is.</summary>
        private bool CleanAll(bool present, params string[] names)
        {
            var hud = _app.Hud;
            foreach (string n in names) if (hud.Has(n) != present) return false;
            return true;
        }

        /// <summary>The names among <paramref name="names"/> that are (present) or are not (absent) in the HUD, for a check's message.</summary>
        private string CleanList(bool present, params string[] names)
        {
            var hud = _app.Hud;
            var sb = new StringBuilder();
            foreach (string n in names)
                if (hud.Has(n) == present) sb.Append(sb.Length > 0 ? ", " : "").Append(n);
            return sb.Length > 0 ? sb.ToString() : "none";
        }

        // ------------------------------------------------------------------ a. the Command tab's views

        private IEnumerator CleanCommandViews()
        {
            var hud = _app.Hud;
            CleanHome();
            yield return Frames(2);

            int waiting = hud.CommandWaiting;
            Check(hud.Click("tab-command"), "the Command tab opens");
            yield return Frames(2);   // the view is chosen as the tab is built
            if (waiting > 0)
            {
                Check(hud.CommandViewShown == CommandView.Goals, "with " + waiting + " rewards to claim the Command tab opens on its Goals view (" + hud.CommandViewShown + ")");
                Check(hud.Click("collect-all"), "Collect all claims them from the Goals view");
                yield return Frames(3);
                Check(hud.CommandWaiting == 0, "nothing is left to claim (" + hud.CommandWaiting + ")");
                _app.SetTab(Tab.Map);
                yield return Frames(2);
                Check(hud.Click("tab-command"), "the Command tab opens again");
                yield return Frames(2);
            }
            else Check(true, "the Goals-first opening is checked in RunFeelRewards here: nothing is left to claim at this point of the run");
            Check(hud.CommandViewShown == CommandView.Station, "with nothing to claim the Command tab opens on its Station view (" + hud.CommandViewShown + ")");
            Check(hud.Has("cmd-seg") && hud.Has("cmd-seg-station") && hud.Has("cmd-seg-goals"), "the Command tab has its Station and Goals control");

            string[] station = { "station-card", "cmd-stock-card", "sell-ore", "cmd-away-card", "cmd-systems-card", "cmd-galaxy" };
            string[] notStation = { "empire-card", "collect-all", "settings-card", "help-open", "about-startup" };
            Check(CleanAll(true, station), "the Station view holds the station, stock and sell, away rules and systems cards (missing: " + CleanList(false, station) + ")");
            Check(CleanAll(false, notStation), "the Station view has no Empire card, no Collect all, and no Settings, Handbook or About (found: " + CleanList(true, notStation) + ")");
            CheckNoMissingKeys("in the Command tab's Station view");
            yield return CheckSceneBudget("system view under the Command tab's Station view");
            yield return Shot("39a_command_station");

            Check(hud.Click("cmd-seg-goals"), "the Goals button of the Command tab can be pressed");
            yield return Frames(2);
            Check(hud.CommandViewShown == CommandView.Goals && hud.Has("empire-card") && !hud.Has("station-card"),
                  "the Goals view holds the Empire card and not the station card (" + hud.CommandViewShown + ")");
            Check(!hud.Has("settings-card") && !hud.Has("help-open"), "the Goals view has no Settings card and no Handbook button");
            yield return Frames(4);
            Check(hud.CommandViewShown == CommandView.Goals, "the chosen view stays while the tab is open");
            CheckNoMissingKeys("in the Command tab's Goals view");
            yield return CheckSceneBudget("system view under the Command tab's Goals view");
            yield return Shot("39b_command_goals");

            Check(hud.Click("cmd-seg-station"), "the Station button of the Command tab can be pressed");
            yield return Frames(2);
            Check(hud.CommandViewShown == CommandView.Station && hud.Has("station-card") && !hud.Has("empire-card"), "the Station button goes back to the Station view");
            CleanHome();
            yield return Frames(2);
        }

        // ------------------------------------------------------------------ b. the gear and the Settings overlay

        private IEnumerator CleanOverlay()
        {
            var hud = _app.Hud;
            CleanHome();
            yield return Frames(2);
            var inv = System.Globalization.CultureInfo.InvariantCulture;

            var gear = hud.Element("settings-open");
            var tabs = hud.Element("tab-map");
            Rect g = gear != null ? gear.worldBound : new Rect();
            Rect t = tabs != null ? tabs.worldBound : new Rect();
            Check(gear is Button && hud.Shown("settings-open"), "the gear (settings-open) is a button in the HUD at all times");
            Check(g.width >= CleanGearMin - 0.5f && g.height >= CleanGearMin - 0.5f,
                  "the gear is at least " + CleanGearMin + " x " + CleanGearMin + " panel units at Normal text (" + g.width.ToString("0", inv) + " x " + g.height.ToString("0", inv) + ")");
            Check(gear != null && tabs != null && g.yMax < t.yMin * 0.3f, "the gear is in the top bar (bottom " + g.yMax.ToString("0", inv) + ", tab bar at " + t.yMin.ToString("0", inv) + ")");
            Check(!hud.SettingsOpen && !hud.Has("settings-overlay"), "Settings is closed before the gear is pressed");

            Check(hud.Click("settings-open"), "the gear can be pressed");
            yield return Frames(2);   // the overlay is built on a later frame
            Check(hud.SettingsOpen && hud.OverlayOpen && hud.ModalPicking == PickingMode.Position, "the gear opens Settings over the HUD, catching taps");
            string[] parts = { "settings-overlay", "settings-close", "settings-card", "set-smooth", "help-card", "help-open", "game-card", "savecode-card",
                               "reset", "about-card", "about-version", "credits-open" };
            Check(CleanAll(true, parts), "the Settings overlay holds Settings (with Smooth), Help, Your game (with the save code and Start over) and About (missing: "
                  + CleanList(false, parts) + ")");
            string[] kept = { "set-sound", "set-fx-up", "set-amb-up", "set-music-up", "set-motion", "set-quality", "set-guidance", "intro-replay",
                              "set-text-size", "set-contrast", "set-markers", "set-calm" };
            Check(CleanAll(true, kept), "the Settings card kept every control it had (missing: " + CleanList(false, kept) + ")");
            CheckNoMissingKeys("in the Settings overlay");
            yield return CheckSceneBudget("Settings overlay");
            yield return Shot("39c_settings_overlay");

            // The Handbook opens over it and goes back to it.
            Check(hud.Click("help-open"), "the Handbook opens from the Settings overlay");
            yield return Frames(3);
            Check(hud.HandbookOpen && hud.SettingsOpen && hud.Has("handbook"), "the Handbook shows over Settings");
            Check(hud.Click("help-close"), "Close leaves the Handbook");
            yield return Frames(2);
            Check(!hud.HandbookOpen && hud.SettingsOpen && hud.Has("settings-overlay"), "closing the Handbook goes back to Settings");

            // The back gesture closes it, and so does its Close button.
            Check(hud.Back() && !hud.SettingsOpen, "the back gesture (Escape, Android back) closes Settings");
            yield return Frames(2);
            Check(!hud.Has("settings-overlay") && !hud.OverlayOpen && hud.ModalPicking == PickingMode.Ignore, "with Settings closed the overlay slot lets taps through");
            Check(!hud.Back(), "with nothing open the back gesture closes nothing");
            yield return OpenSettings();
            Check(hud.SettingsOpen && hud.Click("settings-close") && !hud.SettingsOpen, "the Close button closes Settings");
            yield return Frames(2);
            Check(!hud.Has("settings-overlay"), "the overlay is gone after Close");

            // At Larger text with high contrast the overlay still lays out.
            Settings.TextSize = TextSize.Larger;
            Settings.HighContrast = true;
            yield return OpenSettings();
            yield return Frames(4);
            var overlay = hud.Element("settings-overlay");
            var close = hud.Element("settings-close");
            Rect o = overlay != null ? overlay.worldBound : new Rect();
            Rect c = close != null ? close.worldBound : new Rect();
            float width = hud.PanelWidth;
            Check(hud.TextSizeApplied == TextSize.Larger && hud.HighContrastShown && hud.LayoutLooksValid(), "HUD has a valid layout with Settings open at Larger text with high contrast");
            Check(overlay != null && o.width > 100f && o.height > 100f && close != null && c.width > 1f && c.xMin >= -1f && c.xMax <= width + 1f && c.yMin >= -1f,
                  "at Larger text the Settings overlay and its Close button are on screen (overlay " + o.width.ToString("0", inv) + " x " + o.height.ToString("0", inv)
                  + ", close at " + c.xMin.ToString("0", inv) + "," + c.yMin.ToString("0", inv) + " of width " + width.ToString("0", inv) + ")");
            CheckNoMissingKeys("in the Settings overlay at Larger text");
            hud.CloseSettings();
            Settings.TextSize = TextSize.Normal;
            Settings.HighContrast = false;
            yield return Frames(4);
        }

        // ------------------------------------------------------------------ c. the developer details

        private IEnumerator CleanDeveloper()
        {
            var hud = _app.Hud;
            Settings.Developer = false;   // memory only in a scripted run (Settings.MemoryOnly)
            yield return OpenSettings();
            Check(!Settings.Developer && hud.Has("about-version") && !hud.Has("about-startup"), "with the developer details off, About shows no start-up timings");
            int pressed = 0;
            for (int i = 0; i < 7; i++) if (hud.Click("about-version")) pressed++;
            Check(pressed == 7 && Settings.Developer, "seven taps on the version line turn the developer details on (" + pressed + " taps)");
            hud.CloseSettings();
            yield return Frames(2);
            yield return OpenSettings();
            Check(hud.Has("about-startup"), "with the developer details on, About shows the start-up timings");
            CheckNoMissingKeys("in About with the developer details");
            hud.CloseSettings();
            yield return Frames(2);
        }

        // ------------------------------------------------------------------ d. details toggles and the overflow

        /// <summary>A built facility that makes something per second (Extractor first), in the home system first; null when none.</summary>
        private Facility CleanRateFacility(out Colony colony)
        {
            colony = null;
            var order = new[] { FacilityType.Extractor, FacilityType.Refinery, FacilityType.Laboratory, FacilityType.Harvester };
            for (int pass = 0; pass < 2; pass++)
                foreach (var type in order)
                    foreach (var c in G.State.Colonies)
                    {
                        if ((WorldGenerator.SystemOf(c.BodyId) == 0) != (pass == 0)) continue;
                        foreach (var f in c.Facilities)
                            if (f.Type == type && f.Level >= 1)
                            {
                                colony = c;
                                return f;
                            }
                    }
            return null;
        }

        private int CleanFacilityCount()
        {
            int n = 0;
            foreach (var c in G.State.Colonies) n += c.Facilities.Count;
            return n;
        }

        /// <summary>Every text under the element's parent (the open sheet's content), one per line.</summary>
        private string CleanSheetText(string inside)
        {
            var e = _app.Hud.Element(inside);
            var sheet = e != null ? e.parent : null;
            var sb = new StringBuilder();
            if (sheet != null) sheet.Query<TextElement>().ForEach(t => sb.Append(t.text).Append('\n'));
            return sb.ToString();
        }

        private IEnumerator CleanCards()
        {
            var hud = _app.Hud;
            CleanHome();
            Colony colony;
            var f = CleanRateFacility(out colony);
            Check(f != null, "a built facility with a rate for the card checks");
            if (f == null) yield break;
            int body = colony.BodyId, slot = f.Slot, facilities0 = CleanFacilityCount();
            yield return UiViewSystemOf(body);
            _app.FocusBody(body);
            yield return new WaitForSecondsRealtime(1.3f);
            _app.SelectSlot(slot);
            yield return Frames(2);
            string what = Strings.FacilityName(f.Type) + " on " + G.BodyName(body);

            // The facility card's details are behind its (i).
            Check(hud.Has("info-facility") && !hud.Shown("info-body-facility") && !hud.InfoOpen("facility"),
                  "the " + what + " card has a details button and its details are hidden at first");
            Check(hud.Click("info-facility"), "the facility card's details button can be pressed");
            yield return Frames(2);
            Check(hud.InfoOpen("facility") && hud.Shown("info-body-facility"), "the details show after a press");
            _app.SetTab(Tab.Fleet);
            yield return Frames(2);
            _app.SetTab(Tab.Map);
            yield return Frames(2);
            Check(_app.SelectedSlot == slot && hud.InfoOpen("facility") && hud.Shown("info-body-facility"), "the details stay open after switching to another tab and back");
            CheckNoMissingKeys("with the facility card's details open");
            Check(hud.Click("info-facility"), "a second press on the details button");
            yield return Frames(2);
            Check(!hud.InfoOpen("facility") && !hud.Shown("info-body-facility"), "a second press hides the details again");

            // Demolish waits behind the "..." overflow, with its confirm unchanged.
            Check(hud.Has("act-more") && !hud.Has("act-demolish") && !hud.Has("act-demolish-confirm"), "the facility card shows a ... button and no Demolish");
            Check(hud.Click("act-more"), "the ... button can be pressed");
            yield return Frames(2);
            Check(hud.Has("act-demolish") && !hud.Has("act-demolish-confirm"), "Demolish shows only after the ... button, still asking to confirm");
            Check(CleanFacilityCount() == facilities0 && G.FindFacility(colony, slot) != null, "nothing was demolished (" + CleanFacilityCount() + " facilities)");

            // Rates per second (Format.PerSecond), never per minute.
            string text = CleanSheetText("act-slot-back");
            string firstLine = text.Length > 0 ? text.Replace('\n', ' ') : "";
            if (firstLine.Length > 160) firstLine = firstLine.Substring(0, 160) + "...";
            Check(text.Length > 0 && text.IndexOf("/min", StringComparison.Ordinal) < 0 && text.IndexOf("/s", StringComparison.Ordinal) >= 0,
                  "the " + what + " card gives its rate per second, not per minute (\"" + firstLine + "\")");

            _app.SelectSlot(-1);
            _app.BackToSystem();
            yield return Frames(2);

            // The away rules card's explanation is behind its (i) too.
            _app.SetTab(Tab.Command);
            yield return OnCommandView(CommandView.Station);
            hud.ScrollTo("cmd-away-card");
            Check(hud.Has("info-command-away") && !hud.Shown("info-body-command-away") && !hud.InfoOpen("command-away"),
                  "the away rules card has a details button and its details are hidden at first");
            Check(hud.Click("info-command-away"), "the away rules card's details button can be pressed");
            yield return Frames(2);
            Check(hud.InfoOpen("command-away") && hud.Shown("info-body-command-away"), "the away rules show after a press");
            CheckNoMissingKeys("with the away rules card's details open");
            Check(hud.Click("info-command-away"), "a second press on the away rules details button");
            yield return Frames(2);
            Check(!hud.InfoOpen("command-away") && !hud.Shown("info-body-command-away"), "a second press hides the away rules again");
            CleanHome();
            yield return Frames(2);
        }

        // ------------------------------------------------------------------ e. labels in the close-up

        private IEnumerator CleanLabels()
        {
            var hud = _app.Hud;
            CleanHome();
            yield return Frames(2);
            int body, slot;
            UiEmptySite(out body, out slot);
            Check(body >= 0, "a colony with an empty building site for the label check");
            if (body < 0) yield break;
            yield return UiViewSystemOf(body);
            _app.FocusBody(body);
            yield return new WaitForSecondsRealtime(1.3f);

            // Of that colony's empty sites, the one nearest the camera (never behind the planet) that
            // the guide does not point at (the guide's target keeps its label).
            var colony = G.FindColonyOnBody(body);
            var guide = hud.GuideNow;
            Vector3 camAt = _app.Cam.transform.position;
            float best = float.MaxValue;
            for (int s = 0; colony != null && s < G.UnlockedSlots(colony); s++)
            {
                if (G.FindFacility(colony, s) != null) continue;
                if (guide.Kind == GuideKind.Site && guide.Id == body && guide.Slot == s) continue;
                float d = Vector3.Distance(camAt, _app.World.SitePosition(body, s));
                if (d < best) { best = d; slot = s; }
            }
            string id = "site" + body + "_" + slot;
            _app.SelectSlot(-1);
            yield return Frames(3);
            Check(!hud.WorldLabelShown(id), "an empty site that is not selected shows its ring only, no label (" + id + ")");
            _app.SelectSlot(slot);
            yield return Frames(3);
            Check(hud.WorldLabelShown(id), "the same site shows its label once it is selected (" + id + ")");
            CheckNoMissingKeys("in the colony close-up with a site selected");
            _app.SelectSlot(-1);
            yield return Frames(2);
            CleanHome();
            yield return Frames(2);
        }

        // ------------------------------------------------------------------ f. the save code

        /// <summary>The save files in the folder a full run's save would go to: name, size and time written, or "none".</summary>
        private static string CleanSaveFiles()
        {
            try
            {
                string dir = Application.persistentDataPath;
                if (!Directory.Exists(dir)) return "none";
                var names = new List<string>(Directory.GetFiles(dir, "longorbit_save*"));
                names.Sort(StringComparer.Ordinal);
                var sb = new StringBuilder();
                foreach (string n in names)
                {
                    var info = new FileInfo(n);
                    sb.Append(info.Name).Append(' ').Append(info.Length).Append(' ').Append(info.LastWriteTimeUtc.Ticks).Append("; ");
                }
                return sb.Length > 0 ? sb.ToString() : "none";
            }
            catch (Exception e) { return "unreadable (" + e.Message + ")"; }
        }

        private IEnumerator CleanSaveCode()
        {
            var hud = _app.Hud;
            CleanHome();
            yield return Frames(2);
            string files0 = CleanSaveFiles();
            long seed0 = G.State.UniverseSeed;

            // --- copy: the code is made from the game as it is in this frame
            yield return OpenSettings();
            Check(hud.Has("set-savecode-copy") && hud.Has("set-savecode-field") && hud.Has("set-savecode-paste") && hud.Has("set-savecode-load"),
                  "Your game has Copy save code, the code field, Paste and Load save code");
            string json0 = JsonUtility.ToJson(G.State);
            string fpLive = StateFingerprint.Of(G.State);
            Check(hud.Click("set-savecode-copy"), "Copy save code can be pressed");
            string code = _app.LastExportedSaveCode ?? "";
            var saved = JsonUtility.FromJson<GameState>(json0);
            string fp0 = saved != null ? StateFingerprint.Of(saved) : "";
            Check(code.StartsWith(SaveCode.Prefix, StringComparison.Ordinal) && code.Length > 100,
                  "the save code starts with " + SaveCode.Prefix + " (" + code.Length + " characters for " + json0.Length + " characters of save)");
            hud.CloseSettings();
            yield return Frames(2);

            // --- a new game, then the code loaded back
            _app.StartNewGame();
            yield return Frames(3);
            Check(G.State.UniverseSeed != seed0, "Start over made a new game (seed " + seed0 + " -> " + G.State.UniverseSeed + ")");
            yield return OpenSettings();
            hud.SaveCodeField = code;
            Check(hud.Click("set-savecode-load"), "Load save code can be pressed with the code in the field");
            yield return Frames(2);
            Check(hud.SaveCodeConfirmShown && hud.Has("savecode-confirm") && hud.Has("savecode-diff") && hud.Has("savecode-confirm-ok") && hud.Has("savecode-confirm-cancel"),
                  "loading asks first, with what changes (now and in the code) and both answers");
            Check(hud.SaveCodeErrorText.Length == 0, "a good code shows no error (\"" + hud.SaveCodeErrorText + "\")");
            CheckNoMissingKeys("in the save code confirm");
            Check(hud.Click("savecode-confirm-ok"), "Load it can be pressed");
            yield return Frames(3);
            if (_app.OfflineReport != null) hud.Click("offline-ok");
            string imported = _app.ImportedFingerprint ?? "";
            Check(imported.Length > 0 && imported == fp0, "the game loaded from the code is field for field the game it was copied from ("
                  + HandsOnFirstDifference(fp0, imported) + (fpLive == fp0 ? "; the save JSON is also field for field the live state)"
                                                                            : "; the live state differs from its save JSON, " + HandsOnFirstDifference(fpLive, fp0) + ")"));
            Check(G.State.UniverseSeed == seed0, "the game from the code is back (seed " + G.State.UniverseSeed + ")");
            Check(!hud.SettingsOpen && !hud.SaveCodeConfirmShown, "Settings and the confirm close once the code is loaded");

            // --- a damaged code is refused and changes nothing
            var game1 = _app.Game;
            yield return OpenSettings();
            hud.SaveCodeField = SaveCode.Prefix + "abc:00000000";
            Check(hud.Click("set-savecode-load"), "Load save code can be pressed with a damaged code");
            yield return Frames(2);
            string checksum = Strings.T("hud.savecode.err.checksum");
            Check(hud.SaveCodeErrorText == checksum && hud.TextIn("set-savecode-error", null) == checksum && !hud.SaveCodeConfirmShown,
                  "a damaged code is refused with \"" + hud.SaveCodeErrorText + "\" and no confirm");
            Check(ReferenceEquals(_app.Game, game1) && G.State.UniverseSeed == seed0, "the damaged code changed nothing");

            // --- a code from a newer version is refused and changes nothing
            var copy = JsonUtility.FromJson<GameState>(JsonUtility.ToJson(G.State));
            copy.SaveVersion = SaveMigration.CurrentVersion + 1;
            hud.SaveCodeField = SaveCode.Encode(JsonUtility.ToJson(copy));
            Check(hud.Click("set-savecode-load"), "Load save code can be pressed with a code from a newer version");
            yield return Frames(2);
            string newer = Strings.T("hud.savecode.err.newer");
            Check(hud.SaveCodeErrorText == newer && !hud.SaveCodeConfirmShown, "a code from a newer version is refused with \"" + hud.SaveCodeErrorText + "\"");
            Check(ReferenceEquals(_app.Game, game1) && G.State.UniverseSeed == seed0, "the newer code changed nothing");
            CheckNoMissingKeys("with a save code error");
            hud.SaveCodeField = "";
            hud.CloseSettings();
            yield return Frames(2);

            string files1 = CleanSaveFiles();
            Check(files1 == files0, "no save file was written by the save code checks (the full run plays in memory; " + files1 + ")");
            CleanHome();
            yield return Frames(2);
        }

        // ------------------------------------------------------------------ g. Smooth (60 fps)

        private IEnumerator CleanSmooth()
        {
            var hud = _app.Hud;
            Check(GameApp.TargetFrameRate(true, false, true, false, 0.5f) == 60, "Smooth: a phone runs at 60 fps while touched");
            Check(GameApp.TargetFrameRate(true, false, true, false, 2.5f) == 30, "Smooth: and at 30 fps once 2 s have passed without a touch");
            Check(GameApp.TargetFrameRate(true, false, true, true, 5f) == 20, "Smooth: at 20 fps when idle in Calm mode");
            Check(GameApp.TargetFrameRate(true, false, false, false, 0f) == 30, "Smooth off: a phone runs at 30 fps as before, even while touched");
            Check(GameApp.TargetFrameRate(false, false, true, true, 0f) == 60, "a desktop runs at 60 fps whatever Smooth and Calm mode say");
            Check(GameApp.TargetFrameRate(false, true, false, false, 0f) == 30, "a desktop on Low graphics runs at 30 fps");
            _app.NoteInteraction();
            Check(_app.SecondsSinceInput >= 0f && _app.SecondsSinceInput < 1f, "a noted touch counts as input for Smooth (" + _app.SecondsSinceInput.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " s)");
            yield return Frames(3);
            int expected = GameApp.TargetFrameRate(Application.isMobilePlatform, Settings.Quality == GraphicsQuality.Low, Settings.Smooth, Settings.CalmMode, _app.SecondsSinceInput);
            Check(Application.targetFrameRate == expected, "the app runs at the rule's frame rate (" + Application.targetFrameRate + ", rule " + expected + ")");

            bool smooth0 = Settings.Smooth;
            yield return OpenSettings();
            Check(hud.Has("set-smooth") && hud.Click("set-smooth") && Settings.Smooth != smooth0, "the Smooth (60 fps) button switches Smooth");
            yield return Frames(2);
            Check(hud.Click("set-smooth") && Settings.Smooth == smooth0, "a second press puts Smooth back as it was");
            CheckNoMissingKeys("on the Settings card with Smooth");
            hud.CloseSettings();
            yield return Frames(2);
        }
    }
}
