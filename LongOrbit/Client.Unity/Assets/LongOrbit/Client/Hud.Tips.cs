using LongOrbit.Core;
using UnityEngine.UIElements;

namespace LongOrbit.Client
{
    /// <summary>
    /// Briefing notes (v0.26.0): six one-time notes that explain what the opening's waits are
    /// about. A note sits at the top of the bottom sheet, which already scrolls and has a height
    /// cap, so the layout never grows; it never blocks a tap. One at a time, only with Guidance on,
    /// and it goes away by itself once its job is done (Story.RetireTips) or when "Got it" is
    /// pressed. It carries the word BRIEFING and the Info icon, so it is not told apart by colour
    /// alone. A new note enters once (HudMotion.Enter); rebuilds of the sheet show it still.
    /// </summary>
    public sealed partial class Hud
    {
        /// <summary>The note in the sheet as last built, or 0.</summary>
        private int _tipBuilt;
        /// <summary>The note that last made its entrance, so a rebuilt sheet does not replay it; 0 when none is up.</summary>
        private int _tipEntered;

        /// <summary>The briefing note on screen, or 0. Used by the scripted smoke run.</summary>
        public int TipShown { get { return _tipBuilt; } }

        /// <summary>Which place the bottom sheet shows now, for the notes.</summary>
        private TipPlace TipPlaceNow()
        {
            switch (_app.Tab)
            {
                case Tab.Fleet: return TipPlace.Fleet;
                case Tab.Research: return TipPlace.Research;
                case Tab.Command: return TipPlace.Command;
                case Tab.Colonies: return TipPlace.None;
                default:
                    if (_app.GalaxyOpen) return TipPlace.None;
                    if (_app.FocusedBody >= 0) return TipPlace.Colony;
                    if (_app.SelectedAnomaly >= 0) return TipPlace.None;
                    return _app.SelectedBody >= 0 ? TipPlace.WorldDrawer : TipPlace.None;
            }
        }

        /// <summary>The note that belongs in the sheet now, or 0.</summary>
        private int TipNow()
        {
            if (!StoryAuto || !Settings.Guidance || OverlayOpen) return 0;
            return Story.TipFor(G, TipPlaceNow());
        }

        /// <summary>Called by Sheet() as the first child of every sheet's content.</summary>
        private void BuildTip(VisualElement content)
        {
            int id = TipNow();
            _tipBuilt = id;
            bool fresh = id != _tipEntered;
            _tipEntered = id;
            if (id == 0) return;
            var note = Add(content, "inner card-brief");
            note.name = "tip-card";
            OverlayEyebrow(note, Strings.T("tip.eyebrow"), IconId.Info);
            Text(note, Strings.T(Story.TipKey(id)), "body tip-text");
            var ok = Btn(note, "tip-ok", Strings.T("tip.ok"), "btn-small btn-ghost", () =>
            {
                G.MarkTip(id);
                _app.StructureVersion++;
            });
            ok.style.alignSelf = Align.FlexStart;
            // Not in scripted runs: their screenshot of the note is taken a few frames after it appears.
            if (fresh && !_app.SmokeMode) HudMotion.Enter(note);
        }

        /// <summary>
        /// Twice a second: retire notes whose job is done, and rebuild the sheet only when the note
        /// that belongs there changed (a first ore sale makes the selling note appear).
        /// </summary>
        private void PollTips()
        {
            if (!StoryAuto) return;
            Story.RetireTips(G);
            if (TipNow() != _tipBuilt) _app.StructureVersion++;
        }
    }
}
