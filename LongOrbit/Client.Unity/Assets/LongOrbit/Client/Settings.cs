using System;
using System.Collections.Generic;
using UnityEngine;

namespace LongOrbit.Client
{
    public enum GraphicsQuality { Low = 0, High = 1 }

    /// <summary>HUD text and touch-target size: Normal, Large (about +15%) or Larger (about +30%).</summary>
    public enum TextSize { Normal = 0, Large = 1, Larger = 2 }

    /// <summary>
    /// Device preferences (sound, motion, graphics, guidance, text size, contrast, status markers, calm mode,
    /// music, Overdrive auto-fire, haptics and the coach marks already seen), kept in PlayerPrefs. These belong to the
    /// device, not to the game: they are never part of the save and survive "Start over".
    /// Read freely every frame; every change is written at once and raises <see cref="Changed"/>.
    /// </summary>
    public static class Settings
    {
        private const string KeySound = "longorbit.sound";
        private const string KeyEffects = "longorbit.effectsVolume";
        private const string KeyAmbience = "longorbit.ambienceVolume";
        private const string KeyMotion = "longorbit.reducedMotion";
        private const string KeyQuality = "longorbit.graphicsQuality";
        private const string KeyGuidance = "longorbit.guidance";
        private const string KeyTextSize = "longorbit.textSize";
        private const string KeyHighContrast = "longorbit.highContrast";
        private const string KeyStatusMarkers = "longorbit.statusMarkers";
        private const string KeyCalmMode = "longorbit.calmMode";
        /// <summary>Set once slow frames have switched graphics to Low by themselves (v0.29.1), so it happens at most once per device.</summary>
        public const string KeyQualityAutoLow = "longorbit.qualityAutoLow";
        private const string KeyMusic = "longorbit.musicVolume";
        private const string KeyAutoFire = "longorbit.overdriveAutoFire";
        private const string KeyHaptics = "longorbit.haptics";
        private const string KeyIntroPrefix = "longorbit.intro.";
        private const string KeyDeveloper = "longorbit.developer";
        private const string KeySmooth = "longorbit.smooth";

        public const bool DefaultSound = true;
        public const int DefaultEffectsVolume = 80;
        public const int DefaultAmbienceVolume = 50;
        public const bool DefaultReducedMotion = false;
        public const GraphicsQuality DefaultQuality = GraphicsQuality.High;
        public const bool DefaultGuidance = true;
        public const TextSize DefaultTextSize = TextSize.Normal;
        public const bool DefaultHighContrast = false;
        /// <summary>
        /// Off since v0.28.0: the world labels and rated values carry icons, so status is never told by
        /// colour alone; the text marks and the "high"/"low" words are an opt-in accessibility setting.
        /// </summary>
        public const bool DefaultStatusMarkers = false;
        public const bool DefaultCalmMode = false;
        public const int DefaultMusicVolume = 50;
        public const bool DefaultOverdriveAutoFire = false;
        public const bool DefaultHaptics = true;
        public const bool DefaultDeveloper = false;
        /// <summary>Every coach mark id (v0.30.0), for <see cref="ResetIntros"/>.</summary>
        public static readonly string[] IntroIds = { "transients", "overdrive" };
        /// <summary>Step of the +/- volume buttons, in percent.</summary>
        public const int VolumeStep = 10;

        private static bool _sound = DefaultSound;
        private static int _effects = DefaultEffectsVolume, _ambience = DefaultAmbienceVolume;
        private static bool _reducedMotion = DefaultReducedMotion;
        private static GraphicsQuality _quality = DefaultQuality;
        private static bool _guidance = DefaultGuidance;
        private static TextSize _textSize = DefaultTextSize;
        private static bool _highContrast = DefaultHighContrast;
        private static bool _statusMarkers = DefaultStatusMarkers;
        private static bool _calmMode = DefaultCalmMode;
        private static int _music = DefaultMusicVolume;
        private static bool _autoFire = DefaultOverdriveAutoFire;
        private static bool _haptics = DefaultHaptics;
        private static bool _developer = DefaultDeveloper;
        // Smooth (v0.32.0): the stored choice, or none (_smoothStored false) while the player has never set it.
        private static bool _smooth, _smoothStored;
        private static readonly HashSet<string> _introsInMemory = new HashSet<string>(StringComparer.Ordinal);
        // The coach-mark flags read from PlayerPrefs, each once (v0.30.0 review: IntroSeen runs every
        // frame while a coach could open, so it must not build a key or read PlayerPrefs each time).
        private static readonly Dictionary<string, bool> _introsCached = new Dictionary<string, bool>(StringComparer.Ordinal);

