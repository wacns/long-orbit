using System;
using UnityEngine;

namespace Frontier.Client
{
    public enum GraphicsQuality { Low = 0, High = 1 }

    /// <summary>
    /// Device preferences (sound, motion, graphics, guidance), kept in PlayerPrefs. These belong to the
    /// device, not to the game: they are never part of the save and survive "Start over".
    /// Read freely every frame; every change is written at once and raises <see cref="Changed"/>.
    /// </summary>
    public static class Settings
    {
        private const string KeySound = "frontier.sound";
        private const string KeyEffects = "frontier.effectsVolume";
        private const string KeyAmbience = "frontier.ambienceVolume";
        private const string KeyMotion = "frontier.reducedMotion";
        private const string KeyQuality = "frontier.graphicsQuality";
        private const string KeyGuidance = "frontier.guidance";

        public const bool DefaultSound = true;
        public const int DefaultEffectsVolume = 80;
        public const int DefaultAmbienceVolume = 50;
        public const bool DefaultReducedMotion = false;
        public const GraphicsQuality DefaultQuality = GraphicsQuality.High;
        public const bool DefaultGuidance = true;
        /// <summary>Step of the +/- volume buttons, in percent.</summary>
        public const int VolumeStep = 10;

        private static bool _sound = DefaultSound;
        private static int _effects = DefaultEffectsVolume, _ambience = DefaultAmbienceVolume;
        private static bool _reducedMotion = DefaultReducedMotion;
        private static GraphicsQuality _quality = DefaultQuality;
        private static bool _guidance = DefaultGuidance;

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

        public static float EffectsLevel { get { return _sound ? _effects / 100f : 0f; } }
        public static float AmbienceLevel { get { return _sound ? _ambience / 100f : 0f; } }

        /// <summary>Reads the stored preferences. Safe to call more than once.</summary>
        public static void Load()
        {
            _sound = PlayerPrefs.GetInt(KeySound, DefaultSound ? 1 : 0) != 0;
            _effects = Mathf.Clamp(PlayerPrefs.GetInt(KeyEffects, DefaultEffectsVolume), 0, 100);
            _ambience = Mathf.Clamp(PlayerPrefs.GetInt(KeyAmbience, DefaultAmbienceVolume), 0, 100);
            _reducedMotion = PlayerPrefs.GetInt(KeyMotion, DefaultReducedMotion ? 1 : 0) != 0;
            _quality = PlayerPrefs.GetInt(KeyQuality, (int)DefaultQuality) == (int)GraphicsQuality.Low ? GraphicsQuality.Low : GraphicsQuality.High;
            _guidance = PlayerPrefs.GetInt(KeyGuidance, DefaultGuidance ? 1 : 0) != 0;
            Loaded = true;
        }

        private static void Store(string key, int value)
        {
            PlayerPrefs.SetInt(key, value);
            PlayerPrefs.Save();
            if (Changed != null) Changed();
        }
    }
}
