namespace LongOrbit.Core
{
    /// <summary>
    /// Accessibility text (v0.15.0): the Settings card's text size, contrast and status marker
    /// buttons, the marks put before world labels so status is not told by colour alone, the
    /// words after coloured values, and the reasons shown under buttons that cannot be pressed yet.
    /// </summary>
    public static partial class Strings
    {
        private static void AddAccessibility(StringTable t)
        {
            // Settings card
            t.Add("hud.settings.text_size", "Text size: {0}")
             .Add("hud.settings.size.normal", "Normal")
             .Add("hud.settings.size.large", "Large")
             .Add("hud.settings.size.larger", "Larger")
             .Add("hud.settings.contrast", "High contrast: {0}")
             .Add("hud.settings.markers", "Status markers: {0}")
             .Add("hud.settings.markers_note", "Marks labels that need you with \u00BB and good news with *.");

            // Marks before a world label. Only Latin-1 characters: the default UI font has no check
            // mark or triangle glyphs. A right-to-left table would use "\u00AB " for the action mark.
            t.Add("hud.marker.action", "\u00BB ")
             .Add("hud.marker.good", "* ");

            // Words after values whose colour says high or low.
            t.Add("hud.value.high", "{0} (high)")
             .Add("hud.value.low", "{0} (low)");

            // Why a button cannot be pressed yet.
            t.Add("hud.reason.credits", "Not enough credits yet.")
             .Add("hud.reason.alloy", "Not enough alloy at the station yet.")
             .Add("hud.reason.data", "Not enough research data yet.")
             .Add("hud.reason.credits_alloy", "Not enough credits or alloy yet.")
             .Add("hud.reason.alloy_data", "Not enough alloy or research data yet.")
             .Add("hud.reason.build_menu", "Greyed-out choices cost more than you have right now.")
             .Add("hud.reason.research_busy", "Another project is under way. Research runs one project at a time.");
        }
    }
}
