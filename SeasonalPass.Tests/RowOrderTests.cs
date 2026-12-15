using System;
using System.Linq;
using SeasonalPass.Core;
using Xunit;

namespace SeasonalPass.Tests
{
    public class RowOrderTests
    {
        private static readonly DateTime Dec = new DateTime(2026, 12, 10);

        [Fact]
        public void RandomIsTheDefaultAndNeedsNoDirection()
        {
            var (by, order) = RowOrder.Fields(RowSort.Random);
            Assert.Equal(new[] { "Random" }, by);
            Assert.Equal("Ascending", order);
        }

        [Fact]
        public void EverySortHasFieldsAndAUniqueSuffix()
        {
            var all = Enum.GetValues<RowSort>();
            Assert.All(all, s => Assert.NotEmpty(RowOrder.Fields(s).SortBy));
            Assert.Equal(all.Length, all.Select(s => RowOrder.Suffix(s, PlayedFilter.All)).Distinct().Count());
        }

        [Theory]
        [InlineData(RowSort.NameAsc, "SortName", "Ascending")]
        [InlineData(RowSort.NameDesc, "SortName", "Descending")]
        [InlineData(RowSort.RecentlyAdded, "DateCreated", "Descending")]
        [InlineData(RowSort.NewestRelease, "PremiereDate", "Descending")]
        [InlineData(RowSort.HighestRated, "CommunityRating", "Descending")]
        [InlineData(RowSort.Shortest, "Runtime", "Ascending")]
        [InlineData(RowSort.ShowThenEpisode, "SeriesSortName", "Ascending")]
        public void SortMapsToEmbyFields(RowSort sort, string first, string direction)
        {
            var (by, order) = RowOrder.Fields(sort);
            Assert.Equal(first, by[0]);
            Assert.Equal(direction, order);
        }

        [Theory]
        [InlineData(RowSort.UnwatchedFirst, "Ascending")]
        [InlineData(RowSort.WatchedFirst, "Descending")]
        public void WatchedGroupsSortOnPlayCountThenShuffle(RowSort sort, string direction)
        {
            var (by, order) = RowOrder.Fields(sort);
            Assert.Equal(new[] { "PlayCount", "Random" }, by);
            Assert.Equal(direction, order);
        }

        [Fact]
        public void PlayedFilterMapsToIsPlayed()
        {
            Assert.Null(RowOrder.IsPlayed(PlayedFilter.All));
            Assert.False(RowOrder.IsPlayed(PlayedFilter.UnplayedOnly));
            Assert.True(RowOrder.IsPlayed(PlayedFilter.PlayedOnly));
        }

        [Fact]
        public void ChangingSortOrPlayedReplacesTheRow()
        {
            var a = RowPlanner.Desired(Holiday.Defaults(), Dec, _ => true);
            var b = RowPlanner.Desired(Holiday.Defaults(), Dec, _ => true, sort: RowSort.NameAsc);
            var c = RowPlanner.Desired(Holiday.Defaults(), Dec, _ => true, played: PlayedFilter.UnplayedOnly);
            Assert.NotEqual(a[0].Variant, b[0].Variant);
            Assert.NotEqual(a[0].Variant, c[0].Variant);
            var owned = a.Select((d, i) => new OwnedRow("s" + i, d.HolidayKey, d.Variant)).ToArray();
            var plan = RowPlanner.Diff(b, owned);
            Assert.Equal(owned.Length, plan.ToRemove.Count);
            Assert.Equal(b.Count, plan.ToAdd.Count);
        }

        [Fact]
        public void RowsCarryTheChoice()
        {
            var rows = RowPlanner.Desired(Holiday.Defaults(), Dec, _ => true, sort: RowSort.Longest, played: PlayedFilter.PlayedOnly);
            Assert.All(rows, r => { Assert.Equal(RowSort.Longest, r.Sort); Assert.Equal(PlayedFilter.PlayedOnly, r.Played); });
        }
    }
}
