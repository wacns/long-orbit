using UnityEngine;

namespace LongOrbit.Client
{
    /// <summary>
    /// Plays the synthesised sounds: one source for one-shots, a small pool for one-shots played at
    /// a varied pitch, three looping sources for the ambience layers, one for the Overdrive phrase
    /// and two voices for the generative music bed. Follows the device settings (sound on/off,
    /// effects, ambience and music volume, Calm mode). Nothing is heard while the app is paused or
    /// in the background: the loops and the music pause, and one-shots asked for meanwhile are
    /// counted but stay silent. Added by GameApp.
    ///
    /// The docking chime (v0.28.0, <see cref="Dock"/>) climbs a pentatonic ladder: each docking within
    /// <see cref="DockLadderSeconds"/> of the one before plays one step higher, and after the top of
    /// SoundBank.DockSteps it starts the climb again from the bottom; a longer gap also starts again
    /// from the bottom. The window is a little longer than the home route's round trip, so the steady
    /// dockings of a session with a few haulers climb, and a pause resets it. Calm mode keeps it at
    /// the base pitch. The steps are separate clips, so a ringing chime never changes pitch.
    ///
    /// v0.30.0 audio pass:
    /// - Ambience: three co-prime loops (7, 11 and 13 s), each at a third of the old ceiling, so the
    ///   layered pad only repeats after 1,001 s.
    /// - Music: a generative bed (<see cref="SetBed"/>), pad notes on two voices at random gaps of
    ///   1.5 to 4 s, at <c>MusicLevel * 0.12</c> (half in Calm mode, 6 dB lower under a burn); and the
    ///   30 s Overdrive phrase (<see cref="SetBurn"/>) at <c>MusicLevel * 0.22</c>, fading in over 0.3 s
    ///   and out over 1.5 s, looping if a burn lasts longer. Both are synthesised lazily, never at
    ///   startup: the bed when it is first wanted (<see cref="SetBed"/>), the 2.6 MB phrase only once
    ///   Overdrive is there (<see cref="PrepareMusic"/>, <see cref="SetBurn"/>).
    /// - Pitch variation: Tap, Buy, Dock and LevelDone repeated within a second play 1 +/- 0.03 in pitch,
    ///   so fast tapping does not machine-gun.
    /// - Calm mode: the stingers (Golden, Breakpoint, TierUp and v0.31.0's Ladder) play as Reward at half volume.
    /// v0.31.0: <see cref="SetEra"/> takes the station era the HUD has shown, with the era swell
    /// (<see cref="Sfx.Era"/>) when asked; a second loop, the era pad (SoundBank.EraPad), grows with
    /// it under the ambience at <c>AmbienceLevel x {0, 0.30, 0.45, 0.60}</c> of its ceiling (3 dB
    /// under the music bed's), fading over 4 s, and is muted in Calm mode. The ladder bells
    /// (<see cref="Sfx.Ladder"/>) ring one and three steps above the docking chime's last step.
    /// Randomness here (bed notes and gaps, pitch) comes from a client-side System.Random, never from
    /// the rules' Rng: it is presentation only and must never touch the game's streams.
    /// </summary>
    public sealed class AudioDirector : MonoBehaviour
    {
        public static AudioDirector I { get; private set; }

        // Mix: relative level of each sound (indexed by Sfx), then the ambience ceiling.
        // Every clip is normalised to -6 dBFS, so these are the only balance controls.
        private static readonly float[] Gain =
        {
            0.22f,   // Tap: barely there
            0.55f,   // Confirm
            0.50f,   // Deny
            0.65f,   // Complete
            0.70f,   // Reward
            0.55f,   // Launch
            0.30f,   // Dock: light, it plays on every docking
            0.60f,   // Reveal
            0.95f,   // Breakpoint (v0.29.1): a moment, at least as loud as the reward through a phone speaker (it has fewer notes)
            0.45f,   // Transient (v0.30.0)
            0.70f,   // Overdrive
            0.75f,   // Golden
            0.40f,   // Buy
            0.50f,   // LevelDone
            0.60f,   // Research
            0.70f,   // Jump
            0.75f,   // TierUp
            0.60f,   // Ladder (v0.31.0): a ladder breakpoint at Lv 15, 20 or 25, or a hauler's Lv 12
            0.70f,   // Era (v0.31.0): the era swell of the pull-back
        };

