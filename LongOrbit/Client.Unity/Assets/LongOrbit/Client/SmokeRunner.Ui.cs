using System;
using System.Collections;
using System.Collections.Generic;
using LongOrbit.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace LongOrbit.Client
{
    /// <summary>
    /// v0.27.0 art, the HUD's shots (SmokeRunner.Art runs them after the other tracks'): the map at
    /// rest, a colony world's drawer, a building site's build menu, the Command tab, Larger text
    /// with high contrast, and the loading screen drawn over the HUD. Each is a 1080x1920 HiShot,
    /// taken after the HUD's own entrance and counter motions have settled, and each leaves the
    /// Map tab with nothing selected, the star system that was in view when they began, the usual
    /// system camera and the settings as they were. A world in another system is shown by
    /// switching to that system first, as the orbital section does.
    /// Checks: the resource bar and every tab carry their icons, no text shows a missing key, the
    /// HUD fits at Larger text with high contrast, and the loading preview is whole and on top.
    /// </summary>
    public sealed partial class SmokeRunner
    {
        /// <summary>Long enough for the HUD's entrance (0.18 s) and counter roll (0.4 s) to finish before a shot.</summary>
        private const float UiSettleSeconds = 0.6f;

        private static readonly string[] UiResIcons = { "res-icon-credits", "res-icon-ore", "res-icon-alloy", "res-icon-data" };
        private static readonly string[] UiTabs = { "map", "colonies", "fleet", "research", "command" };

        /// <summary>The star system in view when the HUD shots began; every shot goes back to it.</summary>
        private int _uiView = -1;

        partial void AddUiShots(List<Func<IEnumerator>> shots)
        {
            shots.Add(UiShotStart);
            shots.Add(UiShotColonySheet);
            shots.Add(UiShotBuildMenu);
            shots.Add(UiShotCommand);
            shots.Add(UiShotLargerTextContrast);
            shots.Add(UiShotLoading);
        }

        /// <summary>Back to the plain map: no galaxy, no close-up, the system the shots began in, nothing selected.</summary>
        private IEnumerator UiPlainMap()
        {
            if (_uiView < 0) _uiView = _app.ViewSystem;
            if (_app.GalaxyOpen) _app.CloseGalaxy();
            if (_app.FocusedBody >= 0)
            {
                _app.SelectSlot(-1);
                _app.BackToSystem();
            }
            _app.ClearSelection();
            if (_app.ViewSystem != _uiView) _app.SwitchSystem(_uiView);
            _app.SetTab(Tab.Map);
            _app.ClearSelection();
            _app.World.OnFocusChanged();   // the usual system camera
            yield return new WaitForSecondsRealtime(UiSettleSeconds);
        }

        // ------------------------------------------------------------------ the shots

        /// <summary>The map at rest; the resource bar and the tab bar carry their icons.</summary>
        private IEnumerator UiShotStart()
        {
            var hud = _app.Hud;
            yield return UiPlainMap();
            var root = _app.Document.rootVisualElement;
            var resbar = root.Q(className: "resbar");
            var missingRes = new List<string>();
            foreach (string name in UiResIcons) if (!hud.Has(name) || resbar == null || resbar.Q(name) == null) missingRes.Add(name);
            Check(missingRes.Count == 0, "every resource in the resource bar has its icon" + (missingRes.Count > 0 ? " (missing " + string.Join(", ", missingRes) + ")" : ""));
            var missingTabs = new List<string>();
            foreach (string id in UiTabs)
            {
                var tab = root.Q("tab-" + id);
                if (tab == null || tab.Q("tab-icon-" + id) == null) missingTabs.Add("tab-icon-" + id);
            }
            Check(missingTabs.Count == 0, "every tab has its icon inside its button" + (missingTabs.Count > 0 ? " (missing " + string.Join(", ", missingTabs) + ")" : ""));
            yield return HiShot("hud_start");
            CheckNoMissingKeys("on the map for the HUD shot");
        }

        /// <summary>A colony world's drawer on the map (the rocky world settled in the opening).</summary>
        private IEnumerator UiShotColonySheet()
        {
            int world = UiColonyWorld();
            Check(world >= 0, "a colony world to show in the drawer (" + world + ")");
            if (world < 0) yield break;
            yield return UiViewSystemOf(world);
            _app.SelectBody(world);
            yield return new WaitForSecondsRealtime(UiSettleSeconds);
            Check(_app.SelectedBody == world && _app.Tab == Tab.Map, "the colony world's drawer is open for its HUD shot");
            yield return HiShot("hud_colony_sheet");
            CheckNoMissingKeys("in the colony drawer");
            yield return UiPlainMap();
        }

        /// <summary>An empty building site's build menu, on whichever colony still has one free.</summary>
        private IEnumerator UiShotBuildMenu()
        {
            var hud = _app.Hud;
            int body = -1, slot = -1;
            UiEmptySite(out body, out slot);
            if (body < 0)
            {
                Check(true, "build menu shot skipped: no colony of this run has a free building site");
                yield break;
            }
            yield return UiViewSystemOf(body);
            _app.FocusBody(body);
            _app.SelectSlot(slot);
            yield return new WaitForSecondsRealtime(1.3f);   // the close-up camera, as in the opening's build shots
            bool options = false;
            foreach (FacilityType type in Enum.GetValues(typeof(FacilityType)))
                if (type != FacilityType.None && hud.Has("build-" + type)) options = true;
            Check(_app.SelectedSlot == slot && hud.Has("act-slot-back") && options,
                  "a free site of " + G.BodyName(body) + " shows its build options (site " + (slot + 1) + ")");
            yield return HiShot("hud_build_menu");
            CheckNoMissingKeys("in the build menu");
            yield return UiPlainMap();
        }

        /// <summary>The Command tab at its top.</summary>
        private IEnumerator UiShotCommand()
        {
            var hud = _app.Hud;
            yield return UiPlainMap();
            Check(hud.Click("tab-command"), "the Command tab opens for its HUD shot");
            yield return new WaitForSecondsRealtime(UiSettleSeconds);
            yield return HiShot("hud_command");
            CheckNoMissingKeys("on the Command tab");
            yield return UiPlainMap();
        }

        /// <summary>
        /// A colony drawer at Larger text with high contrast: the layout still fits. Text size, high
        /// contrast and status markers are put back exactly as they were (they are device preferences).
        /// </summary>
        private IEnumerator UiShotLargerTextContrast()
        {
            var hud = _app.Hud;
            TextSize size0 = Settings.TextSize;
            bool contrast0 = Settings.HighContrast, markers0 = Settings.StatusMarkers;
            yield return UiPlainMap();
            int world = UiColonyWorld();
            if (world >= 0)
            {
                yield return UiViewSystemOf(world);
                _app.SelectBody(world);
            }
            Settings.TextSize = TextSize.Larger;
            Settings.HighContrast = true;
            Settings.StatusMarkers = true;
            yield return Frames(4);
            yield return new WaitForSecondsRealtime(UiSettleSeconds);
            Check(hud.TextSizeApplied == TextSize.Larger && hud.HighContrastShown, "Larger text and high contrast are applied for the HUD shot");
            Check(hud.LayoutLooksValid() && hud.LayoutFits(), "the HUD fits at Larger text with high contrast, with a drawer open (" + hud.LayoutSummary() + ")");
            yield return HiShot("hud_larger_text_hc");
            CheckNoMissingKeys("at Larger text with high contrast");

            Settings.TextSize = size0;
            Settings.HighContrast = contrast0;
            Settings.StatusMarkers = markers0;
            yield return Frames(4);
            Check(Settings.TextSize == size0 && Settings.HighContrast == contrast0 && Settings.StatusMarkers == markers0
                  && hud.TextSizeApplied == size0 && hud.HighContrastShown == contrast0, "text size, high contrast and status markers are back as they were");
            yield return UiPlainMap();
        }

        /// <summary>The loading screen drawn complete over the HUD at 64%, on the world-building step.</summary>
        private IEnumerator UiShotLoading()
        {
            yield return UiPlainMap();
            string step = Strings.T(Strings.LoadingStepKey("world"));
            var preview = LoadingScreen.OpenPreview(_app.Document, _app.Logo, 0.64f, step);
            yield return Frames(3);
            Check(preview.Visible && preview.OnTop && preview.LayoutLooksValid() && preview.Percent == 64 && preview.StepText == step && preview.CaughtUp,
                  "the loading screen preview is drawn whole and on top (" + preview.Diagnostics() + ")");
            var missing = preview.FindMissingKeys();
            Check(missing.Count == 0, "no missing string keys on the loading screen preview" + (missing.Count > 0 ? " (" + string.Join(", ", missing) + ")" : ""));
            yield return HiShot("loading");
            preview.ClosePreview();
            yield return Frames(2);
            Check(preview.Removed && _app.Document.rootVisualElement.Q(LoadingScreen.OverlayName) == null && _app.Hud.ModalPicking == PickingMode.Ignore,
                  "the loading screen preview is gone and the HUD takes taps again");
            yield return UiPlainMap();
        }

        /// <summary>Shows the star system a world belongs to (built and framed) before it is selected or focused.</summary>
        private IEnumerator UiViewSystemOf(int bodyId)
        {
            int system = WorldGenerator.SystemOf(bodyId);
            if (_app.ViewSystem == system) yield break;
            _app.SwitchSystem(system);
            _app.SetTab(Tab.Map);
            yield return new WaitForSecondsRealtime(1.0f);
        }

        // ------------------------------------------------------------------ finding things to show

        /// <summary>The rocky world's colony (the first one of the run), else any colony in the system in view, else any colony; -1 if none.</summary>
        private int UiColonyWorld()
        {
            int rocky = BodyOfType(BodyType.Rocky);
            if (rocky >= 0 && G.FindColonyOnBody(rocky) != null) return rocky;
            int any = -1;
            foreach (var c in G.State.Colonies)
            {
                if (WorldGenerator.SystemOf(c.BodyId) == _app.ViewSystem) return c.BodyId;
                if (any < 0) any = c.BodyId;
            }
            return any;
        }

        /// <summary>
        /// An unlocked, empty building site, preferring the system in view and surface colonies:
        /// surface here, orbital here, surface elsewhere, orbital elsewhere.
        /// </summary>
        private void UiEmptySite(out int body, out int slot)
        {
            body = -1;
            slot = -1;
            for (int pass = 0; pass < 4 && body < 0; pass++)
                foreach (var c in G.State.Colonies)
                {
                    bool here = WorldGenerator.SystemOf(c.BodyId) == _app.ViewSystem;
                    if (here != (pass < 2) || G.IsOrbitalColony(c) != (pass % 2 == 1)) continue;
                    int open = G.UnlockedSlots(c);
                    for (int s = 0; s < open; s++)
                        if (G.FindFacility(c, s) == null)
                        {
                            body = c.BodyId;
                            slot = s;
                            return;
                        }
                }
        }
    }
}
