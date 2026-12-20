using System;
using Xunit;

namespace LongOrbit.Core.Tests
{
    /// <summary>
    /// v0.28.0 "Feel it", the feel part's strings: the docking pops, the survey name plate, the one
    /// introduction card, the text-mark and calm-mode settings. Every key resolves and formats with
    /// StringTable.F, the pops read with the K/M/B/T number format, and the retired three-card keys
    /// are gone. English only reads the global table.
    /// </summary>
    public class FeelStringsTests
    {
        private static readonly string[] FeelKeys =
        {
            "feel.pop.credits", "feel.pop.ore", "feel.pop.alloy", "feel.reveal.eyebrow",
            "hud.settings.calm", "hud.settings.calm_note", "hud.settings.markers", "hud.settings.markers_note",
            "hud.marker.action", "hud.marker.good",
            "intro.arrival.title", "intro.arrival.body", "intro.charter.body", "intro.charter.note",
            "intro.replay.note", "intro.skip", "intro.begin", "intro.close", "story.mission",
        };

        [Fact]
        public void EveryFeelKeyResolvesAndFormats()
        {
            foreach (string key in FeelKeys)
            {
                Assert.True(Strings.English.Has(key), key + " is missing");
                string text = Strings.English.F(key, "Kessa", "3");
                Assert.False(string.IsNullOrEmpty(text), key + " is empty");
                Assert.False(StringTable.IsMissing(text), key + " shows as missing");
                Assert.DoesNotContain("{", text);
                Assert.DoesNotContain("}", text);
            }
        }

        [Fact]
        public void PopsReadAsSignedCompactAmounts()
        {
            // A level-1 hauler sells 60 ore at 2 credits a trip: +120.
            long trip = 120 * Units.Credits;
            Assert.Equal("+120", Strings.English.F("feel.pop.credits", Format.Amount(trip, Res.Credits)));
            Assert.Equal("+60 ore", Strings.English.F("feel.pop.ore", Format.Amount(60 * Units.Ore, Res.Ore)));
            Assert.Equal("+12 alloy", Strings.English.F("feel.pop.alloy", Format.Amount(12 * Units.Alloy, Res.Alloy)));
            // Late-game trips use the K/M/B/T format, never a long row of digits.
            Assert.Equal("+12.5K", Strings.English.F("feel.pop.credits", Format.Amount(12_500 * Units.Credits, Res.Credits)));
            Assert.Equal("+3.2M", Strings.English.F("feel.pop.credits", Format.Amount(3_200_000 * Units.Credits, Res.Credits)));
        }

        [Fact]
        public void SettingsButtonsSayWhatTheyDo()
        {
            Assert.Equal("Calm mode: On", Strings.English.F("hud.settings.calm", "On"));
            Assert.Equal("Text marks: Off", Strings.English.F("hud.settings.markers", "Off"));
            Assert.Contains("chime", Strings.English.T("hud.settings.calm_note"));
            // The marks the note names are the marks the labels get.
            string note = Strings.English.T("hud.settings.markers_note");
            Assert.Contains(Strings.English.T("hud.marker.action").Trim(), note);
            Assert.Contains(Strings.English.T("hud.marker.good").Trim(), note);
        }

        [Fact]
        public void TheIntroductionIsOneCard()
        {
            foreach (string retired in new[] { "intro.next", "intro.page", "intro.station.eyebrow", "intro.station.title", "intro.station.body",
                                               "intro.charter.eyebrow", "intro.charter.title" })
                Assert.False(Strings.English.Has(retired), retired + " belonged to the three-card introduction");
            // The one card names the star and the first world, as the three did.
            Assert.Contains("the star Kessa", Strings.English.F("intro.arrival.body", "Kessa"));
            Assert.Contains("the world Orthee", Strings.English.F("intro.charter.body", "Orthee"));
        }

        [Fact]
        public void FeelTextStaysPlainAndCalm()
        {
            var keys = new[] { "feel.reveal.eyebrow", "hud.settings.calm", "hud.settings.calm_note", "hud.settings.markers" };
            foreach (string key in keys)
            {
                string text = Strings.English.T(key);
                foreach (char c in text) Assert.True(c >= 32 && c < 127, key + " is not plain ASCII");
                Assert.DoesNotContain("!", text);
                // The old working title never comes back (kept as letters so this file does not carry it).
                string legacy = new string(new[] { 'f', 'r', 'o', 'n', 't', 'i', 'e', 'r' });
                Assert.DoesNotContain(legacy, text.ToLowerInvariant());
            }
        }
    }
}
