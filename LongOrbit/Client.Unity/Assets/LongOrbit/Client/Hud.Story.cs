using LongOrbit.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace LongOrbit.Client
{
    /// <summary>
    /// The introduction and the story cards (v0.26.0). Everything here shares the one modal slot
    /// with the welcome-back summary and the Handbook; when more than one wants it, the
    /// introduction wins, then the welcome-back summary, then a story card, then the Handbook.
    ///
    /// The introduction (one card since v0.28.0; three before) lies over the live 3D view while the
    /// camera drifts in on the home star: the arrival and the charter together, naming the star and
    /// the first world to survey, with Begin (Close on a replay) and Skip. Begin and Close pull the
    /// camera back out to the usual system view over <see cref="IntroPullSeconds"/> with the HUD
    /// already in place; Skip hands straight over. With Reduced motion the card is a still at its
    /// final framing and the system view comes back at once. The Settings overlay has "Replay the introduction".
    /// Arrival (beat 0) is recorded on Begin or Skip, never on show, so closing the app
    /// mid-introduction shows it again next time. Neither the introduction nor a story card opens
    /// while the HUD's tab reveal card ("reveal-card") is up.
    ///
    /// Story cards are short, one tap to close, never stacked: one at a time, at least 20 seconds
    /// after any overlay closed and 60 after the last card, and never over the route editor or a
    /// confirmation. All of this is off while StoryAuto is false (the scripted checks), unless the
    /// smoke run switches it on for its story section.
    ///
    /// Look (v0.27.0): each card enters with HudMotion.Enter and its body text types itself out
    /// (HudMotion.Typewriter, instant under Reduced motion, at Larger text and in scripted runs),
    /// once per opening: a rebuild of the same card (any StructureVersion change) shows it
    /// complete and still. The introduction marks its place with page dots. Under high contrast
    /// the icons are white, like the text.
    /// </summary>
    public sealed partial class Hud
    {
        /// <summary>
        /// True when the introduction, story cards and briefing notes may appear by themselves.
        /// Init sets it to false in every scripted check, so their pinned screens stay as they were.
        /// </summary>
        public static bool StoryAuto;

        /// <summary>Test hook for the smoke run: story cards ignore their waiting times.</summary>
        public static bool StoryNoWait;

        private const float IntroStarSeconds = 8f, IntroPullSeconds = 2.4f;
        private const float StoryPollSeconds = 0.5f, StoryAfterOverlay = 20f, StoryAfterStory = 60f;

        private bool _openingBegun;
        /// <summary>Introduction card on screen (0: there is one), or -1.</summary>
        private int _introPage = -1;
        private bool _introReplay;
        private float _shotStart, _pullStart;
        /// <summary>True while Begin's pull back to the system view runs (the card has already gone).</summary>
        private bool _introPulling;
        private Vector3 _pullTarget;
        private float _pullYaw, _pullPitch, _pullDistance, _pullLift;
        /// <summary>Story card on screen (a Story beat id), or -1.</summary>
        private int _storyCard = -1;
        private bool _helpOpen;
        private float _overlayClosedAt = -1000f, _storyClosedAt = -1000f, _storyPollAt;
        /// <summary>The safe-area insets ApplySafeArea worked out (left, top, right, bottom), in panel units.</summary>
        private Vector4 _safeInsets;

        /// <summary>Panel units of the small icon beside a card's eyebrow.</summary>
        private const float OverlayIconSize = 28f;
        /// <summary>
        /// Raised each time an introduction card, a story card or the Handbook is opened; the overlay
        /// that has already been revealed for this number is rebuilt without its entrance (see OverlayReveal).
        /// </summary>
        private int _overlayOpening, _overlayRevealed = -1;

        /// <summary>
        /// True while the introduction, the welcome-back summary, a story card, the Handbook, the
        /// credits, Settings or the save-code confirm (v0.32.0) cover the HUD.
        /// </summary>
        public bool OverlayOpen
        {
            get { return _introPage >= 0 || (_app != null && _app.OfflineReport != null) || _storyCard >= 0 || _helpOpen || _creditsOpen || _settingsOpen || SaveCodeConfirmOpen; }
        }

        public bool IntroOpen { get { return _introPage >= 0; } }
        /// <summary>The introduction card on screen (0, the only one since v0.28.0), or -1.</summary>
        public int IntroPage { get { return _introPage; } }
        public int StoryCardShown { get { return _storyCard; } }
        public bool HandbookOpen { get { return _helpOpen; } }
        /// <summary>Whether the overlay slot catches taps (it does only while something is shown in it).</summary>
        public PickingMode ModalPicking { get { return _modalHost.pickingMode; } }

        // ------------------------------------------------------------------ start

        /// <summary>
        /// THE ONE ENTRY POINT. Call once the game has fully started and nothing covers the screen
        /// any more. Opens the introduction if this is a game that has not seen it. A game whose
        /// save was recovered or set aside records Arrival quietly instead, so the recovery message
        /// is seen; the introduction is still in Settings. Does nothing while StoryAuto is false.
        /// Safe to call more than once.
        /// </summary>
        public void BeginOpening()
        {
            if (_openingBegun || _app == null || _app.Game == null) return;
            _openingBegun = true;
            if (!StoryAuto || !Story.IntroDue(G)) return;
            if (_app.RecoveredFromBackup || _app.UnreadableSaveCopy != null)
            {
                G.MarkStory(Story.Arrival);
                return;
            }
            if (FeelTabCardUp()) return;   // UpdateStory opens it once the HUD's tab reveal card has gone
            OpenIntro(false);
        }

        /// <summary>Per frame, before the HUD is rebuilt.</summary>
        private void UpdateStory()
        {
            UpdateFeel();   // Hud.Feel: docking pops and the survey name plate, every frame

            // The opening begins only when GameApp calls BeginOpening(), after the loading screen
            // has gone (GameApp.Startup: Ready); until then the story does nothing.
            if (!_openingBegun) return;

            // Start over makes a new game: it gets the introduction too (after a tab reveal card).
            if (_introPage < 0 && StoryAuto && Story.IntroDue(G) && !FeelTabCardUp()) OpenIntro(false);
            if (_introPage >= 0) DriveIntroCamera();
            else if (_introPulling) DriveIntroPull();

            if (Time.unscaledTime < _storyPollAt) return;
            _storyPollAt = Time.unscaledTime + StoryPollSeconds;
            PollTips();
            PollStory();
        }

        // ------------------------------------------------------------------ introduction

        /// <summary>Replays the introduction from Settings: back to the home system's map first. Changes no saved state.</summary>
        public void ReplayIntro()
        {
            if (_app.GalaxyOpen) _app.CloseGalaxy();
            if (_app.FocusedBody >= 0) _app.BackToSystem();
            if (_app.ViewSystem != 0) _app.SwitchSystem(0);
            _app.SetTab(Tab.Map);
            _app.ClearSelection();
            _helpOpen = false;
            // v0.32.0: the button is in the Settings overlay, which the introduction replaces.
            _settingsOpen = false;
            _confirmReset = false;
            OpenIntro(true);
        }

        private void OpenIntro(bool replay)
        {
            _introReplay = replay;
            _introPulling = false;
            _root.AddToClassList("intro-on");
            _app.Rig.FrameYaw = 0f;   // a close-up left before Start over may have left the planet's spin here
            _introPage = 0;
            _overlayOpening++;
            _shotStart = Time.unscaledTime;
            _labelLayer.style.display = DisplayStyle.None;
            // A cut: straight to the star shot (its final framing with Reduced motion).
            WriteShot(Settings.ReducedMotion ? 1f : 0f);
            _app.Rig.Snap();
            _app.StructureVersion++;
        }

        /// <summary>
        /// Begin (<paramref name="pull"/> on: back out to the system view over IntroPullSeconds),
        /// Close on a replay (the same pull, nothing recorded) or Skip (straight to the system view).
        /// </summary>
        private void CloseIntro(bool begin, bool pull)
        {
            if (_introPage < 0) return;
            bool replay = _introReplay;
            _introPage = -1;
            _introReplay = false;
            _root.RemoveFromClassList("intro-on");
            _labelLayer.style.display = DisplayStyle.Flex;
            var rig = _app.Rig;
            if (pull && !Settings.ReducedMotion)
            {
                // No cut: from the star shot back out to the system view, the HUD already in place.
                _introPulling = true;
                _pullStart = Time.unscaledTime;
                _pullTarget = rig.Target; _pullYaw = rig.Yaw; _pullPitch = rig.Pitch; _pullDistance = rig.Distance; _pullLift = rig.Lift;
            }
            else
            {
                _app.World.OnFocusChanged();
                if (Settings.ReducedMotion) rig.Snap();
            }
            _overlayClosedAt = Time.unscaledTime;
            if (!replay)
            {
                G.MarkStory(Story.Arrival);
                // A game with no progress has nothing to report (reopened a minute or more into the introduction).
                _app.OfflineReport = null;
                _app.Save();
            }
            if (begin) AudioDirector.Fx(Sfx.Confirm);
            _app.StructureVersion++;
        }

        private static float Smooth(float t) { return Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t)); }

        /// <summary>Writes the star shot at <paramref name="u"/> (0 to 1) through its drift.</summary>
        private void WriteShot(float u)
        {
            var rig = _app.Rig;
            rig.Target = Vector3.zero;
            rig.Yaw = Mathf.Lerp(-50f, -30f, u);
            rig.Pitch = Mathf.Lerp(14f, 20f, u);
            rig.Distance = Mathf.Lerp(60f, 48f, u);
            rig.Lift = 0.22f;
        }

        /// <summary>Per frame while the introduction is open. The rig's own easing smooths what is written here.</summary>
        private void DriveIntroCamera()
        {
            float t = Time.unscaledTime - _shotStart;
            WriteShot(Settings.ReducedMotion ? 1f : Smooth(t / IntroStarSeconds));
        }

        /// <summary>
        /// Per frame after Begin or Close: from the star shot back out to the system view. Stops at
        /// once if the player opens a world, the galaxy map or the introduction again meanwhile.
        /// </summary>
        private void DriveIntroPull()
        {
            if (_app.FocusedBody >= 0 || _app.GalaxyOpen || _introPage >= 0) { _introPulling = false; return; }
            float t = Time.unscaledTime - _pullStart;
            float u = Smooth(t / IntroPullSeconds);
            var rig = _app.Rig;
            rig.Target = Vector3.Lerp(_pullTarget, Vector3.zero, u);
            rig.Yaw = Mathf.LerpAngle(_pullYaw, 20f, u);
            rig.Pitch = Mathf.Lerp(_pullPitch, 46f, u);
            rig.Distance = Mathf.Lerp(_pullDistance, 37f, u);
            rig.Lift = Mathf.Lerp(_pullLift, 0.06f, u);
            if (t >= IntroPullSeconds)
            {
                _introPulling = false;
                _app.World.OnFocusChanged();   // the same values, and the usual limits back
            }
        }

        /// <summary>True while the HUD's tab reveal card is up: the introduction and story cards wait for it.</summary>
        private bool FeelTabCardUp()
        {
            return _modalHost != null && _modalHost.Q("reveal-card") != null;
        }

        /// <summary>
        /// The one introduction card: the arrival and the charter (the star and the first world to
        /// survey), the reminder that work carries on (or the expedition-record note on a replay),
        /// then Begin (Close on a replay). Skip sits at the top.
        /// </summary>
        private void BuildIntro()
        {
            var intro = Add(_modalHost, "intro");
            intro.name = "intro";
            intro.pickingMode = PickingMode.Position;   // the camera gestures stay off while it is open
            PadSafe(intro, 28f);

            var top = Add(intro, "intro-top");
            top.pickingMode = PickingMode.Ignore;
            Btn(top, "intro-skip", Strings.T("intro.skip"), "btn-small btn-ghost", () => CloseIntro(false, false));
            Add(intro, "spacer").pickingMode = PickingMode.Ignore;

            var card = Add(intro, "modal intro-card");
            card.name = "intro-card";
            int world = Story.IntroWorld(G);
            // Two sentences each, typed out together: the arrival, then the charter.
            string body = Strings.F("intro.arrival.body", G.SystemName(0)) + "\n"
                          + Strings.F("intro.charter.body", world >= 0 ? G.BodyName(world) : G.SystemName(0));
            OverlayEyebrow(card, Strings.T("story.mission").ToUpperInvariant(), IconId.Star);
            Text(card, Strings.T("intro.arrival.title"), "h1");
            var bodyLabel = Text(card, "", "body intro-body");
            Text(card, Strings.T(_introReplay ? "intro.replay.note" : "intro.charter.note"), "sub good intro-note");

            var row = Add(card, "row intro-row");
            Add(row, "spacer").pickingMode = PickingMode.Ignore;   // the button to the right
            OverlayReveal(card, bodyLabel, body);
            if (_introReplay) Btn(row, "intro-close", Strings.T("intro.close"), "btn-primary intro-button", () => CloseIntro(false, true));
            else Btn(row, "intro-begin", Strings.T("intro.begin"), "btn-primary intro-button", () => CloseIntro(true, true));
        }

        /// <summary>True when the introduction card lies inside the HUD and its top is below 35% of its height. Used by the scripted smoke run.</summary>
        public bool IntroFits()
        {
            var card = _root.Q("intro-card");
            if (card == null || _root.panel == null) return false;
            Rect root = _root.worldBound, c = card.worldBound;
            return c.width > 1f && c.height > 1f && !float.IsNaN(c.y)
                   && c.yMin >= root.yMin + root.height * 0.35f && c.yMax <= root.yMax + 2f
                   && c.xMin >= root.xMin - 2f && c.xMax <= root.xMax + 2f;
        }

        /// <summary>Every text in the overlay slot, joined. Used by the scripted smoke run.</summary>
        public string OverlayText()
        {
            var sb = new System.Text.StringBuilder();
            _modalHost.Query<TextElement>().ForEach(e => { if (!string.IsNullOrEmpty(e.text)) sb.Append(OverlayPlain(e.text)).Append('\n'); });
            return sb.ToString();
        }

        /// <summary>True if a shown label or button in the HUD has exactly this text. Used by the scripted smoke run.</summary>
        public bool ShowsText(string text)
        {
            bool found = false;
            _root.Query<TextElement>().ForEach(e =>
            {
                if (!found && e.text != null && OverlayPlain(e.text) == text && e.resolvedStyle.display != DisplayStyle.None && e.style.display != DisplayStyle.None) found = true;
            });
            return found;
        }

        /// <summary>The hidden-rest marker HudMotion.Typewriter puts in a text while it types it out.</summary>
        private const string OverlayHiddenTag = "<alpha=#00>";

        /// <summary>A text as it reads once fully shown: a typewriter's hidden-rest marker taken out.</summary>
        private static string OverlayPlain(string text)
        {
            int at = text.IndexOf(OverlayHiddenTag, System.StringComparison.Ordinal);
            return at < 0 ? text : text.Remove(at, OverlayHiddenTag.Length);
        }

        // ------------------------------------------------------------------ the cards' look

        /// <summary>
        /// The card's entrance and its body text. On the first build after an opening the card
        /// enters (HudMotion.Enter; not in scripted runs, whose pinned screenshots are taken a few
        /// frames after a card appears) and the body types itself out (HudMotion.Typewriter, which
        /// is instant where it should be). Any later rebuild of the same card shows it complete.
        /// </summary>
        private void OverlayReveal(VisualElement card, Label body, string text)
        {
            bool fresh = _overlayRevealed != _overlayOpening;
            _overlayRevealed = _overlayOpening;
            if (!fresh)
            {
                if (body != null) body.text = text;
                return;
            }
            if (!_app.SmokeMode) HudMotion.Enter(card);
            if (body != null) HudMotion.Typewriter(body, text);
        }

        /// <summary>An eyebrow line led by a small icon: gold and teal, or white under high contrast.</summary>
        private static Label OverlayEyebrow(VisualElement parent, string text, IconId icon)
        {
            var head = Add(parent, "row-left");
            head.pickingMode = PickingMode.Ignore;
            head.style.flexWrap = Wrap.NoWrap;
            OverlayIcon(head, icon, OverlayIconSize);
            var label = Text(head, text, "eyebrow");
            label.style.flexShrink = 1;
            label.style.whiteSpace = WhiteSpace.Normal;
            return label;
        }

        /// <summary>
        /// A two-tone icon with a gap after it: the given tones, else gold and teal; white under high
        /// contrast (set when built, like every inline colour here).
        /// </summary>
        private static VisualElement OverlayIcon(VisualElement parent, IconId id, float px, Color? first = null, Color? second = null)
        {
            bool contrast = Settings.HighContrast;
            Color a = contrast ? Color.white : first ?? OverlaySkin(HudSkin.Gold, new Color32(255, 214, 107, 255));
            Color b = contrast ? Color.white : second ?? OverlaySkin(HudSkin.Teal, new Color32(53, 208, 200, 255));
            var icon = HudIcons.Make(id, px, a, b);
            icon.style.marginRight = 12f;
            parent.Add(icon);
            return icon;
        }

        /// <summary>A HudSkin colour, or the old palette's when the skin has none.</summary>
        private static Color OverlaySkin(Color skin, Color fallback) { return skin.a > 0f ? skin : fallback; }

        // ------------------------------------------------------------------ safe area for overlays

        /// <summary>
        /// The overlay layers fill the whole screen (absolutely positioned, so the root's safe-area
        /// padding does not reach them): pad their content by the insets, plus a margin.
        /// </summary>
        private void PadSafe(VisualElement e, float extra)
        {
            e.style.paddingLeft = _safeInsets.x + extra;
            e.style.paddingTop = _safeInsets.y + extra;
            e.style.paddingRight = _safeInsets.z + extra;
            e.style.paddingBottom = _safeInsets.w + extra;
        }

        /// <summary>Called when the insets change: an overlay already built (the first frame often comes before the layout) takes them at once.</summary>
        private void ApplyOverlayInsets()
        {
            if (_modalHost == null) return;
            _modalHost.Query(className: "intro").ForEach(e => PadSafe(e, 28f));
            _modalHost.Query(className: "modal-bg").ForEach(e => PadSafe(e, 0f));
        }

        // ------------------------------------------------------------------ story cards

        /// <summary>Opens the next story card when it is due and nothing else is in the way.</summary>
        private void PollStory()
        {
            if (!StoryAuto || OverlayOpen || FeelTabCardUp()) return;
            // Only while the route editor or a confirmation is on screen: the flags outlive a tab change.
            bool routeEditor = _routeShip >= 0 && _app.Tab == Tab.Fleet;
            bool resetConfirm = _confirmReset && _settingsOpen;
            bool demolishConfirm = _confirmDemolishSlot >= 0 && _app.Tab == Tab.Map && !_app.GalaxyOpen
                                   && _app.FocusedBody >= 0 && _app.SelectedSlot == _confirmDemolishSlot;
            if (routeEditor || resetConfirm || demolishConfirm) return;
            float now = Time.unscaledTime;
            if (!StoryNoWait && (now - _overlayClosedAt < StoryAfterOverlay || now - _storyClosedAt < StoryAfterStory)) return;
            int beat = Story.NextBeat(G);
            if (beat < 0) return;
            _storyCard = beat;
            _overlayOpening++;
            _app.StructureVersion++;
        }

        private void BuildStoryCard(int id)
        {
            var bg = Add(_modalHost, "modal-bg");
            PadSafe(bg, 0f);
            var modal = Add(bg, "modal");
            modal.name = "story-card";
            var content = ModalScroll(modal);
            string key = Story.BeatKey(id);
            OverlayEyebrow(content, Strings.T("story.mission").ToUpperInvariant(), IconId.Event);
            Text(content, Strings.T(key + ".title"), "h1");
            var body = Text(content, "", "body story-body");
            if (id == Story.Jump && Settings.Guidance) Text(content, Strings.T("story.jump.guide"), "sub story-extra");
            Btn(modal, "story-ok", Strings.T("hud.away.continue"), "btn-primary", () => CloseStoryCard());
            OverlayReveal(modal, body, Strings.F(key + ".body", Story.BeatName(G, id)));
        }

        private void CloseStoryCard()
        {
            if (_storyCard < 0) return;
            G.MarkStory(_storyCard);
            _storyCard = -1;
            _overlayClosedAt = _storyClosedAt = Time.unscaledTime;
            _app.Save();
            _app.StructureVersion++;
        }

        /// <summary>A scrolling column inside a modal, so a long card still fits a short screen at Larger text.</summary>
        private static VisualElement ModalScroll(VisualElement modal)
        {
            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            scroll.verticalScrollerVisibility = ScrollerVisibility.Hidden;
            scroll.style.flexShrink = 1;
            modal.Add(scroll);
            return scroll.contentContainer;
        }
    }
}
