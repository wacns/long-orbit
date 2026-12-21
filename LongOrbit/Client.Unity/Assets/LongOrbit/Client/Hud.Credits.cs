using System;
using LongOrbit.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace LongOrbit.Client
{
    /// <summary>
    /// The Credits &amp; licences screen (v0.27.0): the free textures and fonts the game is made with,
    /// opened from the About card of the Settings overlay (v0.32.0), which it covers. It lists the entries of the shipped credits list
    /// (ArtCatalog.Credits, written by tools/pack_art.py) as Textures (CC0) and Fonts (SIL OFL 1.1),
    /// each with its maker and source; a font's Licence button shows the licence text that ships
    /// with it. It shares the overlay slot (Hud.Story) and scrolls, so it fits any screen at any
    /// text size. Only the shared classes (modal, inner, h1, h2, body, sub, btn-small) are used, so
    /// the HUD's restyle applies here too.
    /// </summary>
    public sealed partial class Hud
    {
        [Serializable]
        private sealed class CreditEntry
        {
            public string file, kind, name, author, source, licence, url, licenceText;
        }

        [Serializable]
        private sealed class CreditList
        {
            public CreditEntry[] entries;
        }

        private static CreditList _creditList;
        private static bool _creditListRead;

        private bool _creditsOpen;
        /// <summary>The font entry whose licence text is showing, or null for the list.</summary>
        private CreditEntry _creditsLicence;

        /// <summary>True while the Credits screen covers the HUD.</summary>
        public bool CreditsOpen { get { return _creditsOpen; } }

        /// <summary>Texture and font lines on the Credits screen as last built. Used by the scripted smoke run.</summary>
        public int CreditsEntriesShown()
        {
            var list = _root.Q("credits");
            return list == null ? 0 : list.Query(className: "credit-entry").ToList().Count;
        }

        /// <summary>The credits list shipped with the art, read once; null if it is missing or unreadable.</summary>
        private static CreditList Credits()
        {
            if (_creditListRead) return _creditList;
            _creditListRead = true;
            var asset = Resources.Load<TextAsset>(ArtCatalog.Credits);
            if (asset == null) return null;
            try { _creditList = JsonUtility.FromJson<CreditList>(asset.text); }
            catch (Exception) { _creditList = null; }
            Resources.UnloadAsset(asset);
            if (_creditList != null && _creditList.entries == null) _creditList = null;
            return _creditList;
        }

        /// <summary>The "Credits &amp; licences" button ("credits-open") on the About card of the Settings overlay.</summary>
        private void CreditsButton(VisualElement card)
        {
            Btn(card, "credits-open", Strings.T("hud.credits.button"), "btn-small btn-ghost", () =>
            {
                _creditsOpen = true;
                _creditsLicence = null;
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

            if (_creditsLicence != null) BuildCreditsLicence(modal, content, _creditsLicence);
            else BuildCreditsList(content);

            Btn(modal, "credits-close", Strings.T("hud.credits.close"), "btn-primary", CloseCredits);
        }

        private void BuildCreditsList(VisualElement content)
        {
            Text(content, Strings.T("hud.credits.title"), "h1");
            Text(content, Strings.T("hud.credits.intro"), "sub");
            var list = Credits();
            if (list == null)
            {
                Text(content, Strings.T("hud.credits.unavailable"), "sub warn");
                return;
            }

            var textures = Add(content, "inner");
            Text(textures, Strings.T("hud.credits.textures"), "h2");
            Text(textures, Strings.T("hud.credits.textures_note"), "sub");
            var fonts = Add(content, "inner");
            Text(fonts, Strings.T("hud.credits.fonts"), "h2");
            Text(fonts, Strings.T("hud.credits.fonts_note"), "sub");

            int index = 0;
            foreach (var e in list.entries)
            {
                int i = index++;
                if (e == null) continue;
                bool font = e.kind == "font";
                var section = font ? fonts : textures;
                var name = Text(section, e.name ?? "", "body credit-entry");
                name.style.marginTop = 12;
                string licence = Strings.T(e.licence == "OFL-1.1" ? "hud.credits.ofl" : "hud.credits.cc0");
                Text(section, Strings.F("hud.credits.line", e.author ?? "", e.source ?? "", licence), "sub");
                if (font && !string.IsNullOrEmpty(e.licenceText))
                {
                    var entry = e;
                    var open = Btn(section, "credits-licence-" + i, Strings.T("hud.credits.licence"), "btn-small btn-ghost", () =>
                    {
                        _creditsLicence = entry;
                        _app.StructureVersion++;
                    });
                    open.style.alignSelf = Align.FlexStart;
                }
            }
        }

        private void BuildCreditsLicence(VisualElement modal, VisualElement content, CreditEntry entry)
        {
            Text(content, Strings.F("hud.credits.licence_title", entry.name ?? ""), "h1");
            // The licence is a legal text: shown exactly as it ships, not through the string table.
            var asset = Resources.Load<TextAsset>(entry.licenceText);
            string text = asset != null ? asset.text.Replace("\r\n", "\n") : Strings.T("hud.credits.unavailable");
            if (asset != null) Resources.UnloadAsset(asset);
            var body = Text(content, text, "sub");
            body.name = "credits-licence-text";
            Btn(modal, "credits-back", Strings.T("hud.credits.back"), "btn-small btn-ghost", () =>
            {
                _creditsLicence = null;
                _app.StructureVersion++;
            });
        }

        private void CloseCredits()
        {
            _creditsOpen = false;
            _creditsLicence = null;
            _overlayClosedAt = Time.unscaledTime;
            _app.StructureVersion++;
        }
    }
}
