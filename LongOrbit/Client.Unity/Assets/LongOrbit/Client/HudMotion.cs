using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.UIElements;

namespace LongOrbit.Client
{
    /// <summary>
    /// Every HUD animation, in one place that checks Settings.ReducedMotion: reduced motion means
    /// opacity only (no scale, no translate, no counter roll, no sweeping shimmer).
    ///
    /// Built on inline USS transitions and element.schedule only (no MonoBehaviour, no Update hook).
    /// A transition needs one style pass at its starting value, so each animation sets the start at
    /// once and the end in a callback scheduled a frame later; the end value is the resting style
    /// (the inline value cleared), so nothing is left hidden if a transition never runs.
    ///
    /// <see cref="InstantText"/> (set to the smoke mode by the HUD) also makes every animation snap,
    /// so scripted screenshots and pixel counts never catch a frame mid-way.
    /// </summary>
    public static class HudMotion
    {
        public const float EnterSeconds = 0.18f, RollSeconds = 0.4f, OverlayFadeSeconds = 0.4f, TypeCharsPerSecond = 40f;

        /// <summary>Distance an entering panel rises, and a toast slides, in panel units.</summary>
        private const float EnterRise = 14f, ToastSlide = 18f, SheetSlide = 48f;
        private const float PressScale = 0.95f, PressSeconds = 0.08f;
        private const float FlareSeconds = 0.45f, ShimmerSweepSeconds = 1.1f;
        private const long ShimmerPeriodMs = 2500, StartDelayMs = 16;
        private const string AlphaTag = "<alpha=#00>";

        /// <summary>When true, text appears whole and every animation snaps. The HUD sets it to the smoke mode.</summary>
        public static bool InstantText { get; set; }

        /// <summary>The Reduced motion setting.</summary>
        public static bool Reduced { get { return Settings.ReducedMotion; } }

        /// <summary>No animation at all: the scripted run, or a caller that must not wait.</summary>
        private static bool Snap { get { return InstantText; } }

        private static readonly StylePropertyName Opacity = new StylePropertyName("opacity");
        private static readonly StylePropertyName Translate = new StylePropertyName("translate");
        private static readonly StylePropertyName Scale = new StylePropertyName("scale");

        // ------------------------------------------------------------------ enter, fade, toasts

        /// <summary>A panel or row appearing: a 0.18 s ease-out rise and fade in. Reduced: fade only.</summary>
        public static void Enter(VisualElement e)
        {
            if (e == null || Snap) return;
            // The start state jumps in (no transition), so a visible element does not first fade out.
            NoTransitions(e);
            e.style.opacity = 0f;
            if (!Reduced) e.style.translate = new Translate(0f, EnterRise);
            e.schedule.Execute(SettleIn(e, EnterSeconds)).StartingIn(StartDelayMs);
        }

        /// <summary>
        /// The bottom sheet growing to a taller state (Hud.Peek): it rises the last
        /// <see cref="SheetSlide"/> units into place over the entrance time, without fading.
        /// Reduced motion or <see cref="InstantText"/>: it snaps.
        /// </summary>
        public static void SlideIn(VisualElement e)
        {
            if (e == null || Snap || Reduced) return;
            NoTransitions(e);
            e.style.translate = new Translate(0f, SheetSlide);
            e.schedule.Execute(SettleIn(e, EnterSeconds)).StartingIn(StartDelayMs);
        }

        /// <summary>
        /// Fades an element out over <paramref name="seconds"/>, then calls <paramref name="done"/>
        /// exactly once: on the opacity TransitionEndEvent, on a scheduled fallback a little after
        /// the fade should have ended, or when the element leaves its panel, whichever is first.
        /// Reduced motion (or a detached element): instant, done is called before this returns.
        /// Unlike the other animations it still runs while <see cref="InstantText"/> (the scripted
        /// run times the loading screen's fade). The element is left at opacity 0; removing it is
        /// the caller's business.
        /// </summary>
        public static void FadeOut(VisualElement e, float seconds, Action done)
        {
            if (e == null)
            {
                if (done != null) done();
                return;
            }
            if (Reduced || seconds <= 0f || e.panel == null)
            {
                e.style.opacity = 0f;
                if (done != null) done();
                return;
            }
            new FadeOp(e, seconds, false, false, done).Start();
        }