        /// <summary>Entries in the mix table; one per Sfx (the scripted run checks it equals SoundBank.SfxCount).</summary>
        public static int GainCount { get { return Gain.Length; } }

        /// <summary>
        /// A docking this soon after the previous one climbs the ladder; a longer gap starts again at
        /// the bottom. Just above the home route's round trip (75 s at the start), so one to three
        /// haulers docking 25 to 75 s apart still climb.
        /// </summary>
        public const float DockLadderSeconds = 90f;
        /// <summary>Dockings closer together than this share one chime, so a convoy is one note, not a flam.</summary>
        private const float DockMinGapSeconds = 0.15f;
        private const float AmbienceMax = 0.22f;      // at 100% ambience volume, all three layers together
        private const float AmbienceFadeSeconds = 1.5f;

        /// <summary>The Overdrive phrase's level at 100% music volume.</summary>
        public const float BurnMax = 0.22f;
        private const float BurnFadeInSeconds = 0.3f;
        private const float BurnFadeOutSeconds = 1.5f;

        /// <summary>The generative bed's level at 100% music volume.</summary>
        public const float BedMax = 0.12f;
        /// <summary>The bed's level in Calm mode, relative to its normal level.</summary>
        public const float BedCalmScale = 0.5f;
        /// <summary>The bed's level under a burn, relative to its normal level (6 dB down).</summary>
        public const float BedDuckScale = 0.5f;
        private const float BedFadeSeconds = 1.5f;
        private const float BedGapMinSeconds = 1.5f;
        private const float BedGapMaxSeconds = 4f;

        /// <summary>The same sound again within this many seconds plays at a varied pitch (Tap, Buy, Dock, LevelDone).</summary>
        public const float RepeatSeconds = 1f;
        /// <summary>The largest pitch change of a repeated sound: 1 +/- this.</summary>
        public const float PitchSpread = 0.03f;
        private const int VaryVoices = 4;

        /// <summary>The level of a stinger (Golden, Breakpoint, TierUp, Ladder) played as Reward in Calm mode, relative to Reward's own.</summary>
        public const float CalmStingerScale = 0.5f;

        /// <summary>The era pad's ceiling at 100% ambience (v0.31.0): 3 dB under the music bed's (<see cref="BedMax"/>).</summary>
        public static readonly float EraPadMax = BedMax * Mathf.Pow(10f, -3f / 20f);
        /// <summary>The era pad's share of its ceiling in eras 1 to 4: silent in the Outpost era.</summary>
        private static readonly float[] EraPadShares = { 0f, 0.30f, 0.45f, 0.60f };
        /// <summary>Seconds the era pad takes to fade across its whole ceiling.</summary>
        public const float EraPadFadeSeconds = 4f;

        private AudioSource _fx, _burn, _eraPad;
        private float _eraPadLevel;
        private AudioSource[] _ambience, _vary, _bed;
        private readonly int[] _lastFrame = new int[SoundBank.SfxCount];
        private readonly float[] _lastPlayAt = new float[SoundBank.SfxCount];
        private float _ambienceLevel, _ambienceTarget;
        private bool _background;
        private float _lastDockAt = -1000f;
        private int _dockStep = -1;
        private int _varyNext;
        private readonly System.Random _random = new System.Random();
        private static readonly int[] Requests = new int[SoundBank.SfxCount];

        // Music state. The wishes are static (SetBurn/SetBed may be called before the director
        // exists); everything else lives on the instance, so a new play session starts clean.
        private static bool _wantBurn, _wantBed;
        private bool _burnBuildStarted, _bedBuildStarted;
        private bool _burnOn, _burnStarted;
        private float _burnLevel, _burnFadeFrom;
        private float _bedLevel, _nextBedAt;
        private int _bedVoice, _lastBedNote = -1;

