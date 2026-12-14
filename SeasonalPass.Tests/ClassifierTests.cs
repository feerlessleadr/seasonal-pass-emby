using System.Linq;
using System;
using SeasonalPass.Core;
using Xunit;

namespace SeasonalPass.Tests
{
    public class ClassifierTests
    {
        private static ItemFacts Movie(string name, string? overview = null, params string[] genres)
            => new("Movie", name, null, overview, genres, null);

        private static ItemFacts Episode(string name, string series, string? overview = null, DateTime? aired = null)
            => new("Episode", name, series, overview, Array.Empty<string>(), aired);

        [Fact]
        public void ChristmasInTitleTags()
            => Assert.Equal(Decision.Tag, Classifier.Classify(Movie("A Charlie Brown Christmas"), "christmas").Decision);

        [Fact]
        public void HalloweentownTagsForHalloween()
            => Assert.Equal(Decision.Tag, Classifier.Classify(Movie("Halloweentown"), "halloween").Decision);

        [Fact]
        public void EpisodeWithChristmasInTitleTags()
            => Assert.Equal(Decision.Tag, Classifier.Classify(Episode("The Christmas Episode", "Some Sitcom"), "christmas").Decision);

        [Fact]
        public void SantaBarbaraIsNotChristmas()
            => Assert.Equal(Decision.None, Classifier.Classify(Movie("Santa Barbara"), "christmas").Decision);

        [Fact]
        public void SantaAloneInTitleOnlyGoesToReview()
            => Assert.Equal(Decision.Review, Classifier.Classify(Movie("Santa Buddies"), "christmas").Decision);

        [Fact]
        public void ChristmasInOverviewTags()
            => Assert.Equal(Decision.Tag, Classifier.Classify(Episode("The Party", "Show", "The gang plans a Christmas party."), "christmas").Decision);

        [Fact]
        public void SeriesNameAloneIsNotEnoughForAnEpisode()
        {
            var c = Classifier.Classify(Episode("Episode 4", "Christmas Cookie Showdown"), "christmas");
            Assert.Equal(Decision.Review, c.Decision);
        }

        [Fact]
        public void SeriesNameDoesNotCountForMovies()
            => Assert.Equal(Decision.None, Classifier.Classify(new ItemFacts("Movie", "Plain", "Christmas Show", null, Array.Empty<string>(), null), "christmas").Decision);

        [Fact]
        public void HorrorMovieTagsForHalloween()
            => Assert.Equal(Decision.Tag, Classifier.Classify(Movie("The Thing", null, "Horror"), "halloween").Decision);

        [Fact]
        public void HorrorGenreDoesNotTagEpisodes()
            => Assert.Equal(Decision.None, Classifier.Classify(new ItemFacts("Episode", "Pilot", "Show", null, new[] { "Horror" }, null), "halloween").Decision);

        [Fact]
        public void GhostTitleAloneIsOnlyReview()
            => Assert.Equal(Decision.Review, Classifier.Classify(Movie("Ghost"), "halloween").Decision);

        [Fact]
        public void ThanksgivingEpisodeTags()
            => Assert.Equal(Decision.Tag, Classifier.Classify(Episode("Thanksgiving", "Friends"), "thanksgiving").Decision);

        [Fact]
        public void TurkeyAloneIsOnlyReview()
            => Assert.Equal(Decision.Review, Classifier.Classify(Movie("Turkey Hunt"), "thanksgiving").Decision);

        [Fact]
        public void AirDateAloneNeverCreatesEvidence()
            => Assert.Equal(Decision.None, Classifier.Classify(Episode("Pilot", "Show", "Nothing seasonal.", new DateTime(2020, 12, 10)), "christmas").Decision);

        private static System.Collections.Generic.Dictionary<string, Classification> AllHolidays(ItemFacts f)
            => Classifier.BestFit(new[] { "christmas", "halloween", "thanksgiving" }.ToDictionary(k => k, k => Classifier.Classify(f, k)));

        [Fact]
        public void ASureMatchForOneHolidayRulesOutAMaybeForAnother()
        {
            // titled Halloween, but the overview mentions an elf: a Halloween episode, not a Christmas candidate
            var all = AllHolidays(Episode("Halloween", "Last Man Standing", "The family argues about an elf on the shelf."));
            Assert.Equal(Decision.Tag, all["halloween"].Decision);
            Assert.Equal(Decision.None, all["christmas"].Decision);
            Assert.Contains(all["christmas"].Reasons, r => r.StartsWith("not queued: a sure match for halloween"));
        }