        /// <summary>A toast arriving: slides down a little and fades in. Reduced: fade only.</summary>
        public static void ToastIn(VisualElement e)
        {
            if (e == null || Snap) return;
            NoTransitions(e);
            e.style.opacity = 0f;
            if (!Reduced) e.style.translate = new Translate(0f, -ToastSlide);
            e.schedule.Execute(SettleIn(e, EnterSeconds * 1.4f)).StartingIn(StartDelayMs);
        }

        /// <summary>
        /// A toast leaving: slides up and fades out, then is removed from the hierarchy, then
        /// <paramref name="removed"/> is called (exactly once). Reduced: fade only. Instant while
        /// <see cref="InstantText"/> or when the toast is not on a panel.
        /// </summary>
        public static void ToastOut(VisualElement e, Action removed)
        {
            if (e == null)
            {
                if (removed != null) removed();
                return;
            }
            if (Snap || e.panel == null)
            {
                e.RemoveFromHierarchy();
                if (removed != null) removed();
                return;
            }
            new FadeOp(e, EnterSeconds * 1.4f, !Reduced, true, removed).Start();
        }

        // ------------------------------------------------------------------ press

        private static readonly EventCallback<PointerDownEvent> PressDown = OnPressDown;
        private static readonly EventCallback<PointerUpEvent> PressUp = OnPressUp;
        private static readonly EventCallback<PointerCancelEvent> PressCancel = OnPressCancel;
        private static readonly EventCallback<PointerCaptureOutEvent> PressCaptureOut = OnPressCaptureOut;
        private static readonly EventCallback<PointerLeaveEvent> PressLeave = OnPressLeave;

        /// <summary>
        /// Scales the element to 0.95 while a pointer is down on it (the lighter fill comes from the
        /// style sheet's :active rule). Reduced motion: no scale. Safe to call more than once.
        /// The callbacks listen in the trickle-down phase, because a Button's Clickable stops the
        /// pointer events it handles.
        /// </summary>
        public static void Pressable(VisualElement e)
        {
            if (e == null) return;
            e.UnregisterCallback(PressDown, TrickleDown.TrickleDown);
            e.UnregisterCallback(PressUp, TrickleDown.TrickleDown);
            e.UnregisterCallback(PressCancel, TrickleDown.TrickleDown);
            e.UnregisterCallback(PressCaptureOut, TrickleDown.TrickleDown);
            e.UnregisterCallback(PressLeave, TrickleDown.TrickleDown);
            e.RegisterCallback(PressDown, TrickleDown.TrickleDown);
            e.RegisterCallback(PressUp, TrickleDown.TrickleDown);
            e.RegisterCallback(PressCancel, TrickleDown.TrickleDown);
            e.RegisterCallback(PressCaptureOut, TrickleDown.TrickleDown);
            e.RegisterCallback(PressLeave, TrickleDown.TrickleDown);
        }

        private static void OnPressDown(PointerDownEvent evt) { Press(evt.currentTarget as VisualElement, true); }
        private static void OnPressUp(PointerUpEvent evt) { Press(evt.currentTarget as VisualElement, false); }
        private static void OnPressCancel(PointerCancelEvent evt) { Press(evt.currentTarget as VisualElement, false); }
        private static void OnPressCaptureOut(PointerCaptureOutEvent evt) { Press(evt.currentTarget as VisualElement, false); }
        private static void OnPressLeave(PointerLeaveEvent evt) { Press(evt.currentTarget as VisualElement, false); }

        private static void Press(VisualElement e, bool down)
        {
            if (e == null) return;
            if (!down)
            {
                if (e.style.scale.keyword != StyleKeyword.Null) e.style.scale = StyleKeyword.Null;
                return;
            }
            if (Snap || Reduced || !e.enabledInHierarchy) return;
            SetTransitions(e, EnterSeconds, EnterSeconds, PressSeconds, EasingMode.EaseOut);
            e.style.scale = new Scale(new Vector2(PressScale, PressScale));
        }

        // ------------------------------------------------------------------ shake

        /// <summary>
        /// A short sideways wobble (v0.29.1): the element swings up to <paramref name="pixels"/>
        /// panel units left and right, dying away over <paramref name="seconds"/>, then rests where
        /// it was. It moves the element's own left offset (relative position), which no transition
        /// animates and the press squash (scale and translate) never touches, so the two can run at
        /// once; the layout around it does not move. Nothing under Reduced motion or while
        /// <see cref="InstantText"/>. A new shake on the same element replaces the running one.
        /// <paramref name="swings"/> is the number of half swings (3: left, right, left).
        /// </summary>
        public static void Shake(VisualElement e, float pixels, float seconds, float swings = 3f)
        {
            if (e == null || Reduced || Snap || pixels <= 0f || seconds <= 0f || swings <= 0f) return;
            Shaking running;
            if (Shakes.TryGetValue(e, out running)) running.Stop();
            var shake = new Shaking(e, pixels, seconds, swings);
            Shakes.Add(e, shake);
            shake.Start();
        }