        /// <summary>How many times a sound was asked for since the app started (heard or not). Used by the scripted smoke run.</summary>
        public static int RequestCount(Sfx sfx)
        {
            int i = (int)sfx;
            return i >= 0 && i < Requests.Length ? Requests[i] : 0;
        }

        /// <summary>The ladder step of the last docking chime (0 is the base pitch), or -1 before the first. Used by the scripted smoke run.</summary>
        public static int LastDockStep { get { return I != null ? I._dockStep : -1; } }

        /// <summary>
        /// The last sound asked for through <see cref="Fx(Sfx)"/>, <see cref="Fx(Sfx, float)"/> or
        /// <see cref="Play"/>, heard or not (also with sound off); null before the first. The docking
        /// chime's own path (<see cref="Dock"/>) does not set it. Used by the scripted smoke run.
        /// </summary>
        public static Sfx? LastFx { get; private set; }

        /// <summary>The pitch of the last one-shot that was heard: 1, or within 1 +/- <see cref="PitchSpread"/> for a quick repeat.</summary>
        public static float LastPitch { get; private set; } = 1f;

        /// <summary>The clip the last heard one-shot used (Reward for a stinger in Calm mode). Used by the scripted smoke run.</summary>
        public static Sfx LastPlayed { get; private set; }

        /// <summary>
        /// The level the Overdrive phrase is fading toward: <c>MusicLevel * 0.22</c> while a burn is on
        /// (even in the frames before the phrase is built), 0 while it is off, in Calm mode, with
        /// sound off or with no director. A target from the settings, so it does not depend on focus.
        /// </summary>
        public static float BurnTarget
        {
            get { return I != null && _wantBurn && !Settings.CalmMode ? Settings.MusicLevel * BurnMax : 0f; }
        }

        /// <summary>True once the Overdrive phrase has been synthesised.</summary>
        public static bool MusicBuilt { get { return SoundBank.MusicBurn != null; } }

        /// <summary>
        /// True while the generative bed is scheduled at an audible level: it is wanted, its notes
        /// are built and <see cref="BedLevel"/> is above 0. Between notes it is still playing.
        /// </summary>
        public static bool BedPlaying { get { return BedLevel > 0f && SoundBank.BedBuilt; } }

        /// <summary>
        /// The level the bed is fading toward: <c>MusicLevel * 0.12</c>, half in Calm mode, half again
        /// (6 dB) while a burn is on; 0 while the bed is off, with sound off or with no director.
        /// </summary>
        public static float BedLevel
        {
            get
            {
                if (I == null || !_wantBed) return 0f;
                float level = Settings.MusicLevel * BedMax;
                if (Settings.CalmMode) level *= BedCalmScale;
                if (BurnTarget > 0f) level *= BedDuckScale;
                return level;
            }
        }

        /// <summary>
        /// Starts building the music clips (the Overdrive phrase and the bed) as coroutines on the
        /// director, a slice per frame. Does nothing once started, so it is safe to call every frame.
        /// </summary>
        public static void PrepareMusic()
        {
            if (I != null) { I.StartBedBuild(); I.StartBurnBuild(); }
        }

        /// <summary>
        /// Starts (true) or fades out (false) the Overdrive phrase. Only a change matters, so it is
        /// safe to call every frame: turning it on starts the phrase from the top at volume 0 and
        /// fades it in over 0.3 s (as soon as it is built); turning it off fades it out over 1.5 s.
        /// Silent in Calm mode.
        /// </summary>
        public static void SetBurn(bool on)
        {
            _wantBurn = on;
            if (on) PrepareMusic();
        }

        /// <summary>
        /// Starts (true) or fades out (false) the generative bed. Safe to call every frame. Builds the
        /// bed's notes the first time it is wanted, never the Overdrive phrase.
        /// </summary>
        public static void SetBed(bool on)
        {
            _wantBed = on;
            if (on && I != null) I.StartBedBuild();
        }

