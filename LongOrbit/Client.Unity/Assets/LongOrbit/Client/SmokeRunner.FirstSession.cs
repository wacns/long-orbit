using System;
using System.Collections;
using System.Collections.Generic;
using LongOrbit.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace LongOrbit.Client
{
    /// <summary>
    /// The first session as a brand-new player gets it (RunFirstSession), last in the full run (after
    /// RunAudioRouting, on a fresh game of its own; the game before it is put back at the end, so
    /// nothing after it sees a change). Every other section plays with the verbs switched off
    /// (GameApp.RulesForThisRun) or switches them on in a late save (RunVerbs); this one adopts a
    /// new fixed-seed game with the rules a player gets (GameConfig.CreateDefault: Transients and
    /// Overdrive on) and switches on everything a player sees by itself: the introduction, story
    /// cards and briefing notes (Hud.StoryAuto, with StoryNoWait), the reveal cards
    /// (RevealsInSmoke), the verbs (VerbsInSmoke, TransientsInSmoke) and the scene launch ring
    /// (LaunchRingInSmoke), with both coach marks unseen. Sound plays as usual; haptics stay muted
    /// as in every scripted run.
    ///
    /// It plays by following the guide, one tap per step, about 15 minutes of game time: whatever
    /// card is up is closed first (introduction: Begin; story card, reveal card, welcome back); a
    /// live Transient is caught from its chip; the first Overdrive charge is fired by holding the
    /// ring; otherwise the guide's target is pressed (a button), held (the launch ring or the Fleet
    /// tab's launch control) or tapped in the world (WorldView.HandleTap at a world or site; a tap
    /// that the moving camera misses falls back to the selection call and is counted). A wait (the
    /// guide points at nothing, or its button cannot be pressed yet) moves the clock on 5 s with a
    /// settlement whose report is announced as GameApp's own would be (PlayFor), never past the
    /// next Transient's arrival or into the last 5 s before the autopilot. Briefing notes are left
    /// alone (they sit in the sheet and retire by themselves) and the Overdrive coach mark is never
    /// dismissed with Got it, so it stays up from the unlock to the first fire, as for a player who
    /// ignores it. Two clocks: the game clock moves by PlayFor and with real time; the story
    /// cards' waits, the coach mark's 3 s of quiet, banners (3 to 4.2 s) and toasts (3.2 s) run on
    /// real seconds only, so each is polled for explicitly with a generous limit.
    ///
    /// The "never" checks are watched every frame by a side coroutine (FirstSessionWatch); a
    /// breach counts only once it has lasted 1 s of real time (a target is chosen a frame before it
    /// has a layout; the launch ring has a 0.5 s grace), and each check also says how often it was
    /// armed. "At once" means:
    ///   - one voice: a coach mark card drawn and a modal card (introduction, story card, reveal
    ///     card, welcome back, Handbook) never at the same time; at most one coach card, one guide
    ///     highlight in the HUD, one briefing note, and never a HUD highlight and the world ring
    ///     together (the guide has one target);
    ///   - a drawn coach card never lies over the guide's target (its button, or the ring on a world
    ///     or site), the guide's hint line, a briefing note or a banner;
    ///   - the catch chip, the Overdrive ring and the Fire button take a tap at their centre whenever
    ///     they show (a panel pick reaches them: no coach card or banner over them);
    ///   - the guide never points at something hidden: with no modal card up, its button is shown, or
    ///     its world ring is drawn;
    ///   - the Next strip's Now slot always names a goal;
    ///   - the banner slot never holds two banners.
    /// The guide's own hint line and ring stay up during the opening by design (also under a coach
    /// mark); they are one voice with the coach only in the sense above.
    ///
    /// Shots: 36f_first_comet, 36g_first_catch, 36h_overdrive_coach, 36i_first_burn, 36j_overdrive_toast.
    /// </summary>
    public sealed partial class SmokeRunner
    {
        /// <summary>The first session lasts this long in game time (more if the first charge is not fired yet).</summary>
        private const long FsSessionMs = 15 * 60_000L;
        /// <summary>It ends here whatever happened.</summary>
        private const long FsHardEndMs = 20 * 60_000L;
        /// <summary>A wait moves the game clock on this much.</summary>
        private const long FsWaitMs = 5000;
        /// <summary>Real seconds a breach must last before it counts.</summary>
        private const float FsDebounceSeconds = 1f;

        /// <summary>One "never" check, watched every frame.</summary>
        private sealed class FsWatch
        {
            public string Name;
            public int Armed, Bad;
            public float BadSince = -1f;
            public string First;

            public void See(bool armed, bool bad, string detail, string when)
            {
                if (!armed) { BadSince = -1f; return; }
                Armed++;
                if (!bad) { BadSince = -1f; return; }
                float now = Time.realtimeSinceStartup;
                if (BadSince < 0f) BadSince = now;
                if (now - BadSince < FsDebounceSeconds) return;
                Bad++;
                if (First == null) First = detail + " at " + when;
            }
        }

        private bool _fsWatching;
        private long _fsStartMs;
        private FsWatch _fsOneVoice, _fsCoachClear, _fsChip, _fsRing, _fsFire, _fsGuideShown, _fsNow, _fsBanners;
        private int _fsBannerWaitFrames, _fsBannersSeen;
        private VisualElement _fsBannerEl;
        private int _fsFallbackTaps;
        private bool _fsCaughtFirst, _fsCoachSeen, _fsFired, _fsOdUnlockSeen, _fsLaunched;
        private string _fsLastKey;
        private int _fsSame;
        private readonly List<string> _fsCards = new List<string>();

        /// <summary>Game time since the session began, as m:ss.</summary>
        private string FsClock()
        {
            long s = Math.Max(0L, (_app.NowMs - _fsStartMs) / 1000);
            return (s / 60) + ":" + (s % 60).ToString("00");
        }

        private VisualElement FsRoot { get { return _app.Document.rootVisualElement; } }

        /// <summary>True when a panel pick at the element's centre lands on it or inside it: nothing pickable is drawn over it.</summary>
        private static bool FsReaches(VisualElement e)
        {
            if (e == null || e.panel == null) return false;
            Rect b = e.worldBound;
            if (float.IsNaN(b.width) || b.width < 1f || b.height < 1f) return false;
            for (var p = e.panel.Pick(b.center); p != null; p = p.parent)
                if (p == e) return true;
            return false;
        }

        /// <summary>The element is in the HUD and displayed (with its parents).</summary>
        private static bool FsDisplayed(VisualElement e)
        {
            if (e == null || e.panel == null) return false;
            for (var p = e; p != null; p = p.parent)
                if (p.resolvedStyle.display == DisplayStyle.None || p.style.display == DisplayStyle.None) return false;
            return true;
        }

        private static bool FsHasArea(Rect r) { return !float.IsNaN(r.width) && !float.IsNaN(r.height) && r.width >= 1f && r.height >= 1f; }

        /// <summary>
        /// Moves the game clock on <paramref name="ms"/> (never past the next Transient's arrival plus
        /// a second, nor into the last 5 s before the autopilot launches a waiting hauler) and
        /// announces the settlement's report as GameApp does for its own: toasts, banners, sound.
        /// </summary>
        private void PlayFor(long ms)
        {
            long now = _app.NowMs, to = now + ms;
            var next = G.NextTransient();
            if (next.AppearMs > now && next.AppearMs + 1000 < to) to = next.AppearMs + 1000;
            if (G.LaunchableHauler() != null && G.AutopilotAtMs > 0)
            {
                long last = G.AutopilotAtMs - 5000;
                if (last > now && last < to) to = last;
            }
            long d = to - now;
            if (d <= 0) return;
            _app.DebugOffsetMs += d;
            var report = G.Settle(_app.NowMs, true);
            _app.StructureVersion++;
            _app.Announce(report);
        }

        // ------------------------------------------------------------------ the section

        private IEnumerator RunFirstSession()
        {
            var hud = _app.Hud;
            // A quiet start: the audio section's toasts and any banner go first.
            yield return PollSeconds(() => !hud.BannerShown && !hud.BreakpointBannerShown && hud.CoachShown == null && !hud.OverlayOpen, 8f);
            yield return new WaitForSecondsRealtime(3.4f);

            var game0 = G;
            long offset0 = _app.DebugOffsetMs;
            bool guidance0 = Settings.Guidance, storyAuto0 = Hud.StoryAuto, storyNoWait0 = Hud.StoryNoWait, reveals0 = hud.RevealsInSmoke;
            TakeSettings();
            _fsOneVoice = new FsWatch { Name = "one voice" };
            _fsCoachClear = new FsWatch { Name = "coach clear" };
            _fsChip = new FsWatch { Name = "chip" };
            _fsRing = new FsWatch { Name = "ring" };
            _fsFire = new FsWatch { Name = "fire" };
            _fsGuideShown = new FsWatch { Name = "guide shown" };
            _fsNow = new FsWatch { Name = "now" };
            _fsBanners = new FsWatch { Name = "banners" };
            try
            {
                Settings.CalmMode = false;
                Settings.ReducedMotion = false;
                Settings.OverdriveAutoFire = false;
                Settings.TextSize = TextSize.Normal;
                Settings.Guidance = true;
                // RunVerbs left both coach marks seen (the flags live in memory in a scripted run).
                Settings.ResetIntros();
                var rules = GameConfig.CreateDefault();
                Check(rules.OverdriveEnabled && rules.TransientsEnabled, "first session: a new player's rules (GameConfig.CreateDefault) have Transients and Overdrive on");
                // Everything a player sees by itself, switched on in the same frame the new game is adopted.
                Hud.StoryAuto = true;
                Hud.StoryNoWait = true;
                hud.RevealsInSmoke = true;
                Hud.VerbsInSmoke = true;
                WorldView.TransientsInSmoke = true;
                Hud.LaunchRingInSmoke = true;
                _app.AdoptForCheck(Game.NewGame(rules, 12345, _app.NowMs));
                _fsStartMs = _app.NowMs;
                _app.SetTab(Tab.Map);
                _app.World.OnFocusChanged();
                _fsWatching = true;
                StartCoroutine(FirstSessionWatch());

                yield return FirstSessionIntro();
                yield return FirstSessionPlay();
                yield return FirstSessionToast();
                yield return FirstSessionBannerQueue();
            }
            finally
            {
                _fsWatching = false;
                Hud.VerbsInSmoke = false;
                WorldView.TransientsInSmoke = false;
                Hud.LaunchRingInSmoke = false;
                Hud.StoryAuto = storyAuto0;
                Hud.StoryNoWait = storyNoWait0;
                hud.RevealsInSmoke = reveals0;
                RestoreSettings();
                Settings.Guidance = guidance0;
            }
            FirstSessionWatchChecks();

            // Put back the game from before (RunAudioRouting's): nothing follows, but the run ends on the game it had.
            if (_app.GalaxyOpen) _app.CloseGalaxy();
            _app.SetTab(Tab.Map);
            Check(_app.RestoreGameForSmoke(game0, offset0) && G == game0 && !Hud.VerbsInSmoke && !Hud.StoryAuto && Settings.CalmMode == _calm0 && Settings.TextSize == _textSize0,
                  "first session: the game, the clock, the switches and the settings from before are put back");
            yield return new WaitForSecondsRealtime(3.5f);
        }

        // ------------------------------------------------------------------ the introduction

        private IEnumerator FirstSessionIntro()
        {
            var hud = _app.Hud;
            yield return PollFrames(() => hud.IntroOpen, 60);
            Check(_polled && hud.Has("intro-begin"), "first session: the brand-new game opens the introduction by itself");
            Check(!hud.GuideShown() && hud.CoachShown == null && !hud.VerbDockShown && !hud.LaunchRingShown,
                  "first session: over the introduction no guide, coach mark, verb dock or launch ring shows");
            yield return new WaitForSecondsRealtime(0.6f);
            Check(hud.Click("intro-begin"), "first session: Begin closes the introduction");
            // Begin pulls the camera back (2.4 s).
            yield return new WaitForSecondsRealtime(2.8f);
            int rocky = BodyOfType(BodyType.Rocky);
            var guide = hud.GuideNow;
            Check(!hud.OverlayOpen && ((guide.Kind == GuideKind.Body && guide.Id == rocky) || (guide.Kind == GuideKind.Button && guide.Button == "act-survey")),
                  "first session: after Begin the guide sends the scout to the rocky world (" + guide + ")");
            Check(rocky >= 0 && G.SurveySeconds(rocky) == G.Config.FirstSurveySeconds && G.Config.FirstSurveySeconds == 5,
                  "first session: the first survey takes 5 s (" + (rocky >= 0 ? G.SurveySeconds(rocky) : -1) + " s)");
        }

        // ------------------------------------------------------------------ the play

        /// <summary>Closes whatever card is up, as a player would. True when something was pressed.</summary>
        private bool FirstSessionCloseCard()
        {
            var hud = _app.Hud;
            if (hud.IntroOpen) return hud.Click("intro-begin") || hud.Click("intro-skip");
            if (_app.OfflineReport != null) return hud.Click("offline-ok");
            if (hud.StoryCardShown >= 0)
            {
                int id = hud.StoryCardShown;
                if (!hud.Click("story-ok")) return false;
                _fsCards.Add("story " + id + " at " + FsClock());
                return true;
            }
            if (hud.RevealOpen)
            {
                if (!hud.Click("reveal-ok")) return false;
                _fsCards.Add("reveal at " + FsClock());
                return true;
            }
            return false;
        }

        private IEnumerator FirstSessionPlay()
        {
            var hud = _app.Hud;
            float realLimit = Time.realtimeSinceStartup + 420f;
            long unlockAt = -1, transientsAt = -1;
            for (int step = 0; step < 1200; step++)
            {
                long t = _app.NowMs - _fsStartMs;
                if (t >= FsHardEndMs || (t >= FsSessionMs && _fsFired)) break;
                if (Time.realtimeSinceStartup > realLimit) { Check(false, "first session: the session finished within 7 minutes of real time (stopped at " + FsClock() + ")"); break; }
                if (transientsAt < 0 && G.TransientsUnlocked) transientsAt = t;

                if (FirstSessionCloseCard()) { yield return Frames(3); continue; }

                var live = G.CurrentTransient();
                if (live.Live && !live.FromCache && !G.CatchInFlight) { yield return FirstSessionCatch(); continue; }

                if (G.OverdriveUnlocked && !_fsOdUnlockSeen)
                {
                    unlockAt = t;
                    _fsOdUnlockSeen = true;
                    yield return FirstSessionOverdriveCoach();
                    continue;
                }
                if (G.OverdriveUnlocked && !_fsFired && G.OverdriveCanFire(1) > 0) { yield return FirstSessionFire(); continue; }

                yield return FirstSessionGuideStep();
            }
            Check(_fsLaunched, "first session: the first hauler was launched by the player's hold before the autopilot");
            Check(transientsAt >= 0 && _fsCaughtFirst, "first session: Transients unlocked (at " + (transientsAt >= 0 ? FsMinutes(transientsAt) : "never") + ") and the tutorial comet was caught");
            Check(unlockAt >= 0 && unlockAt <= FsSessionMs, "first session: Overdrive unlocked within the first 15 minutes (at " + (unlockAt >= 0 ? FsMinutes(unlockAt) : "never") + ")");
            Check(_fsFired, "first session: the first Overdrive charge filled and was fired by minute 20 (" + G.State.Stats.OverdrivesFired + " fired)");
            Check(true, "first session: played to " + FsClock() + ", contract " + G.State.ContractIndex + ", " + G.State.Stats.TransientsCaught + " caught, "
                  + _fsFallbackTaps + " world taps fell back to the selection call; cards closed: " + (_fsCards.Count > 0 ? string.Join(", ", _fsCards) : "none"));
        }

        private static string FsMinutes(long ms)
        {
            long s = ms / 1000;
            return (s / 60) + ":" + (s % 60).ToString("00");
        }

        /// <summary>One step of the guide: press, hold or tap its target, or wait.</summary>
        private IEnumerator FirstSessionGuideStep()
        {
            var hud = _app.Hud;
            var world = _app.World;
            var target = hud.GuideNow;
            string key = target.ToString();
            _fsSame = key == _fsLastKey ? _fsSame + 1 : 0;
            _fsLastKey = key;
            // The same step a third time: the button cannot be used yet or the press changed nothing that shows; wait.
            if (_fsSame >= 3)
            {
                _fsSame = 0;
                PlayFor(FsWaitMs);
                yield return Frames(3);
                yield break;
            }
            switch (target.Kind)
            {
                case GuideKind.Button:
                    if (target.Button == "launch-ring") { yield return FirstSessionLaunch(); yield break; }
                    if (target.Button.StartsWith("hauler-launch-", StringComparison.Ordinal))
                    {
                        bool waiting = G.LaunchableHauler() != null && G.AutopilotAtMs > _app.NowMs;
                        if (hud.HoldButton(target.Button) && waiting && G.LaunchableHauler() == null) _fsLaunched = true;
                        yield return Frames(3);
                        yield break;
                    }
                    if (!hud.Click(target.Button)) PlayFor(FsWaitMs);
                    yield return Frames(3);
                    // A tab, a close-up or the system view: the camera eases (about a second) before the next world tap.
                    if (target.Button == "act-back" || target.Button == "act-view-colony" || target.Button.StartsWith("colony-open-", StringComparison.Ordinal))
                        yield return new WaitForSecondsRealtime(1.3f);
                    yield break;
                case GuideKind.Body:
                    Tap(world.BodyPosition(target.Id));
                    yield return Frames(2);
                    if (_app.SelectedBody != target.Id && _app.FocusedBody != target.Id) { _fsFallbackTaps++; _app.SelectBody(target.Id); }
                    yield return Frames(2);
                    yield break;
                case GuideKind.Site:
                    Tap(world.SitePosition(target.Id, target.Slot));
                    yield return Frames(2);
                    if (_app.SelectedSlot != target.Slot) { _fsFallbackTaps++; _app.SelectSlot(target.Slot); }
                    yield return Frames(2);
                    yield break;
                case GuideKind.Star:
                    Tap(world.GalaxyStarWorld(target.Id));
                    yield return Frames(3);
                    yield break;
                default:
                    PlayFor(FsWaitMs);
                    yield return Frames(3);
                    yield break;
            }
        }

        /// <summary>The guide points at the launch ring on the waiting hauler: a 0.65 s hold launches it.</summary>
        private IEnumerator FirstSessionLaunch()
        {
            var hud = _app.Hud;
            yield return PollFrames(() => hud.LaunchRingShown, 120);
            if (!_polled) yield break;   // the ship left the band: the guide moves to the Fleet tab, and the loop follows it
            bool before = G.LaunchableHauler() != null && G.AutopilotAtMs > _app.NowMs;
            long left = G.AutopilotAtMs - _app.NowMs;
            var ring = FsRoot.Q("launch-ring");
            Check(FsReaches(ring), "first session: a tap on the launch ring reaches it (" + FsClock() + ")");
            bool held = hud.PressHoldFor("launch-ring", 0.65f);
            Check(held && before && G.LaunchableHauler() == null && G.State.Routes.Count >= 1,
                  "first session: holding the ring on the hauler launches it at " + FsClock() + ", " + left / 1000 + " s before the autopilot would have");
            if (held && before) _fsLaunched = true;
            yield return Frames(3);
        }

        // ------------------------------------------------------------------ Transients

        private IEnumerator FirstSessionCatch()
        {
            var hud = _app.Hud;
            var live = G.CurrentTransient();
            bool first = G.State.Stats.TransientsCaught == 0 && !_fsCaughtFirst;
            yield return Frames(3);
            if (first)
            {
                var guide = hud.GuideNow;
                Check(live.Tutorial && live.Kind == TransientKind.IceComet && G.TransientTierOf(live.Slot) == G.Config.TutorialCometTier,
                      "first session: the first Transient is the tutorial comet, a sure Rich find, at " + FsClock() + " (" + KindName(live.Kind) + ")");
                Check(G.State.ContractIndex < Guide.GuidedContracts && (guide.Kind != GuideKind.None || guide.Hint != null),
                      "first session: it arrives while the guide is still leading the opening (contract " + G.State.ContractIndex + ", " + guide + ")");
                yield return PollFrames(() => hud.CoachShown == "transients", 60);
                Check(_polled, "first session: the tutorial comet brings its coach mark (" + (hud.CoachDrawn ? "drawn" : hud.CoachHeldByGuide ? "waiting off the guide's target" : "none") + ")");
                Check(hud.CatchChipShown && hud.CatchChipText.Contains(Strings.T("verb.transient.first")),
                      "first session: the chip says it is the first catch (\"" + hud.CatchChipText + "\")");
                yield return PollFrames(() => hud.CatchChipTakesTaps, 10);
                Check(_polled, "first session: with the coach mark and the guide up, a tap at the catch chip's centre reaches the chip");
                CheckNoMissingKeys("with the tutorial comet in the first session");
                yield return Shot("36f_first_comet");
            }
            live = G.CurrentTransient();
            if (!live.Live || live.FromCache || G.CatchInFlight) yield break;
            var before = ReadBefore(live.Kind);
            bool sent = (hud.CatchChipShown && hud.Click("transient-catch")) || (hud.PeekCatchShown && hud.Click("peek-catch"));
            if (!sent) _app.Run(G.CatchTransient(_app.NowMs), Sfx.Launch);   // neither shows (an overlay): caught as the chip would
            var flight = CopyFlight();
            if (first)
            {
                Check(sent && G.CatchInFlight, "first session: tapping the chip sends a hauler for the tutorial comet");
                yield return PollFrames(() => hud.CoachShown != "transients", 30);
                Check(_polled && Settings.IntroSeen("transients"), "first session: the coach mark closes on the catch and is recorded as seen");
            }
            // The flight: the payout lands at docking, with its pop (no long wait: real seconds move the clock too).
            PlayFor(VerbLandMs);
            yield return Land();
            if (G.CatchInFlight) { PlayFor(VerbLandMs); yield return Land(); }
            if (first)
            {
                yield return CheckPayout(flight, before, "first session: the tutorial comet");
                Check(G.State.Stats.CometsCaught == 1 && flight.Tier == G.Config.TutorialCometTier,
                      "first session: one comet caught, at the tutorial's tier (" + flight.Tier + ")");
                yield return Shot("36g_first_catch");
                _fsCaughtFirst = true;
            }
            else yield return Frames(3);
        }

        // ------------------------------------------------------------------ Overdrive

        /// <summary>Just unlocked: the ring shows, and its coach mark opens once the screen is quiet.</summary>
        private IEnumerator FirstSessionOverdriveCoach()
        {
            var hud = _app.Hud;
            string when = FsClock();
            Check(G.OverdriveUnlocked && G.OverdriveCharges() == 0 && G.OverdriveNotchesFilled() == G.Config.OverdriveFirstFillNotches,
                  "first session: Overdrive unlocks at " + when + " with its gauge half full (" + G.OverdriveNotchesFilled() + " of " + G.Config.OverdriveNotches + " notches)");
            yield return PollFrames(() => hud.OverdriveRingShown, 60);
            Check(_polled, "first session: the Overdrive ring shows in the dock");
            // Its coach mark: after 3 s of the ring on a quiet screen (no card, banner or live Transient).
            float began = Time.realtimeSinceStartup, until = began + 25f;
            while (Time.realtimeSinceStartup < until && hud.CoachShown != "overdrive")
            {
                if (FirstSessionCloseCard()) { yield return Frames(3); continue; }
                var live = G.CurrentTransient();
                if (live.Live && !live.FromCache && !G.CatchInFlight) { yield return FirstSessionCatch(); continue; }
                yield return null;
            }
            bool open = hud.CoachShown == "overdrive";
            Check(open, "first session: the Overdrive coach mark opens once the screen is quiet ("
                  + (Time.realtimeSinceStartup - began).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " s of real time after the unlock)");
            if (!open) yield break;
            _fsCoachSeen = true;
            yield return Frames(3);
            Check(FsReaches(FsRoot.Q("od-ring")), "first session: with the coach mark up a tap at the ring's centre reaches the ring");
            var coach = FsRoot.Q("coach");
            var ring = FsRoot.Q("od-ring");
            Check(!hud.CoachDrawn || (coach != null && ring != null && coach.worldBound.yMax <= ring.worldBound.yMin + 1f),
                  "first session: the coach card stands above the ring, its arrow at it (" + (coach != null ? coach.worldBound.ToString() : "none") + ", ring "
                  + (ring != null ? ring.worldBound.ToString() : "none") + ")");
            CheckNoMissingKeys("with the Overdrive coach mark in the first session");
            yield return Shot("36h_overdrive_coach");
        }

        /// <summary>The first charge is full: Fire shows, the ring and Fire take taps, a hold on the ring fires it.</summary>
        private IEnumerator FirstSessionFire()
        {
            var hud = _app.Hud;
            yield return Frames(3);
            string when = FsClock();
            Check(hud.OverdriveRingShown && hud.ButtonReady("od-tap"), "first session: the first charge is full at " + when + ": the ring is ready and Fire shows");
            Check(FsReaches(FsRoot.Q("od-ring")) && FsReaches(FsRoot.Q("od-tap")),
                  "first session: taps at the ring and at Fire reach them" + (hud.CoachShown != null ? " with the " + hud.CoachShown + " coach mark up" : ""));
            int burnMs = G.OverdriveBurnSeconds() * 1000;
            string prefix = FsOverdriveToastPrefix();
            Check(hud.HoldButton("od-ring") && G.OverdriveActive, "first session: holding the ring fires the first Overdrive");
            long burn = G.OverdriveEndsMs - G.State.LastSettledMs;
            Check(burn == burnMs, "first session: the burn runs " + burnMs / 1000 + " s (" + burn + " ms)");
            if (_fsCoachSeen)
            {
                yield return PollFrames(() => hud.CoachShown != "overdrive", 30);
                Check(_polled && Settings.IntroSeen("overdrive"), "first session: the Overdrive coach mark closes on the first fire and is recorded as seen");
            }
            yield return PollFrames(() => hud.ToastsShowing(prefix) > 0 && hud.OverdriveVignetteShown, 30);
            Check(hud.ToastsShowing(prefix) == 1, "first session: one toast says the burn (" + hud.ToastsShowing(prefix) + " showing)");
            Check(hud.OverdriveVignetteShown, "first session: the burn shows its amber vignette");
            CheckNoMissingKeys("during the first burn");
            yield return Shot("36i_first_burn");
            _fsFired = true;
        }

        /// <summary>The Overdrive toast's text up to the multiplier ("Overdrive: every sale x").</summary>
        private static string FsOverdriveToastPrefix()
        {
            string full = Strings.T("verb.overdrive.fired");
            int at = full.IndexOf("{0}", StringComparison.Ordinal);
            return at > 0 ? full.Substring(0, at) : full;
        }

        /// <summary>
        /// The stacked toasts (shots 37c/37d showed three: 30s, 1m 30s, 30s): a hold, then Fire x2 at
        /// once, leave one Overdrive toast that says the whole burn left. TEST GRANT of charges (in memory).
        /// </summary>
        private IEnumerator FirstSessionToast()
        {
            var hud = _app.Hud;
            if (!G.OverdriveUnlocked) { Check(false, "first session: Overdrive is unlocked for the toast check"); yield break; }
            // The session is over: no card opens by itself from here, and the plain system view shows the dock.
            Hud.StoryAuto = false;
            hud.RevealsInSmoke = false;
            while (FirstSessionCloseCard()) yield return Frames(3);
            VerbsHome();
            _app.World.OnFocusChanged();
            if (hud.SheetNow == Hud.SheetState.Full) hud.SetSheetState(Hud.SheetState.Half);
            if (G.CatchInFlight) { PlayFor(VerbLandMs); yield return Land(); }
            yield return PollSeconds(() => hud.CoachShown == null || hud.CoachShown == "overdrive", 5f);
            EndBoosts();
            yield return new WaitForSecondsRealtime(3.4f);   // the first burn's toast has gone
            string prefix = FsOverdriveToastPrefix();
            G.State.OverdriveCharge = G.OverdriveChargePerCharge;
            yield return Frames(3);
            Check(hud.HoldButton("od-ring") && G.OverdriveActive, "first session: a granted charge fires by a hold");
            yield return Frames(3);
            G.State.OverdriveCharge = 2L * G.OverdriveChargePerCharge;
            yield return Frames(3);
            Check(hud.Click("od-tap") && G.OverdriveCharges() == 0, "first session: Fire x2 spends both granted charges into the running burn");
            yield return Frames(3);
            long left = G.OverdriveEndsMs - G.State.LastSettledMs;
            string whole = Strings.F("verb.overdrive.fired", G.SaleBoostPermille() / 1000, Format.Duration(left));
            Check(hud.ToastsShowing(prefix) == 1 && hud.ToastShows(whole),
                  "first session: three charges fired in a row leave one Overdrive toast, with the whole burn left (\"" + whole + "\", " + hud.ToastsShowing(prefix) + " showing)");
            yield return Shot("36j_overdrive_toast");
            EndBoosts();
            yield return Frames(2);
        }

        /// <summary>
        /// Two banners asked for at once (TEST: queued by the check, after the session) show one after
        /// the other in the one slot: the second waits, then takes the slot when the first has gone.
        /// </summary>
        private IEnumerator FirstSessionBannerQueue()
        {
            var hud = _app.Hud;
            yield return PollSeconds(() => !hud.BannerShown && !hud.BreakpointBannerShown && hud.BannersWaiting == 0, 15f);
            int seen0 = _fsBannersSeen;
            string golden = Strings.T("verb.transient.kind." + (int)TransientKind.GoldenDerelict);
            hud.QueueBanner(golden, Strings.T("verb.transient.first"), "banner--golden");
            hud.QueueBanner(golden, Strings.T("verb.transient.from_cache"), "banner--golden");
            yield return PollFrames(() => hud.BannerShown, 30);
            Check(_polled && hud.BannersInSlot == 1 && hud.BannersWaiting == 1, "first session: two banners asked for at once: one in the slot, the other waiting ("
                  + hud.BannersInSlot + " in the slot, " + hud.BannersWaiting + " waiting)");
            yield return PollSeconds(() => hud.BannersWaiting == 0 && hud.BannerShown, 8f);
            Check(_polled && hud.BannersInSlot == 1 && _fsBannersSeen >= seen0 + 2, "first session: the waiting banner takes the slot once the first has gone, never beside it");
            yield return PollSeconds(() => !hud.BannerShown, 8f);
        }

        // ------------------------------------------------------------------ the watch

        private IEnumerator FirstSessionWatch()
        {
            while (_fsWatching)
            {
                try { FirstSessionSample(); }
                catch (Exception e)
                {
                    _errors.Add("First session watch threw: " + e);
                    yield break;
                }
                yield return null;
            }
        }

        /// <summary>One frame of the "never" checks (see the summary at the top).</summary>
        private void FirstSessionSample()
        {
            var hud = _app.Hud;
            var world = _app.World;
            var root = FsRoot;
            if (hud == null || root == null || root.panel == null || G == null) return;
            string when = FsClock();
            bool modal = hud.OverlayOpen || hud.RevealOpen || hud.IntroOpen;

            // --- one voice
            int coaches = 0, rings = 0, tips = 0;
            root.Query(className: "coach").ForEach(e => { if (FsDisplayed(e) && e.resolvedStyle.visibility == Visibility.Visible) coaches++; });
            root.Query(className: "guide-ring").ForEach(e => { if (FsDisplayed(e)) rings++; });
            root.Query(name: "tip-card").ForEach(e => { if (FsDisplayed(e)) tips++; });
            bool coachDrawn = hud.CoachDrawn;
            bool both = rings > 0 && world != null && world.GuideShown;
            bool loud = (coachDrawn && modal) || coaches > 1 || rings > 1 || tips > 1 || both;
            _fsOneVoice.See(true, loud, "coach " + (hud.CoachShown ?? "none") + (coachDrawn ? " drawn" : "") + ", modal " + modal + ", " + coaches + " coach cards, "
                            + rings + " guide highlights, " + tips + " notes, world ring " + (world != null && world.GuideShown), when);

            // --- a drawn coach card lies over nothing the player is guided to
            var coach = root.Q("coach");
            if (coachDrawn && coach != null && FsHasArea(coach.worldBound))
            {
                Rect card = coach.worldBound;
                string over = FsCoachOver(card);
                _fsCoachClear.See(true, over != null, "the " + hud.CoachShown + " coach card " + card + " lies over " + over, when);
            }
            else _fsCoachClear.See(false, false, null, when);

            // --- the chip, the ring and Fire take taps whenever they show
            bool chip = hud.CatchChipShown;
            _fsChip.See(chip, chip && !hud.CatchChipTakesTaps, "the catch chip does not take a tap at its centre (coach " + (hud.CoachShown ?? "none") + ", banner " + hud.BannerShown + ")", when);
            bool ring = hud.OverdriveRingShown;
            _fsRing.See(ring, ring && !FsReaches(root.Q("od-ring")), "the Overdrive ring does not take a tap at its centre (coach " + (hud.CoachShown ?? "none") + ")", when);
            var fire = root.Q("od-tap");
            bool fireShown = FsDisplayed(fire);
            _fsFire.See(fireShown, fireShown && !FsReaches(fire), "the Fire button does not take a tap at its centre (coach " + (hud.CoachShown ?? "none") + ")", when);

            // --- the guide points at something shown
            var target = hud.GuideNow;
            bool armed = !modal && target != null && target.Kind != GuideKind.None;
            bool hidden = false;
            if (armed && target.Kind == GuideKind.Button) hidden = !hud.Shown(target.Button);
            else if (armed) hidden = world == null || !world.GuideShown;
            _fsGuideShown.See(armed, hidden, "the guide points at " + (target != null ? target.ToString() : "nothing") + ", which is not shown", when);

            // --- the Now slot names a goal
            // While the guide leads (contracts 1-10) Now is the contract's next step, never "nothing to do".
            string now = hud.TextIn("next-now", "next-slot-title").Trim();
            var picked = hud.StripGoals != null ? hud.StripGoals.Now : null;
            bool empty = now.Length == 0 || (hud.StripGoals != null && (picked == null || picked.Kind == NextGoalKind.None));
            _fsNow.See(G.State.ContractIndex < Guide.GuidedContracts, empty,
                       "the Now slot is empty (shown \"" + now + "\", picked " + (picked != null ? picked.Kind.ToString() : "none") + ")", when);

            // --- one banner in the slot; a banner waiting behind another is noted
            VisualElement banner = root.Q("milestone-banner") ?? root.Q("verb-banner") ?? root.Q("breakpoint-banner");
            bool up = banner != null && (hud.BannerShown || hud.BreakpointBannerShown);
            _fsBanners.See(true, hud.BannersInSlot > 1, hud.BannersInSlot + " banners in the slot", when);
            if (up && hud.BannersWaiting > 0) _fsBannerWaitFrames++;
            // Counted by element: the next banner can take the slot in the frame the last one leaves it.
            if (up && banner != _fsBannerEl) _fsBannersSeen++;
            _fsBannerEl = up ? banner : null;
        }

        /// <summary>What a coach card at <paramref name="card"/> lies over: the guide's target, its hint line, a briefing note or a banner; null for nothing.</summary>
        private string FsCoachOver(Rect card)
        {
            var hud = _app.Hud;
            var root = FsRoot;
            var target = hud.GuideNow;
            if (target != null && target.Kind == GuideKind.Button)
            {
                var b = root.Q(target.Button);
                if (FsDisplayed(b) && FsHasArea(b.worldBound))
                {
                    Rect r = b.worldBound;
                    var scroll = b.GetFirstAncestorOfType<ScrollView>();
                    bool inView = true;
                    if (scroll != null && scroll.contentViewport != null)
                    {
                        Rect v = scroll.contentViewport.worldBound;
                        float x0 = Mathf.Max(r.xMin, v.xMin), y0 = Mathf.Max(r.yMin, v.yMin), x1 = Mathf.Min(r.xMax, v.xMax), y1 = Mathf.Min(r.yMax, v.yMax);
                        inView = x1 > x0 && y1 > y0;
                        if (inView) r = Rect.MinMaxRect(x0, y0, x1, y1);
                    }
                    if (inView && card.Overlaps(r)) return "the guide's button " + target.Button + " " + r;
                }
            }
            else if (target != null && target.Kind != GuideKind.None && _app.World != null)
            {
                Vector2 c;
                float radius;
                if (_app.World.GuideRingPanel(out c, out radius))
                {
                    radius = Mathf.Max(radius, 44f);
                    if (card.Overlaps(new Rect(c.x - radius, c.y - radius, radius * 2f, radius * 2f))) return "the guide's ring at " + c + " (" + target + ")";
                }
            }
            var hint = root.Q("guide-hint");
            if (FsDisplayed(hint) && FsHasArea(hint.worldBound) && card.Overlaps(hint.worldBound)) return "the guide's hint line " + hint.worldBound;
            var tip = root.Q("tip-card");
            if (FsDisplayed(tip) && FsHasArea(tip.worldBound) && card.Overlaps(tip.worldBound)) return "a briefing note " + tip.worldBound;
            foreach (string name in new[] { "milestone-banner", "verb-banner", "breakpoint-banner" })
            {
                var banner = root.Q(name);
                if (FsDisplayed(banner) && FsHasArea(banner.worldBound) && card.Overlaps(banner.worldBound)) return "the " + name + " " + banner.worldBound;
            }
            return null;
        }

        /// <summary>The watched checks, once the session is over: each says how often it was armed and the first breach.</summary>
        private void FirstSessionWatchChecks()
        {
            Check(_fsOneVoice.Armed > 0 && _fsOneVoice.Bad == 0, "first session: one voice at a time: no coach card with a modal card, at most one coach card, guide highlight and briefing note, never the HUD highlight and the world ring together ("
                  + _fsOneVoice.Armed + " frames watched" + (_fsOneVoice.First != null ? "; first: " + _fsOneVoice.First : "") + ")");
            Check(_fsCoachClear.Armed > 0 && _fsCoachClear.Bad == 0, "first session: a drawn coach card never lies over the guide's target, its hint line, a briefing note or a banner ("
                  + _fsCoachClear.Armed + " frames with a coach card" + (_fsCoachClear.First != null ? "; first: " + _fsCoachClear.First : "") + ")");
            Check(_fsChip.Armed > 0 && _fsChip.Bad == 0, "first session: the catch chip takes a tap at its centre whenever it shows ("
                  + _fsChip.Armed + " frames" + (_fsChip.First != null ? "; first: " + _fsChip.First : "") + ")");
            Check(_fsRing.Armed > 0 && _fsRing.Bad == 0 && _fsFire.Armed > 0 && _fsFire.Bad == 0, "first session: the Overdrive ring and Fire take a tap at their centre whenever they show ("
                  + _fsRing.Armed + " and " + _fsFire.Armed + " frames" + (_fsRing.First != null ? "; ring: " + _fsRing.First : "") + (_fsFire.First != null ? "; Fire: " + _fsFire.First : "") + ")");
            Check(_fsGuideShown.Armed > 0 && _fsGuideShown.Bad == 0, "first session: the guide never points at something hidden ("
                  + _fsGuideShown.Armed + " frames with a target" + (_fsGuideShown.First != null ? "; first: " + _fsGuideShown.First : "") + ")");
            Check(_fsNow.Armed > 0 && _fsNow.Bad == 0, "first session: while the guide leads, the Next strip's Now slot always names a goal ("
                  + _fsNow.Armed + " frames" + (_fsNow.First != null ? "; first: " + _fsNow.First : "") + ")");
            Check(_fsBanners.Bad == 0 && _fsBannersSeen > 0, "first session: banners queue in the one slot, never two at once (" + _fsBannersSeen + " banners shown, "
                  + _fsBannerWaitFrames + " frames with one waiting behind another" + (_fsBanners.First != null ? "; first: " + _fsBanners.First : "") + ")");
        }
    }
}