        /// <summary>Raised after any setting changes (already saved).</summary>
        public static event Action Changed;

        public static bool Loaded { get; private set; }

        /// <summary>Master sound switch.</summary>
        public static bool Sound { get { return _sound; } set { if (_sound == value) return; _sound = value; Store(KeySound, value ? 1 : 0); } }

        /// <summary>Effects volume, 0 to 100 percent.</summary>
        public static int EffectsVolume { get { return _effects; } set { value = Mathf.Clamp(value, 0, 100); if (_effects == value) return; _effects = value; Store(KeyEffects, value); } }

        /// <summary>Ambience volume, 0 to 100 percent.</summary>
        public static int AmbienceVolume { get { return _ambience; } set { value = Mathf.Clamp(value, 0, 100); if (_ambience == value) return; _ambience = value; Store(KeyAmbience, value); } }

        /// <summary>When on: no completion flashes, no working-glow pulse, parked rovers, and a camera that snaps.</summary>
        public static bool ReducedMotion { get { return _reducedMotion; } set { if (_reducedMotion == value) return; _reducedMotion = value; Store(KeyMotion, value ? 1 : 0); } }

        public static GraphicsQuality Quality { get { return _quality; } set { if (_quality == value) return; _quality = value; Store(KeyQuality, (int)value); } }

        /// <summary>First-session guidance: highlights the next tap of the opening contracts and shows a hint line.</summary>
        public static bool Guidance { get { return _guidance; } set { if (_guidance == value) return; _guidance = value; Store(KeyGuidance, value ? 1 : 0); } }

        /// <summary>Scales the whole HUD (text, buttons, world labels). Applied at once by the HUD; no restart.</summary>
        public static TextSize TextSize { get { return _textSize; } set { if (_textSize == value) return; _textSize = value; Store(KeyTextSize, (int)value); } }

        /// <summary>Brighter secondary text, opaque panels, stronger button borders and a thicker guidance ring.</summary>
        public static bool HighContrast { get { return _highContrast; } set { if (_highContrast == value) return; _highContrast = value; Store(KeyHighContrast, value ? 1 : 0); } }

        /// <summary>
        /// Status shown by more than colour: a mark before world labels that need an action or show a
        /// good state, and words such as "high" or "low" after coloured values in the panels.
        /// </summary>
        public static bool StatusMarkers { get { return _statusMarkers; } set { if (_statusMarkers == value) return; _statusMarkers = value; Store(KeyStatusMarkers, value ? 1 : 0); } }

        /// <summary>
        /// Calm mode (v0.28.0 groundwork): fewer and softer celebrations. In v0.28.0 it flattens the
        /// docking chime (no rising ladder), keeps docking pops plain and quieter (no merged burst) and
        /// shortens the survey name plate. v0.30.0 makes Transients quiet and still and fires Overdrive
        /// by itself without the glow.
        /// </summary>
        public static bool CalmMode { get { return _calmMode; } set { if (_calmMode == value) return; _calmMode = value; Store(KeyCalmMode, value ? 1 : 0); } }

        /// <summary>Music volume (v0.30.0: the generative bed and the Overdrive phrase), 0 to 100 percent.</summary>
        public static int MusicVolume { get { return _music; } set { value = Mathf.Clamp(value, 0, 100); if (_music == value) return; _music = value; Store(KeyMusic, value); } }

        /// <summary>
        /// Overdrive fires by itself as soon as a charge is ready, and spends banked charges together
        /// on return (v0.30.0). Calm mode does the same whatever this says.
        /// </summary>
        public static bool OverdriveAutoFire { get { return _autoFire; } set { if (_autoFire == value) return; _autoFire = value; Store(KeyAutoFire, value ? 1 : 0); } }