        private static readonly ConditionalWeakTable<VisualElement, Shaking> Shakes = new ConditionalWeakTable<VisualElement, Shaking>();

        private sealed class Shaking
        {
            private readonly VisualElement _e;
            /// <summary>Half swings in one shake (3: left, right, left).</summary>
            private readonly float _pixels, _seconds, _swings;
            private float _t0 = -1f;
            private bool _over;
            private IVisualElementScheduledItem _tick;

            public Shaking(VisualElement e, float pixels, float seconds, float swings)
            {
                _e = e;
                _pixels = pixels;
                _seconds = seconds;
                _swings = swings;
            }

            public void Start()
            {
                _tick = _e.schedule.Execute(Tick).Every(16);
                Tick();
            }

            private void Tick()
            {
                if (_over) return;
                if (_t0 < 0f) _t0 = Time.unscaledTime;
                float t = (Time.unscaledTime - _t0) / _seconds;
                if (t >= 1f || Reduced || _e.panel == null)
                {
                    Stop();
                    return;
                }
                _e.style.left = _pixels * Mathf.Sin(t * _swings * Mathf.PI) * (1f - t);
            }

            /// <summary>Back to rest (the inline offset cleared) and stopped.</summary>
            public void Stop()
            {
                if (_over) return;
                _over = true;
                if (_tick != null) _tick.Pause();
                _e.style.left = StyleKeyword.Null;
                Shaking current;
                if (Shakes.TryGetValue(_e, out current) && current == this) Shakes.Remove(_e);
            }
        }

        // ------------------------------------------------------------------ flare and shimmer

        /// <summary>
        /// A claim or unlock: a round radial flare centred on the host, behind its content (2.2 times
        /// the host's height across), growing from 0.6 to 1.4 while it fades,
        /// then removed. Its classes are "skin skin-flare", so high contrast hides it.
        /// Reduced motion: it only fades. None while <see cref="InstantText"/>.
        /// </summary>
        public static void Flare(VisualElement host, Color color)
        {
            if (host == null || Snap || host.panel == null) return;
            bool reduced = Reduced;
            var f = new VisualElement { pickingMode = PickingMode.Ignore };
            f.AddToClassList(HudSkin.SkinClass);
            f.AddToClassList("skin-flare");
            var s = f.style;
            s.position = Position.Absolute;
            // A round burst centred on the host, behind its content (the values stay on top).
            float h = host.layout.height;
            float size = (float.IsNaN(h) || h < 1f ? 120f : h) * 2.2f;
            s.width = size;
            s.height = size;
            s.left = Length.Percent(50f);
            s.top = Length.Percent(50f);
            s.right = StyleKeyword.Auto;    // .skin sets all four insets
            s.bottom = StyleKeyword.Auto;
            s.marginLeft = -size * 0.5f;
            s.marginTop = -size * 0.5f;
            s.backgroundImage = new StyleBackground(HudSkin.FlareTexture());
            s.unityBackgroundImageTintColor = color;
            s.opacity = 1f;
            if (!reduced) s.scale = new Scale(new Vector2(0.6f, 0.6f));
            SetTransitions(f, FlareSeconds, FlareSeconds, FlareSeconds, EasingMode.EaseOut);
            host.Insert(FirstContentIndex(host), f);
            f.schedule.Execute(() =>
            {
                f.style.opacity = 0f;
                if (!reduced) f.style.scale = new Scale(new Vector2(1.4f, 1.4f));
            }).StartingIn(StartDelayMs);
            f.schedule.Execute(() => f.RemoveFromHierarchy()).StartingIn(StartDelayMs + (long)(FlareSeconds * 1000f) + 60);
        }

