using System;
using System.Collections.Generic;

namespace SeasonalPass.Core
{
    /// <summary>How the titles inside a seasonal row are ordered.</summary>
    public enum RowSort
    {
        Random = 0,
        NameAsc = 1,
        NameDesc = 2,
        RecentlyAdded = 3,
        OldestAdded = 4,
        NewestRelease = 5,
        OldestRelease = 6,
        HighestRated = 7,
        Shortest = 8,
        Longest = 9,
        ShowThenEpisode = 10,
        UnwatchedFirst = 12,
        WatchedFirst = 13,
    }

    /// <summary>Whether a row shows watched titles.</summary>
    public enum PlayedFilter
    {
        All = 0,
        UnplayedOnly = 1,
        PlayedOnly = 2,
    }

    /// <summary>Maps the sort choice to the Emby sort fields. Pure, so it can be tested without a server.</summary>
    public static class RowOrder
    {
        /// <summary>Emby sort fields and direction for a choice.</summary>
        public static (string[] SortBy, string Order) Fields(RowSort sort) => sort switch
        {
            RowSort.NameAsc => (new[] { "SortName" }, "Ascending"),
            RowSort.NameDesc => (new[] { "SortName" }, "Descending"),
            RowSort.RecentlyAdded => (new[] { "DateCreated", "SortName" }, "Descending"),
            RowSort.OldestAdded => (new[] { "DateCreated", "SortName" }, "Ascending"),
            RowSort.NewestRelease => (new[] { "PremiereDate", "SortName" }, "Descending"),
            RowSort.OldestRelease => (new[] { "PremiereDate", "SortName" }, "Ascending"),
            RowSort.HighestRated => (new[] { "CommunityRating", "SortName" }, "Descending"),
            RowSort.Shortest => (new[] { "Runtime", "SortName" }, "Ascending"),
            RowSort.Longest => (new[] { "Runtime", "SortName" }, "Descending"),
            RowSort.ShowThenEpisode => (new[] { "SeriesSortName", "ParentIndexNumber", "IndexNumber", "SortName" }, "Ascending"),
            RowSort.UnwatchedFirst => (new[] { "PlayCount", "Random" }, "Ascending"),
            RowSort.WatchedFirst => (new[] { "PlayCount", "Random" }, "Descending"),
            _ => (new[] { "Random" }, "Ascending"),
        };

        /// <summary>Part of the row variant, so changing the order or the played filter replaces the row.</summary>
        public static string Suffix(RowSort sort, PlayedFilter played)
            => "-o" + (int)sort + (played == PlayedFilter.All ? string.Empty : "p" + (int)played);

        /// <summary>The IsPlayed filter for Emby: null shows everything.</summary>
        public static bool? IsPlayed(PlayedFilter played) => played switch
        {
            PlayedFilter.UnplayedOnly => false,
            PlayedFilter.PlayedOnly => true,
            _ => (bool?)null,
        };
    }
}
