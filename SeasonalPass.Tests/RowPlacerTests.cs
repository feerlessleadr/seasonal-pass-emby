using System;
using System.Collections.Generic;
using System.Linq;
using SeasonalPass.Core;
using Xunit;

namespace SeasonalPass.Tests
{
    public class RowPlacerTests
    {
        // Emby's MoveHomeSections, as decompiled from 4.10.1.0, so the rule is checked against what it really does.
        private static List<string> EmbyMove(List<string> sections, string[] ids, int newIndex)
        {
            var array = sections.Where(i => ids.Contains(i, StringComparer.OrdinalIgnoreCase)).ToArray();
            if (array.Length == 0 || newIndex < 0 || newIndex > sections.Count - 1)
            {
                return sections;
            }

            var num = sections.IndexOf(array[0]);
            if (newIndex > num)
            {
                newIndex -= ids.Length;
                newIndex++;
            }

            var list = sections.Except(array).ToList();
            list.InsertRange(newIndex, array);
            return list;
        }

        private static string Apply(string rows, string ours, RowPlace place, int before)
        {
            var list = rows.Split(',').ToList();
            var set = ours.Split(',').ToHashSet();
            var ni = RowPlacer.NewIndex(list, set, place, before);
            return string.Join(",", ni == null ? list : EmbyMove(list, set.ToArray(), ni.Value));
        }

        [Theory]
        [InlineData("a,b,c,d,X,Y", "X,Y", RowPlace.Top, 0, "X,Y,a,b,c,d")]
        [InlineData("a,b,X,c,d,Y", "X,Y", RowPlace.Top, 0, "X,Y,a,b,c,d")]
        [InlineData("X,a,b,c,d,Y", "X,Y", RowPlace.After, 2, "a,b,X,Y,c,d")]
        [InlineData("a,b,c,d,X,Y", "X,Y", RowPlace.After, 2, "a,b,X,Y,c,d")]
        [InlineData("a,b,c,d,X,Y", "X,Y", RowPlace.After, 3, "a,b,c,X,Y,d")]
        [InlineData("a,b,X,c", "X", RowPlace.After, 99, "a,b,c,X")]
        [InlineData("a,b,c,X", "X", RowPlace.After, 0, "X,a,b,c")]
        [InlineData("X,a,b", "X", RowPlace.After, 1, "a,X,b")]
        [InlineData("a,X,Y,b", "X,Y", RowPlace.After, 1, "a,X,Y,b")]
        public void PutsTheRowsWhereAsked(string rows, string ours, RowPlace place, int before, string expected)
            => Assert.Equal(expected, Apply(rows, ours, place, before));

        [Fact]
        public void EndLeavesEverythingAlone() => Assert.Null(RowPlacer.NewIndex(new[] { "a", "X" }, new HashSet<string> { "X" }, RowPlace.End, 0));

        [Fact]
        public void RowsAlreadyInPlaceNeedNoMove() => Assert.Null(RowPlacer.NewIndex(new[] { "a", "X", "Y", "b" }, new HashSet<string> { "X", "Y" }, RowPlace.After, 1));

        [Fact]
        public void NoSeasonalRowsMeansNothingToDo() => Assert.Null(RowPlacer.NewIndex(new[] { "a", "b" }, new HashSet<string> { "X" }, RowPlace.Top, 0));
    }
}
