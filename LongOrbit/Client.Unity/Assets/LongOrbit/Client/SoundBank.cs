using System;
using System.Collections;
using UnityEngine;

namespace LongOrbit.Client
{
    /// <summary>
    /// The short game sounds. Ambience is a separate loop, see <see cref="SoundBank.Ambience"/>.
    /// The order is part of the contract: new sounds are only appended (Dock and Reveal, v0.28.0;
    /// Breakpoint, v0.29.1; Transient to TierUp, v0.30.0).
    /// </summary>
    public enum Sfx { Tap, Confirm, Deny, Complete, Reward, Launch, Dock, Reveal, Breakpoint, Transient, Overdrive, Golden, Buy, LevelDone, Research, Jump, TierUp }

    /// <summary>
    /// Every sound in the game, synthesised once at startup into mono AudioClips. The project ships
    /// no audio files: the samples come from <see cref="SoundSynth"/>.
    /// </summary>
    public static class SoundBank
    {
        public const int SfxCount = (int)Sfx.TierUp + 1;

        /// <summary>
        /// Steps of the docking chime's ladder (v0.28.0): the major pentatonic from E5 up, one clip
        /// per step, made with the Dock sound. Step 0 is the Dock clip itself.
        /// </summary>
        public const int DockSteps = 7;

        private static AudioClip[] _clips;
        private static AudioClip[] _dockLadder;

        /// <summary>The seamless space-pad loop (the first of <see cref="AmbienceLoops"/>).</summary>
        public static AudioClip Ambience { get; private set; }

        /// <summary>
        /// The ambience loops the director layers (v0.30.0), published with the other clips; empty
        /// before the build. For now the one space-pad loop.
        /// </summary>
        public static AudioClip[] AmbienceLoops { get; private set; } = new AudioClip[0];

        /// <summary>The 30 s Overdrive phrase (v0.30.0), built lazily by <see cref="BuildMusic"/>; null until built.</summary>
        public static AudioClip MusicBurn { get; private set; }

        /// <summary>The generative bed's pad notes (v0.30.0), built lazily by <see cref="BuildMusicBed"/>; null until built.</summary>
        public static AudioClip[] MusicBed { get; private set; }

        /// <summary>
        /// Builds <see cref="MusicBurn"/> a slice per frame (a coroutine, not part of the startup
        /// steps). Not built yet: ends at once and leaves it null.
        /// </summary>
        public static IEnumerator BuildMusic() { yield break; }

        /// <summary>
        /// Builds <see cref="MusicBed"/> a note per frame (a coroutine, not part of the startup steps).
        /// Not built yet: ends at once and leaves it null.
        /// </summary>
        public static IEnumerator BuildMusicBed() { yield break; }

        /// <summary>Time the synthesis itself took, in milliseconds (waits between steps are not counted).</summary>
        public static float BuildMs { get; private set; }

        public static bool Built { get { return _clips != null; } }

        /// <summary>How many calls to <see cref="BuildStep"/> a full build takes: one per sound, then the ambience.</summary>
        public const int BuildSteps = SfxCount + 1;

        // A build in progress (BuildStep): the clips made so far, the next one to make, and the time spent.
        private static AudioClip[] _partial;
        private static AudioClip[] _partialLadder;
        private static int _next;
        private static double _partialMs;

        // Unity's null check also catches clips destroyed between editor play sessions (domain reload is off).
        private static bool Alive { get { return _clips != null && _clips[0] != null && Ambience != null; } }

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
                _next++;
                _partialMs += watch.Elapsed.TotalMilliseconds;
                return false;
            }
            Ambience = MakeClip("ambience", SoundSynth.Ambience());
            AmbienceLoops = new[] { Ambience };
            _clips = _partial;
            _dockLadder = _partialLadder;
            _partial = null;
            _partialLadder = null;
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

        private static AudioClip MakeClip(string name, float[] samples)
        {
            var clip = AudioClip.Create(name, samples.Length, 1, SoundSynth.Rate, false);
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
        /// <summary>Length of the ambience loop. Every partial and LFO completes whole cycles in it.</summary>
        public const int AmbienceSeconds = 10;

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
                // v0.30.0 sounds: an existing sound stands in for each until its own is synthesised.
                case Sfx.Transient: return Reveal();
                case Sfx.Overdrive: return Launch();
                case Sfx.Golden: return Reward();
                case Sfx.Buy: return Confirm();
                case Sfx.LevelDone: return Complete();
                case Sfx.Research: return Complete();
                case Sfx.Jump: return Launch();
                case Sfx.TierUp: return Reward();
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

        /// <summary>
        /// Slow space pad, a seamless 10 s loop: detuned sines on A1, A2, E3, A3, E4 and B4, each with
        /// its own slow swell. Every frequency is a multiple of 0.1 Hz and every swell completes whole
        /// cycles in the loop, so the last sample flows into the first. No fade is applied.
        /// </summary>
        public static float[] Ambience()
        {
            int n = AmbienceSeconds * Rate;
            var buf = new float[n];
            // cycles per loop (frequency x 10 s), amplitude, swell cycles per loop, swell phase (0..1)
            int[] cycles = { 550, 1100, 1104, 1648, 1651, 2203, 3296, 4939 };
            double[] amps = { 0.30, 0.28, 0.22, 0.16, 0.10, 0.10, 0.05, 0.03 };
            int[] swells = { 1, 2, 3, 1, 2, 2, 3, 1 };
            double[] swellPhase = { 0.00, 0.25, 0.60, 0.33, 0.80, 0.50, 0.15, 0.70 };
            // One sine period over the whole loop. Stepping through it by a whole number of entries
            // per sample is exact integer phase, so every partial is periodic in the loop length,
            // and costs one table read instead of a Math.Sin.
            var sine = new float[n];
            for (int i = 0; i < n; i++) sine[i] = (float)Math.Sin(TwoPi * i / n);
            for (int p = 0; p < cycles.Length; p++)
            {
                int c = cycles[p], s = swells[p];
                float amp = (float)amps[p];
                int ph = 0, sw = (int)(swellPhase[p] * n) % n;
                for (int i = 0; i < n; i++)
                {
                    buf[i] += amp * (0.55f + 0.45f * sine[sw]) * sine[ph];
                    ph += c; if (ph >= n) ph -= n;
                    sw += s; if (sw >= n) sw -= n;
                }
            }
            Normalise(buf);
            return buf;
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
