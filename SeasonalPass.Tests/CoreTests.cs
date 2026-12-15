using System;
using System.Linq;
using SeasonalPass.Core;
using Xunit;

namespace SeasonalPass.Tests
{
    public class WindowTests
    {
        [Theory]
        [InlineData(2026, 4, 5)]
        [InlineData(2025, 4, 20)]
        [InlineData(2024, 3, 31)]
        [InlineData(2027, 3, 28)]
        public void EasterMatchesKnownDates(int year, int month, int day)
            => Assert.Equal(new DateTime(year, month, day), HolidayWindow.EasterSunday(year));

        [Fact]
        public void ThanksgivingIsFourthThursday()
        {
            Assert.Equal(new DateTime(2026, 11, 26), HolidayWindow.NthWeekdayOf(2026, 11, DayOfWeek.Thursday, 4));
            Assert.Equal(new DateTime(2025, 11, 27), HolidayWindow.NthWeekdayOf(2025, 11, DayOfWeek.Thursday, 4));
        }

        [Fact]
        public void LastWeekdayWorks()
            => Assert.Equal(new DateTime(2026, 5, 25), HolidayWindow.NthWeekdayOf(2026, 5, DayOfWeek.Monday, 5));

        [Fact]
        public void FixedWindowEdgesAreInclusive()
        {
            var w = new HolidayWindow { Kind = WindowKind.FixedDates, StartMonth = 10, StartDay = 1, EndMonth = 10, EndDay = 31 };
            Assert.False(w.IsActive(new DateTime(2026, 9, 30)));
            Assert.True(w.IsActive(new DateTime(2026, 10, 1)));
            Assert.True(w.IsActive(new DateTime(2026, 10, 31, 23, 59, 0)));
            Assert.False(w.IsActive(new DateTime(2026, 11, 1)));
        }

        [Fact]
        public void FixedWindowCanWrapTheYearEnd()
        {
            var w = new HolidayWindow { Kind = WindowKind.FixedDates, StartMonth = 12, StartDay = 20, EndMonth = 1, EndDay = 5 };
            Assert.True(w.IsActive(new DateTime(2026, 12, 25)));
            Assert.True(w.IsActive(new DateTime(2027, 1, 3)));
            Assert.False(w.IsActive(new DateTime(2027, 1, 6)));
            Assert.False(w.IsActive(new DateTime(2026, 12, 19)));
        }

        [Fact]
        public void ThanksgivingWindowIsPadded()
        {
            var t = Holiday.Defaults().Single(h => h.Key == "thanksgiving").Window;
            Assert.False(t.IsActive(new DateTime(2026, 11, 11)));
            Assert.True(t.IsActive(new DateTime(2026, 11, 12))); // 14 days before Nov 26
            Assert.True(t.IsActive(new DateTime(2026, 11, 29))); // 3 days after
            Assert.False(t.IsActive(new DateTime(2026, 11, 30)));
        }

        [Fact]
        public void EasterWindowAroundEaster()
        {
            var w = new HolidayWindow { Kind = WindowKind.Easter, DaysBefore = 7, DaysAfter = 1 };
            Assert.True(w.IsActive(new DateTime(2026, 3, 29)));
            Assert.True(w.IsActive(new DateTime(2026, 4, 6)));
            Assert.False(w.IsActive(new DateTime(2026, 4, 7)));
        }

        [Fact]
        public void NextRangeIsTheRunningWindowWhenInside()
        {
            var xmas = Holiday.Defaults().Single(h => h.Key == "christmas").Window;
            Assert.Equal((new DateTime(2026, 12, 1), new DateTime(2026, 12, 31)), xmas.NextRange(new DateTime(2026, 12, 14)));
            Assert.Equal((new DateTime(2026, 12, 1), new DateTime(2026, 12, 31)), xmas.NextRange(new DateTime(2026, 12, 31)));
        }

        [Fact]
        public void NextRangeIsTheUpcomingWindowWhenOutside()
        {
            var xmas = Holiday.Defaults().Single(h => h.Key == "christmas").Window;
            Assert.Equal((new DateTime(2026, 12, 1), new DateTime(2026, 12, 31)), xmas.NextRange(new DateTime(2026, 6, 1)));
            Assert.Equal((new DateTime(2027, 12, 1), new DateTime(2027, 12, 31)), xmas.NextRange(new DateTime(2027, 1, 2)));
        }

