using System;
using System.Collections.Generic;
using System.Linq;

namespace SeasonalPass.Core
{
    /// <summary>A row Seasonal Pass wants on a user's home screen.</summary>
    /// <param name="TagKey">The tag suffix the row filters by: "christmas" or "christmas-family".</param>
    public sealed record DesiredRow(string HolidayKey, string Variant, string Title, string[] ItemTypes, string TagKey = "", string[]? HiddenLibraryIds = null, RowSort Sort = RowSort.Random, PlayedFilter Played = PlayedFilter.All);

    /// <summary>A row Seasonal Pass created earlier (from the journal), identified by its section id.</summary>
    public sealed record OwnedRow(string SectionId, string HolidayKey, string Variant);

    /// <summary>What to change: sections to add and section ids to delete.</summary>
    public sealed record RowPlan(IReadOnlyList<DesiredRow> ToAdd, IReadOnlyList<OwnedRow> ToRemove);

    /// <summary>Pure planner: decides which rows should exist today and diffs against what we own.</summary>
    public static class RowPlanner
    {
        /// <summary>
        /// Rows wanted for <paramref name="today"/>. A holiday whose tag does not exist yet is skipped via
        /// <paramref name="hasTag"/> so we never show an empty row. The variant carries the family flag and a short hash
        /// of the hidden libraries, so changing either replaces the row.
        /// </summary>
        public static List<DesiredRow> Desired(IEnumerable<Holiday> holidays, DateTime today, Func<string, bool> hasTag, bool family = false, IReadOnlyCollection<string>? hiddenLibraryIds = null, RowSort sort = RowSort.Random, PlayedFilter played = PlayedFilter.All)
        {
            var hidden = (hiddenLibraryIds ?? Array.Empty<string>()).OrderBy(x => x, StringComparer.Ordinal).ToArray();
            var suffix = (family ? TagNames.FamilySuffix : string.Empty) + (hidden.Length > 0 ? "-x" + ShortHash(hidden) : string.Empty) + RowOrder.Suffix(sort, played);
            var rows = new List<DesiredRow>();
            foreach (var h in holidays.Where(x => x.Enabled && x.Window.IsActive(today)))
            {
                var tagKey = family ? h.Key + TagNames.FamilySuffix : h.Key;
                if (!hasTag(tagKey))
                {
                    continue;
                }

                if (h.Layout == RowLayout.OneRow)
                {
                    rows.Add(new DesiredRow(h.Key, "mixed" + suffix, h.DisplayName, new[] { "Movie", "Episode" }, tagKey, hidden, sort, played));
                }
                else
                {
                    rows.Add(new DesiredRow(h.Key, "movies" + suffix, h.DisplayName + " Movies", new[] { "Movie" }, tagKey, hidden, sort, played));
                    rows.Add(new DesiredRow(h.Key, "episodes" + suffix, h.DisplayName + " Episodes", new[] { "Episode" }, tagKey, hidden, sort, played));
                }
            }

            return rows;
        }

        /// <summary>Diff: add what is wanted but not owned; remove what is owned but no longer wanted.</summary>
        public static RowPlan Diff(IReadOnlyCollection<DesiredRow> desired, IReadOnlyCollection<OwnedRow> owned)
        {
            var toAdd = desired.Where(d => !owned.Any(o => o.HolidayKey == d.HolidayKey && o.Variant == d.Variant)).ToList();
            var toRemove = owned.Where(o => !desired.Any(d => d.HolidayKey == o.HolidayKey && d.Variant == o.Variant)).ToList();
            return new RowPlan(toAdd, toRemove);
        }

        private static string ShortHash(IEnumerable<string> parts)
        {
            // FNV-1a: stable across runs (string.GetHashCode is not).
            var h = 2166136261u;
            foreach (var c in string.Join(",", parts))
            {
                h = (h ^ c) * 16777619u;
            }

            return h.ToString("x8");
        }
    }
}