        /// <summary>
        /// Turns the host's shimmer on or off: a diagonal highlight (SkinPart.Shimmer) sweeping
        /// across it every 2.5 s, inside an overflow-hidden child with the classes
        /// "skin skin-shimmer" (high contrast hides it). Reduced motion or
        /// <see cref="InstantText"/>: a static streak. Off removes the child.
        /// </summary>
        public static void Shimmer(VisualElement host, bool on)
        {
            if (host == null) return;
            VisualElement existing = null;
            for (int i = 0; i < host.childCount; i++)
            {
                var c = host[i];
                if (c.ClassListContains("skin-shimmer") && c.userData is ShimmerState) { existing = c; break; }
            }
            if (!on)
            {
                if (existing != null)
                {
                    ((ShimmerState)existing.userData).Stop();
                    existing.RemoveFromHierarchy();
                }
                return;
            }
            if (existing != null) return;

            var wrap = new VisualElement { pickingMode = PickingMode.Ignore };
            wrap.AddToClassList(HudSkin.SkinClass);
            wrap.AddToClassList("skin-shimmer");
            var ws = wrap.style;
            ws.position = Position.Absolute;
            ws.left = 0; ws.top = 0; ws.right = 0; ws.bottom = 0;
            ws.overflow = Overflow.Hidden;

            var streak = new VisualElement { pickingMode = PickingMode.Ignore };
            var ss = streak.style;
            ss.position = Position.Absolute;
            ss.top = 0; ss.bottom = 0; ss.left = 0;
            ss.width = Length.Percent(40f);
            ss.backgroundImage = new StyleBackground(HudSkin.Get(SkinPart.Shimmer));
            // A warm, faint streak (peak alpha about 0.17): white at the texture's full 0.55 would
            // wash out the white title it passes behind (linear blending lifts it a lot).
            ss.unityBackgroundImageTintColor = ShimmerTint;
            wrap.Add(streak);

            var state = new ShimmerState(streak);
            wrap.userData = state;
            host.Insert(Mathf.Min(host.childCount, FirstContentIndex(host)), wrap);
            state.Start(Snap || Reduced);
        }

        /// <summary>Puts the shimmer after any skin decorations (behind the content, over the fill).</summary>
        private static int FirstContentIndex(VisualElement host)
        {
            int i = 0;
            while (i < host.childCount && host[i].ClassListContains(HudSkin.SkinClass)) i++;
            return i;
        }

        private static readonly Color ShimmerTint = new Color(1f, 0.92f, 0.7f, 0.3f);

        /// <summary>Where a still streak rests, in percent of its own width (40% of the host): it covers 60-100% of the host.</summary>
        private const float StillAt = 150f;

        private sealed class ShimmerState
        {
            private readonly VisualElement _streak;
            private IVisualElementScheduledItem _cycle;
            private bool _stopped;

            public ShimmerState(VisualElement streak) { _streak = streak; }

            public void Start(bool still)
            {
                if (still)
                {
                    // A static highlight at the right end, behind the Claim button, not the title.
                    _streak.style.translate = new Translate(Length.Percent(StillAt), 0f);
                    return;
                }
                _streak.style.translate = new Translate(Length.Percent(-110f), 0f);
                _cycle = _streak.schedule.Execute(Sweep).Every(ShimmerPeriodMs).StartingIn(StartDelayMs);
            }

            public void Stop()
            {
                _stopped = true;
                if (_cycle != null) _cycle.Pause();
            }

            private void Sweep(TimerState t)
            {
                if (_stopped) return;
                if (Reduced || Snap)
                {
                    // The setting changed while it was running: settle on the static streak.
                    _cycle.Pause();
                    _streak.style.transitionDuration = new List<TimeValue> { new TimeValue(0f) };
                    _streak.style.translate = new Translate(Length.Percent(StillAt), 0f);
                    return;
                }
                // Jump back to the start without a transition, then sweep across on the next frame.
                _streak.style.transitionProperty = new List<StylePropertyName> { Translate };
                _streak.style.transitionDuration = new List<TimeValue> { new TimeValue(0f) };
                _streak.style.translate = new Translate(Length.Percent(-110f), 0f);
                _streak.schedule.Execute(SweepAcross).StartingIn(StartDelayMs);
            }

            private void SweepAcross()
            {
                if (_stopped || Reduced || Snap) return;
                _streak.style.transitionProperty = new List<StylePropertyName> { Translate };
                _streak.style.transitionDuration = new List<TimeValue> { new TimeValue(ShimmerSweepSeconds) };
                _streak.style.transitionTimingFunction = new List<EasingFunction> { new EasingFunction(EasingMode.EaseInOut) };
                _streak.style.translate = new Translate(Length.Percent(260f), 0f);
            }
        }

        // ------------------------------------------------------------------ counters

