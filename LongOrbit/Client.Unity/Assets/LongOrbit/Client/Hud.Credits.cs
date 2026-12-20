using LongOrbit.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace LongOrbit.Client
{
    /// <summary>
    /// The Credits &amp; licences screen (v0.27.0): the free textures and fonts the game is made with,
    /// opened from the Settings card. It shares the overlay slot (Hud.Story) and scrolls, so it fits
    /// any screen at any text size.
    /// </summary>
    public sealed partial class Hud
    {
        private bool _creditsOpen;

        /// <summary>True while the Credits screen covers the HUD.</summary>
        public bool CreditsOpen { get { return _creditsOpen; } }

        /// <summary>The "Credits &amp; licences" button at the end of the Settings card.</summary>
        private void CreditsButton(VisualElement card)
        {
            Btn(card, "credits-open", Strings.T("hud.credits.button"), "btn-small btn-ghost", () =>
            {
                _creditsOpen = true;
                _app.StructureVersion++;
            });
        }

        private void BuildCredits()
        {
            var bg = Add(_modalHost, "modal-bg");
            PadSafe(bg, 0f);
            var modal = Add(bg, "modal");
            modal.name = "credits";
            var content = ModalScroll(modal);
            Text(content, Strings.T("hud.credits.title"), "h1");
            Text(content, Strings.T("hud.credits.intro"), "sub");

            Btn(modal, "credits-close", Strings.T("hud.credits.close"), "btn-primary", CloseCredits);
        }

        private void CloseCredits()
        {
            _creditsOpen = false;
            _overlayClosedAt = Time.unscaledTime;
            _app.StructureVersion++;
        }
    }
}
