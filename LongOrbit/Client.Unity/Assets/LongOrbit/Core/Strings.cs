using System;
using System.Collections.Generic;
using System.Globalization;

namespace LongOrbit.Core
{
    /// <summary>
    /// One language's player-facing text: short, stable, dot-namespaced keys ("hud.tab.map",
    /// "research.6.name", "err.insufficient_credits") mapped to text. Templates take arguments as
    /// {0}, {1}, ... and are formatted culture-invariant; numbers arrive already formatted by the
    /// Format helpers wherever they carry units or suffixes.
    /// </summary>
    public sealed class StringTable
    {
        private readonly Dictionary<string, string> _entries = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly List<string> _duplicates = new List<string>();

        public StringTable(string language, bool rightToLeft)
        {
            Language = language;
            RightToLeft = rightToLeft;
        }

        /// <summary>Language tag, e.g. "en" or "ar".</summary>
        public string Language { get; private set; }

        /// <summary>True for a right-to-left language (Arabic). The HUD reads it through Strings.IsRightToLeft.</summary>
        public bool RightToLeft { get; private set; }

        public int Count { get { return _entries.Count; } }

        public IEnumerable<string> Keys { get { return _entries.Keys; } }

        /// <summary>Keys that were added more than once (the first text wins). Should always be empty.</summary>
        public IList<string> Duplicates { get { return _duplicates; } }

        /// <summary>Adds an entry. A key added twice keeps its first text and is recorded in Duplicates; this never throws.</summary>
        public StringTable Add(string key, string text)
        {
            if (string.IsNullOrEmpty(key)) return this;
            if (_entries.ContainsKey(key)) { _duplicates.Add(key); return this; }
            _entries[key] = text ?? "";
            return this;
        }

        public bool Has(string key) { return key != null && _entries.ContainsKey(key); }

        /// <summary>The text for a key, or the key in brackets ("[hud.missing]") so a gap is visible on screen.</summary>
        public string T(string key)
        {
            string text;
            if (key != null && _entries.TryGetValue(key, out text)) return text;
            return Missing(key);
        }

        /// <summary>The template for a key with {0}, {1}, ... filled in, culture-invariant. Missing or broken templates give "[key]".</summary>
        public string F(string key, params object[] args)
        {
            string template;
            if (key == null || !_entries.TryGetValue(key, out template)) return Missing(key);
            try { return string.Format(CultureInfo.InvariantCulture, template, args ?? new object[0]); }
            catch (FormatException) { return Missing(key); }
        }

        public static string Missing(string key) { return "[" + key + "]"; }

        /// <summary>True if a displayed text is a missing-key marker produced by T or F.</summary>
        public static bool IsMissing(string text)
        {
            return text != null && text.Length >= 2 && text[0] == '[' && text[text.Length - 1] == ']';
        }
    }

    /// <summary>
    /// The current string table and the lookups every piece of player-facing text goes through.
    /// English is built in (Strings.English.cs) and is the default; a translation is a further
    /// StringTable passed to SetTable, with no change to game code. Presentation only: the rules
    /// never read text, and saves never store it.
    /// </summary>
    public static partial class Strings
    {
        private static StringTable _english;
        private static StringTable _current;

        /// <summary>The built-in English table, built on first use.</summary>
        public static StringTable English
        {
            get
            {
                if (_english == null) _english = BuildEnglish();
                return _english;
            }
        }

        /// <summary>The table in use. English unless SetTable chose another.</summary>
        public static StringTable Current
        {
            get
            {
                if (_current == null) _current = English;
                return _current;
            }
        }

        /// <summary>Switches every later lookup to this table; null returns to English.</summary>
        public static void SetTable(StringTable table) { _current = table; }

        /// <summary>True when the current language reads right to left. False for English.</summary>
        public static bool IsRightToLeft { get { return Current.RightToLeft; } }

        public static string T(string key) { return Current.T(key); }

        public static string F(string key, params object[] args) { return Current.F(key, args); }

        // ------------------------------------------------------------------ keys of rule data

        /// <summary>"facility.generator", "facility.extractor", ...</summary>
        public static string FacilityKey(FacilityType type) { return "facility." + type.ToString().ToLowerInvariant(); }

        public static string ResearchKey(int id) { return "research." + id.ToString(CultureInfo.InvariantCulture); }

        /// <summary>"contract.3" for an authored contract, "commission.alloy" and so on for a commission.</summary>
        public static string ContractKey(ContractDef c)
        {
            if (!string.IsNullOrEmpty(c.TextKey)) return c.TextKey;
            return "contract." + c.Index.ToString(CultureInfo.InvariantCulture);
        }

        public static string FacilityName(FacilityType type) { return T(FacilityKey(type) + ".name"); }

        public static string FacilityBlurb(FacilityType type) { return T(FacilityKey(type) + ".blurb"); }

        /// <summary>The facility name with its indefinite article ("a Generator", "an Extractor").</summary>
        public static string FacilityWithArticle(FacilityType type) { return T(FacilityKey(type) + ".a"); }

        public static string ResearchName(int id) { return T(ResearchKey(id) + ".name"); }

        public static string ResearchBlurb(int id) { return T(ResearchKey(id) + ".blurb"); }

        /// <summary>A contract's title; a commission after its first round gets a numeral ("Alloy Shipment II").</summary>
        public static string ContractTitle(ContractDef c)
        {
            string title = T(ContractKey(c) + ".title");
            return c.IsCommission && c.Round > 0 ? F("commission.numbered", title, Roman(c.Round + 1)) : title;
        }

        /// <summary>A contract's goal; a commission's goal carries its target.</summary>
        public static string ContractGoal(ContractDef c)
        {
            return c.IsCommission ? F(ContractKey(c) + ".goal", c.Target) : T(ContractKey(c) + ".goal");
        }

        /// <summary>
        /// A commission as who asks for what (v0.32.0): "Ellun foundry wants 150 alloy" for
        /// "commission.alloy" at the place <paramref name="place"/>. An authored contract keeps its title.
        /// </summary>
        public static string CommissionAsk(ContractDef c, string place)
        {
            if (c == null) return "";
            const string prefix = "commission.";
            if (!c.IsCommission || string.IsNullOrEmpty(c.TextKey) || !c.TextKey.StartsWith(prefix, System.StringComparison.Ordinal)) return ContractTitle(c);
            return F("commission.ask." + c.TextKey.Substring(prefix.Length), place ?? "", Format.Compact(c.Target, 1));
        }

        /// <summary>Upper-case Roman numerals, 1 to 3999; other numbers as plain digits.</summary>
        public static string Roman(int number)
        {
            if (number <= 0 || number > 3999) return number.ToString(CultureInfo.InvariantCulture);
            int[] values = { 1000, 900, 500, 400, 100, 90, 50, 40, 10, 9, 5, 4, 1 };
            string[] numerals = { "M", "CM", "D", "CD", "C", "XC", "L", "XL", "X", "IX", "V", "IV", "I" };
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < values.Length; i++)
                while (number >= values[i]) { sb.Append(numerals[i]); number -= values[i]; }
            return sb.ToString();
        }
    }
}