        [Fact]
        public void WithNoSureMatchTheMaybesStay()
        {
            var all = AllHolidays(Episode("The Party", "Show", "A ghost and an elf turn up."));
            Assert.Equal(Decision.Review, all["christmas"].Decision);
            Assert.Equal(Decision.Review, all["halloween"].Decision);
        }

        [Fact]
        public void SureMatchesForSeveralHolidaysAllStay()
        {
            var all = AllHolidays(Episode("Halloween and Christmas Special", "Show"));
            Assert.Equal(Decision.Tag, all["halloween"].Decision);
            Assert.Equal(Decision.Tag, all["christmas"].Decision);
        }

        [Fact]
        public void ReasonsNameTheWordThatMatched()
        {
            var c = Classifier.Classify(Episode("Episode 4", "Show", "A Ghost haunts the house."), "halloween");
            Assert.Contains("overview: related term (\"ghost\")", c.Reasons);
            var t = Classifier.Classify(Movie("The Christmas Party"), "christmas");
            Assert.Contains("title: strong term (\"christmas\")", t.Reasons);
        }

        private static double AirScore(DateTime aired, HolidayWindow? window)
            => Classifier.Classify(Episode("A Night With Santa", "Show", null, aired), "christmas", airWindow: window).Score;

        [Fact]
        public void AirBoostFollowsTheOwnersDates()
        {
            var plain = Classifier.Classify(Episode("A Night With Santa", "Show"), "christmas").Score;
            var wide = new HolidayWindow { Kind = WindowKind.FixedDates, StartMonth = 11, StartDay = 15, EndMonth = 1, EndDay = 6 };
            var narrow = new HolidayWindow { Kind = WindowKind.FixedDates, StartMonth = 12, StartDay = 20, EndMonth = 12, EndDay = 25 };
            Assert.True(AirScore(new DateTime(2020, 11, 20), wide) > plain);   // outside the built-in range, inside the owner's
            Assert.True(AirScore(new DateTime(2021, 1, 3), wide) > plain);     // the window wraps over New Year
            Assert.Equal(plain, AirScore(new DateTime(2020, 12, 10), narrow)); // inside the built-in range, outside the owner's
        }

        [Fact]
        public void AirBoostUsesTheDatesOfTheYearItAired()
        {
            var thanksgiving = new HolidayWindow { Kind = WindowKind.NthWeekday, Month = 11, Weekday = DayOfWeek.Thursday, Nth = 4, DaysBefore = 7, DaysAfter = 1 };
            var plain = Classifier.Classify(Episode("A Night With Santa", "Show"), "christmas").Score;
            Assert.True(AirScore(new DateTime(2020, 11, 24), thanksgiving) > plain);  // 2020: the fourth Thursday was Nov 26
            Assert.Equal(plain, AirScore(new DateTime(2020, 11, 10), thanksgiving));
        }

        [Fact]
        public void BuiltInDatesAreUsedWhenNoWindowIsGiven()
        {
            var plain = Classifier.Classify(Episode("A Night With Santa", "Show"), "christmas").Score;
            Assert.True(AirScore(new DateTime(2020, 12, 10), null) > plain);
        }

        [Fact]
        public void AirDateNudgesRelatedTermIntoReviewToTag()
        {
            var plain = Classifier.Classify(Episode("A Night With Santa", "Show"), "christmas");
            var aired = Classifier.Classify(Episode("A Night With Santa", "Show", null, new DateTime(2020, 12, 10)), "christmas");
            Assert.True(aired.Score > plain.Score);
        }

        [Fact]
        public void UnknownHolidayIsNone()
            => Assert.Equal(Decision.None, Classifier.Classify(Movie("Christmas"), "arbor-day").Decision);

        [Fact]
        public void ThresholdsAreConfigurable()
        {
            var strict = Classifier.Classify(Episode("The Party", "Show", "A Christmas party."), "christmas", tagThreshold: 0.9);
            Assert.Equal(Decision.Review, strict.Decision);
        }

        [Fact]
        public void NoTextMeansNoDecision()
            => Assert.Equal(Decision.None, Classifier.Classify(new ItemFacts("Movie", "", null, null, Array.Empty<string>(), null), "christmas").Decision);

        [Fact]
        public void EveryShippedHolidayHasRules()
        {
            foreach (var h in Holiday.Defaults())
            {
                Assert.Contains(h.Key, Classifier.KnownHolidays);
            }
        }
    }
}
