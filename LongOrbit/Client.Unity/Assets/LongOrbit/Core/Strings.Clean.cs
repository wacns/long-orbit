using System.Collections.Generic;

namespace LongOrbit.Core
{
    /// <summary>
    /// Text of v0.32.0 "Clean deck": the Command tab's Station and Goals views, the Settings overlay
    /// behind the gear (Help, Your game, About and the developer details), the per-card details
    /// toggle and overflow button, the Smooth (60 fps) setting and the save code (copy, load,
    /// confirm and its errors). ASCII only, no exclamation marks, no apostrophes.
    /// </summary>
    public static partial class Strings
    {
        /// <summary>
        /// Every key shown by default in a card body (one line each). StringsTests.CardLinesFitOneLine
        /// checks that each English value fits 44 characters after formatting with the longest
        /// arguments of <see cref="CardLineSamples"/>. Explanations live in *.info keys, with no limit.
        /// </summary>
        public static readonly string[] CardLineKeys = new string[0];

        /// <summary>The longest arguments each template of <see cref="CardLineKeys"/> is shown with (key to arguments).</summary>
        public static readonly Dictionary<string, object[]> CardLineSamples = new Dictionary<string, object[]>();

        private static void AddClean(StringTable t)
        {
            // fmt.per_second ("{0}/s") is already in the table since v0.28.0 (AddFeel); Format.PerSecond uses it.

            // The Command tab's two views.
            t.Add("hud.command.seg_station", "Station")
             .Add("hud.command.seg_goals", "Goals");

            // The Settings overlay behind the gear in the top bar.
            t.Add("hud.settings.open", "Settings")
             .Add("hud.settings.help_title", "Help")
             .Add("hud.settings.game_title", "Your game")
             .Add("hud.settings.smooth", "Smooth (60 fps): {0}")
             .Add("hud.settings.smooth_note", "60 frames a second while you touch the screen and for 2 seconds after, slower when idle to save battery.");

            // About: the version line (7 taps flip the developer details) and the toggle toasts.
            t.Add("hud.about.version", "Version {0}")
             .Add("hud.about.developer_on", "Developer details on")
             .Add("hud.about.developer_off", "Developer details off");

            // Cards: the details toggle in the header and the overflow button.
            t.Add("hud.card.info", "Details")
             .Add("hud.card.more", "...");

            // The save code: copy, load, the confirm with its before and after summary, and the errors.
            t.Add("hud.savecode.title", "Save code")
             .Add("hud.savecode.info", "Copy your game as a code to keep it safe or move it to another phone. No account, and nothing is sent anywhere.")
             .Add("hud.savecode.copy", "Copy save code")
             .Add("hud.savecode.copied", "Save code copied")
             .Add("hud.savecode.load", "Load save code")
             .Add("hud.savecode.paste", "Paste")
             .Add("hud.savecode.field_hint", "Paste a save code here")
             .Add("hud.savecode.confirm_title", "Load this game?")
             .Add("hud.savecode.confirm_text", "Your current game is kept as a backup on this phone.")
             .Add("hud.savecode.col_now", "Now")
             .Add("hud.savecode.col_code", "In the code")
             .Add("hud.savecode.row_credits", "Credits")
             .Add("hud.savecode.row_station", "Station level")
             .Add("hud.savecode.row_colonies", "Colonies")
             .Add("hud.savecode.row_systems", "Systems")
             .Add("hud.savecode.row_time", "Since the start")
             .Add("hud.savecode.confirm_ok", "Load it")
             .Add("hud.savecode.confirm_cancel", "Keep my game")
             .Add("hud.savecode.loaded", "Save code loaded")
             .Add("hud.savecode.err.empty", "Paste a save code first.")
             .Add("hud.savecode.err.prefix", "That is not a Long Orbit save code.")
             .Add("hud.savecode.err.checksum", "This code is damaged or cut short. Copy it again.")
             .Add("hud.savecode.err.corrupt", "This code could not be read.")
             .Add("hud.savecode.err.newer", "This code is from a newer version of Long Orbit.")
             .Add("hud.savecode.err.unreadable", "This code does not hold a game this version can load.");
        }
    }
}
