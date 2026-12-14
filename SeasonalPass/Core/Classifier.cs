using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace SeasonalPass.Core
{
    /// <summary>What the classifier is allowed to look at. Built from an Emby item by the scanner.</summary>
    public sealed record ItemFacts(string Type, string Name, string? SeriesName, string? Overview, string[] Genres, DateTime? Premiere, IReadOnlyList<string>? Keywords = null);

    /// <summary>What to do with an item for one holiday.</summary>
    public enum Decision
    {
        None = 0,

        /// <summary>Some evidence, not enough: goes to the review queue.</summary>
        Review = 1,

        /// <summary>Enough evidence to tag automatically.</summary>
        Tag = 2,
    }

    public sealed record Classification(string HolidayKey, Decision Decision, double Score, IReadOnlyList<string> Reasons);

    /// <summary>
    /// Scores an item against each holiday's text rules. Evidence combines like independent probabilities
    /// (1 - product of (1 - weight)), so one strong title match tags, several weak hints only reach review.
    /// Movies and series have better sources (TMDb keywords, a later phase); episodes have none, so text is the only signal.
    /// </summary>
    public static class Classifier
    {
        public const double DefaultTagThreshold = 0.7;
        public const double DefaultReviewThreshold = 0.35;

        private enum Field { Title, Series, Overview, Genre }

        private sealed record Rule(Field Field, Regex Pattern, double Weight, string Label, string? OnlyType = null);

        private static Regex R(string pattern) => new(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled, TimeSpan.FromMilliseconds(200));

        // Weights: title strong 1.0, title medium 0.6, overview strong 0.7, overview medium 0.35, overview weak 0.1, series strong 0.5, series medium 0.25.
        private static readonly Dictionary<string, (string Strong, string Medium, string Weak, int[]? AirMonthDayStartEnd)> Terms = new()
        {
            ["christmas"] = (
                @"\bchristmas|\bxmas\b|\bsanta claus\b|\bmrs\.? claus\b|\bnativity\b|\byuletide\b|\bbethlehem\b|\bgrinch\b|\bscrooge\b|\bnutcracker\b",
                @"\bsanta\b(?!\s+(barbara|monica|clarita|fe|ana|cruz|rosa|maria|clara|paula|barbra|carla)\b)|\bnorth pole\b|\breindeer\b|\belf\b|\belves\b|\bfrosty\b|\brudolph\b|\bst\.? nick|\bsleigh\b|\bmistletoe\b|\bcarol(s|ing)?\b",
                @"\bholiday\b|\bholidays\b|\bsnowman\b|\bwinter wonderland\b|\bgifts?\b",
                new[] { 1201, 1226 }),
            ["halloween"] = (
                @"\bhalloween|\btrick[- ]or[- ]treat|\bsamhain\b|\bjack[- ]o['’-]?lantern",
                @"\bhaunted\b|\bwitch(es)?\b|\bvampires?\b|\bwerewol(f|ves)\b|\bzombies?\b|\bpumpkins?\b|\bghosts?\b|\bmonsters?\b|\bcostume party\b|\bseance\b|\bspooky\b|\bcreepy\b",
                @"\bscary\b|\bhorror\b|\bnightmare\b|\bterrifying\b|\bmacabre\b",
                new[] { 1015, 1031 }),
            ["thanksgiving"] = (
                @"\bthanksgiving\b|\bturkey day\b",
                @"\bpilgrims?\b|\bmayflower\b|\bcornucopia\b|\bturkey\b|\bgiving thanks\b",
                @"\bharvest\b|\bfamily dinner\b|\bfeast\b",
                new[] { 1115, 1130 }),
        };

        private static readonly Dictionary<string, List<Rule>> Rules = Build();

        private static Dictionary<string, List<Rule>> Build()
        {
            var all = new Dictionary<string, List<Rule>>();
            foreach (var (key, t) in Terms)
            {
                var strong = R(t.Strong);
                var medium = R(t.Medium);
                var weak = R(t.Weak);
                var rules = new List<Rule>
                {
                    new(Field.Title, strong, 1.0, "title: strong term"),
                    new(Field.Title, medium, 0.6, "title: related term"),
                    new(Field.Series, strong, 0.5, "series name: strong term"),
                    new(Field.Series, medium, 0.25, "series name: related term"),
                    new(Field.Overview, strong, 0.7, "overview: strong term"),
                    new(Field.Overview, medium, 0.35, "overview: related term"),
                    new(Field.Overview, weak, 0.1, "overview: weak hint"),
                };
                all[key] = rules;
            }

            // Scary movies belong in the Halloween row (owner request): the Horror genre alone tags a movie; Thriller only nudges.
            all["halloween"].Add(new Rule(Field.Genre, R(@"^horror$"), 0.7, "genre: horror", "Movie"));
            all["halloween"].Add(new Rule(Field.Genre, R(@"^thriller$"), 0.2, "genre: thriller", "Movie"));
            return all;
        }

        /// <summary>Holiday keys the classifier has rules for.</summary>
        public static IReadOnlyCollection<string> KnownHolidays => Rules.Keys;

        /// <summary>Scores <paramref name="item"/> for one holiday key. Unknown keys return None.</summary>
        /// <param name="airWindow">
        /// The owner's configured dates for this holiday. An episode that first aired inside them (in the year it aired) gets the small
        /// "aired during the holiday weeks" boost. When null, a built-in default range for the holiday is used instead.
        /// </param>
        public static Classification Classify(ItemFacts item, string holidayKey, double tagThreshold = DefaultTagThreshold, double reviewThreshold = DefaultReviewThreshold, HolidayWindow? airWindow = null)
        {
            if (!Rules.TryGetValue(holidayKey, out var rules))
            {
                return new Classification(holidayKey, Decision.None, 0, Array.Empty<string>());
            }

            var reasons = new List<string>();
            var miss = 1.0;
            void Add(double weight, string reason)
            {
                miss *= 1 - weight;
                reasons.Add(reason);
            }

            foreach (var rule in rules)
            {
                if (rule.OnlyType != null && !string.Equals(rule.OnlyType, item.Type, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                switch (rule.Field)
                {
                    case Field.Title:
                        Hit(rule, item.Name, Add);
                        break;
                    case Field.Series:
                        if (string.Equals(item.Type, "Episode", StringComparison.OrdinalIgnoreCase))
                        {
                            Hit(rule, item.SeriesName, Add);
                        }

                        break;
                    case Field.Overview:
                        Hit(rule, item.Overview, Add);
                        break;
                    case Field.Genre:
                        if (item.Genres.Any(g => Safe(rule.Pattern, g) != null))
                        {
                            Add(rule.Weight, rule.Label);
                        }

                        break;
                }
            }

            // TMDb keywords (movies only; TMDb has no episode keywords). An exact keyword name is strong evidence.
            if (item.Keywords is { Count: > 0 })
            {
                var hit = HolidayKeywords.For(holidayKey).FirstOrDefault(k => item.Keywords.Contains(k, StringComparer.OrdinalIgnoreCase));
                if (hit != null)
                {
                    Add(0.8, "tmdb keyword: " + hit);
                }
            }

            // Episodes that first aired inside the holiday's weeks only add a small supporting nudge.
            if (string.Equals(item.Type, "Episode", StringComparison.OrdinalIgnoreCase) && item.Premiere is DateTime p && reasons.Count > 0)
            {
                bool inSeason;
                if (airWindow != null)
                {
                    inSeason = airWindow.IsActive(p);
                }
                else
                {
                    var md = (p.Month * 100) + p.Day;
                    inSeason = Terms.TryGetValue(holidayKey, out var t) && t.AirMonthDayStartEnd is int[] w && md >= w[0] && md <= w[1];
                }

                if (inSeason)
                {
                    Add(0.25, "aired during the holiday weeks");
                }
            }

            var score = Math.Round(1 - miss, 3);
            var decision = score >= tagThreshold ? Decision.Tag : score >= reviewThreshold ? Decision.Review : Decision.None;
            return new Classification(holidayKey, decision, score, reasons);
        }

        /// <summary>
        /// Looks at one item's results for every holiday together. When the item is a sure match (Tag) for one holiday,
        /// a mere maybe (Review) for another holiday is dropped: an episode titled "Halloween" is a Halloween episode,
        /// whatever a stray word in its overview says about Christmas. Sure matches for several holidays all stay.
        /// </summary>
        public static Dictionary<string, Classification> BestFit(IReadOnlyDictionary<string, Classification> all)
        {
            var sure = all.Where(kv => kv.Value.Decision == Decision.Tag).Select(kv => kv.Key).ToList();
            var result = new Dictionary<string, Classification>();
            foreach (var kv in all)
            {
                var c = kv.Value;
                if (c.Decision == Decision.Review && sure.Count > 0)
                {
                    var reasons = c.Reasons.Concat(new[] { "not queued: a sure match for " + string.Join(", ", sure) }).ToList();
                    c = new Classification(c.HolidayKey, Decision.None, c.Score, reasons);
                }

                result[kv.Key] = c;
            }

            return result;
        }

        // Text rules are skipped for an empty field. A rule matches at most once per field.
        private static void Hit(Rule rule, string? text, Action<double, string> add)
        {
            // The matched word goes into the reason, e.g. overview: related term ("ghost"), so the owner can see what triggered it.
            var hit = string.IsNullOrWhiteSpace(text) ? null : Safe(rule.Pattern, text);
            if (hit != null)
            {
                add(rule.Weight, rule.Label + " (\"" + hit.Trim().ToLowerInvariant() + "\")");
            }
        }

        private static string? Safe(Regex pattern, string text)
        {
            try
            {
                var m = pattern.Match(text);
                return m.Success ? m.Value : null;
            }
            catch (RegexMatchTimeoutException)
            {
                return null;
            }
        }
    }
}