        /// <summary>Plays a sound if the director exists and sound is on. Safe to call from anywhere.</summary>
        public static void Fx(Sfx sfx)
        {
            LastFx = sfx;
            if (I != null) I.Play(sfx);
        }

        /// <summary>
        /// Plays a sound at <paramref name="volumeScale"/> times its usual level (Calm mode's softer
        /// reward, v0.29.1). Same rules as <see cref="Fx(Sfx)"/>: counted, at most once a frame,
        /// silent with sound off. Safe to call from anywhere.
        /// </summary>
        public static void Fx(Sfx sfx, float volumeScale)
        {
            LastFx = sfx;
            if (I != null) I.Play(sfx, volumeScale);
        }

        /// <summary>The station era last given to <see cref="SetEra"/> (1 to 4); 1 before the first call.</summary>
        public static int Era { get; private set; } = 1;

        /// <summary>
        /// The level the era pad is fading toward (v0.31.0): <c>min(AmbienceLevel, MusicLevel) x
        /// EraPadMax x</c> the era's share (0, 0.30, 0.45, 0.60); 0 in Calm mode, with sound off or with
        /// no director. The pad is a tonal chord, so the Music slider silences it as well as the
        /// Ambience one (v0.31.0 review), and neither slider alone raises it.
        /// </summary>
        public static float EraPadTarget
        {
            get
            {
                if (I == null || !Settings.Sound || Settings.CalmMode) return 0f;
                return Mathf.Min(Settings.AmbienceLevel, Settings.MusicLevel) * EraPadMax * EraPadShares[Mathf.Clamp(Era, 1, EraPadShares.Length) - 1];
            }
        }

        /// <summary>The era pad's level now (fading toward <see cref="EraPadTarget"/>); 0 with no director.</summary>
        public static float EraPadLevel { get { return I != null ? I._eraPadLevel : 0f; } }

        /// <summary>
        /// The station era the HUD has shown (v0.31.0), with the era swell (<see cref="Sfx.Era"/>) when
        /// <paramref name="fanfare"/> is true. Only the HUD's era machine calls it; the director never
        /// reads the game itself. Safe to call from anywhere, also before the director exists.
        /// </summary>
        public static void SetEra(int era, bool fanfare)
        {
            Era = Mathf.Clamp(era, 1, 4);
            if (fanfare) Fx(Sfx.Era);
        }

        /// <summary>The docking chime, one step up its ladder (see the class summary). Safe to call from anywhere.</summary>
        public static void Dock()
        {
            if (I != null) I.PlayDock();
        }

        private void Awake()
        {
            I = this;
            // Statics outlive an editor play session (domain reload is off): start each one clean.
            _wantBurn = false;
            _wantBed = false;
            LastPitch = 1f;
            SoundBank.Build();

            // The scene is created in code without an AudioListener; nothing is heard without one.
            if (FindAnyObjectByType<AudioListener>() == null)
            {
                var cam = GameApp.I != null && GameApp.I.Cam != null ? GameApp.I.Cam.gameObject : gameObject;
                cam.AddComponent<AudioListener>();
            }

            _fx = NewSource(false, 128);

            _vary = new AudioSource[VaryVoices];
            for (int i = 0; i < _vary.Length; i++) _vary[i] = NewSource(false, 128);

            var loops = SoundBank.AmbienceLoops;
            _ambience = new AudioSource[loops.Length];
            for (int i = 0; i < _ambience.Length; i++)
            {
                _ambience[i] = NewSource(true, 200);   // effects win if voices ever run short
                _ambience[i].clip = loops[i];
                _ambience[i].volume = 0f;
            }

            _burn = NewSource(true, 160);
            _burn.volume = 0f;
            // v0.31.0: the era pad, a loop under the ambience; silent until an era above the first.
            _eraPad = NewSource(true, 195);
            _eraPad.clip = SoundBank.EraPad;
            _eraPad.volume = 0f;
            _eraPadLevel = 0f;
            _bed = new AudioSource[2];
            for (int i = 0; i < _bed.Length; i++)
            {
                _bed[i] = NewSource(false, 190);
                _bed[i].volume = 0f;
            }

            for (int i = 0; i < _lastFrame.Length; i++) { _lastFrame[i] = -1; _lastPlayAt[i] = -1000f; }
            Settings.Changed += Apply;
            Apply();
        }