        /// <summary>
        /// A per-frame updater (for Hud._always) that keeps <paramref name="label"/> showing
        /// <paramref name="value"/>, rolling to each new value in about 0.4 s (an eased chase, so a
        /// value that grows every frame glides instead of pulsing). The first call shows the true
        /// value at once. Reduced motion or <see cref="InstantText"/>: snaps.
        /// <paramref name="format"/> is called only when the shown integer changes, so an unchanged
        /// value allocates nothing.
        /// </summary>
        public static Action Roll(Label label, Func<long> value, Func<long, string> format)
        {
            return new Roller(label, value, format).Update;
        }

        private sealed class Roller
        {
            /// <summary>Chase rate per second: 95% of a jump in about 0.3 s, so a roll ends in about <see cref="RollSeconds"/>.</summary>
            private const double Rate = 10.0;
            /// <summary>A roll ends when it is this close (share of the value) or within 1.</summary>
            private const double Close = 0.005;

            private readonly Label _label;
            private readonly Func<long> _value;
            private readonly Func<long, string> _format;
            private bool _started;
            private long _shown, _to;
            private double _exact;
            private float _last;

            public Roller(Label label, Func<long> value, Func<long, string> format)
            {
                _label = label;
                _value = value;
                _format = format;
            }

            public void Update()
            {
                if (_label == null || _value == null) return;
                long v = _value();
                float now = Time.unscaledTime;
                float dt = Mathf.Clamp(now - _last, 0f, 0.1f);
                _last = now;
                if (!_started || Snap || Reduced)
                {
                    _started = true;
                    _to = v;
                    _exact = v;
                    if (v != _shown || _label.text == null || _label.text.Length == 0) Show(v);
                    return;
                }
                // Chase the target (it may move every frame, as income does): no restarts, no pulses.
                _to = v;
                if (_shown == _to) { _exact = v; return; }
                double gap = _to - _exact;
                _exact += gap * (1.0 - Math.Exp(-Rate * dt));
                double left = Math.Abs(_to - _exact);
                if (left < 1.0 || left <= Math.Abs((double)_to) * Close) _exact = _to;
                long s = left < 1.0 || _exact == _to ? _to : (long)Math.Round(_exact);
                if (s != _shown) Show(s);
            }

            private void Show(long v)
            {
                _shown = v;
                string text = _format != null ? _format(v) : v.ToString();
                if (_label.text != text) _label.text = text;
            }
        }

        // ------------------------------------------------------------------ typewriter

        // Weak keys: a label that is dropped before its reveal ends is not kept alive here.
        private static readonly ConditionalWeakTable<Label, Typing> Typings = new ConditionalWeakTable<Label, Typing>();

        /// <summary>
        /// Reveals <paramref name="text"/> at about 40 characters a second: the shown part followed
        /// by the rest made invisible with an alpha tag, so the layout is final from the first frame
        /// and never reflows. Ends as the plain text. A new call on the same label replaces the old
        /// one. Instant (label.text = text) while <see cref="InstantText"/>, with reduced motion, at
        /// the Larger text size, for text that holds its own rich-text tags, and on a label with rich
        /// text off. On a label not yet on a panel the reveal starts when it is attached.
        /// </summary>
        public static void Typewriter(Label label, string text)
        {
            if (label == null) return;
            text = text ?? string.Empty;
            Typing running;
            if (Typings.TryGetValue(label, out running)) running.Cancel();
            if (InstantText || Reduced || Settings.TextSize == TextSize.Larger || text.Length < 2 || text.IndexOf('<') >= 0 || !label.enableRichText)
            {
                label.text = text;
                return;
            }
            var typing = new Typing(label, text);
            Typings.Add(label, typing);
            typing.Start();
        }

        private sealed class Typing
        {
            private readonly Label _label;
            private readonly string _text;
            private IVisualElementScheduledItem _tick;
            private float _t0 = -1f;
            private int _shown = -1;
            private bool _over;
            private readonly EventCallback<DetachFromPanelEvent> _onDetach;

            public Typing(Label label, string text)
            {
                _label = label;
                _text = text;
                _onDetach = OnDetach;
            }

            public void Start()
            {
                if (_label.panel != null) _t0 = Time.unscaledTime;
                _label.RegisterCallback(_onDetach);
                Show(0);
                _tick = _label.schedule.Execute(Tick).Every(25);
            }

            private void Tick()
            {
                if (_over) return;
                if (Reduced || InstantText)
                {
                    Finish();
                    return;
                }
                // The clock starts at the first tick on a panel (the scheduler waits for one).
                if (_t0 < 0f) _t0 = Time.unscaledTime;
                int n = Mathf.FloorToInt((Time.unscaledTime - _t0) * TypeCharsPerSecond);
                if (n >= _text.Length) Finish();
                else if (n != _shown) Show(n);
            }

