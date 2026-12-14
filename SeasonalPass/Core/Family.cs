using System;
using System.Collections.Generic;
using System.Linq;

namespace SeasonalPass.Core
{
    /// <summary>Tag names. One holiday has an "everything" tag and a "-family" tag.</summary>
    public static class TagNames
    {
        public const string FamilySuffix = "-family";

        public static string Holiday(string prefix, string key) => prefix + key;

        public static string Family(string prefix, string key) => prefix + key + FamilySuffix;
    }

    /// <summary>The family-friendly rule, using Emby's own numeric rating levels so every country's rating system works.</summary>
    public static class FamilyRule
    {
        /// <param name="itemLevel">The item's rating level (inherited from its series for episodes), null when unrated.</param>
        /// <param name="maxLevel">Level of the configured family limit; null when Emby does not know that rating (nothing then qualifies).</param>
        public static bool IsFamilyFriendly(int? itemLevel, int? maxLevel, bool unratedIsFamily, IEnumerable<string> genres, bool excludeHorror)
        {
            if (maxLevel is null)
            {
                return false;
            }

            if (excludeHorror && genres.Any(g => string.Equals(g, "Horror", StringComparison.OrdinalIgnoreCase)))
            {
                return false;
            }

            return itemLevel is null ? unratedIsFamily : itemLevel.Value <= maxLevel.Value;
        }

        /// <summary>
        /// Family tag action. The family tag follows the holiday tag: wanted only while the item will carry the holiday tag
        /// and is family friendly. Only a family tag we added is ever removed.
        /// </summary>
        public static TagAction PlanFamilyTag(bool holidayTagWillBePresent, bool familyOk, bool hasFamilyTag, bool ours)
        {
            var want = holidayTagWillBePresent && familyOk;
            if (want && !hasFamilyTag)
            {
                return TagAction.Add;
            }

            return !want && hasFamilyTag && ours ? TagAction.Remove : TagAction.None;
        }

        /// <summary>Whether the holiday tag will be on the item after <paramref name="action"/> is applied.</summary>
        public static bool HolidayTagWillBePresent(bool hasTag, TagAction action)
            => action == TagAction.Add || (hasTag && action != TagAction.Remove);
    }
}
