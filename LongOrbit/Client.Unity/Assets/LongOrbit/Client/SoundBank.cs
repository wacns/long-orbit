using System;
using System.Collections;
using System.Collections.Generic;
using LongOrbit.Core;
using UnityEngine;

namespace LongOrbit.Client
{
    /// <summary>
    /// The short game sounds. Ambience is a separate set of loops, see <see cref="SoundBank.AmbienceLoops"/>.
    /// The order is part of the contract: new sounds are only appended (Dock and Reveal, v0.28.0;
    /// Breakpoint, v0.29.1; Transient to TierUp, v0.30.0; Ladder and Era, v0.31.0).
    /// </summary>
    public enum Sfx { Tap, Confirm, Deny, Complete, Reward, Launch, Dock, Reveal, Breakpoint, Transient, Overdrive, Golden, Buy, LevelDone, Research, Jump, TierUp, Ladder, Era }

    /// <summary>
    /// Every sound in the game, synthesised into mono AudioClips. The project ships no audio files:
    /// the samples come from <see cref="SoundSynth"/>. The short sounds and the ambience loops are
    /// made at startup (<see cref="BuildStep"/>); the music (the Overdrive phrase and the generative
    /// bed, v0.30.0) is made later, a slice per frame, only once a player can hear it
    /// (<see cref="BuildMusic"/>, <see cref="BuildMusicBed"/>).
    /// </summary>
    public static class SoundBank
    {
        public const int SfxCount = (int)Sfx.Era + 1;

        /// <summary>
        /// Steps of the docking chime's ladder (v0.28.0): the major pentatonic from E5 up, one clip
        /// per step, made with the Dock sound. Step 0 is the Dock clip itself.
        /// </summary>
        public const int DockSteps = 7;

        /// <summary>How many ambience loops there are (v0.30.0): 7, 11 and 13 s, see <see cref="SoundSynth.AmbienceLoopSeconds"/>.</summary>
        public const int AmbienceLoopCount = 3;

        private static AudioClip[] _clips;
        private static AudioClip[] _dockLadder;
        private static AudioClip[] _ladderBells;

        /// <summary>The first ambience loop (the low pad, 7 s): <see cref="AmbienceLoops"/>[0].</summary>
        public static AudioClip Ambience { get; private set; }

        /// <summary>
        /// The ambience loops the director layers (v0.30.0): 7, 11 and 13 s long, so together they
        /// only line up again after 1,001 s. Published with the other clips; empty before the build.
        /// </summary>
        public static AudioClip[] AmbienceLoops { get; private set; } = new AudioClip[0];

        /// <summary>The 30 s Overdrive phrase (v0.30.0), built lazily by <see cref="BuildMusic"/>; null until built.</summary>
        public static AudioClip MusicBurn { get; private set; }

        /// <summary>The generative bed's pad notes (v0.30.0), built lazily by <see cref="BuildMusicBed"/>; null until built.</summary>
        public static AudioClip[] MusicBed { get; private set; }

        /// <summary>
        /// The era pad (v0.31.0): a 24 s seamless loop of two detuned saws on A3 and E4 under a slow
        /// low-pass sweep, played under the ambience louder with each station era (AudioDirector).
        /// Made by the last startup step; null before the build.
        /// </summary>
        public static AudioClip EraPad { get; private set; }

        /// <summary>Time the synthesis of <see cref="MusicBurn"/> took, in milliseconds (frames between slices not counted).</summary>
        public static float MusicBuildMs { get; private set; }

        /// <summary>Time the synthesis of <see cref="MusicBed"/> took, in milliseconds (frames between notes not counted).</summary>
        public static float BedBuildMs { get; private set; }

        /// <summary>True once every bed note exists (Unity's null check also catches clips destroyed between editor play sessions).</summary>
        public static bool BedBuilt
        {
            get
            {
                var bed = MusicBed;
                if (bed == null || bed.Length != SoundSynth.BedNotes) return false;
                for (int i = 0; i < bed.Length; i++) if (bed[i] == null) return false;
                return true;
            }
        }

        /// <summary>
        /// Builds <see cref="MusicBurn"/> about one second of audio per frame (a coroutine, not part
        /// of the startup steps), so there is no frame spike. The clip is published only once it is
        /// whole; a second call while it exists ends at once.
        /// </summary>
        public static IEnumerator BuildMusic()
        {
            if (MusicBurn != null) yield break;
            var phrase = SoundSynth.BurnPhrase();
            var buf = new float[phrase.Length];
            double ms = 0;
            for (int from = 0; from < buf.Length; from += SoundSynth.Rate)
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                phrase.Render(buf, from, Math.Min(buf.Length, from + SoundSynth.Rate));
                ms += watch.Elapsed.TotalMilliseconds;
                yield return null;
            }
            var last = System.Diagnostics.Stopwatch.StartNew();
            SoundSynth.FinishMusic(buf);
            if (MusicBurn == null) MusicBurn = MakeClip("music-burn", buf);
            MusicBuildMs = (float)(ms + last.Elapsed.TotalMilliseconds);
        }

