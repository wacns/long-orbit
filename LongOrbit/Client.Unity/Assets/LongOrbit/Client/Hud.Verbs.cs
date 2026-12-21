using System;
using System.Collections.Generic;
using LongOrbit.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace LongOrbit.Client
{
    /// <summary>
    /// The verb dock (v0.30.0): the Transient catch chip, the Drift Cache button, the Overdrive ring
    /// and its Fire control, the Overdrive vignette, the peek strip's catch pill, the coach marks and
    /// the scene launch ring. Element names: "verb-dock", "transient-catch" (classes catch-chip,
    /// catch-chip--golden, catch-chip--calm), "drift-caches", "od-tap", "od-ring" (the Button itself),
    /// "od-vignette", "peek-catch", "coach" (class coach) with its button "coach-ok", and "launch-ring".
    ///
    /// The dock is built once in Init inside the spacer (absolutely placed at its bottom right, two
    /// rows: the catch chip over the cache button, Fire and the ring) and only shown, hidden and
    /// re-labelled afterwards, every frame from UpdateVerbs; sheet rebuilds never touch it. Text is
    /// rebuilt only when what it says changes (the countdown once a second), the ring is repainted
    /// only when its filled notches, charges, state or hold progress change, and the catch range (a
    /// side run of the economy) is read once per appearance.
    ///
    /// The dock steps aside while an overlay is up, while the sheet is Full and when the spacer is
    /// too short for it (Larger text); then the peek strip's catch pill carries a live Transient.
    ///
    /// Sizes are panel units at the 1080-wide reference, where 88 units is the house touch target
    /// (about 44 pt): the design's dock sizes (chip 56, cache 48, Fire 48 x 72, ring 64, launch
    /// ring 96 pt) are in points, so they are doubled here.
    ///
    /// In scripted runs nothing here is shown unless a check turns it on (<see cref="VerbsInSmoke"/>,
    /// <see cref="LaunchRingInSmoke"/>), so every pinned shot stays as it was.
    /// </summary>
    public sealed partial class Hud
    {
        /// <summary>Set by a scripted check to show the verbs in a smoke run (they are hidden there otherwise).</summary>
        public static bool VerbsInSmoke;

        /// <summary>Set by a scripted check to show the scene launch ring in a smoke run.</summary>
        public static bool LaunchRingInSmoke;

        /// <summary>True when the verbs may show: always in play, and in a smoke run only when a check asks.</summary>
        public bool VerbsShown { get { return _app != null && (!_app.SmokeMode || VerbsInSmoke); } }

        /// <summary>The verb dock is on screen (it is allowed and at least one of its controls shows).</summary>
        public bool VerbDockShown
        {
            get { return _dockAllowed && _verbDock != null && _verbDock.panel != null && (Displayed(_catchChip) || Displayed(_cacheButton) || Displayed(_odRing)); }
        }

        /// <summary>The catch chip ("transient-catch") is on screen and offers a catch (not the "on its way" line).</summary>
        public bool CatchChipShown { get { return Displayed(_catchChip) && !_chipFlying; } }

        /// <summary>The peek strip's catch pill ("peek-catch") is on screen.</summary>
        public bool PeekCatchShown { get { return _peekCatchWanted && Displayed(_peekCatch) && _peek != null && _peek.resolvedStyle.display != DisplayStyle.None; } }

        /// <summary>The Drift Cache button ("drift-caches") is on screen.</summary>
        public bool CacheChipShown { get { return Displayed(_cacheButton); } }

        /// <summary>The Overdrive ring ("od-ring") is on screen.</summary>
        public bool OverdriveRingShown { get { return Displayed(_odRing); } }

        /// <summary>The Overdrive vignette ("od-vignette") is on screen.</summary>
        public bool OverdriveVignetteShown { get { return _odVignette != null && _odVignette.panel != null && _odVignette.style.display == DisplayStyle.Flex; } }

        /// <summary>The catch chip is in its Calm mode look (no slide, no countdown).</summary>
        public bool CatchChipCalm { get { return Displayed(_catchChip) && _catchChip.ClassListContains("catch-chip--calm"); } }

        /// <summary>
        /// The catch chip offers a catch and a tap at its centre reaches it: nothing pickable (a coach
        /// mark, a card) is drawn over it. Used by the scripted smoke run (v0.30.1).
        /// </summary>
        public bool CatchChipTakesTaps
        {
            get
            {
                if (!CatchChipShown || _catchChip.panel == null) return false;
                Rect b = _catchChip.worldBound;
                if (float.IsNaN(b.width) || b.width < 1f) return false;
                for (var e = _catchChip.panel.Pick(b.center); e != null; e = e.parent)
                    if (e == _catchChip) return true;
                return false;
            }
        }

        /// <summary>A Golden Derelict banner is on screen.</summary>
        public bool GoldenBannerShown { get { return BannerShown && _bannerCss != null && _bannerCss.Contains("banner--golden"); } }

        /// <summary>The scene launch ring ("launch-ring") is on screen.</summary>
        public bool LaunchRingShown { get { return _launchRingShown; } }

        /// <summary>
        /// The ring as the guide sees it: <see cref="LaunchRingShown"/>, except that a ring hidden only
        /// because the ship left the free band still counts for <see cref="LaunchRingGuideGraceSeconds"/>,
        /// so the guide's line cannot flip between the ring and the Fleet tab frame by frame. A ring
        /// that shows counts at once, and one gone with its hauler (launched) is gone at once.
        /// </summary>
        public bool GuideLaunchRingShown { get { return _launchRingShown || _launchRingGrace; } }

        /// <summary>The scene launch ring can show in this app: in play, or in a scripted run that asks for it.</summary>
        public bool LaunchRingAvailable { get { return _app != null && (!_app.SmokeMode || LaunchRingInSmoke); } }

        /// <summary>Every line of text on the catch chip, joined with " | "; "" when it is not shown.</summary>
        public string CatchChipText
        {
            get
            {
                if (!Displayed(_catchChip)) return "";
                var sb = new System.Text.StringBuilder();
                foreach (var l in new[] { _chipKind, _chipRange, _chipTime, _chipNote })
                {
                    if (l == null || l.style.display == DisplayStyle.None || string.IsNullOrEmpty(l.text)) continue;
                    if (sb.Length > 0) sb.Append(" | ");
                    sb.Append(l.text);
                }
                return sb.ToString();
            }
        }

        /// <summary>The Overdrive ring's centre label; "" when it is not shown.</summary>
        public string RingText { get { return OverdriveRingShown && _odCentre != null ? _odCentre.text ?? "" : ""; } }

        /// <summary>Catch payout pops shown since the app started.</summary>
        public int CatchPopsShown { get { return _catchPops; } }

        /// <summary>The coach mark on screen: "transients", "overdrive", or null for none.</summary>
        public string CoachShown { get { return _coachId != null && Displayed(_coach) ? _coachId : null; } }

        /// <summary>Coach marks shown since the app started.</summary>
        public int CoachesShownTotal { get { return _coachesTotal; } }

        /// <summary>The coach mark on screen is drawn: open, placed and not waiting hidden off the guide's target.</summary>
        public bool CoachDrawn { get { return CoachShown != null && _coach.style.visibility == Visibility.Visible; } }

        /// <summary>The open coach mark waits hidden because its card would lie over what the guide points at.</summary>
        public bool CoachHeldByGuide { get { return CoachShown != null && _coachHeldByGuide; } }

        // ------------------------------------------------------------------ sizes (panel units, 1080 reference)

        private const float ChipMinHeight = 112f, ChipMinWidth = 336f, ChipIconSize = 56f;
        private const float CacheSize = 96f, FireWidth = 144f, FireHeight = 96f, RingSize = 128f;
        /// <summary>Below this much spacer the dock steps aside and the peek pill takes over (design: 150 pt).</summary>
        private const float DockMinSpacer = 300f;
        /// <summary>The scene launch ring's hit area (96 pt).</summary>
        private const float LaunchRingSize = 192f;
        private const float OverdriveHoldSeconds = 0.8f;
        private const float ChipSlideSeconds = 0.25f, ChipSlideDistance = 360f;
        private const float CoachQuietSeconds = 3f;
        private const float SparkSeconds = 0.3f;
        private const float AutoFireRetrySeconds = 5f;
        /// <summary>The key of the one Overdrive toast (Toast(message, key)).</summary>
        private const string OverdriveToastKey = "overdrive";

        private static readonly Color OverdriveAmber = new Color32(255, 182, 64, 255);
        private static readonly Color RingEmpty = new Color(1f, 1f, 1f, 0.18f);

        // ------------------------------------------------------------------ elements

        private VisualElement _spacer, _verbDock, _catchRow, _verbRow, _odCol, _odPipRow;
        private Button _catchChip, _cacheButton, _odTap, _odRing, _peekCatch, _coachOk;
        private VisualElement _catchIcon, _peekCatchIcon, _odVignette, _coachLayer, _coach, _coachArrow;
        private Label _chipKind, _chipRange, _chipTime, _chipNote, _cacheBadge, _odCentre, _odPipText, _coachText, _peekCatchText;
        private VisualElement[] _odPips = new VisualElement[0];
        private HoldState _odHold, _ringHold;

        // ------------------------------------------------------------------ per-frame state

        private Game _verbGame;
        private TransientInfo _tNow;
        private bool _dockAllowed, _peekCatchWanted;
        private bool _chipFlying, _chipCalmShown;
        private long _chipKey = long.MinValue, _chimedKey = long.MinValue;
        private bool _chipWelcome;
        private TransientKind _chipKindShown;
        private int _chipGolden = -1;
        private long _chipSecond = -1;
        private float _chipSlideStart = -1f;
        private int _ringSig = int.MinValue;
        private long _ringTextKey = long.MinValue;
        private int _ringFilled, _ringNotches = 12;
        private bool _ringActive, _ringReady;
        private float _ringHoldFill;
        private long _odBurnTotalMs;
        private bool _ringOn;
        private float _ringShownSince = -1f, _ringPulseAt;
        private bool _ringGlow;
        private int _cacheCountShown = -1, _fireCountShown = -1;
        private float _autoFireRetryAt;
        private int _catchPops;

        // coach marks
        private string _coachId;
        private int _coachesTotal;
        private long _coachBaseCatches, _coachBaseFires, _coachSlot;
        private Rect _coachPlaced = new Rect(float.NaN, float.NaN, 0f, 0f);
        private bool _coachHeldByGuide;

        // ------------------------------------------------------------------ build (once, from Init)

        /// <summary>Builds the dock inside the spacer, the coach layer and the scene launch ring. Called once from Init.</summary>
        private void BuildVerbDock()
        {
            _verbDock.name = "verb-dock";
            _verbDock.pickingMode = PickingMode.Ignore;
            _verbDock.style.display = DisplayStyle.None;

            // Row 1: the catch chip.
            _catchRow = Add(_verbDock, "verb-row verb-row--chip");
            _catchRow.pickingMode = PickingMode.Ignore;
            _catchChip = new Button(OnCatchTap) { name = "transient-catch", text = "" };
            _catchChip.AddToClassList("catch-chip");
            _catchChip.style.minHeight = ChipMinHeight;
            _catchChip.style.minWidth = ChipMinWidth;
            _catchChip.style.display = DisplayStyle.None;
            HudMotion.Pressable(_catchChip);
            _catchIcon = HudIcons.Make(IconId.Comet, ChipIconSize, KindTint(TransientKind.IceComet), KindShade(TransientKind.IceComet));
            _catchIcon.AddToClassList("catch-icon");
            _catchChip.Add(_catchIcon);
            var col = Add(_catchChip, "catch-col");
            col.pickingMode = PickingMode.Ignore;
            _chipKind = Text(col, "", "catch-kind");
            _chipRange = Text(col, "", "catch-range");
            _chipTime = Text(col, "", "catch-time");
            _chipNote = Text(col, "", "catch-note");
            _catchRow.Add(_catchChip);

            // Row 2: the cache button, Fire and the ring.
            _verbRow = Add(_verbDock, "verb-row");
            _verbRow.pickingMode = PickingMode.Ignore;

            _cacheButton = new Button(OpenCachesFromDock) { name = "drift-caches", text = "" };
            _cacheButton.AddToClassList("cache-button");
            _cacheButton.style.width = CacheSize;
            _cacheButton.style.height = CacheSize;
            _cacheButton.style.display = DisplayStyle.None;
            HudMotion.Pressable(_cacheButton);
            var cacheIcon = HudIcons.Make(IconId.Cache, 52f, new Color32(150, 205, 255, 255), new Color32(60, 90, 160, 255));
            cacheIcon.AddToClassList("cache-icon");
            _cacheButton.Add(cacheIcon);
            _cacheBadge = Text(_cacheButton, "", "cache-badge");
            _verbRow.Add(_cacheButton);

            _odTap = new Button(() => FireNow(G.OverdriveCharges(), false)) { name = "od-tap", text = Strings.T("verb.overdrive.tap") };
            _odTap.AddToClassList("od-tap");
            _odTap.style.minWidth = FireWidth;
            _odTap.style.minHeight = FireHeight;
            _odTap.style.display = DisplayStyle.None;
            HudFonts.ApplyDisplayBold(_odTap);
            if (HudFonts.Loaded) _odTap.style.unityFontStyleAndWeight = FontStyle.Normal;
            HudMotion.Pressable(_odTap);
            _verbRow.Add(_odTap);

            _odCol = Add(_verbRow, "od-col");
            _odCol.pickingMode = PickingMode.Ignore;
            _odHold = new HoldState { Seconds = OverdriveHoldSeconds };
            _odHold.Complete = CompleteOverdriveHold;
            _odRing = new Button(() => { }) { name = "od-ring", text = "" };
            _odRing.AddToClassList("od-ring");
            _odRing.style.width = RingSize;
            _odRing.style.height = RingSize;
            _odRing.style.display = DisplayStyle.None;
            _odRing.userData = _odHold;
            _odRing.generateVisualContent += DrawOverdriveRing;
            // The hold starts only while a charge can be fired: a press on a charging ring (or on a
            // running one at the cap) does nothing at all, no sound and no message.
            _odRing.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button != 0 || _odHold.Done || !VerbsShown || G.OverdriveCanFire(1) <= 0) return;
                _odHold.StartedAt = Time.unscaledTime;
            }, TrickleDown.TrickleDown);
            _odRing.RegisterCallback<PointerLeaveEvent>(e => EndHold(_odHold, false));
            // Keyboard and switch access (and Hud.HoldButton) submit: that fires at once.
            _odRing.RegisterCallback<NavigationSubmitEvent>(e => _odHold.Complete(), TrickleDown.TrickleDown);
            _odCentre = Text(_odRing, "", "od-centre");
            _odCol.Add(_odRing);
            _odPipRow = Add(_odCol, "od-pips");
            _odPipRow.pickingMode = PickingMode.Ignore;
            int pips = Mathf.Clamp(G.Config.OverdriveMaxCharges, 1, 6);
            _odPips = new VisualElement[pips];
            for (int i = 0; i < pips; i++)
            {
                _odPips[i] = Add(_odPipRow, "od-pip");
                _odPips[i].pickingMode = PickingMode.Ignore;
            }
            _odPipText = Text(_odPipRow, Strings.T("verb.overdrive.full"), "od-pip-text");
            _odPipText.style.display = DisplayStyle.None;

            // The vignette lives in the effects layer (Hud.Feel), made when that layer is; see UpdateVignette.
            _odVignette = new VisualElement { name = "od-vignette", pickingMode = PickingMode.Ignore };
            _odVignette.AddToClassList("od-vignette");
            _odVignette.AddToClassList("fill");
            _odVignette.style.display = DisplayStyle.None;

            // The coach marks: a layer of their own under the overlay slot, never picked but for the card.
            _coachLayer = new VisualElement { name = "coach-layer", pickingMode = PickingMode.Ignore };
            _coachLayer.AddToClassList("fill");
            int modalAt = _root.IndexOf(_modalHost);
            _root.Insert(modalAt >= 0 ? modalAt : _root.childCount, _coachLayer);
            _coach = Add(_coachLayer, "coach");
            _coach.name = "coach";
            _coach.style.display = DisplayStyle.None;
            _coachText = Text(_coach, "", "coach-text");
            // "Got it" is written when a coach mark opens (OpenCoach), so no text check finds it hidden.
            _coachOk = new Button(() => { AudioDirector.Fx(Sfx.Tap); CloseCoach(true); }) { name = "coach-ok", text = "" };
            _coachOk.AddToClassList("btn");
            _coachOk.AddToClassList("btn-small");
            _coachOk.AddToClassList("btn-primary");
            _coachOk.AddToClassList("coach-ok");
            ApplyFace(_coachOk, null);
            HudMotion.Pressable(_coachOk);
            _coach.Add(_coachOk);
            _coachArrow = new VisualElement { name = "coach-arrow", pickingMode = PickingMode.Ignore };
            _coachArrow.AddToClassList("coach-arrow");
            _coachArrow.generateVisualContent += DrawCoachArrow;
            _coach.Add(_coachArrow);

            BuildLaunchRing();
        }

        /// <summary>The peek strip's catch pill, built once in BuildPeek after the Next host (hidden until wanted).</summary>
        private void BuildPeekCatch()
        {
            _peekCatch = new Button(OnCatchTap) { name = "peek-catch", text = "" };
            _peekCatch.AddToClassList("peek-catch");
            _peekCatch.style.display = DisplayStyle.None;
            HudMotion.Pressable(_peekCatch);
            _peekCatchIcon = HudIcons.Make(IconId.Comet, 36f, KindTint(TransientKind.IceComet), KindShade(TransientKind.IceComet));
            _peekCatchIcon.AddToClassList("peek-catch-icon");
            _peekCatch.Add(_peekCatchIcon);
            // Its word is written only while it shows, so no text check finds it hidden.
            _peekCatchText = Text(_peekCatch, "", "peek-catch-text");
            _peek.Add(_peekCatch);
        }

        // ------------------------------------------------------------------ per frame

        /// <summary>One of the _always actions: everything in the dock, the pill, the vignette, the coach marks, auto-fire and the launch ring.</summary>
        private void UpdateVerbs()
        {
            if (_verbDock == null || _app == null || _app.Game == null) return;
            var g = G;
            bool shown = VerbsShown;
            AudioDirector.SetBurn(shown && g.OverdriveActive && !Settings.CalmMode);
            if (!ReferenceEquals(_verbGame, g)) ResetVerbState(g);

            _tNow = shown ? g.CurrentTransient() : default(TransientInfo);
            bool overlay = OverlayOpen || IntroOpen || RevealOpen;
            bool sheetFull = _sheetState == SheetState.Full && SheetBodyShown;
            float spacer = _spacer != null ? _spacer.layout.height : float.NaN;
            bool roomy = !float.IsNaN(spacer) && spacer >= DockMinSpacer;
            _dockAllowed = shown && !overlay && !sheetFull && roomy;
            SetShown(_verbDock, _dockAllowed);

            float now = Time.unscaledTime;
            UpdateCatchChip(g, now);
            UpdateCacheButton(g);
            UpdateOverdrive(g, shown, now);
            _peekCatchWanted = shown && !overlay && !_dockAllowed && _tNow.Live && !_tNow.FromCache && !g.CatchInFlight;
            if (_peekCatch != null)
            {
                SetShown(_peekCatch, _peekCatchWanted);
                SetLabel(_peekCatchText, _peekCatchWanted ? Strings.T("verb.transient.catch") : "");
                if (_peekCatchWanted) HudIcons.Set(_peekCatchIcon, IconId.Comet, KindTint(_tNow.Kind), KindShade(_tNow.Kind));
            }
            // The soft two-note shimmer, once per appearance, when the chip or the pill first offers
            // it; Calm mode keeps Transients silent.
            if (CatchChipShown || _peekCatchWanted)
            {
                long key = _tNow.FromCache ? -1 - _tNow.Slot : _tNow.Slot;
                if (key != _chimedKey)
                {
                    _chimedKey = key;
                    if (!Settings.CalmMode) AudioDirector.Fx(Sfx.Transient);
                }
            }
            UpdateVignette(g, shown, now);
            UpdateCoach(g, shown, overlay, now);
            UpdateAutoFire(g, shown, now);
            UpdateLaunchRing(now);
        }

        /// <summary>A new game (Start over, a scripted adoption): every cached reading starts again.</summary>
        private void ResetVerbState(Game g)
        {
            _verbGame = g;
            _chipKey = long.MinValue;
            _chimedKey = long.MinValue;
            _chipGolden = -1;
            _chipSecond = -1;
            _ringSig = int.MinValue;
            _ringTextKey = long.MinValue;
            _odBurnTotalMs = 0;
            _cacheCountShown = -1;
            _fireCountShown = -1;
            _autoFireRetryAt = 0f;
            if (_coachId != null) CloseCoach(false);
        }

        // ---------- the catch chip

        private void UpdateCatchChip(Game g, float now)
        {
            bool flying = _dockAllowed && g.CatchInFlight;
            bool catchable = _dockAllowed && _tNow.Live && !g.CatchInFlight;
            bool on = flying || catchable;
            SetShown(_catchChip, on);
            if (!on)
            {
                if (_chipFlying)
                {
                    // Back to the catchable look for the next Transient.
                    _chipFlying = false;
                    _catchChip.SetEnabled(true);
                    _catchChip.RemoveFromClassList("catch-chip--flying");
                    _chipKey = long.MinValue;
                }
                return;
            }
            bool calm = Settings.CalmMode;
            if (calm != _chipCalmShown)
            {
                _chipCalmShown = calm;
                _catchChip.EnableInClassList("catch-chip--calm", calm);
                _chipSecond = -1;
            }
            if (flying)
            {
                if (!_chipFlying)
                {
                    _chipFlying = true;
                    _catchChip.SetEnabled(false);
                    _catchChip.AddToClassList("catch-chip--flying");
                    SetLabel(_chipKind, Strings.T("verb.transient.flying"));
                    SetLabel(_chipRange, "");
                    SetLabel(_chipTime, "");
                    SetLabel(_chipNote, "");
                    _chipKey = long.MinValue;
                    _chipSlideStart = -1f;
                    _catchChip.style.translate = StyleKeyword.Null;
                }
                return;
            }
            if (_chipFlying)
            {
                _chipFlying = false;
                _catchChip.SetEnabled(true);
                _catchChip.RemoveFromClassList("catch-chip--flying");
            }

            long key = _tNow.FromCache ? -1 - _tNow.Slot : _tNow.Slot;
            if (key != _chipKey || _tNow.Welcome != _chipWelcome || _tNow.Kind != _chipKindShown)
            {
                bool appeared = key != _chipKey;
                _chipKey = key;
                _chipWelcome = _tNow.Welcome;
                _chipKindShown = _tNow.Kind;
                _chipGolden = -1;
                _chipSecond = -1;
                bool golden = _tNow.Kind == TransientKind.GoldenDerelict;
                _catchChip.EnableInClassList("catch-chip--golden", golden);
                HudIcons.Set(_catchIcon, IconId.Comet, KindTint(_tNow.Kind), KindShade(_tNow.Kind));
                SetLabel(_chipKind, KindName(_tNow.Kind));
                // The range: one side run of the economy per appearance, never per frame. The size is
                // hidden until the pop, so only the tutorial comet (a sure Rich find) and the golden
                // (one size) show a single amount.
                int tier = _tNow.Tutorial ? g.TransientTierOf(_tNow.Slot) : 0;
                CatchReward max;
                var min = g.PreviewRange(_tNow.Kind, tier, _tNow.Welcome, out max);
                bool fixedSize = _tNow.Tutorial || _tNow.Kind == TransientKind.GoldenDerelict;
                SetLabel(_chipRange, RangeText(_tNow.Kind, min, max, fixedSize));
                // Slide in from the right (not under Reduced motion, in Calm mode or in a scripted run).
                if (appeared) _chipSlideStart = !Still && !Settings.ReducedMotion && !calm ? now : -1f;
            }

            // The note under the range: the first catch, a cache, the welcome or the golden countdown.
            int toGolden = g.CatchesToGolden;
            if (toGolden != _chipGolden)
            {
                _chipGolden = toGolden;
                SetLabel(_chipNote, ChipNote(g, toGolden));
            }

            // The countdown, rebuilt only when its second changes; none for a cache or in Calm mode.
            if (calm || _tNow.FromCache || _tNow.LeaveMs <= 0)
            {
                if (_chipSecond != -2) { _chipSecond = -2; SetLabel(_chipTime, ""); }
            }
            else
            {
                long left = Math.Max(0L, _tNow.LeaveMs - Now);
                long second = (left + 999) / 1000;
                if (second != _chipSecond)
                {
                    _chipSecond = second;
                    SetLabel(_chipTime, Strings.F("verb.transient.left", Format.Duration(second * 1000L)));
                }
            }

            if (_chipSlideStart >= 0f)
            {
                float u = (now - _chipSlideStart) / ChipSlideSeconds;
                if (u >= 1f || Settings.ReducedMotion)
                {
                    _chipSlideStart = -1f;
                    _catchChip.style.translate = StyleKeyword.Null;
                }
                else
                {
                    float ease = 1f - (1f - u) * (1f - u) * (1f - u);
                    _catchChip.style.translate = new Translate((1f - ease) * ChipSlideDistance, 0f);
                }
            }
        }

        private string ChipNote(Game g, int toGolden)
        {
            if (_tNow.Tutorial) return Strings.T("verb.transient.first");
            if (_tNow.FromCache) return Strings.T("verb.transient.from_cache");
            if (_tNow.Welcome) return Strings.F("verb.transient.welcome", Multiple(g.Config.WelcomeCatchPermille));
            if (_tNow.Kind != TransientKind.GoldenDerelict && toGolden > 0 && toGolden <= 3)
                return Strings.F(Strings.Plural("verb.transient.golden_in", toGolden), toGolden);
            return "";
        }

        /// <summary>A permille multiplier as the number after "x": 2000 reads 2, 1500 reads 1.5.</summary>
        private static string Multiple(int permille)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            return permille % 1000 == 0 ? (permille / 1000).ToString(inv) : (permille / 1000f).ToString("0.#", inv);
        }

        private static string KindName(TransientKind kind)
        {
            int k = (int)kind;
            return k >= 1 && k <= 5 ? Strings.T("verb.transient.kind." + k) : "";
        }

        /// <summary>
        /// "+300 to +3K credits" (data, alloy, or a trade window's length); one amount ("+4.5K
        /// credits", the smaller end) for a Transient of one size (the tutorial comet, the golden) or
        /// when both ends agree.
        /// </summary>
        private string RangeText(TransientKind kind, CatchReward min, CatchReward max, bool fixedSize)
        {
            if (fixedSize && kind != TransientKind.PulsarEcho && kind != TransientKind.Derelict && kind != TransientKind.TradeConvoy)
                return Strings.F("verb.transient.fixed.credits", Format.Amount(min.Credits, Res.Credits));
            switch (kind)
            {
                case TransientKind.PulsarEcho:
                    return Strings.F("verb.transient.range.data", Format.Amount(min.Data, Res.Data), Format.Amount(max.Data, Res.Data));
                case TransientKind.Derelict:
                    return Strings.F("verb.transient.range.alloy", Format.Amount(min.Alloy, Res.Alloy), Format.Amount(max.Alloy, Res.Alloy));
                case TransientKind.TradeConvoy:
                    return Strings.F("verb.transient.range.trade", Multiple(G.Config.TradeWindowSalePermille),
                                     Format.Duration(min.TradeSeconds * 1000L), Format.Duration(max.TradeSeconds * 1000L));
                default:
                    if (min.Credits == max.Credits) return Strings.F("verb.transient.fixed.credits", Format.Amount(min.Credits, Res.Credits));
                    return Strings.F("verb.transient.range.credits", Format.Amount(min.Credits, Res.Credits), Format.Amount(max.Credits, Res.Credits));
            }
        }

        /// <summary>The chip or the pill: sends a hauler to the live Transient (or the oldest cache).</summary>
        private void OnCatchTap()
        {
            if (!VerbsShown) return;
            var t = G.CurrentTransient();
            if (!t.Live || G.CatchInFlight) return;
            _app.Run(G.CatchTransient(Now), Sfx.Launch);
            // The coach closes on the catch (UpdateCoach sees the catch count rise).
        }

        /// <summary>The main and accent colours of a Transient's icon: comet teal, pulsar violet, convoy green, derelict steel, golden gold.</summary>
        private static Color KindTint(TransientKind kind)
        {
            switch (kind)
            {
                case TransientKind.PulsarEcho: return new Color32(196, 150, 255, 255);
                case TransientKind.TradeConvoy: return new Color32(120, 230, 140, 255);
                case TransientKind.Derelict: return new Color32(176, 196, 222, 255);
                case TransientKind.GoldenDerelict: return HudSkin.Gold;
                default: return new Color32(110, 236, 228, 255);
            }
        }

        private static Color KindShade(TransientKind kind)
        {
            switch (kind)
            {
                case TransientKind.PulsarEcho: return new Color32(96, 60, 170, 255);
                case TransientKind.TradeConvoy: return new Color32(40, 120, 70, 255);
                case TransientKind.Derelict: return new Color32(80, 96, 124, 255);
                case TransientKind.GoldenDerelict: return new Color32(150, 100, 20, 255);
                default: return new Color32(30, 120, 140, 255);
            }
        }

        // ---------- the Drift Cache button

        private void UpdateCacheButton(Game g)
        {
            int count = g.DriftCacheCount;
            bool on = _dockAllowed && count > 0;
            SetShown(_cacheButton, on);
            SetEnabledLive(_cacheButton, on);
            if (on && count != _cacheCountShown)
            {
                _cacheCountShown = count;
                SetLabel(_cacheBadge, Strings.F("verb.caches.badge", count));
            }
        }

        private void OpenCachesFromDock()
        {
            if (!VerbsShown || G.DriftCacheCount <= 0) return;
            OpenCaches();
        }

        /// <summary>Opens every banked cache (the dock button or the welcome-back row) and says what they held.</summary>
        private void OpenCaches()
        {
            int n = G.DriftCacheCount;
            if (n <= 0) return;
            var pay = G.PreviewCaches();
            if (!_app.Run(G.OpenDriftCaches(Now), Sfx.Reward)) return;
            Toast(Strings.F(Strings.Plural("verb.caches.opened", n), n, RewardText(pay)));
        }

        /// <summary>
        /// The welcome-back summary's verb rows (v0.30.0): drift caches waiting, with Open
        /// ("away-open-caches"), and Overdrive charges banked. Only where the verbs show.
        /// </summary>
        private void AwayVerbRows(VisualElement modal)
        {
            if (!VerbsShown) return;
            int caches = G.DriftCacheCount, charges = G.OverdriveUnlocked ? G.OverdriveCharges() : 0;
            if (caches <= 0 && charges <= 0) return;
            var box = Add(modal, "inner away-verbs");
            box.name = "away-verbs";
            if (caches > 0)
            {
                var row = Add(box, "stat-row away-row away-verb-row");
                var icon = HudIcons.Make(IconId.Cache, 40f, new Color32(150, 205, 255, 255), new Color32(60, 90, 160, 255));
                icon.AddToClassList("row-icon");
                row.Add(icon);
                Text(row, Strings.F(Strings.Plural("away.caches", caches), caches), "sub grow");
                Btn(row, "away-open-caches", Strings.T("verb.caches.open"), "btn-small btn-gold btn-inline", OpenCaches);
            }
            if (charges > 0)
            {
                var row = Add(box, "stat-row away-row away-verb-row");
                var icon = HudIcons.Make(IconId.Overdrive, 40f, OverdriveAmber, new Color32(150, 90, 20, 255));
                icon.AddToClassList("row-icon");
                row.Add(icon);
                Text(row, Strings.F(Strings.Plural("away.overdrive", charges), charges), "sub grow");
            }
        }

        /// <summary>"+300 credits, +15 data, Trade Window x2: 36s": what a reward holds, in words.</summary>
        private string RewardText(CatchReward r)
        {
            var parts = new List<string>(4);
            if (r.Credits > 0) parts.Add(Strings.F("hud.collect.credits", Format.Amount(r.Credits, Res.Credits)));
            if (r.Data > 0) parts.Add(Strings.F("hud.collect.data", Format.Amount(r.Data, Res.Data)));
            if (r.Alloy > 0) parts.Add(Strings.F("hud.collect.alloy", Format.Amount(r.Alloy, Res.Alloy)));
            if (r.TradeSeconds > 0) parts.Add(Strings.F("verb.trade.active", Multiple(G.Config.TradeWindowSalePermille), Format.Duration(r.TradeSeconds * 1000L)));
            return string.Join(Strings.T("hud.collect.join"), parts);
        }

        // ---------- Overdrive: the ring, its pips and Fire

        private void UpdateOverdrive(Game g, bool shown, float now)
        {
            bool unlocked = shown && g.OverdriveUnlocked;
            bool ringOn = _dockAllowed && unlocked;
            if (ringOn != _ringOn)
            {
                _ringOn = ringOn;
                _ringShownSince = ringOn ? now : -1f;
            }
            SetShown(_odRing, ringOn);
            SetShown(_odPipRow, ringOn);
            int charges = unlocked ? g.OverdriveCharges() : 0;
            int canOne = unlocked ? g.OverdriveCanFire(1) : 0;
            int canAll = unlocked && charges > 0 ? g.OverdriveCanFire(charges) : 0;

            // Fire: shown while a charge can be fired; "Fire x2" when more go at once.
            bool fire = ringOn && canOne > 0;
            SetShown(_odTap, fire);
            SetEnabledLive(_odTap, fire);
            int label = canAll > 1 ? canAll : 1;
            if (fire && label != _fireCountShown)
            {
                _fireCountShown = label;
                _odTap.text = label > 1 ? Strings.F("verb.overdrive.tap_all", label) : Strings.T("verb.overdrive.tap");
            }

            // The hold: only while a charge can be fired; complete at 0.8 s.
            if (_odHold.StartedAt >= 0f && (canOne <= 0 || !ringOn)) _odHold.StartedAt = -1f;
            if (_odHold.HeldLongEnough) _odHold.Complete();
            if (!ringOn) return;

            bool active = g.OverdriveActive;
            long left = active ? Math.Max(0L, g.OverdriveEndsMs - Now) : 0L;
            if (active) _odBurnTotalMs = Math.Max(_odBurnTotalMs, left);
            else _odBurnTotalMs = 0;
            int notches = Mathf.Max(1, g.Config.OverdriveNotches);
            int filled = active
                ? (int)Math.Min(notches, (left * notches + _odBurnTotalMs - 1) / Math.Max(1L, _odBurnTotalMs))
                : Mathf.Clamp(g.OverdriveNotchesFilled(), 0, notches);
            bool ready = canOne > 0 && !active;
            float hold = _odHold.Fill();
            int holdStep = _odHold.StartedAt >= 0f ? Mathf.RoundToInt(hold * 24f) : 0;
            int sig = filled | (Mathf.Min(charges, 15) << 6) | ((active ? 1 : 0) << 10) | ((ready ? 1 : 0) << 11)
                      | ((Settings.HighContrast ? 1 : 0) << 12) | (holdStep << 13) | (notches << 20);
            if (sig != _ringSig)
            {
                _ringSig = sig;
                _ringFilled = filled;
                _ringNotches = notches;
                _ringActive = active;
                _ringReady = ready;
                _ringHoldFill = holdStep / 24f;
                _odRing.EnableInClassList("od-ring--ready", ready);
                _odRing.EnableInClassList("od-ring--active", active);
                _odRing.MarkDirtyRepaint();
                for (int i = 0; i < _odPips.Length; i++) _odPips[i].EnableInClassList("od-pip--on", i < charges);
                SetShown(_odPipText, g.OverdriveFull());
            }

            // The centre: seconds left (running), "x5" (ready) or the time to the next charge, rebuilt
            // only when the shown second (or the state) changes.
            long textKey;
            if (active) textKey = 1L << 40 | (left + 999) / 1000;
            else if (charges > 0) textKey = 2L << 40 | (uint)g.Config.OverdriveSalePermille;
            else textKey = 3L << 40 | g.OverdriveSecondsToNextCharge();
            if (textKey != _ringTextKey)
            {
                _ringTextKey = textKey;
                string centre = active ? Format.Duration(left)
                              : charges > 0 ? Strings.F("verb.boost.suffix", Multiple(g.Config.OverdriveSalePermille))
                              : Format.Duration(g.OverdriveSecondsToNextCharge() * 1000L);
                SetLabel(_odCentre, centre);
                _odCentre.EnableInClassList("od-centre--active", active);
            }

            // Ready: a 1 Hz glow (a class toggled twice a second; none under Reduced motion, in Calm
            // mode or in a scripted run, where the ready look is steady).
            bool pulse = ready && !Settings.ReducedMotion && !Settings.CalmMode && !Still;
            if (!pulse)
            {
                if (_ringGlow) { _ringGlow = false; _odRing.RemoveFromClassList("od-ring--glow"); }
            }
            else if (now >= _ringPulseAt)
            {
                _ringPulseAt = now + 0.5f;
                _ringGlow = !_ringGlow;
                _odRing.EnableInClassList("od-ring--glow", _ringGlow);
            }
        }

        /// <summary>The ring held for 0.8 s (or submitted): one charge, then the ring re-arms.</summary>
        private void CompleteOverdriveHold()
        {
            _odHold.StartedAt = -1f;
            _odHold.Done = false;
            if (!VerbsShown || G.OverdriveCanFire(1) <= 0) return;
            if (FireNow(1, false)) Haptics.Strong();
        }

        /// <summary>Fires up to <paramref name="count"/> charges (as many as the burn can hold) through the common feedback path.</summary>
        private bool FireNow(int count, bool auto)
        {
            if (!VerbsShown || count < 1) return false;
            int n = G.OverdriveCanFire(count);
            if (n <= 0) return false;
            if (auto)
            {
                // Auto-fire runs unattended: a refusal must not toast or buzz every frame.
                if (G.FireOverdrive(Now, n) != Err.Ok)
                {
                    _autoFireRetryAt = Time.unscaledTime + AutoFireRetrySeconds;
                    return false;
                }
                _app.StructureVersion++;
                // Calm mode fires by itself and quietly (design 4.5, Overdrive feedback): no sound and no
                // message, only the income readout's multiplier (v0.30.1).
                if (Settings.CalmMode) return true;
                AudioDirector.Fx(Sfx.Overdrive);
                NoteActionSound();
            }
            else if (!_app.Run(G.FireOverdrive(Now, n), Sfx.Overdrive)) return false;
            // One Overdrive toast at most: a fire during a burn rewrites it with the whole burn left
            // (three fires in a row used to stack three toasts, 30s / 1m 30s / 30s).
            long left = Math.Max(0L, G.OverdriveEndsMs - G.State.LastSettledMs);
            Toast(Strings.F("verb.overdrive.fired", Multiple(G.SaleBoostPermille()), Format.Duration(left)), OverdriveToastKey);
            return true;
        }

        /// <summary>
        /// Auto-fire (the setting, or Calm mode): every banked charge goes as soon as one can, but
        /// never under an overlay, the introduction, the Handbook, a reveal or story card, or the
        /// welcome-back summary. Never in a scripted run unless the verbs are shown there.
        /// </summary>
        private void UpdateAutoFire(Game g, bool shown, float now)
        {
            if (!shown || !(Settings.OverdriveAutoFire || Settings.CalmMode) || !g.OverdriveUnlocked) return;
            if (now < _autoFireRetryAt) return;
            int charges = g.OverdriveCharges();
            if (charges <= 0 || g.OverdriveCanFire(charges) <= 0) return;
            if (OverlayOpen || IntroOpen || HandbookOpen || RevealOpen || StoryCardShown >= 0 || _app.OfflineReport != null) return;
            FireNow(charges, true);
        }

        /// <summary>
        /// The ring: 12 arc segments of 26 degrees with 4-degree gaps, amber when filled; a thin teal
        /// arc inside while it is held. High contrast: white segments with a dark outline on a dark disc.
        /// </summary>
        private void DrawOverdriveRing(MeshGenerationContext ctx)
        {
            var e = ctx.visualElement;
            Rect r = e.contentRect;
            float size = Mathf.Min(r.width, r.height);
            if (float.IsNaN(size) || size < 8f) return;
            var p = ctx.painter2D;
            var c = r.center;
            bool hc = Settings.HighContrast;
            float width = size * 0.11f;
            float radius = size * 0.5f - width * 0.5f - 2f;
            int notches = Mathf.Max(1, _ringNotches);
            float step = 360f / notches, gap = Mathf.Min(4f, step * 0.3f);
            p.lineCap = LineCap.Butt;
            for (int i = 0; i < notches; i++)
            {
                float from = -90f + i * step + gap * 0.5f, to = from + step - gap;
                bool on = i < _ringFilled;
                if (hc)
                {
                    p.strokeColor = new Color(0.016f, 0.02f, 0.07f, 1f);
                    p.lineWidth = width + 4f;
                    p.BeginPath();
                    p.Arc(c, radius, Angle.Degrees(from), Angle.Degrees(to), ArcDirection.Clockwise);
                    p.Stroke();
                }
                p.strokeColor = hc ? (on ? Color.white : new Color(1f, 1f, 1f, 0.32f)) : on ? OverdriveAmber : RingEmpty;
                p.lineWidth = width;
                p.BeginPath();
                p.Arc(c, radius, Angle.Degrees(from), Angle.Degrees(to), ArcDirection.Clockwise);
                p.Stroke();
            }
            if (_ringHoldFill > 0f)
            {
                p.lineCap = LineCap.Round;
                p.strokeColor = hc ? Color.white : new Color32(95, 240, 230, 255);
                p.lineWidth = width * 0.5f;
                p.BeginPath();
                p.Arc(c, radius - width * 1.1f, Angle.Degrees(-90f), Angle.Degrees(-90f + 360f * _ringHoldFill), ArcDirection.Clockwise);
                p.Stroke();
            }
        }

        // ---------- the vignette

        private void UpdateVignette(Game g, bool shown, float now)
        {
            if (_fxLayer == null) return;
            if (_odVignette.parent != _fxLayer) _fxLayer.Insert(0, _odVignette);
            bool on = shown && g.OverdriveActive && !Settings.CalmMode && !OverlayOpen;
            SetShown(_odVignette, on);
            if (!on) return;
            // Breathing 0.35 to 0.6 at 0.5 Hz; steady 0.4 under Reduced motion and in a scripted run.
            float alpha = Settings.ReducedMotion || Still ? 0.4f : 0.475f + 0.125f * Mathf.Sin(now * Mathf.PI);
            if (Mathf.Abs(_odVignette.resolvedStyle.opacity - alpha) > 0.01f) _odVignette.style.opacity = alpha;
        }

        // ---------- catch payouts (GameApp.Announce)

        /// <summary>
        /// Catches that paid out: each pops its amount at the station (gold; a Rich find and a
        /// Motherlode say so under it and pop bigger; a convoy pops its Trade Window); a golden one
        /// also gets a banner. No sound: Announce plays one for everything that landed together.
        /// </summary>
        public void ShowCatches(List<CatchReport> catches)
        {
            if (catches == null) return;
            foreach (var r in catches)
            {
                if (r == null) continue;
                string text;
                switch (r.Kind)
                {
                    case TransientKind.PulsarEcho: text = Strings.F("hud.collect.data", Format.Amount(r.Data, Res.Data)); break;
                    case TransientKind.Derelict: text = Strings.F("feel.pop.alloy", Format.Amount(r.Alloy, Res.Alloy)); break;
                    case TransientKind.TradeConvoy:
                        text = Strings.F("verb.trade.active", Multiple(G.Config.TradeWindowSalePermille), Format.Duration(r.TradeSeconds * 1000L));
                        break;
                    default: text = Strings.F("feel.pop.credits", Format.Amount(r.Credits, Res.Credits)); break;
                }
                string css = "pop-catch", sub = null;
                if (r.Kind == TransientKind.GoldenDerelict) css += " pop-catch--golden";
                if (r.Tier >= 3) { css += " pop-catch--tier3"; sub = Strings.T("verb.tier.3"); }
                else if (r.Tier == 2) sub = Strings.T("verb.tier.2");
                ShowStationPop(text, css, sub);
                _catchPops++;
                if (r.Kind == TransientKind.GoldenDerelict)
                    QueueBanner(KindName(TransientKind.GoldenDerelict), r.Line, "banner--golden");
            }
        }

        // ---------- coach marks

        /// <summary>
        /// One coach mark at a time, each once per device (Settings intro flags), whenever its verb is
        /// unlocked and it was not seen: "transients" on the chip (or the pill) of a live Transient,
        /// "overdrive" on the ring once the screen is quiet and the ring has been up 3 s. Transients
        /// go first. A coach stays open while its anchor is briefly hidden (an overlay, a Full sheet).
        /// Its card never lies over the guide's target (the first session's guided button, world or
        /// site): there it stays open but hidden until the guide or the view moves on (PlaceCoach).
        /// </summary>
        private void UpdateCoach(Game g, bool shown, bool overlay, float now)
        {
            if (_coach == null) return;
            if (!shown)
            {
                if (_coachId != null) CloseCoach(false);
                SetShown(_coach, false);
                return;
            }
            bool liveSlot = _tNow.Live && !_tNow.FromCache;

            // What closes an open coach: the catch or the fire it explains (seen), or the Transient
            // leaving uncaught (not seen: it shows again next time).
            if (_coachId == "transients")
            {
                if (g.State.Stats.TransientsCaught > _coachBaseCatches || g.CatchInFlight) CloseCoach(true);
                else if (!liveSlot || _tNow.Slot != _coachSlot) CloseCoach(false);
            }
            else if (_coachId == "overdrive")
            {
                if (g.State.Stats.OverdrivesFired > _coachBaseFires) CloseCoach(true);
                // v0.30.1: a Transient arriving while it is up closes it unseen (it opens again once the
                // Transient has gone). The card sits above the ring, where the dock puts the catch chip,
                // and would take the taps meant for the chip.
                else if (liveSlot) CloseCoach(false);
            }

            if (_coachId == null && !overlay)
            {
                bool chipUp = CatchChipShown || PeekCatchShown;
                if (g.TransientsUnlocked && liveSlot && !g.CatchInFlight && chipUp && !Settings.IntroSeen("transients"))
                    OpenCoach("transients", Strings.T("verb.coach.transients"), g);
                else if (_ringOn && !liveSlot && now - _ringShownSince >= CoachQuietSeconds && Quiet() && !Settings.IntroSeen("overdrive"))
                    OpenCoach("overdrive", Strings.F("verb.coach.overdrive", Multiple(g.Config.OverdriveSalePermille), Format.Duration(g.OverdriveBurnSeconds() * 1000L)), g);
            }

            VisualElement anchor = null;
            if (_coachId == "transients") anchor = CatchChipShown ? (VisualElement)_catchChip : PeekCatchShown ? _peekCatch : null;
            else if (_coachId == "overdrive") anchor = OverdriveRingShown ? _odRing : null;
            bool visible = _coachId != null && anchor != null && !overlay;
            SetShown(_coach, visible);
            if (visible) PlaceCoach(anchor);
        }

        /// <summary>Nothing else is asking for attention: no overlay, card, banner or welcome-back summary.</summary>
        private bool Quiet()
        {
            return !OverlayOpen && !IntroOpen && !HandbookOpen && !RevealOpen && StoryCardShown < 0 && _app.OfflineReport == null && !BannerShown && !BreakpointBannerShown;
        }

        private void OpenCoach(string id, string text, Game g)
        {
            _coachId = id;
            _coachesTotal++;
            _coachBaseCatches = g.State.Stats.TransientsCaught;
            _coachBaseFires = g.State.Stats.OverdrivesFired;
            _coachSlot = _tNow.Slot;
            SetLabel(_coachText, text);
            _coachOk.text = Strings.T("verb.coach.ok");
            _coachPlaced = new Rect(float.NaN, float.NaN, 0f, 0f);
            _coachHeldByGuide = false;
            _coach.style.visibility = Visibility.Hidden;   // until it has a size to be placed by
            if (!Still && !Settings.ReducedMotion) HudMotion.Enter(_coach);
        }

        /// <summary>Closes the coach mark; <paramref name="seen"/> records it so it never shows again on this device.</summary>
        private void CloseCoach(bool seen)
        {
            if (_coachId == null) return;
            if (seen) Settings.MarkIntroSeen(_coachId);
            _coachId = null;
            _coachHeldByGuide = false;
            if (_coach != null) SetShown(_coach, false);
            SetLabel(_coachText, "");
            if (_coachOk != null) _coachOk.text = "";
        }

        /// <summary>Above its anchor, right-aligned with it (the dock is at the right), the arrow under the anchor's centre.</summary>
        private void PlaceCoach(VisualElement anchor)
        {
            Rect a = anchor.worldBound;
            Rect size = _coach.layout;
            if (float.IsNaN(a.width) || float.IsNaN(size.width) || size.width < 1f) return;
            Vector2 tl = _coachLayer.WorldToLocal(new Vector2(a.xMin, a.yMin));
            Vector2 br = _coachLayer.WorldToLocal(new Vector2(a.xMax, a.yMax));
            float layerW = _coachLayer.layout.width;
            if (float.IsNaN(layerW) || layerW < 1f) return;
            const float margin = 16f, arrow = 22f;
            float left = Mathf.Clamp(br.x - size.width, margin, Mathf.Max(margin, layerW - margin - size.width));
            float top = tl.y - arrow - size.height;
            bool below = top < margin;
            if (below) top = br.y + arrow;
            var placed = new Rect(left, top, below ? 1f : 0f, (tl.x + br.x) * 0.5f);
            if (placed != _coachPlaced)
            {
                _coachPlaced = placed;
                _coach.style.left = left;
                _coach.style.top = top;
                float ax = Mathf.Clamp((tl.x + br.x) * 0.5f - left - arrow, 12f, Mathf.Max(12f, size.width - 12f - arrow * 2f));
                _coachArrow.style.left = ax;
                _coachArrow.style.top = below ? new StyleLength(-arrow) : new StyleLength(StyleKeyword.Auto);
                _coachArrow.style.bottom = below ? new StyleLength(StyleKeyword.Auto) : new StyleLength(-arrow);
                _coachArrow.style.rotate = new Rotate(below ? 180f : 0f);
                _coachArrow.MarkDirtyRepaint();
            }
            // The card never lies over what the guide points at (a button, or the ring on a world or
            // a site): there it waits hidden, still open, until the guide moves on or the view does.
            // A hidden card takes no taps.
            Vector2 at = _coachLayer.LocalToWorld(new Vector2(left, top));
            _coachHeldByGuide = CoachOverGuide(new Rect(at.x, at.y, size.width, size.height));
            var visibility = _coachHeldByGuide ? Visibility.Hidden : Visibility.Visible;
            if (_coach.style.visibility != visibility) _coach.style.visibility = visibility;
        }

        /// <summary>Half the house touch target (88 units): the least area kept clear around a guided world.</summary>
        private const float GuideTouchRadius = 44f;

        /// <summary>
        /// True when a coach card at <paramref name="card"/> (panel coordinates) would lie over the
        /// guide's target: its highlighted button (the part of it inside a scrolling sheet's view), or
        /// the guidance ring on a world, site or star.
        /// </summary>
        private bool CoachOverGuide(Rect card)
        {
            if (_guide == null || _guide.Kind == GuideKind.None) return false;
            if (_guide.Kind == GuideKind.Button)
            {
                var b = _guideButton;
                if (b == null || b.panel == null || !Displayed(b)) return false;
                Rect r = b.worldBound;
                if (float.IsNaN(r.width) || r.width < 1f || r.height < 1f) return false;
                var scroll = b.GetFirstAncestorOfType<ScrollView>();
                if (scroll != null && scroll.contentViewport != null)
                {
                    Rect view = scroll.contentViewport.worldBound;
                    float x0 = Mathf.Max(r.xMin, view.xMin), y0 = Mathf.Max(r.yMin, view.yMin);
                    float x1 = Mathf.Min(r.xMax, view.xMax), y1 = Mathf.Min(r.yMax, view.yMax);
                    if (x1 <= x0 || y1 <= y0) return false;
                    r = Rect.MinMaxRect(x0, y0, x1, y1);
                }
                return card.Overlaps(r);
            }
            Vector2 c;
            float radius;
            if (_app.World == null || !_app.World.GuideRingPanel(out c, out radius)) return false;
            radius = Mathf.Max(radius, GuideTouchRadius);
            return card.Overlaps(new Rect(c.x - radius, c.y - radius, radius * 2f, radius * 2f));
        }

        private static void DrawCoachArrow(MeshGenerationContext ctx)
        {
            Rect r = ctx.visualElement.contentRect;
            if (float.IsNaN(r.width) || r.width < 2f) return;
            var p = ctx.painter2D;
            bool hc = Settings.HighContrast;
            p.fillColor = hc ? new Color32(6, 8, 26, 255) : new Color32(14, 52, 68, 250);
            p.strokeColor = hc ? Color.white : new Color32(95, 240, 230, 255);
            p.lineWidth = hc ? 3f : 2f;
            p.BeginPath();
            p.MoveTo(new Vector2(r.xMin, r.yMin));
            p.LineTo(new Vector2(r.xMax, r.yMin));
            p.LineTo(new Vector2(r.center.x, r.yMax));
            p.ClosePath();
            p.Fill();
            p.BeginPath();
            p.MoveTo(new Vector2(r.xMin, r.yMin));
            p.LineTo(new Vector2(r.center.x, r.yMax));
            p.LineTo(new Vector2(r.xMax, r.yMin));
            p.Stroke();
        }

        // ------------------------------------------------------------------ the scene launch ring (audit 17)

        private VisualElement _launchLayer, _launchHost;
        private Button _launchRing;
        private Label _launchHint;
        private bool _launchRingShown, _launchHintKeep;
        private Game _ringHoldGame;
        private int _ringHoldShip = -1;
        private Vector2 _launchAt = new Vector2(float.NaN, float.NaN);
        private float _launchSize = -1f, _launchWobbleStart = -1f, _launchFillDrawn = -1f;
        private bool _launchRingGrace;
        private float _launchRingLastShown = -1000f;

        /// <summary>How long a ring hidden by the free band alone still counts for the guide.</summary>
        private const float LaunchRingGuideGraceSeconds = 0.5f;
        /// <summary>Screen pixels a shown ring may drift past the band's edge before it hides.</summary>
        private const float LaunchRingBandSlackPixels = 24f;

        /// <summary>
        /// The ring over the waiting hauler in the scene: a layer under the panels, and in it a holder
        /// that is moved (translate only) to follow the ship, with the button and its hint inside, so
        /// the guide's highlight (a sibling of the button) moves with it.
        /// </summary>
        private void BuildLaunchRing()
        {
            _launchLayer = new VisualElement { name = "launch-layer", pickingMode = PickingMode.Ignore };
            _launchLayer.AddToClassList("fill");
            int at = _labelLayer != null ? _root.IndexOf(_labelLayer) : -1;
            _root.Insert(at >= 0 ? at + 1 : _root.childCount, _launchLayer);
            _launchHost = Add(_launchLayer, "launch-ring-host");
            _launchHost.pickingMode = PickingMode.Ignore;
            _launchHost.style.display = DisplayStyle.None;
            _launchRing = new Button(() => { }) { name = "launch-ring", text = "" };
            _launchRing.AddToClassList("launch-ring");
            _launchRing.style.width = LaunchRingSize;
            _launchRing.style.height = LaunchRingSize;
            _launchRing.generateVisualContent += DrawLaunchRing;
            _launchRing.RegisterCallback<PointerDownEvent>(e =>
            {
                var s = _ringHold;
                if (e.button != 0 || s == null || s.Done) return;
                s.StartedAt = Time.unscaledTime;
                _keepHoldingUntil = -1f;
            }, TrickleDown.TrickleDown);
            _launchRing.RegisterCallback<PointerLeaveEvent>(e => EndHold(_ringHold, false));
            _launchRing.RegisterCallback<NavigationSubmitEvent>(e => { if (_ringHold != null) _ringHold.Complete(); }, TrickleDown.TrickleDown);
            _launchHost.Add(_launchRing);
            // Written only while the ring shows (UpdateLaunchRing), so no text check finds it hidden.
            _launchHint = Text(_launchHost, "", "launch-ring-hint");
            _launchHint.name = "launch-ring-hint";
            _launchHint.style.display = DisplayStyle.None;
        }

        /// <summary>
        /// The band the launch ring may stand in, in screen pixels from the top: from the bottom of the
        /// contract card to the top of the bottom HUD. Unlike FreeBandPixels it leaves out the toasts and
        /// the guide hint, which come and go (a toast lands just as the ring appears, and the hint's own
        /// text depends on the ring), so neither can hide the ring or make it flicker.
        /// </summary>
        private Vector2 LaunchRingBandPixels()
        {
            float screenHeight = Screen.height;
            Rect root = _root.worldBound;
            if (float.IsNaN(root.height) || root.height <= 1f) return new Vector2(0f, screenHeight);
            float topEnd = _contractHost.worldBound.yMax;
            float bottom = BottomHudTop();
            if (float.IsNaN(topEnd) || float.IsNaN(bottom)) return new Vector2(0f, screenHeight);
            float toPixels = screenHeight / root.height;
            float top = Mathf.Clamp((topEnd - root.yMin) * toPixels, 0f, screenHeight);
            float end = Mathf.Clamp((bottom - root.yMin) * toPixels, top, screenHeight);
            return new Vector2(top, end);
        }

        /// <summary>
        /// Shown while the first hauler waits for its launch, on the Map tab in the home system's
        /// overview with no overlay or card up, wherever the view can place the ship in the band
        /// between the contract card and the bottom HUD; in a scripted run only when a check asks.
        /// Held as long as the Fleet tab's control (LaunchHoldSeconds) it launches, through the same
        /// path. A press under way keeps the ring up whatever the band does.
        /// </summary>
        private void UpdateLaunchRing(float now)
        {
            if (_launchHost == null) return;
            var waiting = G.LaunchableHauler();
            bool want = waiting != null && LaunchRingAvailable && _app.Tab == Tab.Map && _app.ViewSystem == 0
                        && _app.FocusedBody < 0 && !_app.GalaxyOpen && !OverlayOpen && !IntroOpen && !RevealOpen
                        && _app.World != null && _root.panel != null;
            bool bandOnly = false;
            Vector2 local = Vector2.zero;
            float size = LaunchRingSize;
            if (want)
            {
                Vector2 p;
                float radius;
                want = _app.World.HaulerPadScreenPoint(waiting.Id, out p, out radius);
                if (want)
                {
                    // Screen pixels (origin bottom-left) to panel units (origin top-left, y flipped), by the
                    // root's own ratio, as FreeBandPixels and the safe area work it out: the root fills
                    // the screen, also when a scripted run draws the panel off-screen.
                    float screenFromTop = Screen.height - p.y;
                    Vector2 band = LaunchRingBandPixels();
                    float slack = _launchRingShown ? LaunchRingBandSlackPixels : 0f;
                    bool inBand = screenFromTop >= band.x - slack && screenFromTop <= band.y + slack;
                    bool holding = _ringHold != null && !_ringHold.Done && _ringHold.StartedAt >= 0f
                                   && _ringHoldShip == waiting.Id && ReferenceEquals(_ringHoldGame, G);
                    want = inBand || holding;
                    bandOnly = !want;
                    Rect root = _root.worldBound;
                    float kx = Screen.width > 0 && !float.IsNaN(root.width) ? root.width / Screen.width : 1f;
                    float ky = Screen.height > 0 && !float.IsNaN(root.height) ? root.height / Screen.height : 1f;
                    Vector2 panel = new Vector2(root.xMin + p.x * kx, root.yMin + screenFromTop * ky);
                    local = _launchLayer.WorldToLocal(panel);
                    size = Mathf.Max(LaunchRingSize, radius * 2f * kx);
                }
            }
            _launchRingShown = want;
            if (want) _launchRingLastShown = now;
            _launchRingGrace = !want && bandOnly && now - _launchRingLastShown < LaunchRingGuideGraceSeconds;
            SetShown(_launchHost, want);
            if (!want)
            {
                if (_ringHold != null) _ringHold.StartedAt = -1f;
                if (_launchHint.text.Length > 0) SetLabel(_launchHint, "");
                return;
            }

            if (_ringHold == null || _ringHold.Done || _ringHoldShip != waiting.Id || !ReferenceEquals(_ringHoldGame, G))
            {
                // The same hold as the Fleet tab's launch control (0.6 s), which the player may know already.
                var state = new HoldState { Seconds = LaunchHoldSeconds };
                state.ShortPress = () =>
                {
                    _keepHoldingUntil = Time.unscaledTime + KeepHoldingSeconds;
                    _launchWobbleStart = Settings.ReducedMotion || Still ? -1f : Time.unscaledTime;
                };
                state.Complete = () =>
                {
                    // Only the ring on screen launches (a scripted HoldButton on a hidden ring does nothing).
                    if (state.Done || !_launchRingShown) return;
                    state.Done = true;
                    state.StartedAt = -1f;
                    _keepHoldingUntil = -1f;
                    if (!_app.Run(G.LaunchFirstHauler(Now), Sfx.Launch)) return;
                    Haptics.Strong();
                    Toast(Strings.T("hud.launch.done"));
                    if (!Still && !Settings.CalmMode) HudMotion.Flare(_resbar, HudSkin.Teal);
                };
                _ringHold = state;
                _ringHoldShip = waiting.Id;
                _ringHoldGame = G;
                _launchRing.userData = state;
            }
            if (_ringHold.HeldLongEnough) _ringHold.Complete();

            if (Mathf.Abs(size - _launchSize) > 0.5f)
            {
                _launchSize = size;
                _launchRing.style.width = size;
                _launchRing.style.height = size;
            }
            // Follow the ship: the holder is translated, nothing is laid out or repainted for it.
            Vector2 to = new Vector2(Mathf.Round(local.x - size * 0.5f), Mathf.Round(local.y - size * 0.5f));
            if (to != _launchAt)
            {
                _launchAt = to;
                _launchHost.style.translate = new Translate(to.x, to.y);
            }

            // Linear, so the last part of the hold does not crawl.
            float fill = _ringHold.Fill();
            float quant = Mathf.Round(fill * 32f) / 32f;
            if (quant != _launchFillDrawn)
            {
                _launchFillDrawn = quant;
                _launchRing.MarkDirtyRepaint();
            }

            bool keep = KeepHoldingShown;
            if (keep != _launchHintKeep || _launchHint.text.Length == 0)
            {
                _launchHintKeep = keep;
                SetLabel(_launchHint, Strings.T(keep ? "hud.launch.keep_holding_scene" : "hud.launch.hold"));
                _launchHint.EnableInClassList("launch-ring-hint--keep", keep);
            }

            // A short tap wobbles the ring (static under Reduced motion).
            if (_launchWobbleStart >= 0f)
            {
                float t = now - _launchWobbleStart;
                if (t >= 0.45f || Settings.ReducedMotion)
                {
                    _launchWobbleStart = -1f;
                    _launchRing.style.rotate = StyleKeyword.Null;
                }
                else _launchRing.style.rotate = new Rotate(9f * Mathf.Sin(t * 40f) * (1f - t / 0.45f));
            }
        }

        /// <summary>
        /// The launch ring: a faint disc (so the hauler and its crates stay in view; a dark one in high
        /// contrast), a thin rim and the hold's radial fill in teal (white in high contrast).
        /// </summary>
        private void DrawLaunchRing(MeshGenerationContext ctx)
        {
            Rect r = ctx.visualElement.contentRect;
            float size = Mathf.Min(r.width, r.height);
            if (float.IsNaN(size) || size < 8f) return;
            var p = ctx.painter2D;
            var c = r.center;
            bool hc = Settings.HighContrast;
            float width = Mathf.Max(8f, size * 0.07f);
            float radius = size * 0.5f - width;
            p.fillColor = hc ? new Color(0.02f, 0.03f, 0.1f, 0.85f) : new Color(0.03f, 0.05f, 0.16f, 0.12f);
            p.BeginPath();
            p.Arc(c, radius, Angle.Degrees(0f), Angle.Degrees(360f), ArcDirection.Clockwise);
            p.Fill();
            p.lineCap = LineCap.Round;
            p.strokeColor = hc ? Color.white : new Color(0.37f, 0.94f, 0.90f, 0.55f);
            p.lineWidth = hc ? 4f : 2.5f;
            p.BeginPath();
            p.Arc(c, radius, Angle.Degrees(0f), Angle.Degrees(360f), ArcDirection.Clockwise);
            p.Stroke();
            float fill = Mathf.Max(0f, _launchFillDrawn);
            if (fill <= 0f) return;
            if (hc)
            {
                p.strokeColor = new Color(0.016f, 0.02f, 0.07f, 1f);
                p.lineWidth = width + 4f;
                p.BeginPath();
                p.Arc(c, radius, Angle.Degrees(-90f), Angle.Degrees(-90f + 360f * fill), ArcDirection.Clockwise);
                p.Stroke();
            }
            p.strokeColor = hc ? Color.white : new Color32(95, 240, 230, 255);
            p.lineWidth = width;
            p.BeginPath();
            p.Arc(c, radius, Angle.Degrees(-90f), Angle.Degrees(-90f + 360f * fill), ArcDirection.Clockwise);
            p.Stroke();
        }

        // ------------------------------------------------------------------ helpers

        private static bool Displayed(VisualElement e)
        {
            if (e == null || e.panel == null || e.style.display == DisplayStyle.None) return false;
            for (var p = e.parent; p != null; p = p.parent)
                if (p.style.display == DisplayStyle.None) return false;
            return true;
        }

        /// <summary>Shows or hides an element (display), writing the style only when it changes.</summary>
        private static void SetShown(VisualElement e, bool on)
        {
            if (e == null) return;
            var d = on ? DisplayStyle.Flex : DisplayStyle.None;
            if (e.style.display != d) e.style.display = d;
        }

        /// <summary>Sets a label's text and hides it while empty; writes only what changed.</summary>
        private static void SetLabel(Label l, string text)
        {
            if (l == null) return;
            text = text ?? "";
            if (l.text != text) l.text = text;
            SetShown(l, text.Length > 0);
        }
    }
}
