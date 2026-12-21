using UnityEngine;

namespace LongOrbit.Client
{
    /// <summary>
    /// Plays the synthesised sounds: one source for one-shots and one looping source for the
    /// ambience. Follows the device settings (sound on/off, effects and ambience volume) and
    /// pauses the ambience while the app is paused or in the background. Added by GameApp.
    ///
    /// The docking chime (v0.28.0, <see cref="Dock"/>) climbs a pentatonic ladder: each docking within
    /// <see cref="DockLadderSeconds"/> of the one before plays one step higher, and after the top of
    /// SoundBank.DockSteps it starts the climb again from the bottom; a longer gap also starts again
    /// from the bottom. The window is a little longer than the home route's round trip, so the steady
    /// dockings of a session with a few haulers climb, and a pause resets it. Calm mode keeps it at
    /// the base pitch. The steps are separate clips, so a ringing chime never changes pitch. The
    /// docking and reveal sounds stay silent while the app is paused or in the background.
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
        };

        /// <summary>Entries in the mix table; one per Sfx (the scripted run checks it equals SoundBank.SfxCount).</summary>
        public static int GainCount { get { return Gain.Length; } }

        // Music (v0.30.0): the generative bed and the Overdrive phrase over it. Interface stage: the
        // clips are not built yet, so nothing plays and these hooks report silence.

        /// <summary>The level the Overdrive phrase is fading toward (0 while it is off).</summary>
        public static float BurnTarget { get; private set; }

        /// <summary>True once the Overdrive phrase has been synthesised.</summary>
        public static bool MusicBuilt { get { return SoundBank.MusicBurn != null; } }

        /// <summary>True while the generative bed is playing.</summary>
        public static bool BedPlaying { get; private set; }

        /// <summary>The bed's current level (0 while it is silent).</summary>
        public static float BedLevel { get; private set; }

        /// <summary>Starts building the music clips (the phrase and the bed) in the background. Safe to call every frame.</summary>
        public static void PrepareMusic() { }

        /// <summary>Starts (true) or fades out (false) the Overdrive phrase. Safe to call every frame.</summary>
        public static void SetBurn(bool on) { }

        /// <summary>Starts (true) or fades out (false) the generative bed. Safe to call every frame.</summary>
        public static void SetBed(bool on) { }
        /// <summary>
        /// A docking this soon after the previous one climbs the ladder; a longer gap starts again at
        /// the bottom. Just above the home route's round trip (75 s at the start), so one to three
        /// haulers docking 25 to 75 s apart still climb.
        /// </summary>
        public const float DockLadderSeconds = 90f;
        /// <summary>Dockings closer together than this share one chime, so a convoy is one note, not a flam.</summary>
        private const float DockMinGapSeconds = 0.15f;
        private const float AmbienceMax = 0.22f;      // at 100% ambience volume
        private const float AmbienceFadeSeconds = 1.5f;

        private AudioSource _fx, _ambience;
        private readonly int[] _lastFrame = new int[SoundBank.SfxCount];
        private float _ambienceLevel, _ambienceTarget;
        private bool _background;
        private float _lastDockAt = -1000f;
        private int _dockStep = -1;
        private static readonly int[] Requests = new int[SoundBank.SfxCount];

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

        /// <summary>The docking chime, one step up its ladder (see the class summary). Safe to call from anywhere.</summary>
        public static void Dock()
        {
            if (I != null) I.PlayDock();
        }

        private void Awake()
        {
            I = this;
            SoundBank.Build();

            // The scene is created in code without an AudioListener; nothing is heard without one.
            if (FindAnyObjectByType<AudioListener>() == null)
            {
                var cam = GameApp.I != null && GameApp.I.Cam != null ? GameApp.I.Cam.gameObject : gameObject;
                cam.AddComponent<AudioListener>();
            }

            _fx = gameObject.AddComponent<AudioSource>();
            _fx.playOnAwake = false;
            _fx.spatialBlend = 0f;

            _ambience = gameObject.AddComponent<AudioSource>();
            _ambience.playOnAwake = false;
            _ambience.loop = true;
            _ambience.spatialBlend = 0f;
            _ambience.priority = 200;   // effects win if voices ever run short
            _ambience.clip = SoundBank.Ambience;
            _ambience.volume = 0f;

            for (int i = 0; i < _lastFrame.Length; i++) _lastFrame[i] = -1;
            Settings.Changed += Apply;
            Apply();
        }

        private void OnDestroy()
        {
            Settings.Changed -= Apply;
            if (I == this) I = null;
        }

        /// <summary>Plays a one-shot. The same sound is played at most once per frame.</summary>
        public void Play(Sfx sfx) { Play(sfx, 1f); }

        /// <summary>Plays a one-shot at <paramref name="volumeScale"/> times its mix level. The same sound is played at most once per frame.</summary>
        public void Play(Sfx sfx, float volumeScale)
        {
            int i = (int)sfx;
            LastFx = sfx;   // before every check below: it is the sound asked for, heard or not
            if (sfx == Sfx.Dock) { PlayDock(); return; }   // counts its own requests
            if (i >= 0 && i < Requests.Length) Requests[i]++;
            if (sfx == Sfx.Reveal && _background) return;
            if (!Settings.Sound || Settings.EffectsVolume <= 0 || i < 0 || i >= Gain.Length) return;
            if (_lastFrame[i] == Time.frameCount) return;
            var clip = SoundBank.Get(sfx);
            if (clip == null) return;
            _lastFrame[i] = Time.frameCount;
            _fx.PlayOneShot(clip, Gain[i] * Mathf.Clamp01(volumeScale));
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
            // Past the top step the climb starts again from the bottom, so it keeps moving.
            _dockStep = Settings.CalmMode ? 0 : climb ? (_dockStep + 1) % SoundBank.DockSteps : 0;
            _lastDockAt = now;
            if (_background || !Settings.Sound || Settings.EffectsVolume <= 0) return;
            var clip = SoundBank.DockStep(_dockStep);
            if (clip != null) _fx.PlayOneShot(clip, Gain[i]);
        }

        private void Apply()
        {
            _fx.volume = Settings.EffectsLevel;
            _fx.mute = !Settings.Sound;
            _ambienceTarget = Settings.AmbienceLevel * AmbienceMax;
            if (_ambienceTarget > 0f && !_background && !_ambience.isPlaying && _ambience.clip != null)
            {
                _ambience.volume = _ambienceLevel;
                _ambience.Play();
            }
        }

        private void Update()
        {
            if (_ambienceLevel == _ambienceTarget || _background) return;
            _ambienceLevel = Mathf.MoveTowards(_ambienceLevel, _ambienceTarget, AmbienceMax / AmbienceFadeSeconds * Time.unscaledDeltaTime);
            _ambience.volume = _ambienceLevel;
            if (_ambienceLevel <= 0f && _ambience.isPlaying) _ambience.Stop();
        }

        private void OnApplicationPause(bool paused) { SetBackground(paused); }

        // The app keeps running unfocused on desktop (runInBackground), so focus counts too.
        private void OnApplicationFocus(bool focused) { SetBackground(!focused); }

        private void SetBackground(bool background)
        {
            if (_background == background || _ambience == null) return;
            _background = background;
            if (background) _ambience.Pause();
            else
            {
                _ambience.UnPause();
                Apply();   // starts the loop if it was never started or was stopped meanwhile
            }
        }
    }
}
