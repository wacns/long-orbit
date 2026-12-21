using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using LongOrbit.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace LongOrbit.Client
{
    /// <summary>
    /// v0.27.0 art: the full run's art section, played just before the story cards. Each art track
    /// adds its own shots in its own file (SmokeRunner.Planets, .Space, .Hardware, .Ui) by
    /// implementing one of the partial methods below; a shot is any coroutine, typically one that
    /// frames something and calls <see cref="HiShot"/>. Every shot must leave the view as it found
    /// it: the Map tab, nothing selected, the usual system camera. Then the Credits screen.
    /// </summary>
    public sealed partial class SmokeRunner
    {
        /// <summary>Planet close-ups (implemented in SmokeRunner.Planets).</summary>
        partial void AddPlanetShots(List<Func<IEnumerator>> shots);

        /// <summary>Sky, stars, galaxy and the post-processing look (implemented in SmokeRunner.Space).</summary>
        partial void AddSpaceShots(List<Func<IEnumerator>> shots);

        /// <summary>Ships, the station and colonies (implemented in SmokeRunner.Hardware).</summary>
        partial void AddHardwareShots(List<Func<IEnumerator>> shots);

        /// <summary>The HUD (implemented in SmokeRunner.Ui).</summary>
        partial void AddUiShots(List<Func<IEnumerator>> shots);

        /// <summary>The art section: every track's shots in a fixed order, then the Credits screen.</summary>
        private IEnumerator RunArtShots()
        {
            CheckArtLoaded();
            var shots = new List<Func<IEnumerator>>();
            AddPlanetShots(shots);
            AddSpaceShots(shots);
            AddHardwareShots(shots);
            AddUiShots(shots);
            foreach (var shot in shots) yield return shot();
            yield return RunCredits();
        }

        /// <summary>
        /// The detail layers are loaded and bound, all 6 terrain and 3 hull layers, unless -noart
        /// asked for the procedural look, in which case nothing is bound and the reason is recorded.
        /// No shader may need them, so without this check a broken load would pass unseen.
        /// </summary>
        private void CheckArtLoaded()
        {
            if (ArtCatalog.Disabled)
            {
                Check(!ArtCatalog.Ready && ArtCatalog.FallbackReason != null && Shader.GetGlobalFloat(ArtCatalog.ArtReadyId) == 0f,
                      "with -noart the detail layers stay unloaded (" + ArtSummary() + ")");
                return;
            }
            Check(ArtCatalog.Ready && ArtCatalog.Terrain != null && ArtCatalog.Terrain.depth == ArtCatalog.TerrainLayers
                  && ArtCatalog.Hull != null && ArtCatalog.Hull.depth == ArtCatalog.HullLayers
                  && Shader.GetGlobalFloat(ArtCatalog.ArtReadyId) == 1f && Shader.GetGlobalTexture(ArtCatalog.TerrainArrId) == ArtCatalog.Terrain,
                  "the detail layers are loaded and bound (" + ArtSummary() + ")");
        }

        /// <summary>"ready, terrain 6 x 1024 BC7, hull 3 x ..., 21 MB" or why not: for the result file.</summary>
        private static string ArtSummary()
        {
            if (!ArtCatalog.Ready) return "not ready: " + (ArtCatalog.FallbackReason ?? "not loaded");
            var t = ArtCatalog.Terrain;
            var h = ArtCatalog.Hull;
            return "ready, terrain " + t.depth + " x " + t.width + " " + t.format + " (" + t.mipmapCount + " mips), hull " + h.depth + " x " + h.width + " " + h.format
                   + ", " + (ArtCatalog.TextureBytes() / 1024) + " KB";
        }

        /// <summary>
        /// A high-resolution capture for judging the art: art_&lt;name&gt;.png at twice the window
        /// size (1080x1920 from the 540x960 smoke window), after 3 frames, then 3 more frames.
        /// </summary>
        private IEnumerator HiShot(string name)
        {
            yield return Frames(3);
            ScreenCapture.CaptureScreenshot(Path.Combine(OutputDir, "art_" + name + ".png"), 2);
            yield return Frames(3);
        }

        /// <summary>The Credits &amp; licences screen, opened from the Settings overlay (v0.32.0; the Settings card before), and back.</summary>
        private IEnumerator RunCredits()
        {
            var hud = _app.Hud;
            _app.SetTab(Tab.Command);
            _app.ClearSelection();
            yield return OnCommandView(CommandView.Station);
            yield return OpenSettings();
            hud.ScrollTo("credits-open");
            Check(hud.Click("credits-open"), "Credits & licences is in the Settings overlay");
            yield return Frames(3);
            Check(hud.CreditsOpen && hud.Has("credits") && hud.ModalPicking == PickingMode.Position, "the Credits screen is showing");
            CheckNoMissingKeys("on the Credits screen");
            // 9 detail textures and 4 fonts ship (credits.json); each has a line.
            Check(hud.CreditsEntriesShown() >= 13, "the Credits screen lists every shipped texture and font (" + hud.CreditsEntriesShown() + ")");
            yield return Shot("32_credits");
            yield return HiShot("credits");

            string licenceButton = null;
            for (int i = 0; i < 64 && licenceButton == null; i++) if (hud.Has("credits-licence-" + i)) licenceButton = "credits-licence-" + i;
            Check(licenceButton != null && hud.Click(licenceButton), "a font's Licence button is on the Credits screen");
            yield return Frames(3);
            Check(hud.Has("credits-licence-text") && hud.OverlayText().IndexOf("SIL OPEN FONT LICENSE", StringComparison.OrdinalIgnoreCase) >= 0,
                  "the font licence text is shown in full");
            CheckNoMissingKeys("on the licence page");
            yield return Shot("32b_credits_licence");
            Check(hud.Click("credits-back"), "Back returns from the licence to the credits list");
            yield return Frames(2);
            Check(hud.CreditsOpen && hud.CreditsEntriesShown() >= 13, "the credits list is showing again");
            Check(hud.Click("credits-close"), "Close leaves the Credits screen");
            yield return Frames(2);
            Check(!hud.CreditsOpen && hud.SettingsOpen, "closing the Credits screen goes back to the Settings overlay it was opened from");
            hud.CloseSettings();
            yield return Frames(2);
            Check(!hud.OverlayOpen && hud.ModalPicking == PickingMode.Ignore, "the overlay slot lets taps through again after the Credits screen and Settings close");
            _app.SetTab(Tab.Map);
            _app.ClearSelection();
            _app.StructureVersion++;
            yield return Frames(3);
        }
    }
}