        private AudioSource NewSource(bool loop, int priority)
        {
            var s = gameObject.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.loop = loop;
            s.spatialBlend = 0f;
            s.priority = priority;
            return s;
        }

        private void OnDestroy()
        {
            Settings.Changed -= Apply;
            if (I == this)
            {
                I = null;
                _wantBurn = false;
                _wantBed = false;
            }
        }

        private void StartBurnBuild()
        {
            if (_burnBuildStarted) return;
            _burnBuildStarted = true;
            if (SoundBank.MusicBurn == null) StartCoroutine(SoundBank.BuildMusic());
        }

        private void StartBedBuild()
        {
            if (_bedBuildStarted) return;
            _bedBuildStarted = true;
            if (!SoundBank.BedBuilt) StartCoroutine(SoundBank.BuildMusicBed());
        }

        /// <summary>Plays a one-shot. The same sound is played at most once per frame.</summary>
        public void Play(Sfx sfx) { Play(sfx, 1f); }

        /// <summary>Plays a one-shot at <paramref name="volumeScale"/> times its mix level. The same sound is played at most once per frame.</summary>
        public void Play(Sfx sfx, float volumeScale)
        {
            int i = (int)sfx;
            LastFx = sfx;   // before every check below: it is the sound asked for, heard or not
            if (sfx == Sfx.Dock) { PlayDock(); return; }   // counts its own requests
            if (i < 0 || i >= Requests.Length || i >= Gain.Length) return;
            Requests[i]++;   // the requested sound, even when Calm mode plays Reward instead
            if (_lastFrame[i] == Time.frameCount) return;
            _lastFrame[i] = Time.frameCount;
            // What would be heard is decided whether or not it is (background, sound off), so the
            // hooks below read the same in an unattended scripted run.
            var played = sfx;
            float gain = Gain[i] * Mathf.Clamp01(volumeScale);
            if (Settings.CalmMode && IsStinger(sfx))
            {
                played = Sfx.Reward;
                gain = Gain[(int)Sfx.Reward] * CalmStingerScale * Mathf.Clamp01(volumeScale);
            }
            float now = Time.unscaledTime;
            bool repeat = now - _lastPlayAt[i] < RepeatSeconds;
            _lastPlayAt[i] = now;
            float pitch = repeat && Varies(sfx) ? VariedPitch() : 1f;
            LastPlayed = played;
            LastPitch = pitch;
            if (_background || !Settings.Sound || Settings.EffectsVolume <= 0) return;
            // The ladder bells answer from the docking chime's step (v0.31.0): one clip per step.
            var clip = played == Sfx.Ladder ? SoundBank.LadderStep(Mathf.Max(0, _dockStep)) : SoundBank.Get(played);
            if (clip == null) return;
            if (pitch != 1f) PlayVaried(clip, gain, pitch);
            else _fx.PlayOneShot(clip, gain);
        }

        /// <summary>The celebratory stingers Calm mode softens to Reward at half volume.</summary>
        private static bool IsStinger(Sfx sfx)
        {
            return sfx == Sfx.Golden || sfx == Sfx.Breakpoint || sfx == Sfx.TierUp || sfx == Sfx.Ladder;
        }

        /// <summary>The sounds that play at a varied pitch when repeated within <see cref="RepeatSeconds"/>.</summary>
        private static bool Varies(Sfx sfx)
        {
            return sfx == Sfx.Tap || sfx == Sfx.Buy || sfx == Sfx.Dock || sfx == Sfx.LevelDone;
        }

