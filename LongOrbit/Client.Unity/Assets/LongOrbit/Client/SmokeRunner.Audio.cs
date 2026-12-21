using System.Collections;
using LongOrbit.Core;
using UnityEngine;

namespace LongOrbit.Client
{
    /// <summary>
    /// v0.30.0 review: the audio that ships with the verbs switched off, checked without them.
    /// RunAudioRouting, last in the full run (after RunSceneLaunch, on its throwaway fresh game, so
    /// no pinned shot follows):
    ///   1. one sound per settlement report, by priority (GameApp.Announce): TierUp (a station level
    ///      or a colony tier) over Research over Jump over LevelDone (a facility or hauler level),
    ///      and Complete for the rest, read from AudioDirector.LastFx in the frame of the announcement;
    ///   2. buy commands play Sfx.Buy, and a second buy within a second plays at a varied pitch
    ///      (AudioDirector.LastPitch);
    ///   3. in Calm mode the stingers (TierUp, Golden) play as Reward (AudioDirector.LastPlayed).
    /// Calm mode is put back in a finally, and the run waits for the toasts to go.
    /// </summary>
    public sealed partial class SmokeRunner
    {
        private IEnumerator RunAudioRouting()
        {
            var hud = _app.Hud;
            bool calm0 = Settings.CalmMode;
            try
            {
                Settings.CalmMode = false;
                _app.SetTab(Tab.Map);
                yield return Frames(2);

                // --- 1. one sound per report, by priority
                string line = Strings.F("job.research_complete", Strings.ResearchName(GameConfig.ResearchJumpDrive));
                var cases = new (CompletionKind[] kinds, Sfx want, string what)[]
                {
                    (new[] { CompletionKind.Facility, CompletionKind.Station }, Sfx.TierUp, "a station level with a facility level"),
                    (new[] { CompletionKind.Research, CompletionKind.Tier }, Sfx.TierUp, "a colony tier with a research"),
                    (new[] { CompletionKind.Jump, CompletionKind.Research, CompletionKind.Facility }, Sfx.Research, "a research with a jump and a facility level"),
                    (new[] { CompletionKind.Hauler, CompletionKind.Jump }, Sfx.Jump, "a jump with a hauler level"),
                    (new[] { CompletionKind.Other, CompletionKind.Facility }, Sfx.LevelDone, "a facility level with another job"),
                    (new[] { CompletionKind.Hauler }, Sfx.LevelDone, "a hauler level"),
                    (new[] { CompletionKind.Megaproject, CompletionKind.Other }, Sfx.Complete, "a megaproject stage and another job"),
                };
                foreach (var c in cases)
                {
                    var report = new SettleReport();
                    foreach (var kind in c.kinds) report.Add(line, kind);
                    int asked0 = AudioDirector.RequestCount(c.want);
                    _app.Announce(report);
                    var heard = AudioDirector.LastFx;
                    Check(heard == c.want && AudioDirector.RequestCount(c.want) == asked0 + 1,
                          "a report with " + c.what + " plays " + c.want + ", once (heard " + (heard.HasValue ? heard.Value.ToString() : "none") + ")");
                    yield return Frames(2);
                }

                // --- 2. buy commands play the buy sound; a quick second buy is pitched differently
                G.State.Credits += 10_000_000L * Units.Credits;
                G.State.Station.Alloy += 10_000L * Units.Alloy;
                _app.SetTab(Tab.Fleet);
                yield return Frames(3);
                bool first = hud.Click("hauler-buy");
                var firstSound = AudioDirector.LastFx;
                Check(first && firstSound == Sfx.Buy, "buying a hauler plays the buy sound (heard " + (firstSound.HasValue ? firstSound.Value.ToString() : "none") + ")");
                yield return Frames(2);
                string second = hud.Has("hauler-buy") ? "hauler-buy" : "scout-buy";
                bool again = hud.Click(second);
                var secondSound = AudioDirector.LastFx;
                float pitch = AudioDirector.LastPitch;
                Check(again && secondSound == Sfx.Buy && Mathf.Abs(pitch - 1f) > 0.0001f && Mathf.Abs(pitch - 1f) <= AudioDirector.PitchSpread + 0.0001f,
                      "a second buy within a second (" + second + ") plays the buy sound at a varied pitch ("
                      + pitch.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture) + ")");

                // --- 3. Calm mode plays the stingers as the reward sound
                yield return Frames(2);
                Settings.CalmMode = true;
                AudioDirector.Fx(Sfx.TierUp);
                Check(AudioDirector.LastFx == Sfx.TierUp && AudioDirector.LastPlayed == Sfx.Reward, "in Calm mode TierUp plays as the reward sound (" + AudioDirector.LastPlayed + ")");
                AudioDirector.Fx(Sfx.Golden);
                Check(AudioDirector.LastPlayed == Sfx.Reward, "in Calm mode the Golden fanfare plays as the reward sound (" + AudioDirector.LastPlayed + ")");
                AudioDirector.Fx(Sfx.Research);
                Check(AudioDirector.LastPlayed == Sfx.Research, "in Calm mode a sound that is not a stinger plays as it is (" + AudioDirector.LastPlayed + ")");
            }
            finally
            {
                Settings.CalmMode = calm0;
            }
            Check(Settings.CalmMode == calm0, "Calm mode is back as it was after the audio checks");
            _app.SetTab(Tab.Map);
            // The toasts of the reports above go (3.2 s) before the run ends.
            yield return new WaitForSecondsRealtime(3.5f);
            CheckNoMissingKeys("after the audio checks");
        }
    }
}
