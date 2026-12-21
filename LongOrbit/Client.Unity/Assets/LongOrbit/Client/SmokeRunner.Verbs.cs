using System.Collections;
using System.Collections.Generic;
using LongOrbit.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace LongOrbit.Client
{
    /// <summary>
    /// v0.30.0 "Something to catch", in the full run after the closing checks (they still see the
    /// late game as it always was) and before the story's Start over:
    /// RunVerbs, on the fixed-seed late game, with the verbs switched on for the scripted run
    /// (Hud.VerbsInSmoke, WorldView.TransientsInSmoke) and off again at the end:
    ///   0. entry made exact: both verbs unlocked, Drift Caches banked, no slot live, a cache
    ///      catchable; the verb dock clear of the station; every sound clip there;
    ///   1. a cache caught on return from the chip, paid exactly at docking, and the music bed;
    ///   2. the other caches opened at once;
    ///   3. Overdrive emptied;
    ///   4. a live Transient: chip, coach mark, object in the band above the sheet;
    ///   5. caught by tapping the object: the hauler's detour, the payout and its pop;
    ///   6. caught from the chip; 7. from the peek strip with a Full sheet, and at Larger text;
    ///   8. Reduced motion holding it still;
    ///   9. Overdrive: the ring, its coach mark once the screen is quiet (and out of the way of a
    ///      Transient that arrives under it), fired by a hold and by the Fire button, sale prices x5 for exactly the burn, amber trails, the station ring, the
    ///      vignette, the music, the scene budget with a Transient on screen, banked charges stacking;
    ///  10. Calm mode: auto-fire with no glow, a quiet chip, no object, the bed at half;
    ///  11. the Golden Derelict; 12. the Settings rows and auto-fire; 13. the Handbook's odds;
    ///  14. a migrated v0.29 save explaining itself once; 15. everything put back.
    /// RunSceneLaunch, after RunTapLaunch (Audit 17): hold to launch on the ship in the system view.
    ///
    /// The shared Advance is not changed: AdvanceTo and Land are this file's own.
    /// </summary>
    public sealed partial class SmokeRunner
    {
        /// <summary>A catch's flight and payout from the docking, past the catch's tick (CatchFlightSeconds is 6).</summary>
        private const long VerbLandMs = 6500;

        /// <summary>What a catch in flight will pay, copied when it is caught.</summary>
        private struct VerbFlight
        {
            public TransientKind Kind;
            public int Tier, ShipId, TradeSeconds;
            public long Credits, Data, Alloy, ReturnMs;
            public bool FromCache, Welcome;
        }

        /// <summary>The counters a payout moves, read before the catch.</summary>
        private struct VerbBefore
        {
            public long CreditsCaught, Data, Alloy, Caught, KindCount, Caches;
            public int Pops;
        }

        private bool _polled;
        private float _bedLevelNormal = -1f;

        // ------------------------------------------------------------------ helpers

        /// <summary>Moves the game clock forward to <paramref name="ms"/> (epoch) with the shared Advance; nothing when it is already past.</summary>
        private void AdvanceTo(long ms)
        {
            long d = ms - _app.NowMs;
            if (d > 0) Advance(d);
        }

        /// <summary>Three frames, in which GameApp pulls the catch reports and announces them.</summary>
        private IEnumerator Land() { yield return Frames(3); }

        /// <summary>Waits up to <paramref name="frames"/> frames for <paramref name="cond"/>; the result is in _polled.</summary>
        private IEnumerator PollFrames(System.Func<bool> cond, int frames)
        {
            _polled = cond();
            for (int i = 0; i < frames && !_polled; i++) { yield return null; _polled = cond(); }
        }

        /// <summary>Waits up to <paramref name="seconds"/> of real time for <paramref name="cond"/>; the result is in _polled.</summary>
        private IEnumerator PollSeconds(System.Func<bool> cond, float seconds)
        {
            float until = Time.realtimeSinceStartup + seconds;
            _polled = cond();
            while (!_polled && Time.realtimeSinceStartup < until) { yield return null; _polled = cond(); }
        }

        private float _bedStable;

        /// <summary>
        /// Waits until the music bed plays at a settled level: two readings half a second apart
        /// agree within 2% (BedLevel may be fading). The level is in _bedStable, 0 when it never settled.
        /// </summary>
        private IEnumerator StableBedLevel(int tries)
        {
            _bedStable = 0f;
            for (int i = 0; i < tries; i++)
            {
                float a = AudioDirector.BedPlaying ? AudioDirector.BedLevel : 0f;
                yield return new WaitForSecondsRealtime(0.5f);
                float b = AudioDirector.BedPlaying ? AudioDirector.BedLevel : 0f;
                if (a > 0f && b > 0f && Mathf.Abs(a - b) <= 0.02f * Mathf.Max(a, b)) { _bedStable = b; yield break; }
            }
        }

        /// <summary>
        /// Brings the clock to a live Transient (a slot, not a cache offer) <paramref name="leadMs"/>
        /// after it appears, and says whether one is live then. Unless <paramref name="fresh"/>, a slot
        /// already live with more than 10 s left is used as it is. A live slot stays about 20 s of
        /// real time, so every caller acts on it within a few frames.
        /// </summary>
        private bool ToLiveTransient(long leadMs, bool fresh)
        {
            if (!fresh)
            {
                var cur = G.CurrentTransient();
                if (cur.Live && !cur.FromCache && cur.LeaveMs - _app.NowMs > 10_000) return true;
            }
            var next = G.NextTransient();
            if (next.AppearMs <= 0) return false;
            AdvanceTo(next.AppearMs + leadMs);
            var now = G.CurrentTransient();
            return now.Live && !now.FromCache && now.Slot == next.Slot;
        }

        private VerbFlight CopyFlight()
        {
            var c = G.State.Catch;
            return new VerbFlight
            {
                Kind = c.Kind, Tier = c.Tier, ShipId = c.ShipId, TradeSeconds = c.TradeSeconds,
                Credits = c.Credits, Data = c.Data, Alloy = c.Alloy, ReturnMs = c.ReturnMs,
                FromCache = c.FromCache, Welcome = c.Welcome,
            };
        }

        private VerbBefore ReadBefore(TransientKind kind)
        {
            var s = G.State.Stats;
            return new VerbBefore
            {
                CreditsCaught = s.CreditsCaught, Data = G.State.ResearchData, Alloy = G.State.Station.Alloy,
                Caught = s.TransientsCaught, KindCount = KindCaught(kind), Caches = s.CachesCaught, Pops = _app.Hud.CatchPopsShown,
            };
        }

        /// <summary>The per-kind catch counter.</summary>
        private long KindCaught(TransientKind kind)
        {
            var s = G.State.Stats;
            switch (kind)
            {
                case TransientKind.IceComet: return s.CometsCaught;
                case TransientKind.PulsarEcho: return s.PulsarsCaught;
                case TransientKind.TradeConvoy: return s.ConvoysCaught;
                case TransientKind.Derelict: return s.DerelictsCaught;
                case TransientKind.GoldenDerelict: return s.GoldenDerelicts;
                default: return 0;
            }
        }

        private static string KindName(TransientKind kind) { return Strings.T("verb.transient.kind." + (int)kind); }

        /// <summary>An amount in internal units is a whole, round number of its unit (WeeklyEvents.RoundUpNice), or 0.</summary>
        private static bool NiceAmount(long amount, Res r)
        {
            if (amount == 0) return true;
            long whole = Format.Whole(amount, r);
            return whole > 0 && whole * Units.Scale(r) == amount && WeeklyEvents.RoundUpNice(whole) == whole;
        }

        /// <summary>
        /// After a catch has docked: exactly what was fixed at the catch arrived. Credits through the
        /// catch counter (exact: sales during the flight do not touch it); data and alloy by the
        /// balance (at least the amount: labs and deliveries add to them; alloy past the station's cap
        /// is sold); a convoy opens a Trade Window. The amount is a round number, as its pop shows it.
        /// </summary>
        private IEnumerator CheckPayout(VerbFlight f, VerbBefore b, string what)
        {
            var hud = _app.Hud;
            yield return PollFrames(() => hud.CatchPopsShown > b.Pops, 60);
            var s = G.State.Stats;
            Check(!G.CatchInFlight, what + ": the hauler has docked");
            Check(s.TransientsCaught == b.Caught + 1 && KindCaught(f.Kind) > b.KindCount,
                  what + ": the catch and its kind are counted (" + KindName(f.Kind) + ", " + s.TransientsCaught + " caught)");
            Check(s.CreditsCaught - b.CreditsCaught == f.Credits,
                  what + ": catch credits rose by exactly the " + Format.Amount(f.Credits, Res.Credits) + " fixed at the catch ("
                  + Format.Amount(s.CreditsCaught - b.CreditsCaught, Res.Credits) + ")");
            if (f.Data > 0)
                Check(G.State.ResearchData - b.Data >= f.Data, what + ": research data rose by at least the " + Format.Amount(f.Data, Res.Data) + " caught");
            if (f.Alloy > 0)
                Check(G.State.Station.Alloy - b.Alloy >= f.Alloy || G.State.Station.Alloy >= G.StationCap(Res.Alloy, G.StationLevel()),
                      what + ": the station's alloy rose by the " + Format.Amount(f.Alloy, Res.Alloy) + " caught (or filled its store)");
            if (f.TradeSeconds > 0)
                Check(G.TradeWindowActive && G.TradeWindowEndsMs > G.State.LastSettledMs, what + ": a Trade Window of " + f.TradeSeconds + " s is open");
            Check(f.Credits > 0 || f.Data > 0 || f.Alloy > 0 || f.TradeSeconds > 0, what + ": the catch carried a reward (tier " + f.Tier + ")");
            Check(NiceAmount(f.Credits, Res.Credits) && NiceAmount(f.Data, Res.Data) && NiceAmount(f.Alloy, Res.Alloy),
                  what + ": the amount is a round number (" + Format.Amount(f.Credits, Res.Credits) + " credits, " + Format.Amount(f.Data, Res.Data)
                  + " data, " + Format.Amount(f.Alloy, Res.Alloy) + " alloy)");
            Check(_polled, what + ": a reward pop shows at the station (" + hud.CatchPopsShown + " so far)");
        }

        /// <summary>Text of the named element and everything under it.</summary>
        private string VerbText(string name)
        {
            var e = _app.Document.rootVisualElement.Q(name);
            if (e == null) return "";
            var sb = new System.Text.StringBuilder();
            if (e is TextElement self) sb.Append(self.text).Append(' ');
            e.Query<TextElement>().ForEach(t => { if (t != e) sb.Append(t.text).Append(' '); });
            return sb.ToString();
        }

        /// <summary>A shown text element anywhere in the HUD contains every part.</summary>
        private bool VerbShowsAll(params string[] parts)
        {
            bool found = false;
            _app.Document.rootVisualElement.Query<TextElement>().ForEach(e =>
            {
                if (found || string.IsNullOrEmpty(e.text) || e.resolvedStyle.display == DisplayStyle.None) return;
                bool all = true;
                foreach (var p in parts) if (e.text.IndexOf(p, System.StringComparison.Ordinal) < 0) all = false;
                if (all) found = true;
            });
            return found;
        }

        /// <summary>The verb dock's bottom edge in screen pixels from the top, or -1 when it has no size.</summary>
        private float DockBottomPixels()
        {
            var root = _app.Document.rootVisualElement;
            var dock = root.Q("verb-dock");
            if (dock == null || dock.panel == null) return -1f;
            Rect r = root.worldBound, d = dock.worldBound;
            if (float.IsNaN(d.height) || d.height < 1f || r.height < 1f) return -1f;
            return (d.yMax - r.yMin) * Screen.height / r.height;
        }

        /// <summary>The boost the readouts show while Overdrive runs alone ("x5").</summary>
        private string BoostText(int permille) { return Strings.F("verb.boost.suffix", permille / 1000); }

        /// <summary>The income readouts (the top bar's and the peek strip's) show the boost.</summary>
        private bool ReadoutShowsBoost(int permille)
        {
            string boost = BoostText(permille);
            return VerbText("income-rate").Contains(boost) || VerbText("peek-income").Contains(boost);
        }

        /// <summary>A selling route's plan with a price, or null.</summary>
        private RoutePlan SoldRoute()
        {
            if (G.Plan == null) return null;
            foreach (var rp in G.Plan.Routes) if (rp != null && rp.Sold && rp.BasePrice > 0) return rp;
            return null;
        }

        /// <summary>Lets a running burn and an open Trade Window end, so the next price check starts from the base.</summary>
        private void EndBoosts()
        {
            if (G.OverdriveActive) AdvanceTo(G.OverdriveEndsMs + 1000);
            if (G.TradeWindowActive) AdvanceTo(G.TradeWindowEndsMs + 1000);
        }

        /// <summary>The plain home-system overview on the Map tab.</summary>
        private void VerbsHome()
        {
            if (_app.GalaxyOpen) _app.CloseGalaxy();
            if (_app.FocusedBody >= 0) _app.BackToSystem();
            if (_app.ViewSystem != 0) _app.SwitchSystem(0);
            _app.SetTab(Tab.Map);
            _app.ClearSelection();
        }

        // ------------------------------------------------------------------ RunVerbs

        /// <summary>
        /// The rules' config with both verbs switched on: GameConfig.CreateDefault since v0.30.1. A
        /// scripted run plays them off (GameApp.RulesForThisRun), so the checks that load a save to
        /// see the verbs (the migrated v0.29 save) say so here.
        /// </summary>
        private static GameConfig VerbConfig()
        {
            var c = GameConfig.CreateDefault();
            c.OverdriveEnabled = true;
            c.TransientsEnabled = true;
            return c;
        }

        private IEnumerator RunVerbs()
        {
            var hud = _app.Hud;
            TakeSettings();
            var sheet0 = hud.SheetNow;
            // A scripted run plays the verbs switched off (GameApp.RulesForThisRun): switch them on in
            // this game's rules for the section (they unlock at the next settlement) and back off at the
            // end, for every game it used.
            var game0 = G;
            bool overdrive0 = game0.Config.OverdriveEnabled, transients0 = game0.Config.TransientsEnabled;
            game0.Config.OverdriveEnabled = true;
            game0.Config.TransientsEnabled = true;
            try
            {
                // The coach marks are marked seen before the verbs show, so none opens at a moment that
                // depends on the wall clock; the steps that check them clear their flag first.
                Settings.MarkIntroSeen("transients");
                Settings.MarkIntroSeen("overdrive");
                Settings.CalmMode = false;
                Settings.ReducedMotion = false;
                Settings.OverdriveAutoFire = false;
                Settings.TextSize = TextSize.Normal;
                // The music checks need something to hear: sound on and the music at its default.
                Settings.Sound = true;
                if (Settings.MusicVolume <= 0) Settings.MusicVolume = Settings.DefaultMusicVolume;
                Hud.VerbsInSmoke = true;
                WorldView.TransientsInSmoke = true;

                yield return VerbsEntry();
                yield return VerbsCaches();
                yield return VerbsLiveCatches();
                yield return VerbsReducedMotion();
                yield return VerbsOverdrive();
                yield return VerbsCalm();
                yield return VerbsGolden();
                yield return VerbsSettingsAndHandbook();
                yield return VerbsMigratedSave();
            }
            finally
            {
                // 15. Exit: nothing of the verbs shows or fires in the rest of the run.
                Hud.VerbsInSmoke = false;
                WorldView.TransientsInSmoke = false;
                game0.Config.OverdriveEnabled = overdrive0;
                game0.Config.TransientsEnabled = transients0;
                if (G != null && G != game0)
                {
                    G.Config.OverdriveEnabled = overdrive0;
                    G.Config.TransientsEnabled = transients0;
                }
                RestoreSettings();
            }
            Check(!Hud.VerbsInSmoke && !WorldView.TransientsInSmoke && !G.Config.OverdriveEnabled && !G.Config.TransientsEnabled && Settings.CalmMode == _calm0 && Settings.OverdriveAutoFire == _autoFire0
                  && Settings.MusicVolume == _music0 && Settings.TextSize == _textSize0, "the verbs are switched off again and the settings are back as they were");
            VerbsHome();
            hud.SetSheetState(sheet0);
            _app.World.OnFocusChanged();
            _app.StructureVersion++;
            // The story's first shots follow: let the banners, coach marks and toasts of this section go first.
            yield return PollSeconds(() => !hud.BannerShown && !hud.BreakpointBannerShown && hud.CoachShown == null && !hud.OverlayOpen, 8f);
            yield return new WaitForSecondsRealtime(3.4f);
        }

        // ------------------------------------------------------------------ 0. entry

        private IEnumerator VerbsEntry()
        {
            var hud = _app.Hud;
            var world = _app.World;
            VerbsHome();
            _app.World.OnFocusChanged();
            hud.SetSheetState(Hud.SheetState.Half);
            yield return new WaitForSecondsRealtime(0.6f);

            // The scripted run plays the verbs off; RunVerbs switched them on in this game's rules, and the
            // next settlement unlocks them (two haulers and a breakpoint are long since there).
            if (!G.TransientsUnlocked || !G.OverdriveUnlocked) Advance(1000);
            string granted = "";
            if (!G.TransientsUnlocked || !G.OverdriveUnlocked)
            {
                // TEST GRANT (in memory): a breakpoint Extractor and a further hauler, through a command so the unlocks are noted.
                foreach (var c in G.State.Colonies)
                    foreach (var f in c.Facilities)
                        if (granted.Length == 0 && f.Type == FacilityType.Extractor && f.Level > 0 && f.Level < 5) { f.Level = 5; granted = "an Extractor set to level 5"; }
                G.State.Credits += 1_000_000L * Units.Credits;
                G.State.Station.Alloy += 500 * Units.Alloy;
                G.BuyHauler(_app.NowMs);
                Advance(1000);
                granted = (granted.Length > 0 ? granted + " and " : "") + "a hauler bought";
            }
            Check(G.TransientsUnlocked && G.OverdriveUnlocked, "switched on in the rules, Transients and Overdrive unlock at the next settlement ("
                  + (granted.Length > 0 ? "needed a test grant: " + granted : "no grant needed") + ")");

            // Make the entry exact: at least two caches banked (one to catch, the rest to open), no slot live, never caught.
            for (int step = 0; step < 6 && G.DriftCacheCount < 2; step++) Advance(240_000);
            // Unlocked only now, the gauge starts half full (OverdriveFirstFillNotches) and fills while
            // routes deliver: a few more minutes if it has not reached its first charge yet.
            for (int step = 0; step < 4 && G.OverdriveCharges() < 1; step++) Advance(120_000);
            var live = G.CurrentTransient();
            if (live.Live && !live.FromCache) AdvanceTo(live.LeaveMs + 1000);
            bool caughtBefore = G.State.LastCatchMs > 0;
            if (caughtBefore) G.State.LastCatchMs = 0;
            yield return Frames(3);
            live = G.CurrentTransient();
            Check(G.DriftCacheCount >= 1 && !(live.Live && !live.FromCache) && G.CacheCatchAvailable(),
                  "at entry Drift Caches are banked (" + G.DriftCacheCount + "), no Transient is live and the oldest cache can be caught"
                  + (caughtBefore ? " (a catch before RunVerbs was forgotten)" : ""));
            Check(G.State.Stats.TransientsCaught == 0 && !caughtBefore, "nothing was caught before the verbs were shown");
            Check(G.OverdriveCharges() >= 1, "the Overdrive gauge charged while haulers delivered (" + G.OverdriveCharges() + " charges) and nothing fired it");

            // The dock sits in the band above the sheet and never covers the station, at Normal text.
            Vector2 station = world.StationScreenPoint;
            var dock = _app.Document.rootVisualElement.Q("verb-dock");
            Check(hud.VerbDockShown && dock != null && station != Vector2.zero && !dock.worldBound.Contains(station),
                  "the verb dock is shown and clear of the station at Normal text (dock " + (dock != null ? dock.worldBound.ToString() : "none") + ", station " + station + ")");
            Check(hud.OverdriveRingShown, "the Overdrive ring is in the dock");

            // Audit 10: every sound plays once, and none of them is a missing clip.
            var missingClips = new List<string>();
            for (int i = 0; i < SoundBank.SfxCount; i++)
            {
                var sfx = (Sfx)i;
                AudioDirector.Fx(sfx);
                var clip = SoundBank.Get(sfx);
                if (clip == null || clip.samples <= 0) missingClips.Add(sfx.ToString());
            }
            Check(missingClips.Count == 0, "each of the " + SoundBank.SfxCount + " sounds plays once with a clip of its own"
                  + (missingClips.Count > 0 ? " (missing: " + string.Join(", ", missingClips) + ")" : ""));
            yield return Frames(2);
        }

        // ------------------------------------------------------------------ 1-3. caches

        private IEnumerator VerbsCaches()
        {
            var hud = _app.Hud;

            // --- 1. a cache caught on return: the chip offers the oldest one, caught in full
            yield return Frames(2);
            var offer = G.CurrentTransient();
            Check(offer.Live && offer.FromCache && hud.CatchChipShown && hud.CatchChipText.Contains(Strings.T("verb.transient.from_cache")),
                  "after half an hour without a catch the chip offers the oldest Drift Cache: \"" + hud.CatchChipText + "\"");
            var before = ReadBefore(offer.Kind);
            Check(hud.Click("transient-catch"), "the chip can be pressed");
            var flight = CopyFlight();
            Check(G.CatchInFlight && flight.FromCache && flight.Welcome, "pressing the chip sends a hauler for the cache, at the welcome rate");
            Advance(VerbLandMs);
            yield return Land();
            yield return CheckPayout(flight, before, "the cache caught from the chip");
            Check(G.State.Stats.CachesCaught == before.Caches + 1, "the caught cache is counted (" + G.State.Stats.CachesCaught + ")");

            // Audit 10: the generative bed plays once the verbs are there (within 300 frames of the first catch).
            if (Settings.MusicLevel > 0f)
            {
                yield return PollFrames(() => AudioDirector.BedPlaying && AudioDirector.BedLevel > 0f, 300);
                Check(_polled, "the music bed plays within 300 frames of the first catch (level " + AudioDirector.BedLevel.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture) + ")");
                // Its settled level, with no burn running, for the Calm mode check.
                yield return StableBedLevel(8);
                _bedLevelNormal = _bedStable;
                Check(_bedLevelNormal > 0f, "the music bed settles at a steady level (" + _bedLevelNormal.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture) + ")");
            }
            else Check(true, "the music bed is not checked: music is at 0 on this device");

            // --- 2. the rest opened at once
            if (G.DriftCacheCount > 0)
            {
                yield return Frames(2);
                Check(hud.CacheChipShown, "the Drift Cache button shows the caches left (" + G.DriftCacheCount + ")");
                yield return Shot("37b_drift_caches");
                long opened0 = G.State.Stats.DriftCachesOpened;
                int left = G.DriftCacheCount;
                Check(hud.Click("drift-caches"), "the Drift Cache button can be pressed");
                Check(G.DriftCacheCount == 0 && G.State.Stats.DriftCachesOpened == opened0 + left, "Open empties the bank and counts every cache (" + left + ")");
                yield return Frames(2);
                Check(!hud.CacheChipShown, "the Drift Cache button goes once the bank is empty");
            }
            else Check(false, "a second Drift Cache was banked at entry to open (none left)");

            // --- 3. Overdrive from empty, with no burn or Trade Window running
            EndBoosts();
            G.State.OverdriveCharge = 0;
            yield return Frames(2);
        }

        // ------------------------------------------------------------------ 4-7. live catches

        private IEnumerator VerbsLiveCatches()
        {
            var hud = _app.Hud;
            var world = _app.World;
            string leftWord = Strings.F("verb.transient.left", "").Trim();

            // --- 4. a Transient live: chip, coach mark, object
            Settings.ClearIntro("transients");
            int bells0 = AudioDirector.RequestCount(Sfx.Transient);
            Check(ToLiveTransient(2000, true), "a Transient appears on its schedule (" + KindName(G.CurrentTransient().Kind) + ")");
            yield return Frames(3);
            var live = G.CurrentTransient();
            string chip = hud.CatchChipText;
            Check(hud.CatchChipShown && chip.Contains(KindName(live.Kind)) && chip.Contains(" to ") && chip.Contains(leftWord),
                  "the catch chip names the kind, the range and the time left: \"" + chip + "\"");
            Check(AudioDirector.RequestCount(Sfx.Transient) > bells0, "its arrival plays the Transient sound");
            yield return PollFrames(() => hud.CoachShown == "transients", 60);
            Check(_polled, "the first live Transient brings its coach mark (" + (hud.CoachShown ?? "none") + ")");
            Check(world.TransientDrawn, "the Transient is drawn in the system view");
            Check(world.TransientBand.Contains(world.TransientScreenPoint),
                  "it crosses the band above the sheet (at " + world.TransientScreenPoint + ", band " + world.TransientBand + ")");
            CheckNoMissingKeys("with a live Transient");
            yield return Shot("36_transient_live");

            // --- 5. caught by tapping the object
            if (!ToLiveTransient(1000, false)) Check(false, "a Transient is live for the tap");
            yield return Frames(2);
            live = G.CurrentTransient();
            var before = ReadBefore(live.Kind);
            Check(world.TransientDrawn, "the Transient is drawn for the tap");
            world.HandleTap(world.TransientScreenPoint);
            var flight = CopyFlight();
            Check(G.CatchInFlight && !flight.FromCache && flight.Kind == live.Kind, "tapping the Transient in the system view sends a hauler for it");
            yield return Frames(2);
            Check(world.DetourShipId >= 0 && world.DetourShipId == G.State.Catch.ShipId, "the catching hauler leaves its route to fetch it (ship " + world.DetourShipId + ")");
            yield return PollFrames(() => hud.CoachShown != "transients", 30);
            Check(_polled, "the coach mark closes on the catch");
            Advance(3000);
            yield return Shot("36a_catch_flight");
            Advance(VerbLandMs - 3000);
            yield return Land();
            yield return CheckPayout(flight, before, "the Transient caught by a tap");
            Check(world.DetourShipId < 0, "the hauler is back on its route after docking");
            yield return Shot("36b_catch_pop");

            // --- 6. caught from the chip
            Check(ToLiveTransient(1000, true), "the next Transient appears");
            yield return Frames(3);
            live = G.CurrentTransient();
            before = ReadBefore(live.Kind);
            Check(hud.CatchChipShown && hud.Click("transient-catch") && G.CatchInFlight, "the chip catches a live Transient");
            flight = CopyFlight();
            yield return Frames(2);
            Check(hud.CatchChipText.Length == 0 || hud.CatchChipText.Contains(Strings.T("verb.transient.flying")) || !hud.CatchChipShown,
                  "while the hauler flies the chip says so or steps aside (\"" + hud.CatchChipText + "\")");
            Advance(VerbLandMs);
            yield return Land();
            yield return CheckPayout(flight, before, "the Transient caught from the chip");

            // --- 7. from the peek strip with the sheet at Full
            _app.SetTab(Tab.Command);
            yield return Frames(2);
            Check(ToLiveTransient(1000, true), "a Transient is live with the sheet at Full");
            yield return Frames(2);
            hud.SetSheetState(Hud.SheetState.Full);
            yield return Frames(4);
            Check(!hud.VerbDockShown && hud.PeekCatchShown && hud.PeekFits(), "with the sheet at Full the dock steps aside and the peek strip carries the catch, inside the strip");
            live = G.CurrentTransient();
            before = ReadBefore(live.Kind);
            Check(hud.Click("peek-catch") && G.CatchInFlight, "the peek strip's Catch sends a hauler");
            flight = CopyFlight();
            Advance(VerbLandMs);
            yield return Land();
            yield return CheckPayout(flight, before, "the Transient caught from the peek strip");

            // ... and at Larger text with the sheet at Half: the dock fits above the sheet, or the peek pill carries it
            Settings.TextSize = TextSize.Larger;
            Check(ToLiveTransient(1000, true), "a Transient is live at Larger text");
            yield return Frames(2);
            hud.SetSheetState(Hud.SheetState.Half);
            yield return Frames(4);
            float dockBottom = DockBottomPixels();
            Vector2 band = hud.FreeBandPixels();
            bool dockFits = hud.VerbDockShown && dockBottom >= 0f && dockBottom <= band.y + 2f;
            Check(dockFits || hud.PeekCatchShown, "at Larger text the dock fits above the sheet or the peek strip carries the catch (dock bottom "
                  + dockBottom.ToString("0") + " px, sheet top " + band.y.ToString("0") + " px, peek pill " + hud.PeekCatchShown + ")");
            Check(hud.LayoutFits(), "the HUD fits at Larger text with a live Transient (" + hud.LayoutSummary() + ")");
            live = G.CurrentTransient();
            before = ReadBefore(live.Kind);
            Check(hud.Click(dockFits && hud.CatchChipShown ? "transient-catch" : "peek-catch") && G.CatchInFlight, "it is caught at Larger text");
            flight = CopyFlight();
            Advance(VerbLandMs);
            yield return Land();
            yield return CheckPayout(flight, before, "the Transient caught at Larger text");
            Settings.TextSize = TextSize.Normal;
            VerbsHome();
            hud.SetSheetState(Hud.SheetState.Half);
            yield return Frames(4);
        }

        // ------------------------------------------------------------------ 8. Reduced motion

        private IEnumerator VerbsReducedMotion()
        {
            var hud = _app.Hud;
            var world = _app.World;
            var inv = System.Globalization.CultureInfo.InvariantCulture;

            // With motion: it moves along its path (so the still check below can fail).
            Settings.ReducedMotion = false;
            Check(ToLiveTransient(3000, true), "a Transient is live for the motion check");
            yield return Frames(3);
            Vector2 a = world.TransientScreenPoint;
            yield return new WaitForSecondsRealtime(0.5f);
            Vector2 b = world.TransientScreenPoint;
            Check(world.TransientDrawn && (b - a).magnitude > 1f, "the Transient drifts across the view (" + (b - a).magnitude.ToString("0.0", inv) + " px in 0.5 s)");

            // Reduced motion: held still in the middle of its path, and the chip stands where it appears.
            Settings.ReducedMotion = true;
            Check(ToLiveTransient(1000, true), "a Transient is live with Reduced motion");
            yield return null;
            var chip = _app.Document.rootVisualElement.Q("transient-catch");
            Rect r0 = chip != null ? chip.worldBound : new Rect();
            yield return Frames(6);
            Rect r1 = chip != null ? chip.worldBound : new Rect();
            Check(hud.CatchChipShown && Mathf.Abs(r1.x - r0.x) < 0.5f && Mathf.Abs(r1.y - r0.y) < 0.5f, "with Reduced motion the chip stands where it appears");
            a = world.TransientScreenPoint;
            yield return new WaitForSecondsRealtime(0.5f);
            b = world.TransientScreenPoint;
            Check(world.TransientDrawn && (b - a).magnitude < 0.5f, "with Reduced motion the Transient holds still (" + (b - a).magnitude.ToString("0.00", inv) + " px in 0.5 s)");
            Settings.ReducedMotion = false;
            yield return Frames(2);
        }

        // ------------------------------------------------------------------ 9. Overdrive

        private IEnumerator VerbsOverdrive()
        {
            var hud = _app.Hud;
            var world = _app.World;
            int od = G.Config.OverdriveSalePermille;
            int burnMs = G.OverdriveBurnSeconds() * 1000;
            EndBoosts();   // a convoy caught above may have opened a Trade Window (x2): the x5 checks start from the base

            // --- ready, with a Transient live
            Check(ToLiveTransient(1000, true), "a Transient is live for the Overdrive checks");
            G.State.OverdriveCharge = G.OverdriveChargePerCharge;
            yield return Frames(3);
            Check(hud.OverdriveRingShown && hud.ButtonReady("od-tap") && hud.RingText.Contains(BoostText(od)),
                  "a full charge readies the ring (\"" + hud.RingText + "\") and the Fire button");

            // --- its coach mark waits for a quiet screen
            Settings.ClearIntro("overdrive");
            yield return Frames(3);
            Check(hud.CoachShown != "overdrive", "the Overdrive coach mark waits while a Transient is live");
            var live = G.CurrentTransient();
            if (live.Live && !live.FromCache) AdvanceTo(live.LeaveMs + 1000);
            yield return new WaitForSecondsRealtime(3.2f);
            yield return PollSeconds(() => hud.CoachShown == "overdrive", 3f);
            Check(_polled, "once the Transient has gone the coach mark explains Overdrive (" + (hud.CoachShown ?? "none") + ")");
            CheckNoMissingKeys("with the Overdrive coach mark");
            yield return Shot("37_overdrive_ready");

            // --- v0.30.1: a Transient arriving while the coach mark is up closes it unseen (the card sits
            // where the dock puts the catch chip), and it opens again once the Transient has gone
            Check(ToLiveTransient(1000, true), "a Transient arrives while the Overdrive coach mark is up");
            yield return PollFrames(() => hud.CoachShown != "overdrive", 10);
            Check(_polled && !Settings.IntroSeen("overdrive"), "a Transient arriving under the Overdrive coach mark closes it, not marked seen");
            yield return PollFrames(() => hud.CatchChipTakesTaps, 10);
            Check(_polled, "with that coach mark closed a tap on the catch chip reaches the chip");
            live = G.CurrentTransient();
            if (live.Live && !live.FromCache) AdvanceTo(live.LeaveMs + 1000);
            yield return PollSeconds(() => hud.CoachShown == "overdrive", 8f);
            Check(_polled, "once that Transient has gone the Overdrive coach mark opens again (" + (hud.CoachShown ?? "none") + ")");

            // --- hold to fire
            var route = SoldRoute();
            Check(route != null && route.Price == route.BasePrice, "a selling route is at its base price before the burn");
            Check(hud.HoldButton("od-ring"), "holding the ring fires Overdrive");
            long burn = G.OverdriveEndsMs - G.State.LastSettledMs;
            Check(G.OverdriveActive && burn == burnMs, "Overdrive runs for exactly " + burnMs / 1000 + " s (" + burn + " ms)");
            route = SoldRoute();
            Check(route != null && route.Price == route.BasePrice * od / 1000, "every sale pays x" + od / 1000 + " during the burn ("
                  + (route != null ? route.Price + " against " + route.BasePrice : "no selling route") + ")");
            yield return PollFrames(() => hud.CoachShown == null, 30);
            Check(_polled, "the coach mark closes on the fire");
            yield return PollFrames(() => hud.OverdriveVignetteShown && world.HaulerTrailsAmber && world.OverdriveLookOn, 30);
            Check(hud.OverdriveVignetteShown, "the amber vignette shows during the burn");
            Check(world.HaulerTrailsAmber, "the hauler trails burn amber");
            Check(world.OverdriveLookOn, "the ring turns round the station");
            yield return PollFrames(() => ReadoutShowsBoost(od), 30);
            Check(_polled, "the income readout shows " + BoostText(od) + " (\"" + VerbText("income-rate").Trim() + "\")");
            if (Settings.MusicLevel > 0f)
            {
                yield return PollFrames(() => SoundBank.MusicBurn != null && AudioDirector.BurnTarget > 0f, 120);
                Check(_polled, "the burn's music phrase is built and plays within 120 frames");
            }
            yield return Shot("37a_overdrive_burn");

            // --- the scene budget with a burn and a Transient on screen (a burn ends before the next slot: fire again there)
            EndBoosts();
            Check(ToLiveTransient(1000, true), "a Transient is live for the scene budget");
            G.State.OverdriveCharge = G.OverdriveChargePerCharge;
            yield return Frames(2);
            Check(hud.Click("od-tap") && G.OverdriveActive, "the Fire button fires Overdrive");
            yield return Frames(3);
            Check(G.OverdriveActive && world.TransientDrawn && world.OverdriveLookOn, "a burn runs with a Transient on screen for the budget");
            yield return CheckSceneBudget("system view in Overdrive with a Transient");

            // --- banked charges stack: Fire x2 spends both at once, up to the 90 s cap
            G.State.OverdriveCharge = 2L * G.OverdriveChargePerCharge;
            yield return Frames(3);
            string two = Strings.F("verb.overdrive.tap_all", 2), fireText = VerbText("od-tap");
            Check(fireText.Contains(two), "with two charges banked during a burn the button reads \"" + two + "\" (\"" + fireText.Trim() + "\")");
            Check(hud.Click("od-tap"), "Fire x2 can be pressed");
            long left = G.OverdriveEndsMs - G.State.LastSettledMs;
            Check(left <= G.Config.OverdriveMaxCharges * (long)burnMs && left > 2L * burnMs && G.OverdriveCharges() == 0,
                  "Fire x2 adds both charges to the running burn, at most " + G.Config.OverdriveMaxCharges * burnMs / 1000 + " s (" + left / 1000 + " s left, "
                  + G.OverdriveCharges() + " charges)");

            // --- and it ends
            Advance(G.Config.OverdriveMaxCharges * (long)burnMs + 1000);
            yield return Frames(3);
            route = SoldRoute();
            Check(!G.OverdriveActive && route != null && route.Price == route.BasePrice, "after the burn sales are back at the base price");
            yield return PollFrames(() => !world.HaulerTrailsAmber && !world.OverdriveLookOn && !hud.OverdriveVignetteShown, 30);
            Check(_polled, "the trails, the station ring and the vignette are back to normal");
            yield return PollFrames(() => AudioDirector.BurnTarget == 0f, 30);
            Check(_polled, "the burn's music fades out");
        }

        // ------------------------------------------------------------------ 10. Calm mode

        private IEnumerator VerbsCalm()
        {
            var hud = _app.Hud;
            var world = _app.World;
            int od = G.Config.OverdriveSalePermille;
            EndBoosts();
            Settings.CalmMode = true;
            G.State.OverdriveCharge = G.OverdriveChargePerCharge;
            yield return PollFrames(() => G.OverdriveActive, 10);
            Check(_polled, "in Calm mode Overdrive fires by itself once a charge is ready");
            yield return Frames(3);
            Check(!hud.OverdriveVignetteShown && !world.OverdriveLookOn && !world.HaulerTrailsAmber && AudioDirector.BurnTarget == 0f,
                  "in Calm mode the burn has no vignette, station ring, amber trails or music");
            yield return PollFrames(() => ReadoutShowsBoost(od), 30);
            Check(_polled, "in Calm mode the income readout still shows " + BoostText(od));

            int bells0 = AudioDirector.RequestCount(Sfx.Transient);
            Check(ToLiveTransient(1000, true), "a Transient is live in Calm mode");
            yield return Frames(3);
            string leftWord = Strings.F("verb.transient.left", "").Trim();
            Check(hud.CatchChipShown && hud.CatchChipCalm && !hud.CatchChipText.Contains(leftWord),
                  "in Calm mode the chip is quiet and still, with no countdown (\"" + hud.CatchChipText + "\")");
            Check(!world.TransientDrawn, "in Calm mode no Transient is drawn in the scene");
            Check(AudioDirector.RequestCount(Sfx.Transient) == bells0, "in Calm mode the Transient arrives without a sound");
            Check(!G.OverdriveActive, "the calm burn has ended by the next Transient");
            if (Settings.MusicLevel > 0f && _bedLevelNormal > 0f)
            {
                float half = _bedLevelNormal * 0.5f;
                yield return StableBedLevel(10);
                Check(AudioDirector.BedPlaying && Mathf.Abs(_bedStable - half) <= half * 0.15f, "in Calm mode the music bed keeps playing at half its level ("
                      + _bedStable.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture) + " against " + _bedLevelNormal.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture) + ")");
            }
            Settings.CalmMode = false;
            EndBoosts();
            yield return Frames(3);
        }

        // ------------------------------------------------------------------ 11. Golden

        private IEnumerator VerbsGolden()
        {
            var hud = _app.Hud;
            int golden0 = AudioDirector.RequestCount(Sfx.Golden);
            G.State.CatchesToGolden = 1;   // TEST SET (in memory): the golden is due on the next live catch
            Check(ToLiveTransient(1000, true), "a Transient is live for the golden");
            yield return Frames(3);
            var live = G.CurrentTransient();
            Check(live.Kind == TransientKind.GoldenDerelict && hud.CatchChipText.Contains(KindName(TransientKind.GoldenDerelict)),
                  "with the countdown at 1 the next Transient is the Golden Derelict, and the chip says so (\"" + hud.CatchChipText + "\")");
            var before = ReadBefore(TransientKind.GoldenDerelict);
            Check(hud.Click("transient-catch") && G.CatchInFlight, "the Golden Derelict can be caught");
            var flight = CopyFlight();
            Advance(VerbLandMs);
            yield return Land();
            yield return CheckPayout(flight, before, "the Golden Derelict");
            yield return PollSeconds(() => hud.GoldenBannerShown, 8f);
            Check(_polled, "the Golden Derelict gets a gold banner");
            Check(AudioDirector.RequestCount(Sfx.Golden) == golden0 + 1, "and its own fanfare, once (" + (AudioDirector.RequestCount(Sfx.Golden) - golden0) + ")");
            Check(G.State.CatchesToGolden == G.Config.GoldenEveryCatches, "the countdown starts again at " + G.Config.GoldenEveryCatches + " (" + G.State.CatchesToGolden + ")");
            CheckNoMissingKeys("with the golden banner");
            yield return Shot("37c_golden");
        }

        // ------------------------------------------------------------------ 12-13. Settings and the Handbook

        private IEnumerator VerbsSettingsAndHandbook()
        {
            var hud = _app.Hud;
            EndBoosts();
            _app.SetTab(Tab.Command);
            yield return Frames(2);
            if (!hud.ScrollTo("set-music")) hud.ScrollTo("settings-card");
            yield return Frames(2);
            Check(hud.Has("set-music") || (hud.Has("set-music-up") && hud.Has("set-music-down")), "the Settings card has the Music volume row");
            int music0 = Settings.MusicVolume;
            Check(music0 < 100 ? hud.Click("set-music-up") && Settings.MusicVolume > music0 : hud.Click("set-music-down") && Settings.MusicVolume < music0,
                  "the music volume buttons change the music volume");
            Settings.MusicVolume = music0;
            _app.StructureVersion++;
            yield return Frames(2);
            Check(hud.Has("set-autofire"), "the Settings card has Overdrive auto-fire once Overdrive is unlocked");
            CheckNoMissingKeys("on the Settings card with the music and auto-fire rows");
            yield return Shot("37d_settings_music");

            bool fire0 = Settings.OverdriveAutoFire;
            Check(hud.Click("set-autofire") && Settings.OverdriveAutoFire != fire0, "the auto-fire button switches auto-fire");
            G.State.OverdriveCharge = G.OverdriveChargePerCharge;
            yield return PollFrames(() => G.OverdriveActive, 3);
            Check(_polled, "with auto-fire on a ready charge fires within 3 frames");
            Check(hud.Click("set-autofire") && Settings.OverdriveAutoFire == fire0, "a second press puts auto-fire back");
            EndBoosts();

            // --- 13. the Handbook's verbs section: the true odds
            Check(hud.Click("help-open"), "the Handbook opens");
            yield return Frames(3);
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            int odds = 0;
            foreach (var kind in new[] { TransientKind.IceComet, TransientKind.PulsarEcho, TransientKind.TradeConvoy, TransientKind.Derelict })
            {
                string pct = (G.TransientOddsPermille(kind) / 10.0).ToString("0.0", inv);
                if (VerbShowsAll(KindName(kind), pct)) odds++;
            }
            Check(odds == 4, "the Handbook gives the odds of all four kinds (" + odds + " of 4)");
            int[] mult = G.Config.TransientTierMultiplier;
            Check(VerbShowsAll(Strings.T("verb.tier.2"), Strings.T("verb.tier.3"), "x" + mult[mult.Length - 1]), "the Handbook gives the size tiers and their odds");
            CheckNoMissingKeys("in the Handbook with the verbs section");
            Check(hud.Click("help-close"), "the Handbook closes");
            yield return Frames(2);
            VerbsHome();
            yield return Frames(2);
        }

        // ------------------------------------------------------------------ 14. a migrated save

        /// <summary>A v0.29 save made from this game's JSON: version 2, with nothing of v0.30.0 in it (as V2ToV3 finds one).</summary>
        private static GameState MigratedCopy(string json)
        {
            var s = JsonUtility.FromJson<GameState>(json);
            s.SaveVersion = 2;
            s.OverdriveFromMs = 0; s.OverdriveCharge = 0; s.OverdriveEndMs = 0; s.TradeEndMs = 0;
            s.TransientsFromMs = 0; s.TransientsDecided = 0; s.TransientCaughtPlus1 = 0;
            s.DriftCaches = new List<DriftCacheState>(); s.LastCatchMs = 0; s.CatchesToGolden = 0;
            s.Catch = new TransientCatchState();
            var st = s.Stats;
            st.TransientsCaught = 0; st.CometsCaught = 0; st.PulsarsCaught = 0; st.ConvoysCaught = 0; st.DerelictsCaught = 0;
            st.GoldenDerelicts = 0; st.CachesCaught = 0; st.DriftCachesOpened = 0; st.OverdrivesFired = 0; st.CreditsCaught = 0; st.CreditsBoostExtra = 0;
            foreach (int id in new[] { 41, 42, 43, 44 })
            {
                s.MilestonesUnlocked.Remove(id);
                s.MilestonesClaimed.Remove(id);
            }
            return s;
        }

        private IEnumerator VerbsMigratedSave()
        {
            var hud = _app.Hud;
            EndBoosts();
            if (G.CatchInFlight) { Advance(VerbLandMs); yield return Land(); }
            string json = JsonUtility.ToJson(G.State);
            var copy = MigratedCopy(json);
            long at = copy.LastSettledMs;
            var loaded = Game.FromState(VerbConfig(), copy);
            Check(loaded != null && loaded.State.SaveVersion > 2, "a v0.29 save of this game loads and migrates (version " + (loaded != null ? loaded.State.SaveVersion : 0) + ")");
            if (loaded == null) yield break;
            Check(loaded.TransientsUnlocked && loaded.OverdriveUnlocked && loaded.State.TransientsFromMs == at && loaded.State.OverdriveFromMs == at,
                  "the migrated save has both verbs unlocked at the moment it is loaded");

            int coaches0 = hud.CoachesShownTotal;
            _app.DebugOffsetMs += 2 * 3600_000L;
            _app.AdoptForCheck(loaded);
            Settings.ResetIntros();
            yield return Frames(4);
            Check(G == loaded && _app.OfflineReport != null && hud.Has("offline-ok"), "the adopted save opens with the welcome-back card after two hours");
            int caches = G.DriftCacheCount, charges = G.OverdriveCharges();
            string cachesLine = Strings.F(Strings.Plural("away.caches", caches), caches), chargesLine = Strings.F(Strings.Plural("away.overdrive", charges), charges);
            string card = hud.OverlayText();
            Check(caches > 0 && card.Contains(cachesLine) && hud.Has("away-open-caches"), "the welcome-back card lists the drift caches waiting, with Open (\"" + cachesLine + "\")");
            Check(charges > 0 && card.Contains(chargesLine), "the welcome-back card lists the Overdrive charges banked (\"" + chargesLine + "\")");
            CheckNoMissingKeys("on the welcome-back card with caches and charges");
            Check(hud.Click("offline-ok"), "the welcome-back card can be dismissed");
            var live = G.CurrentTransient();
            if (live.Live && !live.FromCache) AdvanceTo(live.LeaveMs + 1000);

            // Once the screen is quiet the save explains itself: Overdrive (and the catch chip, if it is offering a cache), each once.
            // Each coach mark that opens (at most the two) is noted and closed with Got it.
            var seen = new List<string>();
            bool recorded = true;
            yield return new WaitForSecondsRealtime(3.2f);
            for (int round = 0; round < 2; round++)
            {
                yield return PollSeconds(() => hud.CoachShown != null, round == 0 ? 5f : 6f);
                string coach = hud.CoachShown;
                if (coach == null) break;
                seen.Add(coach);
                hud.Click("coach-ok");
                yield return PollFrames(() => hud.CoachShown != coach, 30);
                if (!Settings.IntroSeen(coach)) recorded = false;
                if (coach == "overdrive") break;
            }
            Check(seen.Contains("overdrive"), "after the welcome-back card the migrated save explains Overdrive (" + string.Join(", ", seen) + ")");
            Check(hud.CoachesShownTotal - coaches0 == seen.Count && seen.Count == new HashSet<string>(seen).Count,
                  "each coach mark opened once (" + (hud.CoachesShownTotal - coaches0) + " shown: " + string.Join(", ", seen) + ")");
            Check(recorded, "Got it closes each coach mark and records it as seen");
            yield return Frames(2);
            Check(hud.CoachShown == null, "no coach mark is left on screen");

            // The same save again: the explanations are remembered.
            int coaches1 = hud.CoachesShownTotal;
            var again = Game.FromState(VerbConfig(), MigratedCopy(json));
            Check(again != null, "the same v0.29 save loads a second time");
            if (again == null) yield break;
            _app.AdoptForCheck(again);
            yield return Frames(4);
            if (hud.Has("offline-ok")) hud.Click("offline-ok");
            live = G.CurrentTransient();
            if (live.Live && !live.FromCache) AdvanceTo(live.LeaveMs + 1000);
            yield return PollSeconds(() => hud.CoachShown != null, 4f);
            Check(!_polled && hud.CoachesShownTotal == coaches1, "loaded again, the save shows no coach mark a second time");
        }

        // ------------------------------------------------------------------ Audit 17: hold to launch in the scene

        /// <summary>
        /// On a fresh fixed-seed game (adopted in memory) whose hauler waits for its first launch:
        /// the launch ring stands on the hauler in the system view and the guide points at it; a
        /// 0.1 s press launches nothing and says to keep holding; a full hold launches the hauler.
        /// </summary>
        private IEnumerator RunSceneLaunch()
        {
            var hud = _app.Hud;
            var world = _app.World;
            _app.AdoptForCheck(Game.NewGame(_app.RulesForThisRun(), 12345, _app.NowMs));
            VerbsHome();
            yield return Frames(3);
            Check(G.State.Routes.Count == 0 && G.State.Colonies.Count == 0, "scene launch: a fresh game is in hand");

            // The opening through the rules (TEST GRANT of credits, in memory): survey, outpost, Generator, Extractor.
            long now = _app.NowMs;
            G.MarkStory(Story.Outpost);   // no story card over the HUD for this check
            int rocky = BodyOfType(BodyType.Rocky);
            if (rocky >= 0 && !G.FindBody(rocky).Surveyed && G.StartSurvey(rocky, now) == Err.Ok)
            {
                Advance(G.SurveySeconds(rocky) * 1000L + 2000);
                foreach (var m in new List<Mission>(G.State.Missions)) G.ClaimMission(m.Id, _app.NowMs);
            }
            now = _app.NowMs;
            G.State.Credits += 10_000L * Units.Credits;
            if (G.ContractReady()) G.ClaimContract(now);
            if (rocky >= 0 && G.FindColonyOnBody(rocky) == null) G.EstablishOutpost(rocky, now);
            if (G.ContractReady()) G.ClaimContract(now);
            var colony = rocky >= 0 ? G.FindColonyOnBody(rocky) : null;
            Check(colony != null, "scene launch: an outpost on the fresh game");
            if (colony == null) yield break;
            if (G.FindFacility(colony, 0) == null) G.Build(colony.Id, 0, FacilityType.Generator, now);
            if (G.FindFacility(colony, 1) == null) G.Build(colony.Id, 1, FacilityType.Extractor, now);
            long built = 0;
            foreach (var f in colony.Facilities) if (f.UpgradeEndMs > built) built = f.UpgradeEndMs;
            if (built > _app.NowMs) Advance(built - _app.NowMs + 1000);
            // A ready contract would take the guide (it points at the claim first): claim what is ready.
            for (int i = 0; i < 4 && G.ContractReady(); i++) G.ClaimContract(_app.NowMs);
            _app.StructureVersion++;

            Hud.LaunchRingInSmoke = true;
            try
            {
                // v0.30.0 review: the Extractor is built in the colony close-up, so that is where a new
                // player is when the hauler starts to wait. No ring there; the guide leads back first.
                VerbsHome();
                _app.FocusBody(colony.BodyId);
                yield return Frames(3);
                var back = hud.GuideNow;
                Check(!hud.LaunchRingShown && back.Kind == GuideKind.Button && back.Button == "act-back" && back.Hint == Strings.T("guide.launch.back"),
                      "in the colony close-up the guide leads back to the system view to launch (" + back + ")");
                Check(hud.Click("act-back"), "the System view button returns to the system view");
                VerbsHome();
                _app.World.OnFocusChanged();
                // The camera eases back from the close-up (the main run waits 1.3 s after act-back);
                // then the ship's screen point must hold still before it is read and shot.
                yield return new WaitForSecondsRealtime(1.5f);
                var lead = G.LaunchableHauler();
                if (lead != null)
                {
                    Vector2 p0 = new Vector2(float.NaN, float.NaN), p1;
                    float r1;
                    for (int i = 0; i < 90; i++)
                    {
                        bool seen = world.HaulerPadScreenPoint(lead.Id, out p1, out r1);
                        if (seen && !float.IsNaN(p0.x) && (p1 - p0).magnitude < 1f) break;
                        p0 = seen ? p1 : new Vector2(float.NaN, float.NaN);
                        yield return null;
                    }
                }
                var waiting = G.LaunchableHauler();
                Check(waiting != null && G.AutopilotAtMs > _app.NowMs, "scene launch: the hauler waits for its first launch, the autopilot counting down");
                if (waiting == null) yield break;
                Vector2 pad;
                float radius;
                bool onScreen = world.HaulerPadScreenPoint(waiting.Id, out pad, out radius);
                Check(onScreen && pad.x > 0f && pad.x < Screen.width && pad.y > 0f && pad.y < Screen.height && radius > 0f,
                      "the system view finds the waiting hauler on screen (" + pad + ", radius " + radius.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " px)");
                yield return PollFrames(() => hud.LaunchRingShown, 30);
                Check(_polled, "a launch ring stands on the hauler in the system view");
                var guide = hud.GuideNow;
                Check(guide.Kind == GuideKind.Button && guide.Button == "launch-ring", "the guide points at the launch ring (" + guide + ")");
                Check(guide.Hint == Strings.T("guide.launch.scene"), "the guide's hint names the hold on the ship and the Fleet tab (\"" + guide.Hint + "\")");
                CheckNoMissingKeys("with the launch ring");

                Check(!hud.PressHoldFor("launch-ring", 0.1f) && G.LaunchableHauler() != null && G.State.Routes.Count == 0, "a 0.1 s press on the ring launches nothing");
                yield return Frames(2);
                Check(hud.KeepHoldingShown && hud.ShowsText(Strings.T("hud.launch.keep_holding_scene")), "a press too short on the ring says to keep holding, or to tap Launch now in Fleet");
                yield return Shot("36c_launch_ring");

                Check(G.LaunchableHauler() != null && G.State.Routes.Count == 0, "the hauler still waits for the hold (the autopilot has not launched it)");
                int haptics0 = Haptics.Requests;
                Check(hud.PressHoldFor("launch-ring", 0.65f), "a 0.65 s hold on the ring on the ship launches the hauler (the Fleet tab's 0.6 s hold)");
                Check(Haptics.Requests > haptics0, "the completed hold asks for a firm vibration (" + (Haptics.Requests - haptics0) + ")");
                Check(G.State.Routes.Count == 1 && G.State.Routes[0].Resource == Res.Ore && G.LaunchableHauler() == null && G.AutopilotAtMs == 0,
                      "the scene launch flies ore to the station, with no countdown left");
                yield return Frames(3);
                Check(!hud.LaunchRingShown, "the launch ring is gone once the hauler flies");
            }
            finally
            {
                Hud.LaunchRingInSmoke = false;
            }
            yield return Frames(2);
        }
    }
}