        /// <summary>Short vibrations on a docking, a catch and a breakpoint (v0.30.0, Android only; off in Calm mode).</summary>
        public static bool Haptics { get { return _haptics; } set { if (_haptics == value) return; _haptics = value; Store(KeyHaptics, value ? 1 : 0); } }

        /// <summary>
        /// Developer details (v0.32.0): About shows the last start's timings. Flipped by 7 taps on the
        /// version line; off by default. Not written to PlayerPrefs while <see cref="MemoryOnly"/>
        /// (a scripted run turns it on for itself only).
        /// </summary>
        public static bool Developer
        {
            get { return _developer; }
            set { if (_developer == value) return; _developer = value; StoreUnlessMemoryOnly(KeyDeveloper, value ? 1 : 0); }
        }

        /// <summary>
        /// Smooth (60 fps) (v0.32.0): on a phone, 60 frames a second while the screen is touched and
        /// for 2 s after, 30 when idle, 20 in Calm mode (GameApp.TargetFrameRate). Until the player
        /// sets it, it follows the graphics quality: on while Quality is High, so it reads the choice
        /// v0.29.1's first-launch tiering made after <see cref="Load"/>. Not written to PlayerPrefs
        /// while <see cref="MemoryOnly"/>.
        /// </summary>
        public static bool Smooth
        {
            get { return _smoothStored ? _smooth : _quality == GraphicsQuality.High; }
            set
            {
                if (_smoothStored && _smooth == value) return;
                bool before = Smooth;
                _smooth = value;
                _smoothStored = true;
                if (MemoryOnly) { if (before != value && Changed != null) Changed(); return; }
                Store(KeySmooth, value ? 1 : 0);
            }
        }

        /// <summary>
        /// True: the coach-mark flags live in memory only and never touch PlayerPrefs, so every
        /// scripted run starts with none seen. GameApp sets it in a smoke run.
        /// </summary>
        public static bool MemoryOnly;

        /// <summary>True once the coach mark <paramref name="id"/> ("transients", "overdrive") was seen on this device.</summary>
        public static bool IntroSeen(string id)
        {
            if (string.IsNullOrEmpty(id)) return false;
            if (MemoryOnly) return _introsInMemory.Contains(id);
            bool seen;
            if (_introsCached.TryGetValue(id, out seen)) return seen;
            seen = PlayerPrefs.GetInt(KeyIntroPrefix + id, 0) != 0;
            _introsCached[id] = seen;
            return seen;
        }

        /// <summary>Records the coach mark <paramref name="id"/> as seen. Not a setting: raises no <see cref="Changed"/>.</summary>
        public static void MarkIntroSeen(string id)
        {
            if (string.IsNullOrEmpty(id)) return;
            if (MemoryOnly) { _introsInMemory.Add(id); return; }
            _introsCached[id] = true;
            PlayerPrefs.SetInt(KeyIntroPrefix + id, 1);
            PlayerPrefs.Save();
        }

        /// <summary>Forgets that the coach mark <paramref name="id"/> was seen, so it shows again.</summary>
        public static void ClearIntro(string id)
        {
            if (string.IsNullOrEmpty(id)) return;
            if (MemoryOnly) { _introsInMemory.Remove(id); return; }
            _introsCached[id] = false;
            PlayerPrefs.DeleteKey(KeyIntroPrefix + id);
            PlayerPrefs.Save();
        }

        /// <summary>Forgets every coach mark seen ("Start over").</summary>
        public static void ResetIntros()
        {
            if (MemoryOnly) { _introsInMemory.Clear(); return; }
            _introsCached.Clear();
            foreach (string id in IntroIds) PlayerPrefs.DeleteKey(KeyIntroPrefix + id);
            PlayerPrefs.Save();
        }

        /// <summary>Panel scale for a text size: 1, 1.15 or 1.3.</summary>
        public static float TextScale(TextSize size) { return size == TextSize.Larger ? 1.3f : size == TextSize.Large ? 1.15f : 1f; }

        public static float EffectsLevel { get { return _sound ? _effects / 100f : 0f; } }
        public static float AmbienceLevel { get { return _sound ? _ambience / 100f : 0f; } }
        /// <summary>Music volume as a 0-1 level; 0 while sound is off.</summary>
        public static float MusicLevel { get { return _sound ? _music / 100f : 0f; } }

