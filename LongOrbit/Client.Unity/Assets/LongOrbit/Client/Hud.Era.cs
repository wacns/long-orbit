using System;
using LongOrbit.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace LongOrbit.Client
{
    /// <summary>
    /// Station eras on the HUD (v0.31.0): one state machine, one of the _always actions.
    ///
    /// Idle: waits until an era is pending (Game.EraPending) and nothing covers the HUD (no overlay,
    /// no Refit card waiting, no era card open), unless the scripted run holds the ceremony
    /// (HoldEraCeremony). Then:
    /// - Card (eras 3 and 4, not Calm mode): the era card ("era-card") in the overlay slot, after
    ///   every other card but before a reveal: eyebrow "New era", the era's name, one warm line, what
    ///   changed (the sale step, a hauler bay, "The view widens"), See it ("era-see") and Later
    ///   ("era-later"). See it flies (below); Later draws the era at once and the wider camera comes
    ///   with the next view change.
    /// - Banner (era 2, or any era in Calm mode): the era banner (Hud.Banner, "era-banner"): a tap
    ///   flies (not Calm); its end acts like Later. In Calm mode the era is marked and drawn as the
    ///   banner shows, and a tap only closes it.
    /// - Flying: the Map tab and the home system, a frame for the camera to take the view, then the
    ///   world's pull-back (WorldView.BeginEraPullBack; a snap with Reduced motion) with the era
    ///   swell (AudioDirector.SetEra, none in Calm mode). A full-screen transparent "era-skip" button
    ///   jumps it to the end. When it ends the machine is Idle again.
    /// Leaving Card or Banner, whichever way (in Calm mode when the banner shows), marks the era
    /// shown (Game.MarkEraShown) and saves at once: the world draws GameState.EraShown, so marking is
    /// what changes it, and a killed app never replays it.
    ///
    /// Until the world draws the eras (WorldView.EraLookSupported false, the v0.31.0 seam), every era
    /// takes the Calm path: banner, marked and saved, ApplyEraNow, no card and no flight.
    /// The machine is the only caller of AudioDirector.SetEra: it also sends the era shown whenever it
    /// differs from the one last sent (startup, load, new game), for the era's music layer.
    /// </summary>
    public sealed partial class Hud
    {
        private enum EraState { Idle, Card, Banner, Flying }

        private EraState _eraState = EraState.Idle;
        private int _eraFrom = 1, _eraTo = 1;
        /// <summary>The game the machine works on: a different one (Start over, a load) starts it again.</summary>
        private Game _eraGame;
        /// <summary>The era last given to AudioDirector.SetEra; -1 before any.</summary>
        private int _eraSent = -1;
        /// <summary>The frame a flight was asked for (it starts a frame later), and whether the world's pull-back has begun.</summary>
        private int _eraFlyFrame = -1;
        private bool _eraFlyBegun;
        private Button _eraSkip;

        /// <summary>
        /// Holds the era machine in Idle (the scripted run: every phase sets it at its start, so
        /// pinned shots never meet an era card; only RunLadders releases it). Set on by Init in a
        /// scripted run, before the first HUD frame.
        /// </summary>
        public bool HoldEraCeremony;

        /// <summary>True while the era card is in the overlay slot.</summary>
        public bool EraCardOpen { get { return _eraState == EraState.Card; } }

        /// <summary>True while a pull-back started by the machine is under way (the skip layer is up).</summary>
        public bool EraFlying { get { return _eraState == EraState.Flying; } }

        /// <summary>Era cards shown and flights started so far. Used by the scripted smoke run.</summary>
        public int EraCardsShown { get; private set; }
        public int EraFlights { get; private set; }

        /// <summary>The Calm path for every era: Calm mode, or a world that does not draw the eras yet.</summary>
        private static bool EraCalmPath { get { return Settings.CalmMode || !WorldView.EraLookSupported; } }

        /// <summary>One of the _always actions: the era machine and the era's music layer.</summary>
        private void UpdateEra()
        {
            if (_app == null || G == null) return;
            if (!ReferenceEquals(_eraGame, G))
            {
                // A different game: whatever was under way belonged to the old one.
                bool cardWasOpen = _eraState == EraState.Card;
                _eraGame = G;
                _eraState = EraState.Idle;
                _eraSent = -1;
                RemoveEraSkip();
                if (_app.World != null) _app.World.ApplyEraNow(Math.Max(1, G.State.EraShown), false);
                if (cardWasOpen) _app.StructureVersion++;
            }
            int shown = Math.Max(1, G.State.EraShown);
            if (shown != _eraSent && _eraState != EraState.Flying)
            {
                _eraSent = shown;
                AudioDirector.SetEra(shown, false);
            }

            switch (_eraState)
            {
                case EraState.Idle:
                {
                    int pending = G.EraPending();
                    if (pending <= 0 || HoldEraCeremony || OverlayOpen || _app.PendingRefit != null) return;
                    _eraFrom = shown;
                    _eraTo = pending;
                    if (!EraCalmPath && pending >= 3)
                    {
                        _eraState = EraState.Card;
                        EraCardsShown++;
                        _app.StructureVersion++;   // the overlay slot builds the card (BuildModal)
                    }
                    else
                    {
                        _eraState = EraState.Banner;
                        QueueEraBanner(pending);
                    }
                    return;
                }
                case EraState.Flying:
                    UpdateEraFlight();
                    return;
            }
        }

        /// <summary>
        /// The era banner: the era's name and its line. Calm path: marked, saved and drawn as it
        /// shows, a tap only closes it. Otherwise a tap flies and its end acts like Later.
        /// </summary>
        private void QueueEraBanner(int era)
        {
            bool calm = EraCalmPath;
            var entry = new BannerEntry { Kind = BannerKind.Era, Era = era, Title = Strings.EraName(era), Sub = Strings.T("hud.era.text." + era) };
            if (calm)
            {
                entry.OnShown = () => EraMarkAndDraw(era);
                entry.OnTapped = () => EraDone();
                entry.OnExpired = () => EraDone();
            }
            else
            {
                // v0.31.0 review: the line says a tap plays the pull-back ("... Tap to see it"), and the
                // banner stays 6 s (Hud.Banner, once per save), so the moment is not missed.
                entry.Sub = Strings.F("hud.era.banner", Strings.T("hud.era.text." + era), Strings.T("hud.era.tap"));
                entry.OnTapped = () =>
                {
                    EraMark(era);
                    StartEraFlight(_eraFrom, era);
                };
                entry.OnExpired = () => EraMarkAndDraw(era);
            }
            QueueKind(entry);   // Hud.Banner: after the catches, breakpoints, ladders and milestones
        }

        /// <summary>Marks the era shown and saves at once (a killed app never replays it).</summary>
        private void EraMark(int era)
        {
            G.MarkEraShown(era);
            _app.Save();
        }

        /// <summary>Later, a banner's end, or the Calm path: marked and saved, the era drawn at once, the camera's distance at the next view change; the machine is Idle again.</summary>
        private void EraMarkAndDraw(int era)
        {
            EraMark(era);
            if (_app.World != null) _app.World.ApplyEraNow(era, false);
            if (_eraState != EraState.Flying) _eraState = EraState.Idle;
        }

        private void EraDone()
        {
            if (_eraState == EraState.Banner || _eraState == EraState.Card) _eraState = EraState.Idle;
        }

        /// <summary>
        /// The era card in the overlay slot: eyebrow, the era's name, one warm line, what changed and
        /// two buttons. Static with Reduced motion; its entrance plays once.
        /// </summary>
        private void BuildEraCard()
        {
            _modalHost.pickingMode = PickingMode.Position;
            var bg = Add(_modalHost, "modal-bg");
            PadSafe(bg, 0f);
            var card = Add(bg, "modal era-card");
            card.name = "era-card";
            ShadowUnder(bg, card);
            HudSkin.Decorate(card, SkinPart.GradientSurface, ModalSheen);
            int era = _eraTo;
            if (_eraCardEntered != era)
            {
                _eraCardEntered = era;
                if (!Still && !Settings.ReducedMotion) HudMotion.Enter(card);
                AudioDirector.Fx(Sfx.Reward);
            }
            var content = ModalScroll(card);
            var glyph = HudIcons.Make(IconId.Station, 96f, HudSkin.Teal, IconTealAccent);
            glyph.AddToClassList("reveal-icon");
            content.Add(glyph);
            Text(content, Strings.T("hud.era.eyebrow"), "eyebrow reveal-eyebrow");
            Text(content, Strings.EraName(era), "h1 reveal-title");
            Text(content, Strings.T("hud.era.text." + era), "body reveal-text");
            var what = Add(content, "inner");
            int level = G.StationLevel();
            // v0.31.0 review: the era's line already says the sale, so the list says only what is new:
            // a hauler bay, the wider view and, while the sale still steps up, the level where it next does.
            int bays = G.StationHaulerSlots(level) - G.StationHaulerSlots(level - 1);
            if (bays > 0) Text(what, Strings.F("hud.station.gain_bay", G.MaxHaulers(), G.MaxHaulers() - bays), "sub good");
            Text(what, Strings.T("hud.era.widens"), "sub good");
            int nextSale = G.NextStationSaleLevel();
            if (nextSale > 0) Text(what, Strings.F("hud.station.next_sale", nextSale), "sub");
            var row = Add(card, "row");
            Btn(row, "era-see", Strings.T("hud.era.see"), "btn-primary btn-flex", () =>
            {
                _eraCardEntered = -1;
                EraMark(era);
                StartEraFlight(_eraFrom, era);
            });
            Btn(row, "era-later", Strings.T("hud.era.later"), "btn-ghost btn-flex", () =>
            {
                _eraCardEntered = -1;
                EraMarkAndDraw(era);
                _overlayClosedAt = Time.unscaledTime;
                _app.StructureVersion++;
            });
        }

        private int _eraCardEntered = -1;

        // ------------------------------------------------------------------ the flight

        /// <summary>
        /// See it (or the Refit card's Start climbing): the Map tab and the home system's overview,
        /// then on the next frame the pull-back. The Calm path never flies: it draws the era at once.
        /// </summary>
        private void StartEraFlight(int fromEra, int toEra)
        {
            if (EraCalmPath || _app.World == null)
            {
                EraMarkAndDraw(toEra);
                _app.StructureVersion++;
                return;
            }
            _eraFrom = fromEra;
            _eraTo = toEra;
            _eraState = EraState.Flying;
            _eraFlyFrame = Time.frameCount;
            _eraFlyBegun = false;
            EraFlights++;
            if (_app.GalaxyOpen) _app.CloseGalaxy();
            if (_app.FocusedBody >= 0) _app.BackToSystem();
            if (_app.ViewSystem != 0) _app.SwitchSystem(0);
            _app.ClearSelection();
            // The Map tab turns the Fleet framing off (WorldView.FeelFleetCamera wants the Fleet tab).
            _app.SetTab(Tab.Map);
            _app.World.OnFocusChanged();
            _overlayClosedAt = Time.unscaledTime;
            _app.StructureVersion++;
        }

        /// <summary>
        /// Per frame while flying: a frame after the flight was asked for, the pull-back and the swell;
        /// the skip layer while it runs; Idle again when it has ended.
        /// </summary>
        private void UpdateEraFlight()
        {
            var world = _app.World;
            if (world == null) { _eraState = EraState.Idle; return; }
            if (!_eraFlyBegun)
            {
                if (Time.frameCount <= _eraFlyFrame) return;
                _eraFlyBegun = true;
                world.BeginEraPullBack(_eraFrom, _eraTo, Settings.ReducedMotion);
                _eraSent = _eraTo;
                AudioDirector.SetEra(_eraTo, !Settings.CalmMode);
                if (world.EraPullBackRunning) AddEraSkip();
                return;
            }
            if (world.EraPullBackRunning) return;
            RemoveEraSkip();
            _eraState = EraState.Idle;
        }

        /// <summary>The full-screen transparent "era-skip" button over the HUD while the pull-back runs: a tap jumps it to its end.</summary>
        private void AddEraSkip()
        {
            RemoveEraSkip();
            if (_root == null) return;
            var skip = new Button(() =>
            {
                AudioDirector.Fx(Sfx.Tap);
                if (_app.World != null) _app.World.SkipEraPullBack();
            }) { name = "era-skip", text = "" };
            skip.AddToClassList("era-skip");
            var s = skip.style;
            s.position = Position.Absolute;
            s.left = 0f;
            s.top = 0f;
            s.right = 0f;
            s.bottom = 0f;
            _root.Add(skip);
            _eraSkip = skip;
        }

        private void RemoveEraSkip()
        {
            if (_eraSkip == null) return;
            _eraSkip.RemoveFromHierarchy();
            _eraSkip = null;
        }

        /// <summary>
        /// The Refit card's Start climbing (Hud.Refit): an era the Refit made pending is marked and
        /// saved, then flown to with no era card (drawn at once on the Calm path).
        /// </summary>
        private void EraAfterRefit()
        {
            int pending = G.EraPending();
            if (pending <= 0) return;
            int from = Math.Max(1, G.State.EraShown);
            EraMark(pending);
            StartEraFlight(from, pending);
        }
    }
}
