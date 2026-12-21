using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using LongOrbit.Core;
using Xunit;

namespace LongOrbit.Core.Tests
{
    /// <summary>
    /// v0.32.0 (audit 15): the counts the two READMEs give are checked against the rules, not typed
    /// and forgotten. Each README writes them as digits in a fixed phrase ("24 research projects",
    /// "44 milestones"), and every such phrase must equal the rules' own count, so a release that adds
    /// a project or a milestone fails here until the READMEs say so. The old "no asset licences" line
    /// (the game ships CC0 textures and OFL fonts, see THIRD_PARTY_NOTICES.md) must not come back.
    /// </summary>
    public class ReadmeCountsTests
    {
        /// <summary>The READMEs, relative to the repository root.</summary>
        private static readonly string[] Readmes = { "README.md", Path.Combine("LongOrbit", "README.md") };

        private static readonly Regex ResearchCount = new Regex(@"\b(\d+) research projects\b", RegexOptions.IgnoreCase);
        private static readonly Regex MilestoneCount = new Regex(@"\b(\d+)(?: permanent)? milestones\b", RegexOptions.IgnoreCase);
        /// <summary>A count written in words next to what it counts, which the digit checks could not see.</summary>
        private static readonly Regex CountInWords = new Regex(
            @"\b(?:ten|eleven|twelve|thirteen|fourteen|fifteen|sixteen|seventeen|eighteen|nineteen|twenty|thirty|forty|fifty|sixty)(?:-[a-z]+)?\s+(?:research\s+)?(?:projects|milestones)\b",
            RegexOptions.IgnoreCase);

        /// <summary>The folder holding LongOrbit/VERSION, found by walking up from the test's own folder.</summary>
        private static string RepoRoot()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "LongOrbit", "VERSION"))) dir = dir.Parent;
            Assert.True(dir != null, "no folder above " + AppContext.BaseDirectory + " holds LongOrbit/VERSION");
            return dir.FullName;
        }

        private static string ReadReadme(string relative)
        {
            string path = Path.Combine(RepoRoot(), relative);
            Assert.True(File.Exists(path), relative + " exists");
            return File.ReadAllText(path);
        }

        /// <summary>Every number the pattern finds in the text (its first group).</summary>
        private static List<int> CountsIn(string text, Regex pattern)
        {
            var found = new List<int>();
            foreach (Match m in pattern.Matches(text)) found.Add(int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture));
            return found;
        }

        [Fact]
        public void BothReadmesGiveTheResearchProjectCountOfTheRules()
        {
            int projects = GameConfig.CreateDefault().Research.Count;
            foreach (string readme in Readmes)
            {
                var counts = CountsIn(ReadReadme(readme), ResearchCount);
                Assert.True(counts.Count > 0, readme + " names the number of research projects as \"<n> research projects\"");
                foreach (int n in counts) Assert.True(n == projects, readme + " says " + n + " research projects; the rules have " + projects);
            }
        }

        [Fact]
        public void BothReadmesGiveTheMilestoneCountOfTheRules()
        {
            int milestones = Milestones.All.Count;
            foreach (string readme in Readmes)
            {
                var counts = CountsIn(ReadReadme(readme), MilestoneCount);
                Assert.True(counts.Count > 0, readme + " names the number of milestones as \"<n> milestones\"");
                foreach (int n in counts) Assert.True(n == milestones, readme + " says " + n + " milestones; the rules have " + milestones);
            }
        }

        [Fact]
        public void NoReadmeWritesThoseCountsInWords()
        {
            foreach (string readme in Readmes)
            {
                var m = CountInWords.Match(ReadReadme(readme));
                Assert.False(m.Success, readme + " writes a count in words (\"" + m.Value + "\"); write it as digits so it is checked");
            }
        }

        [Fact]
        public void TheReadmesNoLongerClaimThereAreNoAssetLicences()
        {
            foreach (string readme in Readmes)
            {
                string flat = Regex.Replace(ReadReadme(readme), @"\s+", " ").ToLowerInvariant();
                Assert.DoesNotContain("no asset licences", flat);
                Assert.DoesNotContain("no asset licenses", flat);
                Assert.DoesNotContain("no imported art", flat);
                Assert.Contains("third_party_notices.md", flat);
            }
            string notices = File.ReadAllText(Path.Combine(RepoRoot(), "LongOrbit", "THIRD_PARTY_NOTICES.md"));
            Assert.Contains("CC0", notices);
        }
    }
}
