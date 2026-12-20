namespace LongOrbit.Core
{
    /// <summary>
    /// The Credits &amp; licences screen (v0.27.0), opened from the Settings card: the free textures
    /// and fonts the game is made with, who made them and under which licence. The names, authors
    /// and sources themselves come from the credits list shipped with the art (credits.json); the
    /// font licence is shown as its own text, unchanged.
    /// </summary>
    public static partial class Strings
    {
        private static void AddCredits(StringTable t)
        {
            t.Add("hud.credits.button", "Credits & licences")
             .Add("hud.credits.title", "Credits & licences")
             .Add("hud.credits.intro", "Long Orbit is painted with free textures and set in free fonts. Thank you to the people who made them.")
             .Add("hud.credits.close", "Close")
             .Add("hud.credits.licence", "Licence")
             .Add("hud.credits.back", "Back to the credits")
             .Add("hud.credits.textures", "Textures")
             .Add("hud.credits.textures_note", "Public domain (CC0 1.0). No credit is required; they are credited here with thanks.")
             .Add("hud.credits.fonts", "Fonts")
             .Add("hud.credits.fonts_note", "SIL Open Font License 1.1. The licence text is shipped with the game.")
             .Add("hud.credits.line", "{0}, {1} \u00B7 {2}")
             .Add("hud.credits.cc0", "CC0 1.0")
             .Add("hud.credits.ofl", "SIL Open Font License 1.1")
             .Add("hud.credits.licence_title", "Licence of {0}")
             .Add("hud.credits.unavailable", "The credits list could not be read.");
        }
    }
}
