using System;
using UnityEngine;

namespace LongOrbit.Client
{
    /// <summary>
    /// Short vibrations (v0.30.0): a light tick on a docking pop, a firm pulse on a breakpoint, a
    /// catch payout and a completed hold. Android only, through the platform Vibrator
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
        /// <summary>Light ticks closer together than this are dropped, so a convoy docking is one tick.</summary>
        public const float LightMinGapSeconds = 0.15f;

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

        /// <summary>A light tick: a hauler docked. At most one per 150 ms.</summary>
        public static void Light()
        {
            Requests++;
            if (!Active) return;
            float now = Time.unscaledTime;
            if (now - _lastLightAt < LightMinGapSeconds) return;
            _lastLightAt = now;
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
        // Never true. The reference below makes Unity's Android build add the VIBRATE permission,
        // which it does only when a script uses Handheld.Vibrate; the project has no manifest of its own.
        private static bool _neverTrue;

        private static void Vibrate(int ms, int amplitude)
        {
            if (_failed) return;
            if (_neverTrue) Handheld.Vibrate();
            try
            {
                if (_vibrator == null)
                {
                    using (var version = new AndroidJavaClass("android.os.Build$VERSION")) _sdk = version.GetStatic<int>("SDK_INT");
                    using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                    using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                    {
                        _vibrator = activity.Call<AndroidJavaObject>("getSystemService", "vibrator");
                    }
                    if (_vibrator == null || !_vibrator.Call<bool>("hasVibrator")) { _failed = true; return; }
                }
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
        private static void Vibrate(int ms, int amplitude) { }
#endif
    }
}