        /// <summary>
        /// A one-shot at a pitch of 1 +/- <see cref="PitchSpread"/>, on the next voice of a small pool:
        /// a source's pitch bends every sound still ringing on it, so the main source stays at 1.
        /// </summary>
        private void PlayVaried(AudioClip clip, float gain, float pitch)
        {
            var voice = _vary[_varyNext];
            _varyNext = (_varyNext + 1) % _vary.Length;
            voice.pitch = pitch;
            voice.PlayOneShot(clip, gain);
        }

        /// <summary>A pitch in 1 +/- <see cref="PitchSpread"/>, never exactly 1 (so it always takes the varied voice).</summary>
        private float VariedPitch()
        {
            float pitch = 1f + ((float)_random.NextDouble() * 2f - 1f) * PitchSpread;
            return pitch == 1f ? 1f + PitchSpread * 0.5f : pitch;
        }

        private void PlayDock()
        {
            int i = (int)Sfx.Dock;
            if (_lastFrame[i] == Time.frameCount) return;   // once a frame, like every sound
            float now = Time.unscaledTime;
            if (now - _lastDockAt < DockMinGapSeconds) return;
            Requests[i]++;
            _lastFrame[i] = Time.frameCount;
            // The ladder moves whether or not the chime is heard, so it is the same with sound off.
            bool climb = _dockStep >= 0 && now - _lastDockAt <= DockLadderSeconds;
            bool repeat = now - _lastDockAt < RepeatSeconds;
            // Past the top step the climb starts again from the bottom, so it keeps moving.
            _dockStep = Settings.CalmMode ? 0 : climb ? (_dockStep + 1) % SoundBank.DockSteps : 0;
            _lastDockAt = now;
            _lastPlayAt[i] = now;
            // Calm mode keeps the chime at its base pitch, so it gets no variation either.
            float pitch = repeat && !Settings.CalmMode ? VariedPitch() : 1f;
            LastPlayed = Sfx.Dock;
            LastPitch = pitch;
            if (_background || !Settings.Sound || Settings.EffectsVolume <= 0) return;
            var clip = SoundBank.DockStep(_dockStep);
            if (clip == null) return;
            if (pitch != 1f) PlayVaried(clip, Gain[i], pitch);
            else _fx.PlayOneShot(clip, Gain[i]);
        }

        private void Apply()
        {
            bool mute = !Settings.Sound;
            _fx.volume = Settings.EffectsLevel;
            _fx.mute = mute;
            foreach (var v in _vary) { v.volume = Settings.EffectsLevel; v.mute = mute; }
            _burn.mute = mute;
            foreach (var b in _bed) b.mute = mute;
            _eraPad.mute = mute;
            _ambienceTarget = Settings.AmbienceLevel * AmbienceMax;
            if (_ambienceTarget > 0f && !_background)
            {
                foreach (var a in _ambience)
                {
                    if (a.isPlaying || a.clip == null) continue;
                    a.volume = _ambienceLevel / _ambience.Length;
                    a.Play();
                }
            }
        }

        private void Update()
        {
            if (_background) return;
            float dt = Time.unscaledDeltaTime;
            UpdateAmbience(dt);
            UpdateBurn(dt);
            UpdateBed(dt);
            UpdateEraPad(dt);
        }

        /// <summary>The era pad (v0.31.0): fades toward its target over 4 s, starts when it is wanted, stops once silent.</summary>
        private void UpdateEraPad(float dt)
        {
            float target = EraPadTarget;
            if (_eraPad.clip == null) _eraPad.clip = SoundBank.EraPad;
            _eraPadLevel = Mathf.MoveTowards(_eraPadLevel, target, EraPadMax / EraPadFadeSeconds * dt);
            _eraPad.volume = _eraPadLevel;
            if (_eraPadLevel > 0f && !_eraPad.isPlaying && _eraPad.clip != null) _eraPad.Play();
            else if (_eraPadLevel <= 0f && target <= 0f && _eraPad.isPlaying) _eraPad.Stop();
        }

