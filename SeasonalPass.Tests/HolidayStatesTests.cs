using SeasonalPass.Core;
using Xunit;

namespace SeasonalPass.Tests
{
    public class HolidayStatesTests
    {
        [Theory]
        // the owner's decision wins over everything the rules say
        [InlineData(ReviewStatus.Rejected, true, true, Decision.Tag, "Rejected")]
        [InlineData(ReviewStatus.Rejected, false, false, Decision.None, "Rejected")]
        [InlineData(ReviewStatus.Approved, false, false, Decision.None, "Approved")]
        [InlineData(ReviewStatus.Approved, true, true, Decision.Tag, "Approved")]
        // a tag somebody added by hand is left alone
        [InlineData(null, true, false, Decision.None, "Manual")]
        [InlineData(null, true, false, Decision.Tag, "Manual")]
        // what the rules say
        [InlineData(null, true, true, Decision.Tag, "Tagged")]
        [InlineData(null, false, false, Decision.Tag, "WillBeTagged")]
        [InlineData(null, false, false, Decision.Review, "Waiting")]
        [InlineData(ReviewStatus.Pending, false, false, Decision.Review, "Waiting")]
        [InlineData(ReviewStatus.Pending, false, false, Decision.None, "Outdated")]
        [InlineData(ReviewStatus.Pending, false, false, Decision.Tag, "Outdated")]
        [InlineData(null, false, false, Decision.None, "NoMatch")]
        public void StateFollowsDecisionThenTagThenRules(ReviewStatus? status, bool hasTag, bool ours, Decision decision, string expected)
            => Assert.Equal(expected, HolidayStates.StateOf(status, hasTag, ours, decision));
    }
}