            private void Show(int n)
            {
                _shown = n;
                // Never split a surrogate pair.
                if (n > 0 && n < _text.Length && char.IsHighSurrogate(_text[n - 1])) n++;
                _label.text = _text.Substring(0, n) + AlphaTag + _text.Substring(n);
            }

            private void OnDetach(DetachFromPanelEvent evt) { Finish(); }

            /// <summary>Shows the whole text and stops.</summary>
            public void Finish()
            {
                if (_over) return;
                End();
                _label.text = _text;
            }

            /// <summary>Stops without touching the text (a newer call takes over).</summary>
            public void Cancel()
            {
                if (_over) return;
                End();
            }

            private void End()
            {
                _over = true;
                if (_tick != null) _tick.Pause();
                _label.UnregisterCallback(_onDetach);
                Typing current;
                if (Typings.TryGetValue(_label, out current) && current == this) Typings.Remove(_label);
            }
        }

        // ------------------------------------------------------------------ shared

        /// <summary>A fade out (optionally sliding up and removing the element) that reports its end once.</summary>
        private sealed class FadeOp
        {
            private readonly VisualElement _e;
            private readonly float _seconds;
            private readonly bool _slide, _remove;
            private readonly Action _done;
            private bool _fired;
            private IVisualElementScheduledItem _fallback;
            private readonly EventCallback<TransitionEndEvent> _onEnd;
            private readonly EventCallback<DetachFromPanelEvent> _onDetach;

            public FadeOp(VisualElement e, float seconds, bool slide, bool remove, Action done)
            {
                _e = e;
                _seconds = seconds;
                _slide = slide;
                _remove = remove;
                _done = done;
                _onEnd = OnEnd;
                _onDetach = OnDetach;
            }

            public void Start()
            {
                SetTransitions(_e, _seconds, _seconds, PressSeconds, EasingMode.EaseIn);
                _e.RegisterCallback(_onEnd);
                _e.RegisterCallback(_onDetach);
                // The fade starts a frame later, after a style pass at the current opacity.
                _e.schedule.Execute(Begin).StartingIn(StartDelayMs);
                _fallback = _e.schedule.Execute(Fire).StartingIn(StartDelayMs + (long)(_seconds * 1000f) + 150);
            }

            private void Begin()
            {
                if (_fired) return;
                _e.style.opacity = 0f;
                if (_slide) _e.style.translate = new Translate(0f, -ToastSlide);
            }

            private void OnEnd(TransitionEndEvent evt)
            {
                if (evt.target != _e) return;
                if (evt.stylePropertyNames.Contains(Opacity)) Fire();
            }

            private void OnDetach(DetachFromPanelEvent evt) { Fire(); }

            private void Fire()
            {
                if (_fired) return;
                _fired = true;
                _e.UnregisterCallback(_onEnd);
                _e.UnregisterCallback(_onDetach);
                if (_fallback != null) _fallback.Pause();
                _e.style.opacity = 0f;
                if (_remove) _e.RemoveFromHierarchy();
                if (_done != null) _done();
            }
        }

        /// <summary>Inline transitions on opacity, translate and scale (always all three, so no animation drops another's).</summary>
        private static void SetTransitions(VisualElement e, float fade, float move, float scale, EasingMode easing)
        {
            var s = e.style;
            s.transitionProperty = new List<StylePropertyName> { Opacity, Translate, Scale };
            s.transitionDuration = new List<TimeValue> { new TimeValue(fade), new TimeValue(move), new TimeValue(scale) };
            var ease = new EasingFunction(easing);
            s.transitionTimingFunction = new List<EasingFunction> { ease, ease, ease };
            s.transitionDelay = new List<TimeValue> { new TimeValue(0f) };
        }

        /// <summary>Turns the inline transitions off, so the next style change jumps.</summary>
        private static void NoTransitions(VisualElement e)
        {
            e.style.transitionDuration = new List<TimeValue> { new TimeValue(0f) };
        }

        /// <summary>
        /// The end of an entrance: turns the transitions on and goes back to the resting opacity
        /// and position (the inline values cleared), so the change animates from the start state.
        /// </summary>
        private static Action SettleIn(VisualElement e, float seconds)
        {
            return () =>
            {
                SetTransitions(e, seconds, seconds, PressSeconds, EasingMode.EaseOut);
                e.style.opacity = StyleKeyword.Null;
                e.style.translate = StyleKeyword.Null;
            };
        }
    }
}