        [Fact]
        public void NextRangeHandlesWrapAndPaddedWindows()
        {
            var wrap = new HolidayWindow { Kind = WindowKind.FixedDates, StartMonth = 12, StartDay = 20, EndMonth = 1, EndDay = 5 };
            Assert.Equal((new DateTime(2026, 12, 20), new DateTime(2027, 1, 5)), wrap.NextRange(new DateTime(2027, 1, 3)));
            Assert.Equal((new DateTime(2026, 12, 20), new DateTime(2027, 1, 5)), wrap.NextRange(new DateTime(2026, 7, 1)));

            var thanks = Holiday.Defaults().Single(h => h.Key == "thanksgiving").Window;
            Assert.Equal((new DateTime(2026, 11, 12), new DateTime(2026, 11, 29)), thanks.NextRange(new DateTime(2026, 8, 1)));
            Assert.Equal((new DateTime(2027, 11, 11), new DateTime(2027, 11, 28)), thanks.NextRange(new DateTime(2026, 12, 14)));

            var easter = new HolidayWindow { Kind = WindowKind.Easter, DaysBefore = 7, DaysAfter = 1 };
            Assert.Equal((new DateTime(2026, 3, 29), new DateTime(2026, 4, 6)), easter.NextRange(new DateTime(2026, 1, 10)));
        }

        [Fact]
        public void RemoveDuplicatesKeepsTheLastCopyOfEachHoliday()
        {
            var list = Holiday.Defaults();
            var saved = Holiday.Defaults();
            saved[0].Enabled = false;                    // the saved Christmas was switched off
            list.AddRange(saved);                        // what the XML loader does on top of the defaults
            Holiday.RemoveDuplicates(list);
            Assert.Equal(3, list.Count);
            Assert.Equal(new[] { "christmas", "halloween", "thanksgiving" }, list.Select(h => h.Key).ToArray());
            Assert.False(list[0].Enabled);               // the saved copy won
            Holiday.RemoveDuplicates(list);              // idempotent
            Assert.Equal(3, list.Count);
        }

        [Fact]
        public void NextRangeAgreesWithIsActive()
        {
            foreach (var h in Holiday.Defaults())
            {
                for (var day = new DateTime(2026, 1, 1); day < new DateTime(2027, 6, 1); day = day.AddDays(7))
                {
                    var (start, end) = h.Window.NextRange(day);
                    Assert.True(end >= day);
                    Assert.Equal(day >= start, h.Window.IsActive(day));
                }
            }
        }
    }

    public class PlannerTests
    {
        private static readonly DateTime Dec = new(2026, 12, 14);

        [Fact]
        public void ChristmasInDecemberGivesTwoRowsByDefault()
        {
            var rows = RowPlanner.Desired(Holiday.Defaults(), Dec, _ => true);
            Assert.Equal(new[] { "Christmas Movies", "Christmas Episodes" }, rows.Select(r => r.Title).ToArray());
        }

        [Fact]
        public void OneRowLayoutGivesMixedRow()
        {
            var hs = Holiday.Defaults();
            hs.Single(h => h.Key == "christmas").Layout = RowLayout.OneRow;
            var rows = RowPlanner.Desired(hs, Dec, _ => true);
            Assert.Single(rows);
            Assert.Equal(new[] { "Movie", "Episode" }, rows[0].ItemTypes);
        }

        [Fact]
        public void NoTagMeansNoRow()
            => Assert.Empty(RowPlanner.Desired(Holiday.Defaults(), Dec, _ => false));

        [Fact]
        public void DisabledHolidayIsSkipped()
        {
            var hs = Holiday.Defaults();
            hs.Single(h => h.Key == "christmas").Enabled = false;
            Assert.Empty(RowPlanner.Desired(hs, Dec, _ => true));
        }

        [Fact]
        public void OutOfSeasonRowsAreRemovedAndNothingElseTouched()
        {
            var owned = new[] { new OwnedRow("s1", "halloween", "movies"), new OwnedRow("s2", "christmas", "movies" + RowOrder.Suffix(RowSort.Random, PlayedFilter.All)) };
            var desired = RowPlanner.Desired(Holiday.Defaults(), Dec, _ => true);
            var plan = RowPlanner.Diff(desired, owned);
            Assert.Equal(new[] { "s1" }, plan.ToRemove.Select(r => r.SectionId).ToArray());
            Assert.Equal(new[] { "episodes" + RowOrder.Suffix(RowSort.Random, PlayedFilter.All) }, plan.ToAdd.Select(r => r.Variant).ToArray());
        }

        [Fact]
        public void SteadyStateChangesNothing()
        {
            var desired = RowPlanner.Desired(Holiday.Defaults(), Dec, _ => true);
            var owned = desired.Select((d, i) => new OwnedRow("s" + i, d.HolidayKey, d.Variant)).ToArray();
            var plan = RowPlanner.Diff(desired, owned);
            Assert.Empty(plan.ToAdd);
            Assert.Empty(plan.ToRemove);
        }
    }
}

namespace SeasonalPass.Tests
{
    public class FamilyTests
    {
        private static readonly string[] None = System.Array.Empty<string>();

