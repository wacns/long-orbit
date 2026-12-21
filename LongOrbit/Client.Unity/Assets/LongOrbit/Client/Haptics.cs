using System;
using UnityEngine;

namespace LongOrbit.Client
{
    /// <summary>
    /// Short vibrations (v0.30.0): a light tick on a docking pop (at most one every
    /// <see cref="LightMinGapSeconds"/>, and only on a phone that can make it light), a firm pulse on
    /// a breakpoint (when its banner shows), a catch payout and a completed hold. Android only, through the platform Vibrator
    /// (<c>VibrationEffect.createOneShot</c> from Android 8, a plain timed vibration before it).
    /// Nothing vibrates when the Haptics setting is off, in Calm mode, while <see cref="Muted"/>
    /// (GameApp sets it in scripted runs), in the editor or on any other platform; every call is
    /// still counted in <see cref="Requests"/>. iOS would need a native plugin and is not covered.
    /// </summary>
    public static class Haptics
    {
        /// <summary>The light tick: 10 ms at amplitude 40 (of 255).</summary>
        public const int LightMs = 10, LightAmplitude = 40;
        /// <summary>The firm pulse: 30 ms at amplitude 120 (of 255).</summary>
        public const int StrongMs = 30, StrongAmplitude = 120;
        /// <summary>
        /// Light ticks closer together than this are dropped (v0.30.0 review: 2 s, was the design's
        /// 0.15 s), so a convoy docking is one tick and a fleet of haulers on home routes does not
        /// buzz the phone every few seconds.
        /// </summary>
        public const float LightMinGapSeconds = 2f;

        /// <summary>True: requests are counted but nothing vibrates (scripted runs).</summary>
        public static bool Muted;

        /// <summary>How many vibrations were asked for since the app started (felt or not). Used by the scripted smoke run.</summary>
        public static int Requests { get; private set; }

        /// <summary>How many vibrations actually reached the device's vibrator.</summary>
        public static int Fired { get; private set; }

        private static float _lastLightAt = -1000f;

        /// <summary>True when a vibration asked for now would be felt: the setting is on, Calm mode is off, not muted, on an Android device.</summary>
        public static bool Active
        {
            get { return !Muted && Settings.Haptics && !Settings.CalmMode && !Application.isEditor && Application.platform == RuntimePlatform.Android; }
        }

        /// <summary>
        /// A light tick: a hauler docked. At most one every <see cref="LightMinGapSeconds"/>; none on a
        /// phone without amplitude control, which would play it at full strength.
        /// </summary>
        public static void Light()
        {
            Requests++;
            if (!Active) return;
            float now = Time.unscaledTime;
            if (now - _lastLightAt < LightMinGapSeconds) return;
            _lastLightAt = now;
            if (!CanBeLight()) return;
            Vibrate(LightMs, LightAmplitude);
        }

        /// <summary>A firm pulse: a breakpoint, a catch payout or a completed hold.</summary>
        public static void Strong()
        {
            Requests++;
            if (!Active) return;
            Vibrate(StrongMs, StrongAmplitude);
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        private static AndroidJavaObject _vibrator;
        private static int _sdk;
        private static bool _failed;
        private static int _amplitudeControl = -1;   // -1 not asked yet, 0 no, 1 yes

        /// <summary>True when the vibrator can play a light tick (amplitude control, Android 8 and later).</summary>
        private static bool CanBeLight()
        {
            if (_failed) return false;
            if (_amplitudeControl >= 0) return _amplitudeControl == 1;
            if (!EnsureVibrator()) return false;
            try
            {
                _amplitudeControl = _sdk >= 26 && _vibrator.Call<bool>("hasAmplitudeControl") ? 1 : 0;
            }
            catch (Exception)
            {
                // Asking failed: no light ticks, but the firm pulses stay.
                _amplitudeControl = 0;
            }
            return _amplitudeControl == 1;
        }

        /// <summary>Finds the platform vibrator once; false (and haptics off for good) when there is none.</summary>
        private static bool EnsureVibrator()
        {
            if (_failed) return false;
            if (_vibrator != null) return true;
            try
            {
                using (var version = new AndroidJavaClass("android.os.Build$VERSION")) _sdk = version.GetStatic<int>("SDK_INT");
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                {
                    _vibrator = activity.Call<AndroidJavaObject>("getSystemService", "vibrator");
                }
                if (_vibrator == null || !_vibrator.Call<bool>("hasVibrator")) { _failed = true; return false; }
                return true;
            }
            catch (Exception e)
            {
                _failed = true;
                Debug.LogWarning("Haptics are off on this device: " + e.Message);
                return false;
            }
        }
        // Never true. The reference below makes Unity's Android build add the VIBRATE permission,
        // which it does only when a script uses Handheld.Vibrate; the project has no manifest of its own.
        private static bool _neverTrue;

        private static void Vibrate(int ms, int amplitude)
        {
            if (_failed) return;
            if (_neverTrue) Handheld.Vibrate();
            if (!EnsureVibrator()) return;
            try
            {
                if (_sdk >= 26)
                {
                    using (var effects = new AndroidJavaClass("android.os.VibrationEffect"))
                    using (var effect = effects.CallStatic<AndroidJavaObject>("createOneShot", (long)ms, amplitude))
                    {
                        _vibrator.Call("vibrate", effect);
                    }
                }
                else _vibrator.Call("vibrate", (long)ms);
                Fired++;
            }
            catch (Exception e)
            {
                // A device without a vibrator service or the permission: stop trying, never crash.
                _failed = true;
                Debug.LogWarning("Haptics are off on this device: " + e.Message);
            }
        }
#else
        private static bool CanBeLight() { return false; }
        private static void Vibrate(int ms, int amplitude) { }
#endif
    }
}
