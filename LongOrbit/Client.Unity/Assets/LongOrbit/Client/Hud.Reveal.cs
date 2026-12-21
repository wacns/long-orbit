using System.Collections.Generic;
using LongOrbit.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace LongOrbit.Client
{
    /// <summary>
    /// Staged reveals (v0.28.0): what a new player has no use for yet stays out of sight until it
    /// matters, and the moment it opens up gets one card.
    ///
    /// Every rule is a pure function of the game state (nothing is saved), so an old save shows
    /// at once everything it already used, and Start over hides it all again:
    ///   - the Research tab: any colony has a Laboratory (built or under construction), or there is
    ///     data enough for the cheapest project that can start, a finished project or one under way,
    ///     or the guide points at the tab (the first survey's data alone is not enough for a project);
    ///   - the Megaprojects card on the Command tab: megaprojects open (Game.MegaprojectsUnlocked,
    ///     the station level in the config), or any stage started or done;
    ///   - Colony focus: a second colony, a focus already chosen anywhere, or the guide points at it;
    ///   - Grow to Settlement (act-tier): alloy delivered, a colony past Outpost, or the guide points at it.
    /// Map, Colonies, Fleet and Command are always shown. A hidden tab keeps its button and name
    /// (style.display None), so nothing that looks it up breaks.
    ///
    /// The reveal card ("reveal-card" in the overlay slot, with "reveal-ok") opens only when the
    /// Research tab or the Megaprojects card turns from hidden to shown while the game runs: never
    /// on load, after a new game or Start over, after time away (a welcome-back summary or a long
    /// gap between frames) or in the scripted checks (unless a check asks for it, RevealsInSmoke).
    /// It waits while the introduction, a story card, the Handbook or any other overlay is up.
    ///
    /// v0.29.0 uses the same card once for a save brought up from before v0.29.0 that had built
    /// something (Game.RulesNoteDue, saved): it says that levels 5 and 10 are breakpoints and that
    /// levels 2 to 4 give a little less, so a lower income after the update is explained. It
    /// shows on load too (after any welcome-back summary), and closing it clears the flag for good.
    /// </summary>
    public sealed partial class Hud
    {
        private const int RevealResearch = 0, RevealMega = 1, RevealRules = 2;
        /// <summary>A gap between frames longer than this (seconds) is time away: the rules are read again without a card.</summary>
        private const float RevealAwayGap = 1.5f;
        /// <summary>Frames a queued reveal waits, so a survey name plate started by the same claim is up first.</summary>
        private const int RevealSettleFrames = 3;
        private int _revealQueuedFrame;

        private readonly bool[] _revealWas = new bool[2];
        private bool _revealBaseline;
        private Game _revealGame;
        private float _revealLastFrame;
        private readonly List<int> _revealQueue = new List<int>();
        /// <summary>The reveal card on screen (RevealResearch or RevealMega), or -1.</summary>
        private int _revealShowing = -1;
        private int _revealEntered = -1;
        private bool _megaShownBuilt;
        private string _gateGuideButton;

        /// <summary>Test hook for the scripted checks: a reveal may open its card in a smoke run.</summary>
        public bool RevealsInSmoke { get; set; }

        /// <summary>True while the reveal card is on screen.</summary>
        public bool RevealOpen { get { return _revealShowing >= 0 && _modalHost != null && _modalHost.Q("reveal-card") != null; } }

        // ------------------------------------------------------------------ the rules

        private string GuideButtonNow { get { return _guide != null && _guide.Kind == GuideKind.Button ? _guide.Button : null; } }

        /// <summary>
        /// The Research tab is shown: a laboratory anywhere (any level, or being built), research done
        /// or under way, data enough for a first project (NextGoals.ResearchShown), or the guide's target.
        /// </summary>
        public bool ResearchTabShown()
        {
            var g = G;
            if (g == null) return true;
            return NextGoals.ResearchShown(g) || GuideButtonNow == "tab-research";
        }

        /// <summary>The Megaprojects card is on the Command tab: megaprojects open (the station level Core asks for), or any stage started or done.</summary>
        public bool MegaCardShown()
        {
            var g = G;
            return g == null || g.MegaprojectsUnlocked() || g.MegaStagesTotal() > 0 || g.ActiveMegaproject() != null;
        }

        /// <summary>Colony focus is offered: a second colony, any focus already chosen, or the guide points at a focus button.</summary>
        private bool FocusOffered()
        {
            var g = G;
            if (g.State.Colonies.Count >= 2) return true;
            foreach (var c in g.State.Colonies) if (c.Focus != Focus.None) return true;
            string b = GuideButtonNow;
            return b != null && b.StartsWith("focus-", System.StringComparison.Ordinal);
        }

        /// <summary>Grow to the next tier is offered: alloy delivered, this or any colony past Outpost, or the guide points at it.</summary>
        private bool TierOffered(Colony colony)
        {
            var g = G;
            if (g.State.Stats.AlloyDelivered > 0 || (colony != null && colony.Tier > 1)) return true;
            foreach (var c in g.State.Colonies) if (c.Tier > 1) return true;
            return GuideButtonNow == "act-tier";
        }

        /// <summary>
        /// True if the named element is in the HUD and drawn: it and every parent displayed, and it
        /// not hidden with visibility (inherited, so its own resolved value covers its parents).
        /// Used by the scripted smoke run.
        /// </summary>
        public bool Shown(string name)
        {
            var e = _root.Q(name);
            if (e == null || e.panel == null) return false;
            if (e.style.visibility == Visibility.Hidden || e.resolvedStyle.visibility == Visibility.Hidden) return false;
            for (var p = e; p != null; p = p.parent)
                if (p.resolvedStyle.display == DisplayStyle.None || p.style.display == DisplayStyle.None) return false;
            return true;
        }

        // ------------------------------------------------------------------ per frame

        /// <summary>One of the _always actions: tab visibility, the reveal transitions and the reveal card's turn.</summary>
        private void UpdateReveals()
        {
            if (_app == null || _app.Game == null) return;
            bool research = ResearchTabShown(), mega = MegaCardShown();
            ApplyTabVisibility(research);

            float now = Time.unscaledTime;
            bool away = _revealBaseline && now - _revealLastFrame > RevealAwayGap;
            _revealLastFrame = now;
            // The first look, a different game (new game, Start over) or time away set the baseline quietly.
            bool quiet = !_revealBaseline || !ReferenceEquals(_revealGame, _app.Game) || away || _app.OfflineReport != null
                         || (_app.SmokeMode && !RevealsInSmoke);
            if (!quiet)
            {
                if (research && !_revealWas[RevealResearch]) QueueReveal(RevealResearch);
                if (mega && !_revealWas[RevealMega]) QueueReveal(RevealMega);
            }
            _revealWas[RevealResearch] = research;
            _revealWas[RevealMega] = mega;
            _revealBaseline = true;
            _revealGame = _app.Game;
            // The note on the v0.29.0 levels for an older save: on load as well, never in the scripted checks unless asked.
            // v0.31.0: not while a Refit waits for its card, which carries the note (Hud.Refit).
            if (_app.Game.RulesNoteDue && _app.PendingRefit == null && (!_app.SmokeMode || RevealsInSmoke)) QueueReveal(RevealRules);

            // The Command tab gains or loses its Megaprojects card.
            if (mega != _megaShownBuilt && _app.Tab == Tab.Command) _app.StructureVersion++;
            _megaShownBuilt = mega;

            // A guide target the gates held back (focus, grow) is put in by one rebuild, so the guide finds it.
            string target = GuideButtonNow;
            if (target != _gateGuideButton)
            {
                _gateGuideButton = target;
                if (target != null && (target.StartsWith("focus-", System.StringComparison.Ordinal) || target == "act-tier") && _root.Q(target) == null)
                    _app.StructureVersion++;
            }

            TryShowReveal();
        }

        private void QueueReveal(int kind)
        {
            if (_revealShowing == kind || _revealQueue.Contains(kind)) return;
            _revealQueue.Add(kind);
            _revealQueuedFrame = Time.frameCount;
        }

        /// <summary>
        /// The next waiting reveal takes the overlay slot once nothing else is using it. It also lets
        /// a survey's name plate (Hud.Feel) finish first: the first home survey brings the data that
        /// opens the Research tab, and the card would otherwise cover that survey's reveal. The plate
        /// starts a frame or two after the claim (the world notices the new look in its LateUpdate),
        /// hence the few frames of settling.
        /// </summary>
        private void TryShowReveal()
        {
            if (_revealShowing >= 0 || _revealQueue.Count == 0) return;
            if (OverlayOpen || IntroOpen || StoryCardShown >= 0 || HandbookOpen) return;
            if (Time.frameCount - _revealQueuedFrame < RevealSettleFrames || FeelPlateBody >= 0) return;
            // v0.30.0: a reveal card never covers a live Transient (at most 25 s) or its payout (6 s).
            // A cache offer does not hold it back: that can stay up for hours.
            if (VerbsShown)
            {
                var transient = G.CurrentTransient();
                if ((transient.Live && !transient.FromCache) || G.CatchInFlight) return;
            }
            int kind = _revealQueue[0];
            _revealQueue.RemoveAt(0);
            // A rule that turned false again meanwhile (Start over) has nothing to show.
            if (!(kind == RevealResearch ? ResearchTabShown() : kind == RevealMega ? MegaCardShown() : _app.Game.RulesNoteDue && _app.PendingRefit == null)) return;
            _revealShowing = kind;
            _app.StructureVersion++;
        }

        /// <summary>Shows or hides the Research tab's button. Map, Colonies, Fleet and Command are always shown.</summary>
        private void ApplyTabVisibility(bool research)
        {
            var b = _tabButtons[(int)Tab.Research];
            if (b == null) return;
            var show = research ? DisplayStyle.Flex : DisplayStyle.None;
            if (b.style.display != show) b.style.display = show;
        }

        // ------------------------------------------------------------------ the card

        /// <summary>The reveal card in the overlay slot: an icon, what opened up in one sentence, and one button.</summary>
        private void BuildReveal(int kind)
        {
            _modalHost.pickingMode = PickingMode.Position;
            var bg = Add(_modalHost, "modal-bg");
            PadSafe(bg, 0f);
            var card = Add(bg, "modal reveal-card");
            card.name = "reveal-card";
            ShadowUnder(bg, card);
            HudSkin.Decorate(card, SkinPart.GradientSurface, ModalSheen);
            bool first = _revealEntered != kind, rules = kind == RevealRules;
            _revealEntered = kind;
            if (first)
            {
                if (!Still) HudMotion.Enter(card);
                // The note on the new levels is news, not a reward: a plain sound.
                AudioDirector.Fx(rules ? Sfx.Confirm : Sfx.Reward);
            }
            var glyph = HudIcons.Make(kind == RevealResearch ? IconId.Research : rules ? IconId.Info : IconId.Megaproject, 96f, HudSkin.Teal, IconTealAccent);
            glyph.AddToClassList("reveal-icon");
            card.Add(glyph);
            if (!rules) Text(card, Strings.T("hud.reveal.eyebrow"), "eyebrow reveal-eyebrow");
            string key = kind == RevealResearch ? "hud.reveal.research" : rules ? "hud.rules_note" : "hud.reveal.mega";
            Text(card, Strings.T(key + ".title"), "h1 reveal-title");
            Text(card, Strings.T(key + ".text"), "body reveal-text");
            Btn(card, "reveal-ok", Strings.T(rules ? "hud.rules_note.ok" : "hud.reveal.ok"), "btn-primary reveal-ok", () =>
            {
                if (rules) _app.Game.DismissRulesNote();
                _revealShowing = -1;
                _revealEntered = -1;
                _app.StructureVersion++;
            });
        }
    }
}
