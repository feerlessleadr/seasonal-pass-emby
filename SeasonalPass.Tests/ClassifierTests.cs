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