        /// <summary>
        /// Builds <see cref="MusicBed"/> one pad note per frame (a coroutine, not part of the startup
        /// steps). The notes are published together once all exist; a second call while they exist
        /// ends at once.
        /// </summary>
        public static IEnumerator BuildMusicBed()
        {
            if (BedBuilt) yield break;
            var notes = new AudioClip[SoundSynth.BedNotes];
            double ms = 0;
            for (int i = 0; i < notes.Length; i++)
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                notes[i] = MakeClip("music-bed-" + i, SoundSynth.BedNote(i));
                ms += watch.Elapsed.TotalMilliseconds;
                yield return null;
            }
            if (!BedBuilt) MusicBed = notes;
            BedBuildMs = (float)ms;
        }

        /// <summary>Time the startup synthesis took, in milliseconds (waits between steps are not counted).</summary>
        public static float BuildMs { get; private set; }

        public static bool Built { get { return _clips != null; } }

        /// <summary>
        /// How many calls to <see cref="BuildStep"/> a full build takes: one per sound, then one per
        /// ambience loop (v0.30.0: three), then the era pad (v0.31.0: one more), so the loading bar
        /// moves in even steps.
        /// </summary>
        public const int BuildSteps = SfxCount + AmbienceLoopCount + 1;

        // A build in progress (BuildStep): the clips made so far, the next one to make, and the time spent.
        private static AudioClip[] _partial;
        private static AudioClip[] _partialLadder;
        private static AudioClip[] _partialBells;
        private static AudioClip[] _partialLoops;
        private static int _next;
        private static double _partialMs;

        // Unity's null check also catches clips destroyed between editor play sessions (domain reload is off).
        private static bool Alive
        {
            get
            {
                return _clips != null && _clips[0] != null && Ambience != null
                    && AmbienceLoops.Length == AmbienceLoopCount && AmbienceLoops[AmbienceLoopCount - 1] != null
                    && EraPad != null;
            }
        }

        /// <summary>How far a build has come, 0 to 1.</summary>
        public static float BuildProgress { get { return Alive ? 1f : _partial == null ? 0f : (float)_next / BuildSteps; } }

        /// <summary>Synthesises every clip. Does nothing while the clips from an earlier call are alive.</summary>
        public static void Build()
        {
            while (!BuildStep()) { }
        }

        /// <summary>
        /// Synthesises the next clip and returns true once every clip exists, so the startup can
        /// repaint the loading screen between clips. The clips are published together at the end
        /// (<see cref="Built"/> stays false until then), exactly as <see cref="Build"/> leaves them.
        /// </summary>
        public static bool BuildStep()
        {
            if (Alive) return true;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            // Start afresh if there is no build in progress, or its clips were destroyed meanwhile.
            if (_partial == null || (_next > 0 && _partial[0] == null))
            {
                _partial = new AudioClip[SfxCount];
                _partialLadder = new AudioClip[DockSteps];
                _partialBells = new AudioClip[DockSteps];
                _partialLoops = new AudioClip[AmbienceLoopCount];
                _next = 0;
                _partialMs = 0;
            }
            if (_next < SfxCount)
            {
                var sfx = (Sfx)_next;
                _partial[_next] = MakeClip("sfx-" + sfx.ToString().ToLowerInvariant(), SoundSynth.Make(sfx));
                // The docking chime's higher steps are made in the same step (short clips, a few ms).
                if (sfx == Sfx.Dock)
                {
                    _partialLadder[0] = _partial[_next];
                    for (int k = 1; k < DockSteps; k++) _partialLadder[k] = MakeClip("sfx-dock-" + k, SoundSynth.Dock(k));
                }
                // v0.31.0: the ladder bells follow the docking chime's step, one clip per step (step 0 is Sfx.Ladder itself).
                if (sfx == Sfx.Ladder)
                {
                    _partialBells[0] = _partial[_next];
                    for (int k = 1; k < DockSteps; k++) _partialBells[k] = MakeClip("sfx-ladder-" + k, SoundSynth.Ladder(k));
                }
                _next++;
                _partialMs += watch.Elapsed.TotalMilliseconds;
                return false;
            }
            int loop = _next - SfxCount;
            if (loop < AmbienceLoopCount)
            {
                _partialLoops[loop] = MakeClip("ambience-" + loop, SoundSynth.AmbienceLoop(loop));
                _next++;
                _partialMs += watch.Elapsed.TotalMilliseconds;
                return false;
            }
            // v0.31.0: the last step, the era pad.
            var pad = MakeClip("era-pad", SoundSynth.EraPad(), SoundSynth.EraPadRate);
            AmbienceLoops = _partialLoops;
            Ambience = _partialLoops[0];
            _clips = _partial;
            _dockLadder = _partialLadder;
            _ladderBells = _partialBells;
            EraPad = pad;
            _partial = null;
            _partialLadder = null;
            _partialBells = null;
            _partialLoops = null;
            _next = 0;
            BuildMs = (float)(_partialMs + watch.Elapsed.TotalMilliseconds);
            return true;
        }

        public static AudioClip Get(Sfx sfx)
        {
            int i = (int)sfx;
            return _clips != null && i >= 0 && i < _clips.Length ? _clips[i] : null;
        }

        /// <summary>The docking chime at a step of its ladder (0 is the base pitch), or null before the build.</summary>
        public static AudioClip DockStep(int step)
        {
            if (_dockLadder == null) return Get(Sfx.Dock);
            return _dockLadder[Mathf.Clamp(step, 0, _dockLadder.Length - 1)];
        }

        /// <summary>The ladder bells (v0.31.0) for a docking-chime step: the two notes one and three steps above it; Sfx.Ladder's clip before the build.</summary>
        public static AudioClip LadderStep(int step)
        {
            if (_ladderBells == null) return Get(Sfx.Ladder);
            return _ladderBells[Mathf.Clamp(step, 0, _ladderBells.Length - 1)];
        }

        /// <summary>
        /// Every Sfx whose clip is missing or empty after the build (none when all is well), as a
        /// comma-separated list, plus "ambience" if any loop is missing. For the scripted run.
        /// </summary>
        public static string MissingClips()
        {
            var missing = new List<string>();
            for (int i = 0; i < SfxCount; i++)
            {
                var clip = Get((Sfx)i);
                if (clip == null || clip.samples <= 0) missing.Add(((Sfx)i).ToString());
            }
            if (AmbienceLoops.Length != AmbienceLoopCount) missing.Add("ambience");
            else foreach (var loop in AmbienceLoops) if (loop == null || loop.samples <= 0) { missing.Add("ambience"); break; }
            if (EraPad == null || EraPad.samples <= 0) missing.Add("era pad");
            return string.Join(", ", missing);
        }

        private static AudioClip MakeClip(string name, float[] samples) { return MakeClip(name, samples, SoundSynth.Rate); }

        private static AudioClip MakeClip(string name, float[] samples, int rate)
        {
            var clip = AudioClip.Create(name, samples.Length, 1, rate, false);
            clip.SetData(samples, 0);
            return clip;
        }
    }

    /// <summary>
    /// Pure sample generators (no Unity calls), mono at <see cref="Rate"/>. Every sound has a short
    /// attack and a faded tail so it never clicks, and is normalised to a peak of 0.5 (about -6 dBFS).
    /// Mixing levels between sounds are set in AudioDirector, not here.
    /// </summary>
    public static class SoundSynth
    {
        public const int Rate = 22050;
        public const float Peak = 0.5f;

        /// <summary>Length of the first ambience loop (the low pad). Every partial and swell completes whole cycles in it.</summary>
        public const int AmbienceLowSeconds = 7;
        /// <summary>Length of the second ambience loop (the middle pad).</summary>
        public const int AmbienceMidSeconds = 11;
        /// <summary>Length of the third ambience loop (the high air). 7, 11 and 13 are co-prime: the layers line up every 1,001 s.</summary>
        public const int AmbienceHighSeconds = 13;

        /// <summary>
        /// The common level of the ambience layers. Each plays at a third of the old single loop's
        /// gain, so they are made louder than a one-shot's 0.5 peak (their peaks are 0.65 to 0.88):
        /// together they sit within 2 dB of the old loop's loudness.
        /// </summary>
        public const double AmbienceScale = 1.5;

        /// <summary>The length of ambience loop <paramref name="loop"/> (0 to 2) in seconds.</summary>
        public static int AmbienceLoopSeconds(int loop)
        {
            return loop <= 0 ? AmbienceLowSeconds : loop == 1 ? AmbienceMidSeconds : AmbienceHighSeconds;
        }

        private const double TwoPi = Math.PI * 2.0;

        public static float[] Make(Sfx sfx)
        {
            switch (sfx)
            {
                case Sfx.Tap: return Tap();
                case Sfx.Confirm: return Confirm();
                case Sfx.Deny: return Deny();
                case Sfx.Complete: return Complete();
                case Sfx.Reward: return Reward();
                case Sfx.Dock: return Dock(0);
                case Sfx.Reveal: return Reveal();
                case Sfx.Breakpoint: return Breakpoint();
                case Sfx.Transient: return Transient();
                case Sfx.Overdrive: return Overdrive();
                case Sfx.Golden: return Golden();
                case Sfx.Buy: return Buy();
                case Sfx.LevelDone: return LevelDone();
                case Sfx.Research: return Research();
                case Sfx.Jump: return Jump();
                case Sfx.TierUp: return TierUp();
                case Sfx.Ladder: return Ladder(0);
                case Sfx.Era: return Era();
                default: return Launch();
            }
        }

        // ------------------------------------------------------------------ sounds

        /// <summary>Soft click: a 60 ms sine that drops from 1.5 kHz to 900 Hz with a 12 ms decay.</summary>
        public static float[] Tap()
        {
            var buf = Buffer(0.06);
            double phase = 0;
            for (int i = 0; i < buf.Length; i++)
            {
                double t = (double)i / Rate;
                double f = 900.0 + 600.0 * Math.Exp(-t / 0.008);
                phase += TwoPi * f / Rate;
                buf[i] = (float)((Math.Sin(phase) + 0.12 * Math.Sin(2 * phase)) * Env(t, 0.0015, 0.012));
            }
            return Finish(buf);
        }

        /// <summary>Two-note rise, E5 then A5 85 ms later: soft sines with a little 2nd and 3rd harmonic.</summary>
        public static float[] Confirm()
        {
            var buf = Buffer(0.36);
            Note(buf, 0.000, 659.25, 0.75, 0.004, 0.070, 0.30, 0.08);
            Note(buf, 0.085, 880.00, 1.00, 0.004, 0.110, 0.30, 0.08);
            return Finish(buf);
        }

        /// <summary>Short low blip: a soft triangle gliding 233 to 175 Hz, low-passed at 900 Hz, 200 ms.</summary>
        public static float[] Deny()
        {
            var buf = Buffer(0.20);
            double phase = 0, lp = 0;
            double a = 1.0 - Math.Exp(-TwoPi * 900.0 / Rate);
            for (int i = 0; i < buf.Length; i++)
            {
                double t = (double)i / Rate;
                double f = 175.0 + 58.0 * Math.Exp(-t / 0.06);
                phase += f / Rate;
                double x = phase - Math.Floor(phase);
                double tri = 4.0 * Math.Abs(x - 0.5) - 1.0;
                lp += a * (tri - lp);
                buf[i] = (float)(lp * Env(t, 0.004, 0.065));
            }
            return Finish(buf);
        }

        /// <summary>Bright chime: a G5 grace note, then a C6 bell (inharmonic partials 1, 2.76, 5.4) ringing about 1 s.</summary>
        public static float[] Complete()
        {
            var buf = Buffer(1.0);
            Bell(buf, 0.000, 783.99, 0.45, 0.12);
            Bell(buf, 0.060, 1046.50, 1.00, 0.36);
            return Finish(buf);
        }

        /// <summary>Sparkly arpeggio C5 E5 G5 C6 E6, 65 ms apart, with two faint high twinkles; 1.2 s.</summary>
        public static float[] Reward()
        {
            var buf = Buffer(1.2);
            double[] notes = { 523.25, 659.25, 783.99, 1046.50, 1318.51 };
            for (int n = 0; n < notes.Length; n++)
            {
                bool last = n == notes.Length - 1;
                Note(buf, n * 0.065, notes[n], 0.55 + 0.1 * n, 0.003, last ? 0.42 : 0.22, 0.28, 0.05);
            }
            Note(buf, 0.33, 2637.02, 0.16, 0.002, 0.07, 0.0, 0.0);
            Note(buf, 0.41, 3135.96, 0.12, 0.002, 0.06, 0.0, 0.0);
            Note(buf, 0.50, 2637.02, 0.08, 0.002, 0.05, 0.0, 0.0);
            return Finish(buf);
        }

        /// <summary>
        /// Whoosh: white noise through a band-pass whose centre sweeps 220 Hz to 2.8 kHz, swelling over
        /// 0.45 s then fading, over a faint 62-to-45 Hz rumble; 1.1 s.
        /// </summary>
        public static float[] Launch()
        {
            const double length = 1.1, swell = 0.45;
            var buf = Buffer(length);
            uint seed = 0x9E3779B9u;
            double low = 0, band = 0, damping = 1.3, rumble = 0;
            for (int i = 0; i < buf.Length; i++)
            {
                double t = (double)i / Rate;
                double u = t / length;
                double fc = 220.0 * Math.Pow(2800.0 / 220.0, Math.Min(1.0, u * 1.15));
                double f = 2.0 * Math.Sin(Math.PI * fc / Rate);
                double noise = NextNoise(ref seed);
                double high = noise - low - damping * band;
                band += f * high;
                low += f * band;

                double rise = Math.Min(1.0, t / swell);
                double env = Math.Sin(rise * Math.PI * 0.5);
                env *= env;
                if (t > swell) { double k = 1.0 - (t - swell) / (length - swell); env *= k * k; }

                rumble += TwoPi * (45.0 + 17.0 * (1.0 - u)) / Rate;
                buf[i] = (float)((band * 0.9 + 0.22 * Math.Sin(rumble)) * env);
            }
            return Finish(buf);
        }

        /// <summary>Semitones above E5 of the docking ladder: the major pentatonic, E F# G# B C# E F#.</summary>
        private static readonly int[] DockLadder = { 0, 2, 4, 7, 9, 12, 14 };

        /// <summary>
        /// Docking chime (v0.28.0) at a step of its ladder: a soft glassy pluck (a sine with a faint
        /// octave and a bell partial) and a quieter fifth above it 40 ms later; 0.45 s. Short and
        /// light, since it plays on every docking.
        /// </summary>
        public static float[] Dock(int step)
        {
            int k = Math.Max(0, Math.Min(DockLadder.Length - 1, step));
            double f = 659.25 * Math.Pow(2.0, DockLadder[k] / 12.0);
            var buf = Buffer(0.45);
            Note(buf, 0.000, f, 1.00, 0.003, 0.090, 0.18, 0.0);
            Bell(buf, 0.000, f * 2.0, 0.22, 0.05);
            Note(buf, 0.040, f * 1.5, 0.35, 0.003, 0.070, 0.10, 0.0);
            return Finish(buf);
        }

        /// <summary>
        /// Survey reveal (v0.28.0): a soft airy swell (a low A3 and E4 pad rising over 0.35 s) under
        /// two bells, A5 then E6, that ring out; 1.6 s. Wonder, not alarm.
        /// </summary>
        public static float[] Reveal()
        {
            const double length = 1.6;
            var buf = Buffer(length);
            double pa = 0, pb = 0;
            for (int i = 0; i < buf.Length; i++)
            {
                double t = (double)i / Rate;
                double rise = Math.Min(1.0, t / 0.35);
                double env = Math.Sin(rise * Math.PI * 0.5);
                env *= env;
                if (t > 0.35) env *= Math.Exp(-(t - 0.35) / 0.45);
                pa += TwoPi * 220.0 / Rate;
                pb += TwoPi * 329.63 / Rate;
                buf[i] += (float)(0.28 * env * (Math.Sin(pa) + 0.6 * Math.Sin(pb)));
            }
            Bell(buf, 0.18, 880.00, 0.70, 0.40);
            Bell(buf, 0.36, 1318.51, 0.85, 0.55);
            return Finish(buf);
        }

        /// <summary>
        /// Breakpoint reached (v0.29.1): a fifth that lands, E5 then B5 120 ms later, each a sine
        /// with its octave (10 ms attack). E5 is 120 ms with a short tail; B5 is held 220 ms and
        /// rings out over a 250 ms tail, with a soft E6 lift 0.24 s in. Under the second note a
        /// thump of 150 ms whose pitch drops by a quarter: a faint 60 Hz sub and its 120 and 180 Hz
        /// partials, which a phone speaker (that plays little below 200-300 Hz) can carry, so the
        /// weight is heard there too. Normalised like every sound; about 0.95 s. Distinct from the
        /// Reward arpeggio (1.2 s): two notes and weight, a power-up rather than a prize, played at
        /// a higher gain (AudioDirector 0.95 against 0.7) so that through a phone speaker it carries
        /// at least the reward's energy and never reads as the lesser event.
        /// </summary>
        public static float[] Breakpoint()
        {
            const double attack = 0.010, second = 0.12, thumpSeconds = 0.15;
            var buf = Buffer(0.95);
            BreakpointNote(buf, 0.0, 659.26, 0.5, 0.12, 0.06, attack);
            BreakpointNote(buf, second, 987.77, 0.5, 0.22, 0.25, attack);
            BreakpointNote(buf, 0.24, 1318.51, 0.15, 0.15, 0.12, attack);
            // The thump under the second note: 60, 120 and 180 Hz falling by a quarter, a quick attack and a smooth fall.
            int from = (int)(second * Rate), length = (int)(thumpSeconds * Rate);
            double phase = 0;
            for (int i = 0; i < length && from + i < buf.Length; i++)
            {
                double t = (double)i / Rate, u = t / thumpSeconds;
                phase += TwoPi * (60.0 - 15.0 * u) / Rate;
                double env = t < 0.006 ? Math.Sin(t / 0.006 * Math.PI * 0.5) : Math.Cos(u * Math.PI * 0.5);
                env *= env;
                buf[from + i] += (float)(env * (0.20 * Math.Sin(phase) + 0.25 * Math.Sin(2 * phase) + 0.25 * Math.Sin(3 * phase)));
            }
            return Finish(buf);
        }

        /// <summary>
        /// One breakpoint note: a sine and its octave at half strength, at <paramref name="amp"/>, a
        /// sine-squared attack, held for <paramref name="seconds"/> (easing to three quarters) and
        /// then an exponential tail of time constant <paramref name="tail"/>, so it never clicks.
        /// </summary>
        private static void BreakpointNote(float[] buf, double start, double freq, double amp, double seconds, double tail, double attack)
        {
            int from = (int)(start * Rate);
            for (int i = from; i < buf.Length; i++)
            {
                double t = (double)(i - from) / Rate;
                double env;
                if (t < attack) { double s = Math.Sin(t / attack * Math.PI * 0.5); env = s * s; }
                else if (t < seconds) env = 1.0 - 0.25 * (t - attack) / (seconds - attack);
                else env = 0.75 * Math.Exp(-(t - seconds) / tail);
                if (env < 1e-4 && t > seconds) break;
                double ph = TwoPi * freq * t;
                buf[i] += (float)(amp * env * (Math.Sin(ph) + 0.5 * Math.Sin(2 * ph)));
            }
        }

        // ------------------------------------------------------------------ v0.30.0 sounds

        /// <summary>
        /// A Transient appears (v0.30.0): two soft sine bells, E6 then A6 110 ms later, with a faint
        /// glassy partial; 0.5 s. Something passing, worth a look, never an alarm.
        /// </summary>
        public static float[] Transient()
        {
            var buf = Buffer(0.5);
            Note(buf, 0.000, 1318.51, 0.80, 0.004, 0.100, 0.10, 0.0);
            Note(buf, 0.000, 1318.51 * 2.76, 0.08, 0.002, 0.030, 0.0, 0.0);
            Note(buf, 0.110, 1760.00, 1.00, 0.004, 0.130, 0.10, 0.0);
            Note(buf, 0.110, 1760.00 * 2.76, 0.10, 0.002, 0.035, 0.0, 0.0);
            return Finish(buf);
        }

        /// <summary>
        /// Overdrive fires (v0.30.0): a low thump (a sine falling 85 to 38 Hz over 0.15 s), then a
        /// 1.1 s rising sweep from 110 to 440 Hz, a soft sawtooth-like tone (four harmonics) with a
        /// fifth above it, swelling over 0.7 s and easing out.
        /// </summary>
        public static float[] Overdrive()
        {
            const double length = 1.1;
            var buf = Buffer(length);
            double ph = 0, ph5 = 0;
            for (int i = 0; i < buf.Length; i++)
            {
                double t = (double)i / Rate;
                double u = t / length;
                double f = 110.0 * Math.Pow(4.0, u);   // 110 to 440 Hz, an even rise in pitch
                ph += TwoPi * f / Rate;
                ph5 += TwoPi * f * 1.5 / Rate;
                double tone = Math.Sin(ph) + 0.5 * Math.Sin(2 * ph) + 0.30 * Math.Sin(3 * ph) + 0.18 * Math.Sin(4 * ph)
                            + 0.35 * Math.Sin(ph5);
                double rise = Math.Min(1.0, t / 0.7);
                double env = Math.Sin(rise * Math.PI * 0.5);
                env *= env;
                if (t > 0.8) { double k = 1.0 - (t - 0.8) / (length - 0.8); env *= k * k; }
                env *= Math.Min(1.0, t / 0.01);

                // The thump: an analytic falling sine (no accumulated phase), gone by 0.3 s.
                double thump = 0;
                if (t < 0.3)
                {
                    double phase = TwoPi * (38.0 * t + 47.0 * 0.05 * (1.0 - Math.Exp(-t / 0.05)));
                    thump = Math.Sin(phase) * Env(t, 0.002, 0.07);
                }
                buf[i] = (float)(0.32 * tone * env + 1.1 * thump);
            }
            return Finish(buf);
        }

        /// <summary>
        /// A Golden Derelict is caught (v0.30.0): an A-major pentatonic arpeggio climbing A5 B5 C#6
        /// E6 F#6 A6, 80 ms apart, over a warm A4 and E5 swell, the top note ringing as a bell with
        /// high twinkles; 1.4 s. Bigger and warmer than Reward.
        /// </summary>
        public static float[] Golden()
        {
            const double length = 1.4;
            var buf = Buffer(length);
            double[] notes = { 880.00, 987.77, 1108.73, 1318.51, 1479.98, 1760.00 };
            double pa = 0, pe = 0;
            for (int i = 0; i < buf.Length; i++)
            {
                double t = (double)i / Rate;
                double rise = Math.Min(1.0, t / 0.25);
                double env = Math.Sin(rise * Math.PI * 0.5);
                env *= env;
                if (t > 0.25) env *= Math.Exp(-(t - 0.25) / 0.5);
                pa += TwoPi * 440.0 / Rate;
                pe += TwoPi * 659.25 / Rate;
                double v = 0.22 * env * (Math.Sin(pa) + 0.55 * Math.Sin(pe));
                // The run-up: each note a sine with a soft 2nd and 3rd harmonic, 80 ms apart.
                for (int n = 0; n < notes.Length - 1; n++)
                {
                    double tn = t - n * 0.08;
                    if (tn < 0) break;
                    double ph = TwoPi * notes[n] * tn;
                    v += (0.50 + 0.08 * n) * Env(tn, 0.003, 0.20) * (Math.Sin(ph) + 0.25 * Math.Sin(2 * ph) + 0.06 * Math.Sin(3 * ph));
                }
                buf[i] = (float)v;
            }
            Bell(buf, 0.40, notes[notes.Length - 1], 1.00, 0.45);
            Note(buf, 0.55, 3520.00, 0.12, 0.002, 0.07, 0.0, 0.0);
            Note(buf, 0.66, 2959.96, 0.10, 0.002, 0.06, 0.0, 0.0);
            Note(buf, 0.78, 3520.00, 0.07, 0.002, 0.05, 0.0, 0.0);
            return Finish(buf);
        }

        /// <summary>
        /// A purchase (v0.30.0): a coin click, a 2 kHz sine with a 3 kHz partial and a 2 ms burst of
        /// noise on the attack; 60 ms.
        /// </summary>
        public static float[] Buy()
        {
            var buf = Buffer(0.06);
            uint seed = 0x2545F491u;
            for (int i = 0; i < buf.Length; i++)
            {
                double t = (double)i / Rate;
                double ph = TwoPi * 2000.0 * t;
                double tone = Math.Sin(ph) * Env(t, 0.001, 0.014) + 0.6 * Math.Sin(TwoPi * 3000.0 * t) * Env(t, 0.001, 0.009);
                double click = t < 0.002 ? NextNoise(ref seed) * (1.0 - t / 0.002) * 0.5 : 0.0;
                buf[i] = (float)(tone + click);
            }
            return Finish(buf);
        }

        /// <summary>A facility or hauler level is done (v0.30.0): a soft fifth, C5 then G5 90 ms later; 0.5 s.</summary>
        public static float[] LevelDone()
        {
            var buf = Buffer(0.5);
            Note(buf, 0.000, 523.25, 0.80, 0.005, 0.110, 0.20, 0.04);
            Note(buf, 0.090, 783.99, 1.00, 0.005, 0.140, 0.20, 0.04);
            return Finish(buf);
        }

        /// <summary>
        /// A research finishes (v0.30.0): a bell triad, E5 G#5 B5 struck 45 ms apart and ringing
        /// together; 0.5 s.
        /// </summary>
        public static float[] Research()
        {
            var buf = Buffer(0.5);
            Bell(buf, 0.000, 659.25, 0.80, 0.16);
            Bell(buf, 0.045, 830.61, 0.75, 0.15);
            Bell(buf, 0.090, 987.77, 0.85, 0.15);
            return Finish(buf);
        }

        /// <summary>
        /// A jump to a new system (v0.30.0): white noise through a band-pass whose centre sweeps up
        /// from 300 Hz to 5 kHz, swelling over 0.35 s and cut short; 0.5 s. Shorter and brighter
        /// than the Launch whoosh, with no rumble.
        /// </summary>
        public static float[] Jump()
        {
            const double length = 0.5, swell = 0.35;
            var buf = Buffer(length);
            uint seed = 0x6C8E9CF5u;
            double low = 0, band = 0, damping = 0.9;
            for (int i = 0; i < buf.Length; i++)
            {
                double t = (double)i / Rate;
                double u = t / length;
                double fc = 300.0 * Math.Pow(5000.0 / 300.0, u);
                double f = 2.0 * Math.Sin(Math.PI * Math.Min(fc, Rate * 0.25) / Rate);
                double high = NextNoise(ref seed) - low - damping * band;
                band += f * high;
                low += f * band;
                double rise = Math.Min(1.0, t / swell);
                double env = rise * rise;
                if (t > swell) { double k = 1.0 - (t - swell) / (length - swell); env *= k; }
                buf[i] = (float)(band * env);
            }
            return Finish(buf);
        }

        /// <summary>
        /// A station or tier steps up (v0.30.0): a three-note rise G5 C6 E6, 80 ms apart, with a
        /// brighter, reedier tone (strong 2nd and 3rd harmonics) and the top note held; 0.45 s.
        /// </summary>
        public static float[] TierUp()
        {
            var buf = Buffer(0.45);
            Note(buf, 0.000, 783.99, 0.70, 0.003, 0.060, 0.40, 0.20);
            Note(buf, 0.080, 1046.50, 0.80, 0.003, 0.060, 0.40, 0.20);
            Note(buf, 0.160, 1318.51, 1.00, 0.003, 0.120, 0.40, 0.20);
            return Finish(buf);
        }

        // ------------------------------------------------------------------ v0.31.0 sounds

        /// <summary>Semitones above E5 of the ladder bells: the docking chime's major pentatonic carried three steps further.</summary>
        private static readonly int[] BellLadder = { 0, 2, 4, 7, 9, 12, 14, 16, 19, 21 };

        /// <summary>
        /// A ladder breakpoint (v0.31.0: Lv 15, 20 or 25, or a hauler's Lv 12): two sine bells, one
        /// and three steps of the docking chime's pentatonic above <paramref name="dockStep"/> (the
        /// step the last docking rang), 90 ms apart, the second ringing out; 0.35 s. It answers the
        /// docking music from where it stands, a step up, so it reads as part of the same climb.
        /// </summary>
        public static float[] Ladder(int dockStep)
        {
            int k = Math.Max(0, Math.Min(SoundBank.DockSteps - 1, dockStep));
            double low = 659.25 * Math.Pow(2.0, BellLadder[k + 1] / 12.0);
            double high = 659.25 * Math.Pow(2.0, BellLadder[k + 3] / 12.0);
            var buf = Buffer(0.35);
            Note(buf, 0.000, low, 0.80, 0.003, 0.070, 0.15, 0.0);
            Bell(buf, 0.000, low, 0.30, 0.08);
            Note(buf, 0.090, high, 1.00, 0.003, 0.090, 0.15, 0.0);
            Bell(buf, 0.090, high, 0.35, 0.10);
            return Finish(buf);
        }

        /// <summary>Root and fifth of the era swell and pad: A3 and E4.</summary>
        private const double EraRoot = 220.0, EraFifth = 330.0;

        /// <summary>
        /// The era swell (v0.31.0), under the pull-back: A3 and E4 (root and fifth), each a band-limited
        /// saw with a sine under it, through a low-pass that opens from 350 Hz to 3.2 kHz as the swell
        /// rises over 1.6 s, then eases out by 2.4 s. Warm and wide, never a stinger.
        /// </summary>
        public static float[] Era()
        {
            const double length = 2.4, rise = 1.6;
            var buf = Buffer(length);
            double pr = 0, pf = 0, low1 = 0, low2 = 0;
            for (int i = 0; i < buf.Length; i++)
            {
                double t = (double)i / Rate;
                pr += EraRoot / Rate; pr -= Math.Floor(pr);
                pf += EraFifth / Rate; pf -= Math.Floor(pf);
                double saw = BlepSaw(pr, EraRoot / Rate) + 0.8 * BlepSaw(pf, EraFifth / Rate);
                double sine = Math.Sin(TwoPi * pr) + 0.7 * Math.Sin(TwoPi * pf);
                double u = Math.Min(1.0, t / rise);
                double cutoff = 350.0 * Math.Pow(3200.0 / 350.0, u * u * (3.0 - 2.0 * u));
                double a = 1.0 - Math.Exp(-TwoPi * cutoff / Rate);
                low1 += a * (0.6 * saw - low1);   // two poles: a gentle 12 dB slope
                low2 += a * (low1 - low2);
                double env;
                if (t < rise) { double s = Math.Sin(t / rise * Math.PI * 0.5); env = s * s; }
                else { double k = (length - t) / (length - rise); env = k * k; }
                buf[i] = (float)((low2 + 0.45 * sine) * env);
            }
            return Finish(buf);
        }

        /// <summary>Length of the era pad loop.</summary>
        public const int EraPadSeconds = 24;

        /// <summary>
        /// Sample rate of the era pad: half the one-shots' rate. It holds nothing above 2 kHz, so this
        /// halves its memory and its synthesis time and loses nothing.
        /// </summary>
        public const int EraPadRate = Rate / 2;

        /// <summary>
        /// The era pad loop (v0.31.0), seamless over <see cref="EraPadSeconds"/>: two saws on A3 and E4
        /// (each two voices a quarter of a hertz apart, a slow beat), through a low-pass swept from
        /// 600 to 1,400 Hz and back twice a loop (about 0.083 Hz: 0.07 Hz is 1.68 sweeps in 24 s,
        /// which would click at the seam, so the nearest whole number is kept). Every partial and the
        /// sweep complete whole cycles in the loop, the saws are summed from their harmonics (none
        /// above 2 kHz, so nothing aliases), and the low-pass is the sweep's gain on each harmonic (a
        /// two-pole magnitude, evaluated every 256 samples and blended between, with no running
        /// filter state), so the last sample flows into the first. At <see cref="EraPadRate"/>,
        /// normalised like the one-shots; the director sets its level.
        /// </summary>
        public static float[] EraPad()
        {
            const int rate = EraPadRate, block = 256, sweeps = 2;
            const double maxPartial = 2000.0;
            int n = EraPadSeconds * rate;
            var buf = new float[n];
            var sine = new float[n];
            for (int i = 0; i < n; i++) sine[i] = (float)Math.Sin(TwoPi * i / n);
            // Cycles per loop of each voice: 220 and 330 Hz, each with a twin 0.25 Hz higher (6 cycles more).
            int[] voices = { (int)(EraRoot * EraPadSeconds), (int)(EraRoot * EraPadSeconds) + 6, (int)(EraFifth * EraPadSeconds), (int)(EraFifth * EraPadSeconds) + 6 };
            double[] level = { 0.5, 0.5, 0.38, 0.38 };
            int blocks = (n + block - 1) / block;
            var gains = new float[blocks + 1];
            for (int v = 0; v < voices.Length; v++)
            {
                double f0 = voices[v] / (double)EraPadSeconds;
                for (int h = 1; f0 * h <= maxPartial; h++)
                {
                    double fh = f0 * h;
                    // The sweep's gain on this harmonic at each block edge (block count wraps to 0).
                    for (int b = 0; b <= blocks; b++)
                    {
                        double at = (double)(b * block % n) / n;
                        double cutoff = 1000.0 + 400.0 * Math.Sin(TwoPi * sweeps * at);
                        double x = fh / cutoff;
                        gains[b] = (float)(level[v] / h / (1.0 + x * x * x * x));
                    }
                    long step = (long)voices[v] * h % n;
                    long ph = (v * 7919L * h) % n;   // a fixed phase per voice and harmonic, so the voices never start together
                    for (int b = 0; b < blocks; b++)
                    {
                        int from = b * block, to = Math.Min(n, from + block);
                        float g = gains[b], dg = (gains[b + 1] - g) / block;
                        for (int i = from; i < to; i++)
                        {
                            buf[i] += g * sine[ph];
                            g += dg;
                            ph += step; if (ph >= n) ph -= n;
                        }
                    }
                }
            }
            Normalise(buf);
            return buf;
        }

        /// <summary>A band-limited sawtooth (-1..1) at phase <paramref name="p"/> (0..1) with phase step <paramref name="dt"/> (polyBLEP).</summary>
        private static double BlepSaw(double p, double dt)
        {
            double v = 2.0 * p - 1.0;
            if (p < dt) { double x = p / dt; v -= x + x - x * x - 1.0; }
            else if (p > 1.0 - dt) { double x = (p - 1.0) / dt; v -= x * x + x + x + 1.0; }
            return v;
        }

        // ------------------------------------------------------------------ ambience

        /// <summary>
        /// Ambience loop <paramref name="loop"/> (v0.30.0), seamless: detuned sines, each with its
        /// own slow swell. The three loops are 7, 11 and 13 s and play together, so the whole bed
        /// only repeats after 1,001 s. Loop 0 is the low pad (A1, A2 twice, E3), loop 1 the middle
        /// (A3 twice, E4), loop 2 the high air (B4, E5, A5, quieter). Every partial and swell
        /// completes whole cycles in its loop, so the last sample flows into the first. No fade or
        /// normalising is applied: every loop is scaled by the same <see cref="AmbienceScale"/>, which
        /// keeps the three layers in balance.
        /// </summary>
        public static float[] AmbienceLoop(int loop)
        {
            int seconds = AmbienceLoopSeconds(loop);
            // frequency in Hz (rounded to whole cycles per loop below), amplitude, swell cycles per loop, swell phase (0..1)
            double[] freqs, amps, swellPhase;
            int[] swells;
            if (loop <= 0)
            {
                freqs = new[] { 55.0, 110.0, 110.15, 164.81 };
                amps = new[] { 0.30, 0.28, 0.22, 0.16 };
                swells = new[] { 1, 2, 1, 1 };
                swellPhase = new[] { 0.00, 0.25, 0.60, 0.33 };
            }
            else if (loop == 1)
            {
                freqs = new[] { 220.0, 220.12, 329.63 };
                amps = new[] { 0.34, 0.26, 0.24 };
                swells = new[] { 1, 2, 3 };
                swellPhase = new[] { 0.80, 0.50, 0.15 };
            }
            else
            {
                freqs = new[] { 493.88, 659.25, 880.0 };
                amps = new[] { 0.22, 0.16, 0.08 };
                swells = new[] { 2, 1, 3 };
                swellPhase = new[] { 0.70, 0.10, 0.40 };
            }
            int n = seconds * Rate;
            var buf = new float[n];
            // One sine period over the whole loop. Stepping through it by a whole number of entries
            // per sample is exact integer phase, so every partial is periodic in the loop length,
            // and costs one table read instead of a Math.Sin.
            var sine = new float[n];
            for (int i = 0; i < n; i++) sine[i] = (float)Math.Sin(TwoPi * i / n);
            for (int p = 0; p < freqs.Length; p++)
            {
                int c = (int)Math.Round(freqs[p] * seconds), s = swells[p];
                float amp = (float)(amps[p] * AmbienceScale);
                int ph = 0, sw = (int)(swellPhase[p] * n) % n;
                for (int i = 0; i < n; i++)
                {
                    buf[i] += amp * (0.55f + 0.45f * sine[sw]) * sine[ph];
                    ph += c; if (ph >= n) ph -= n;
                    sw += s; if (sw >= n) sw -= n;
                }
            }
            return buf;
        }

        // ------------------------------------------------------------------ music (v0.30.0)

        /// <summary>Tempo of the Overdrive phrase.</summary>
        public const int MusicBpm = 96;
        /// <summary>Bars in the Overdrive phrase (4 beats each): 12 bars of 2.5 s, 48 beats, 30 s.</summary>
        public const int MusicBars = 12;
        /// <summary>Seed of the phrase's per-bar pattern choice (a fixed phrase, the same on every device).</summary>
        public const ulong MusicSeed = 0x4F44;
        /// <summary>The fade at the end of the phrase, after it resolves to A, so the loop restarts from silence.</summary>
        public const double MusicTailSeconds = 1.5;

        /// <summary>Pad notes in the generative bed.</summary>
        public const int BedNotes = 10;
        /// <summary>Length of each bed note.</summary>
        public const double BedNoteSeconds = 2.5;

        /// <summary>A minor pentatonic from A3: the phrase's note set (A3 C4 D4 E4 G4 A4, then the octave above).</summary>
        private static readonly double[] Pentatonic = { 220.00, 261.63, 293.66, 329.63, 392.00, 440.00, 523.25, 587.33, 659.25, 783.99, 880.00 };

        /// <summary>The chord roots, as indices into <see cref="Pentatonic"/>, for each group of 3 bars: A, C, D, E.</summary>
        private static readonly int[] ChordRoots = { 0, 1, 2, 3 };

        /// <summary>
        /// The 30 s Overdrive phrase in one go (v0.30.0). <see cref="SoundBank.BuildMusic"/> renders
        /// the same <see cref="BurnPhrase"/> a second at a time and then calls <see cref="FinishMusic"/>,
        /// so the two give identical samples.
        /// </summary>
        public static float[] MusicBurn()
        {
            var phrase = BurnPhrase();
            var buf = new float[phrase.Length];
            phrase.Render(buf, 0, buf.Length);
            FinishMusic(buf);
            return buf;
        }

        /// <summary>
        /// The Overdrive phrase as a list of events (v0.30.0): 30 s at 96 BPM (12 bars of 4 beats),
        /// A minor pentatonic, chords A, C, D, E for 3 bars each. Each bar plays one of three
        /// sixteenth-note arpeggio patterns (root-fifth-octave-fifth, rising, call-and-answer)
        /// chosen by <c>new Rng(0x4F44)</c> (<see cref="BurnPatterns"/>), so the phrase does not
        /// repeat inside a burn; plucks with
        /// two harmonics and a 0.25 s decay, a soft bass note on each bar, a soft kick on every beat
        /// (a sine falling 90 to 50 Hz over 0.12 s) and an off-beat hat (30 ms of noise). The last
        /// bar resolves to an A chord that rings into a 1.5 s fade.
        /// </summary>
        public static Phrase BurnPhrase()
        {
            double beat = 60.0 / MusicBpm;
            double bar = beat * 4, sixteenth = beat / 4;
            var phrase = new Phrase((int)Math.Round(MusicBars * bar * Rate));
            int[] patterns = BurnPatterns();
            for (int b = 0; b < MusicBars; b++)
            {
                double t0 = b * bar;
                bool last = b == MusicBars - 1;
                if (last)
                {
                    // Resolution: an A minor chord struck on the downbeat, ringing into the tail.
                    phrase.Add(Phrase.Pluck, t0, 110.00, 0.55, 0.60, 2.5);
                    phrase.Add(Phrase.Pluck, t0, 220.00, 0.50, 0.70, 2.5);
                    phrase.Add(Phrase.Pluck, t0 + 0.02, 261.63, 0.40, 0.65, 2.5);
                    phrase.Add(Phrase.Pluck, t0 + 0.04, 329.63, 0.40, 0.65, 2.5);
                    phrase.Add(Phrase.Pluck, t0 + 0.06, 440.00, 0.35, 0.70, 2.5);
                    phrase.Add(Phrase.Kick, t0, 0, 1.0, 0, 0.12);
                    continue;
                }
                int root = ChordRoots[b / 3];
                double rootHz = Pentatonic[root];
                int pattern = patterns[b];
                // A soft bass on the bar's root, an octave down, and again on beat 3.
                phrase.Add(Phrase.Pluck, t0, rootHz * 0.5, 0.45, 0.30, 1.0);
                phrase.Add(Phrase.Pluck, t0 + 2 * beat, rootHz * 0.5, 0.35, 0.30, 1.0);
                for (int beatIndex = 0; beatIndex < 4; beatIndex++)
                {
                    double tb = t0 + beatIndex * beat;
                    phrase.Add(Phrase.Kick, tb, 0, beatIndex == 0 ? 1.0 : 0.8, 0, 0.12);
                    phrase.Add(Phrase.Hat, tb + beat * 0.5, 0, beatIndex % 2 == 0 ? 0.30 : 0.24, 0, 0.03);
                }
                for (int k = 0; k < 16; k++)
                {
                    double hz = PatternNote(pattern, root, k);
                    if (hz <= 0) continue;
                    double accent = k == 0 ? 0.62 : k % 4 == 0 ? 0.52 : k % 2 == 0 ? 0.42 : 0.34;
                    phrase.Add(Phrase.Pluck, t0 + k * sixteenth, hz, accent, 0.072, 0.25);
                }
            }
            return phrase;
        }

        /// <summary>
        /// The arpeggio pattern (0 to 2) of each bar of the phrase but the last, drawn from
        /// <c>new Rng(0x4F44)</c>: the first bar picks any of the three, every later bar one of the
        /// two that differ from the bar before, so no two bars in a row sound the same.
        /// </summary>
        public static int[] BurnPatterns()
        {
            var rng = new Rng(MusicSeed);
            var patterns = new int[MusicBars - 1];
            for (int b = 0; b < patterns.Length; b++)
                patterns[b] = b == 0 ? rng.Range(0, 3) : (patterns[b - 1] + 1 + rng.Range(0, 2)) % 3;
            return patterns;
        }

        /// <summary>
        /// The note of sixteenth <paramref name="k"/> (0 to 15) of a bar, in Hz, or 0 for a rest.
        /// Pattern 0: root, fifth, octave, fifth on every beat. Pattern 1: rising up the pentatonic
        /// from the root, twice per bar. Pattern 2: call and answer, a falling figure from the octave
        /// on beats 1 and 2 answered by a rising one from the root on beats 3 and 4, with rests.
        /// </summary>
        private static double PatternNote(int pattern, int root, int k)
        {
            double rootHz = Pentatonic[root];
            switch (pattern)
            {
                case 0:
                {
                    int step = k % 4;
                    return step == 0 ? rootHz : step == 2 ? rootHz * 2.0 : rootHz * 1.5;
                }
                case 1:
                    return Pentatonic[Math.Min(Pentatonic.Length - 1, root + k % 8)];
                default:
                {
                    int[] call = { 5, 4, 3, -1, 4, -1, 5, -1 };
                    int[] answer = { 0, 1, 2, -1, 1, -1, 0, -1 };
                    int step = k < 8 ? call[k] : answer[k - 8];
                    return step < 0 ? 0.0 : Pentatonic[Math.Min(Pentatonic.Length - 1, root + step)];
                }
            }
        }

        /// <summary>Fades the phrase's last <see cref="MusicTailSeconds"/> to silence (so a loop restarts cleanly), then normalises.</summary>
        public static void FinishMusic(float[] buf)
        {
            int tail = Math.Min(buf.Length, (int)(MusicTailSeconds * Rate));
            for (int i = 0; i < tail; i++)
            {
                double k = (double)i / tail;
                buf[buf.Length - 1 - i] *= (float)(k * k);
            }
            Normalise(buf);
        }

        /// <summary>
        /// Bed note <paramref name="index"/> (v0.30.0): a 2.5 s pad, a slow 0.9 s attack and a 1.2 s
        /// release around a short hold, made of two sines 0.7 Hz apart (a gentle beating) with a soft
        /// octave. Notes 0 to 8 are the A minor pentatonic from A3 (220 Hz) to E5 (659 Hz); note 9
        /// is an open fifth on A3 (A3 with E4), so the bed can rest on the tonic.
        /// </summary>
        public static float[] BedNote(int index)
        {
            int i0 = Math.Max(0, Math.Min(BedNotes - 1, index));
            var buf = Buffer(BedNoteSeconds);
            double f = i0 < 9 ? Pentatonic[i0] : 220.0;
            double fifth = i0 == 9 ? 329.63 : 0.0;
            for (int i = 0; i < buf.Length; i++)
            {
                double t = (double)i / Rate;
                double env;
                if (t < 0.9) { double s = Math.Sin(t / 0.9 * Math.PI * 0.5); env = s * s; }
                else if (t > BedNoteSeconds - 1.2) { double s = Math.Sin((BedNoteSeconds - t) / 1.2 * Math.PI * 0.5); env = s * s; }
                else env = 1.0;
                double v = Math.Sin(TwoPi * f * t) + 0.8 * Math.Sin(TwoPi * (f + 0.7) * t) + 0.18 * Math.Sin(TwoPi * 2 * f * t);
                if (fifth > 0) v += 0.7 * Math.Sin(TwoPi * fifth * t) + 0.5 * Math.Sin(TwoPi * (fifth + 0.5) * t);
                buf[i] = (float)(v * env);
            }
            Normalise(buf);
            return buf;
        }

        /// <summary>
        /// A piece of music as timed events (plucks, kicks, hats) that can be rendered any range of
        /// samples at a time: each sample depends only on its index, never on a running state, so
        /// rendering in slices gives exactly what one pass gives.
        /// </summary>
        public sealed class Phrase
        {
            public const int Pluck = 0, Kick = 1, Hat = 2;

            private struct Event
            {
                public int Kind, Start, Length;
                public double Freq, Amp, Tau;
            }

            private readonly List<Event> _events = new List<Event>();

            public Phrase(int length) { Length = length; }

            /// <summary>Length of the phrase in samples.</summary>
            public int Length { get; }

            /// <summary>How many events the phrase holds.</summary>
            public int Count { get { return _events.Count; } }

            /// <summary>Adds an event at <paramref name="start"/> seconds lasting at most <paramref name="seconds"/> (cut off at the end of the phrase).</summary>
            public void Add(int kind, double start, double freq, double amp, double tau, double seconds)
            {
                int from = (int)Math.Round(start * Rate);
                if (from >= Length) return;
                int len = Math.Min((int)(seconds * Rate), Length - from);
                _events.Add(new Event { Kind = kind, Start = from, Length = len, Freq = freq, Amp = amp, Tau = tau });
            }

            /// <summary>Adds every event's samples in [<paramref name="from"/>, <paramref name="to"/>) into <paramref name="buf"/>.</summary>
            public void Render(float[] buf, int from, int to)
            {
                for (int e = 0; e < _events.Count; e++)
                {
                    var ev = _events[e];
                    int a = Math.Max(from, ev.Start), b = Math.Min(to, ev.Start + ev.Length);
                    if (a >= b) continue;
                    int fade = Math.Min(ev.Length, (int)(0.010 * Rate));
                    for (int i = a; i < b; i++)
                    {
                        int j = i - ev.Start;
                        double t = (double)j / Rate;
                        double v;
                        if (ev.Kind == Kick)
                        {
                            // A sine falling from 90 to 50 Hz, with its phase in closed form.
                            double phase = TwoPi * (50.0 * t + 40.0 * 0.04 * (1.0 - Math.Exp(-t / 0.04)));
                            v = Math.Sin(phase) * Env(t, 0.002, 0.045) * 0.9;
                        }
                        else if (ev.Kind == Hat)
                        {
                            // High-passed noise: the difference of two hashed samples.
                            double n0 = Hash(e, j), n1 = Hash(e, j - 1);
                            v = (n0 - n1) * 0.5 * Env(t, 0.001, 0.008);
                        }
                        else
                        {
                            double ph = TwoPi * ev.Freq * t;
                            v = (Math.Sin(ph) + 0.35 * Math.Sin(2 * ph) + 0.12 * Math.Sin(3 * ph)) * Env(t, 0.003, ev.Tau);
                        }
                        // The last 10 ms of every event fade out, so a cut never clicks.
                        int left = ev.Length - j;
                        if (left < fade) v *= (double)left / fade;
                        buf[i] += (float)(ev.Amp * v);
                    }
                }
            }

            /// <summary>Noise in -1..1 for sample <paramref name="j"/> of event <paramref name="e"/>, from an integer hash (no running state).</summary>
            private static double Hash(int e, int j)
            {
                unchecked
                {
                    uint h = (uint)(e * 0x27D4EB2D) ^ (uint)(j * (int)0x9E3779B1);
                    h ^= h >> 16; h *= 0x7FEB352Du;
                    h ^= h >> 15; h *= 0x846CA68Bu;
                    h ^= h >> 16;
                    return h / 2147483648.0 - 1.0;
                }
            }
        }

        // ------------------------------------------------------------------ building blocks

        private static float[] Buffer(double seconds) { return new float[(int)(seconds * Rate)]; }

        /// <summary>Smooth attack (sine squared), then exponential decay with time constant tau.</summary>
        private static double Env(double t, double attack, double tau)
        {
            if (t < attack) { double s = Math.Sin(t / attack * Math.PI * 0.5); return s * s; }
            return Math.Exp(-(t - attack) / tau);
        }

        /// <summary>Adds a sine note with optional 2nd and 3rd harmonics, starting at start seconds.</summary>
        private static void Note(float[] buf, double start, double freq, double amp, double attack, double tau, double h2, double h3)
        {
            int from = (int)(start * Rate);
            for (int i = from; i < buf.Length; i++)
            {
                double t = (double)(i - from) / Rate;
                double env = Env(t, attack, tau);
                if (env < 1e-4 && t > attack) break;
                double ph = TwoPi * freq * t;
                buf[i] += (float)(amp * env * (Math.Sin(ph) + h2 * Math.Sin(2 * ph) + h3 * Math.Sin(3 * ph)));
            }
        }

        /// <summary>Adds a bell: partials 1, 2.76 and 5.4 times the pitch, the higher ones dying faster.</summary>
        private static void Bell(float[] buf, double start, double freq, double amp, double tau)
        {
            int from = (int)(start * Rate);
            for (int i = from; i < buf.Length; i++)
            {
                double t = (double)(i - from) / Rate;
                double ph = TwoPi * freq * t;
                double v = Env(t, 0.002, tau) * Math.Sin(ph)
                         + 0.35 * Env(t, 0.002, tau * 0.45) * Math.Sin(ph * 2.76)
                         + 0.12 * Env(t, 0.002, tau * 0.22) * Math.Sin(ph * 5.40);
                buf[i] += (float)(amp * v);
            }
        }

        /// <summary>White noise in -1..1 from a xorshift generator (no global random state).</summary>
        private static double NextNoise(ref uint s)
        {
            s ^= s << 13; s ^= s >> 17; s ^= s << 5;
            return s / 2147483648.0 - 1.0;
        }

        /// <summary>Fades the last 8 ms to silence, then normalises.</summary>
        private static float[] Finish(float[] buf)
        {
            int fade = Math.Min(buf.Length, (int)(0.008 * Rate));
            for (int i = 0; i < fade; i++) buf[buf.Length - 1 - i] *= (float)i / fade;
            Normalise(buf);
            return buf;
        }

        private static void Normalise(float[] buf)
        {
            float peak = 0f;
            for (int i = 0; i < buf.Length; i++) { float a = Math.Abs(buf[i]); if (a > peak) peak = a; }
            if (peak <= 0f) return;
            float k = Peak / peak;
            for (int i = 0; i < buf.Length; i++) buf[i] *= k;
        }
    }
}