        // ------------------------------------------------------------------ device tiering (v0.29.1)

        /// <summary>
        /// Below this much system memory (MB) a device starts on Low graphics. Phones report less
        /// than their nominal memory (the kernel and firmware keep some): a 4 GB phone reports
        /// about 3600-3800 MB and a 3 GB one about 2700-2900, so the line sits between them.
        /// </summary>
        public const int LowTierMemoryMb = 3500;
        /// <summary>Below this much graphics memory (MB) a device starts on Low graphics.</summary>
        public const int LowTierGraphicsMemoryMb = 1024;
        /// <summary>A median frame time above this (seconds) while on High switches graphics to Low once.</summary>
        public const float AutoLowMedianSeconds = 0.040f;
        /// <summary>
        /// GPUs that start on Low whatever their memory: older Mali (G51, G52 and the Midgard T
        /// series), the Adreno 300 and 500 families and PowerVR GE8xxx. Matched as substrings of
        /// SystemInfo.graphicsDeviceName, ignoring case.
        /// </summary>
        public static readonly string[] LowTierGpus = { "Mali-G52", "Mali-G51", "Mali-T", "Adreno (TM) 50", "Adreno (TM) 30", "PowerVR GE8" };

        /// <summary>
        /// The graphics quality a device starts on (first launch): Low with less than 3500 MB of
        /// memory (3 GB phones and smaller), less than 1 GB of graphics memory, or a GPU on
        /// <see cref="LowTierGpus"/>; otherwise High.
        /// A size the platform does not report (0 or less) does not count as small. Pure: the
        /// scripted run checks it with made-up devices.
        /// </summary>
        public static GraphicsQuality ChooseQuality(int systemMemoryMb, int graphicsMemoryMb, string graphicsDeviceName)
        {
            if (systemMemoryMb > 0 && systemMemoryMb < LowTierMemoryMb) return GraphicsQuality.Low;
            if (graphicsMemoryMb > 0 && graphicsMemoryMb < LowTierGraphicsMemoryMb) return GraphicsQuality.Low;
            if (!string.IsNullOrEmpty(graphicsDeviceName))
                foreach (string gpu in LowTierGpus)
                    if (graphicsDeviceName.IndexOf(gpu, StringComparison.OrdinalIgnoreCase) >= 0) return GraphicsQuality.Low;
            return GraphicsQuality.High;
        }

        /// <summary>
        /// First launch only: when no graphics quality has ever been stored on this device (under the
        /// current key or the one from before v0.23.0), picks one from the device (ChooseQuality over
        /// SystemInfo) and stores it, so the choice is made once and the player's own later choice
        /// always wins. Returns true when it chose. Never called by the scripted runs.
        /// </summary>
        public static bool ApplyFirstLaunchQuality()
        {
            if (PlayerPrefs.HasKey(KeyQuality) || PlayerPrefs.HasKey(LegacyKey(KeyQuality))) return false;
            // An iPhone shares one memory between CPU and GPU and Unity reports only an estimate of
            // its graphics memory there: that figure does not count (the memory and GPU rules do).
            int graphicsMemory = Application.platform == RuntimePlatform.IPhonePlayer ? 0 : SystemInfo.graphicsMemorySize;
            var choice = ChooseQuality(SystemInfo.systemMemorySize, graphicsMemory, SystemInfo.graphicsDeviceName);
            // Written directly: the setter skips a value equal to the current one (High), and the key must exist after this.
            _quality = choice;
            Store(KeyQuality, (int)choice);
            return true;
        }

        /// <summary>True once slow frames have switched graphics to Low by themselves on this device.</summary>
        public static bool QualityAutoLowDone { get { return PlayerPrefs.GetInt(KeyQualityAutoLow, 0) != 0; } }

        /// <summary>
        /// Whether the frame-time fallback switches graphics to Low: the median frame is slower than
        /// <see cref="AutoLowMedianSeconds"/>, graphics are on High, and it has not happened before.
        /// </summary>
        public static bool ShouldAutoLow(float medianSeconds, GraphicsQuality quality, bool doneBefore)
        {
            return !doneBefore && quality == GraphicsQuality.High && medianSeconds > AutoLowMedianSeconds;
        }

