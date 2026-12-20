using System;
using UnityEngine;

namespace LongOrbit.Client
{
    public enum GraphicsQuality { Low = 0, High = 1 }

    /// <summary>HUD text and touch-target size: Normal, Large (about +15%) or Larger (about +30%).</summary>
    public enum TextSize { Normal = 0, Large = 1, Larger = 2 }

    /// <summary>
    /// Device preferences (sound, motion, graphics, guidance, text size, contrast, status markers, calm mode), kept in PlayerPrefs. These belong to the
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
        /// shortens the survey name plate. v0.29.0 extends it to Transients.
        /// </summary>
        public static bool CalmMode { get { return _calmMode; } set { if (_calmMode == value) return; _calmMode = value; Store(KeyCalmMode, value ? 1 : 0); } }

        /// <summary>Panel scale for a text size: 1, 1.15 or 1.3.</summary>
        public static float TextScale(TextSize size) { return size == TextSize.Larger ? 1.3f : size == TextSize.Large ? 1.15f : 1f; }

        public static float EffectsLevel { get { return _sound ? _effects / 100f : 0f; } }
        public static float AmbienceLevel { get { return _sound ? _ambience / 100f : 0f; } }

        /// <summary>Reads the stored preferences. Safe to call more than once.</summary>
        public static void Load()
        {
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
            Loaded = true;
        }

        /// <summary>
        /// Reads a preference, falling back to the key it had before v0.23.0 (the old prefix, from the
        /// game's working title) so settings survive the rename. New values are stored under the new key.
        /// </summary>
        private static int Read(string key, int fallback)
        {
            if (PlayerPrefs.HasKey(key)) return PlayerPrefs.GetInt(key, fallback);
            string legacy = LegacyPrefix + key.Substring(key.IndexOf('.') + 1);
            return PlayerPrefs.GetInt(legacy, fallback);
        }

        private const string LegacyPrefix = "frontier.";

        private static void Store(string key, int value)
        {
            PlayerPrefs.SetInt(key, value);
            PlayerPrefs.Save();
            if (Changed != null) Changed();
        }
    }
}