        [Theory]
        [InlineData(5, 5, true)]
        [InlineData(3, 5, true)]
        [InlineData(7, 5, false)]
        public void RatingAtOrUnderLimitIsFamily(int item, int max, bool expected)
            => Xunit.Assert.Equal(expected, Core.FamilyRule.IsFamilyFriendly(item, max, false, None, true));

        [Fact]
        public void UnratedFollowsTheSetting()
        {
            Xunit.Assert.False(Core.FamilyRule.IsFamilyFriendly(null, 5, false, None, true));
            Xunit.Assert.True(Core.FamilyRule.IsFamilyFriendly(null, 5, true, None, true));
        }

        [Fact]
        public void UnknownLimitMeansNothingQualifies()
            => Xunit.Assert.False(Core.FamilyRule.IsFamilyFriendly(1, null, true, None, true));

        [Fact]
        public void HorrorIsExcludedUnlessAllowed()
        {
            Xunit.Assert.False(Core.FamilyRule.IsFamilyFriendly(3, 5, false, new[] { "horror" }, true));
            Xunit.Assert.True(Core.FamilyRule.IsFamilyFriendly(3, 5, false, new[] { "Horror" }, false));
        }

        [Fact]
        public void FamilyTagFollowsHolidayTag()
        {
            Xunit.Assert.Equal(Core.TagAction.Add, Core.FamilyRule.PlanFamilyTag(true, true, false, false));
            Xunit.Assert.Equal(Core.TagAction.None, Core.FamilyRule.PlanFamilyTag(true, false, false, false));
            Xunit.Assert.Equal(Core.TagAction.Remove, Core.FamilyRule.PlanFamilyTag(false, true, true, true));
            Xunit.Assert.Equal(Core.TagAction.Remove, Core.FamilyRule.PlanFamilyTag(true, false, true, true));
        }

        [Fact]
        public void ManualFamilyTagIsNeverRemoved()
            => Xunit.Assert.Equal(Core.TagAction.None, Core.FamilyRule.PlanFamilyTag(false, false, true, false));

        [Fact]
        public void HolidayTagPresenceAfterAction()
        {
            Xunit.Assert.True(Core.FamilyRule.HolidayTagWillBePresent(false, Core.TagAction.Add));
            Xunit.Assert.True(Core.FamilyRule.HolidayTagWillBePresent(true, Core.TagAction.None));
            Xunit.Assert.False(Core.FamilyRule.HolidayTagWillBePresent(true, Core.TagAction.Remove));
            Xunit.Assert.False(Core.FamilyRule.HolidayTagWillBePresent(false, Core.TagAction.None));
        }

        [Fact]
        public void FamilyRowsUseTheFamilyTagAndDifferentVariant()
        {
            var day = new System.DateTime(2026, 12, 14);
            var all = Core.RowPlanner.Desired(Core.Holiday.Defaults(), day, _ => true);
            var fam = Core.RowPlanner.Desired(Core.Holiday.Defaults(), day, _ => true, family: true);
            Xunit.Assert.Equal("christmas", all[0].TagKey);
            Xunit.Assert.Equal("christmas-family", fam[0].TagKey);
            Xunit.Assert.NotEqual(all[0].Variant, fam[0].Variant);
            // switching a user from Everything to FamilyOnly replaces their rows
            var owned = all.Select((d, i) => new Core.OwnedRow("s" + i, d.HolidayKey, d.Variant)).ToArray();
            var plan = Core.RowPlanner.Diff(fam, owned);
            Xunit.Assert.Equal(2, plan.ToAdd.Count);
            Xunit.Assert.Equal(2, plan.ToRemove.Count);
        }

        [Fact]
        public void FamilyRowNeedsTheFamilyTagToExist()
        {
            var day = new System.DateTime(2026, 12, 14);
            var rows = Core.RowPlanner.Desired(Core.Holiday.Defaults(), day, k => k == "christmas", family: true);
            Xunit.Assert.Empty(rows);
        }

        [Fact]
        public void HiddenLibrariesChangeTheVariantAndAreOrderIndependent()
        {
            var day = new System.DateTime(2026, 12, 14);
            var a = Core.RowPlanner.Desired(Core.Holiday.Defaults(), day, _ => true, false, new[] { "1", "2" });
            var b = Core.RowPlanner.Desired(Core.Holiday.Defaults(), day, _ => true, false, new[] { "2", "1" });
            var none = Core.RowPlanner.Desired(Core.Holiday.Defaults(), day, _ => true);
            Xunit.Assert.Equal(a[0].Variant, b[0].Variant);
            Xunit.Assert.NotEqual(a[0].Variant, none[0].Variant);
            Xunit.Assert.Equal(new[] { "1", "2" }, a[0].HiddenLibraryIds);
        }
    }
}