        /// <summary>The frame-time fallback's switch: Low graphics, and the flag that it happened, both stored.</summary>
        public static void ApplyAutoLow()
        {
            PlayerPrefs.SetInt(KeyQualityAutoLow, 1);
            Quality = GraphicsQuality.Low;   // stores, saves and raises Changed
            PlayerPrefs.Save();
        }

        /// <summary>The median of the first <paramref name="count"/> samples (sorts a copy); 0 for none.</summary>
        public static float Median(float[] samples, int count)
        {
            if (samples == null || count <= 0) return 0f;
            count = Math.Min(count, samples.Length);
            var sorted = new float[count];
            Array.Copy(samples, sorted, count);
            Array.Sort(sorted);
            return count % 2 == 1 ? sorted[count / 2] : 0.5f * (sorted[count / 2 - 1] + sorted[count / 2]);
        }

        /// <summary>Reads the stored preferences. Safe to call more than once.</summary>
        public static void Load()
        {
            _introsCached.Clear();
            _sound = Read(KeySound, DefaultSound ? 1 : 0) != 0;
            _effects = Mathf.Clamp(Read(KeyEffects, DefaultEffectsVolume), 0, 100);
            _ambience = Mathf.Clamp(Read(KeyAmbience, DefaultAmbienceVolume), 0, 100);
            _reducedMotion = Read(KeyMotion, DefaultReducedMotion ? 1 : 0) != 0;
            _quality = Read(KeyQuality, (int)DefaultQuality) == (int)GraphicsQuality.Low ? GraphicsQuality.Low : GraphicsQuality.High;
            _guidance = Read(KeyGuidance, DefaultGuidance ? 1 : 0) != 0;
            _textSize = (TextSize)Mathf.Clamp(Read(KeyTextSize, (int)DefaultTextSize), (int)TextSize.Normal, (int)TextSize.Larger);
            _highContrast = Read(KeyHighContrast, DefaultHighContrast ? 1 : 0) != 0;
            _statusMarkers = Read(KeyStatusMarkers, DefaultStatusMarkers ? 1 : 0) != 0;
            _calmMode = Read(KeyCalmMode, DefaultCalmMode ? 1 : 0) != 0;
            _music = Mathf.Clamp(Read(KeyMusic, DefaultMusicVolume), 0, 100);
            _autoFire = Read(KeyAutoFire, DefaultOverdriveAutoFire ? 1 : 0) != 0;
            _haptics = Read(KeyHaptics, DefaultHaptics ? 1 : 0) != 0;
            // v0.32.0: neither key existed under the old prefix, so PlayerPrefs is read directly.
            _developer = PlayerPrefs.GetInt(KeyDeveloper, DefaultDeveloper ? 1 : 0) != 0;
            _smoothStored = PlayerPrefs.HasKey(KeySmooth);
            _smooth = _smoothStored && PlayerPrefs.GetInt(KeySmooth, 0) != 0;
            Loaded = true;
        }

        /// <summary>
        /// Reads a preference, falling back to the key it had before v0.23.0 (the old prefix, from the
        /// game's working title) so settings survive the rename. New values are stored under the new key.
        /// </summary>
        private static int Read(string key, int fallback)
        {
            if (PlayerPrefs.HasKey(key)) return PlayerPrefs.GetInt(key, fallback);
            return PlayerPrefs.GetInt(LegacyKey(key), fallback);
        }

        /// <summary>The key a preference had before v0.23.0 (the old prefix).</summary>
        private static string LegacyKey(string key) { return LegacyPrefix + key.Substring(key.IndexOf('.') + 1); }

        private const string LegacyPrefix = "frontier.";

        /// <summary>Like <see cref="Store"/>, but only raises <see cref="Changed"/> while <see cref="MemoryOnly"/>.</summary>
        private static void StoreUnlessMemoryOnly(string key, int value)
        {
            if (MemoryOnly) { if (Changed != null) Changed(); return; }
            Store(key, value);
        }

        private static void Store(string key, int value)
        {
            PlayerPrefs.SetInt(key, value);
            PlayerPrefs.Save();
            if (Changed != null) Changed();
        }
    }
}