        private void UpdateAmbience(float dt)
        {
            if (_ambienceLevel == _ambienceTarget) return;
            _ambienceLevel = Mathf.MoveTowards(_ambienceLevel, _ambienceTarget, AmbienceMax / AmbienceFadeSeconds * dt);
            // Each layer at a third of the old single loop's level, so the three together match it.
            float each = _ambienceLevel / _ambience.Length;
            foreach (var a in _ambience)
            {
                a.volume = each;
                if (_ambienceLevel <= 0f && a.isPlaying) a.Stop();
            }
        }

        private void UpdateBurn(float dt)
        {
            float target = BurnTarget;
            bool on = target > 0f;
            if (on && !_burnOn)
            {
                _burnOn = true;
                _burnStarted = false;   // from the top, at 0, as soon as the phrase exists
            }
            else if (!on && _burnOn)
            {
                _burnOn = false;
                _burnFadeFrom = _burnLevel;
            }
            if (_burnOn && !_burnStarted && SoundBank.MusicBurn != null)
            {
                _burn.clip = SoundBank.MusicBurn;
                _burnLevel = 0f;
                _burn.volume = 0f;
                _burn.time = 0f;
                _burn.Play();
                _burnStarted = true;
            }
            if (!_burnStarted) return;
            float rate = _burnOn ? target / BurnFadeInSeconds : Mathf.Max(_burnFadeFrom, 0.001f) / BurnFadeOutSeconds;
            _burnLevel = Mathf.MoveTowards(_burnLevel, _burnOn ? target : 0f, rate * dt);
            _burn.volume = _burnLevel;
            if (!_burnOn && _burnLevel <= 0f)
            {
                _burn.Stop();
                _burnStarted = false;
            }
        }

        private void UpdateBed(float dt)
        {
            float target = BedLevel;
            bool scheduled = target > 0f && SoundBank.BedBuilt;
            _bedLevel = Mathf.MoveTowards(_bedLevel, scheduled ? target : 0f, BedMax / BedFadeSeconds * dt);
            foreach (var b in _bed) b.volume = _bedLevel;
            if (!scheduled)
            {
                if (_bedLevel <= 0f) foreach (var b in _bed) if (b.isPlaying) b.Stop();
                return;
            }
            float now = Time.unscaledTime;
            if (now < _nextBedAt) return;
            // A fresh note on the voice that rang longest ago, never the same note twice in a row.
            var notes = SoundBank.MusicBed;
            int note;
            if (_lastBedNote < 0) note = _random.Next(notes.Length);
            else
            {
                note = _random.Next(notes.Length - 1);
                if (note >= _lastBedNote) note++;
            }
            _lastBedNote = note;
            var voice = _bed[_bedVoice];
            _bedVoice = (_bedVoice + 1) % _bed.Length;
            voice.clip = notes[note];
            voice.volume = _bedLevel;
            voice.Play();
            // Gaps from start to start; a note lasts 2.5 s, so at most two ring at once.
            _nextBedAt = now + BedGapMinSeconds + (float)_random.NextDouble() * (BedGapMaxSeconds - BedGapMinSeconds);
        }

        private void OnApplicationPause(bool paused) { SetBackground(paused); }

        // The app keeps running unfocused on desktop (runInBackground), so focus counts too.
        private void OnApplicationFocus(bool focused) { SetBackground(!focused); }

        private void SetBackground(bool background)
        {
            if (_background == background || _ambience == null) return;
            _background = background;
            if (background)
            {
                foreach (var a in _ambience) a.Pause();
                _burn.Pause();
                foreach (var b in _bed) b.Pause();
                _eraPad.Pause();
            }
            else
            {
                foreach (var a in _ambience) a.UnPause();
                _burn.UnPause();
                foreach (var b in _bed) b.UnPause();
                _eraPad.UnPause();
                // No backlog of bed notes after a long absence: the next one comes after a fresh gap.
                _nextBedAt = Mathf.Max(_nextBedAt, Time.unscaledTime + BedGapMinSeconds);
                Apply();   // starts the loops if they were never started or were stopped meanwhile
            }
        }
    }
}
