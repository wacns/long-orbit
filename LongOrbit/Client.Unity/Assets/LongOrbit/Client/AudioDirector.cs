using UnityEngine;

namespace LongOrbit.Client
{
    /// <summary>
    /// Plays the synthesised sounds: one source for one-shots and one looping source for the
    /// ambience. Follows the device settings (sound on/off, effects and ambience volume) and
    /// pauses the ambience while the app is paused or in the background. Added by GameApp.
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
        };
        private const float AmbienceMax = 0.22f;      // at 100% ambience volume
        private const float AmbienceFadeSeconds = 1.5f;

        private AudioSource _fx, _ambience;
        private readonly int[] _lastFrame = new int[SoundBank.SfxCount];
        private float _ambienceLevel, _ambienceTarget;
        private bool _background;

        /// <summary>Plays a sound if the director exists and sound is on. Safe to call from anywhere.</summary>
        public static void Fx(Sfx sfx)
        {
            if (I != null) I.Play(sfx);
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
        public void Play(Sfx sfx)
        {
            int i = (int)sfx;
            if (!Settings.Sound || Settings.EffectsVolume <= 0 || i < 0 || i >= Gain.Length) return;
            if (_lastFrame[i] == Time.frameCount) return;
            var clip = SoundBank.Get(sfx);
            if (clip == null) return;
            _lastFrame[i] = Time.frameCount;
            _fx.PlayOneShot(clip, Gain[i]);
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
