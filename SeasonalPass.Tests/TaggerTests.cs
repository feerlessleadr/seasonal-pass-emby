using System;
using System.IO;
using System.Linq;
using SeasonalPass.Core;
using Xunit;

namespace SeasonalPass.Tests
{
    public class TagPlannerTests
    {
        [Fact]
        public void StrongMatchAddsTag()
            => Assert.Equal(TagAction.Add, TagPlanner.Plan(Decision.Tag, false, false, null).Action);

        [Fact]
        public void StrongMatchAlreadyTaggedDoesNothing()
            => Assert.Equal(TagAction.None, TagPlanner.Plan(Decision.Tag, true, true, null).Action);

        [Fact]
        public void ReviewQueuesAndLeavesNoTag()
        {
            var o = TagPlanner.Plan(Decision.Review, false, false, null);
            Assert.True(o.Queue);
            Assert.Equal(TagAction.None, o.Action);
        }

        [Fact]
        public void ReviewRemovesOnlyOurOwnTag()
        {
            Assert.Equal(TagAction.Remove, TagPlanner.Plan(Decision.Review, true, true, null).Action);
            var manual = TagPlanner.Plan(Decision.Review, true, false, null);
            Assert.Equal(TagAction.None, manual.Action);
            Assert.False(manual.Queue);
        }

        [Fact]
        public void NoEvidenceNeverRemovesAManualTag()
            => Assert.Equal(TagAction.None, TagPlanner.Plan(Decision.None, true, false, null).Action);

        [Fact]
        public void NoEvidenceRemovesOurOldTag()
        {
            var o = TagPlanner.Plan(Decision.None, true, true, null);
            Assert.Equal(TagAction.Remove, o.Action);
            Assert.True(o.DropPending);
        }

        [Fact]
        public void ApprovedKeepsTagEvenWithNoEvidence()
        {
            Assert.Equal(TagAction.Add, TagPlanner.Plan(Decision.None, false, false, ReviewStatus.Approved).Action);
            Assert.Equal(TagAction.None, TagPlanner.Plan(Decision.None, true, true, ReviewStatus.Approved).Action);
        }

        [Fact]
        public void RejectedNeverTagsAndNeverQueues()
        {
            var o = TagPlanner.Plan(Decision.Tag, false, false, ReviewStatus.Rejected);
            Assert.Equal(TagAction.None, o.Action);
            Assert.False(o.Queue);
            Assert.Equal(TagAction.Remove, TagPlanner.Plan(Decision.Tag, true, true, ReviewStatus.Rejected).Action);
            Assert.Equal(TagAction.None, TagPlanner.Plan(Decision.Tag, true, false, ReviewStatus.Rejected).Action);
        }
    }

    public class StoreTests : IDisposable
    {
        private readonly string _dir = Path.Combine(Path.GetTempPath(), "sp-tests-" + Guid.NewGuid().ToString("N"));

        public void Dispose()
        {
            if (Directory.Exists(_dir))
            {
                Directory.Delete(_dir, true);
            }
        }

        [Fact]
        public void LedgerRoundTripsAndForgets()
        {
            var l = new TagLedger(_dir);
            l.Add(5, "holiday-christmas");
            l.Add(5, "HOLIDAY-CHRISTMAS");
            Assert.Equal(1, l.Count);
            l.Save();
            var again = new TagLedger(_dir);
            Assert.True(again.Owns(5, "holiday-christmas"));
            again.Remove(5, "holiday-christmas");
            Assert.False(again.Owns(5, "holiday-christmas"));
            Assert.Equal(0, again.Count);
        }

        [Fact]
        public void QueueKeepsOwnerDecisionsWhenRescanned()
        {
            var q = new ReviewQueue(_dir);
            q.Upsert(new ReviewEntry { ItemId = 1, Holiday = "christmas", Name = "A", Score = 0.4 });
            Assert.True(q.Decide(1, "christmas", true));
            q.Upsert(new ReviewEntry { ItemId = 1, Holiday = "christmas", Name = "A", Score = 0.9 });
            Assert.Equal(ReviewStatus.Approved, q.Find(1, "christmas")!.Status);
            Assert.Equal(0.4, q.Find(1, "christmas")!.Score);
            q.DropPending(1, "christmas");
            Assert.NotNull(q.Find(1, "christmas"));
        }

        [Fact]
        public void ResetPutsADecidedEntryBackToPending()
        {
            var q = new ReviewQueue(_dir);
            q.Upsert(new ReviewEntry { ItemId = 1, Holiday = "christmas", Name = "A", Score = 0.4 });
            q.Decide(1, "christmas", false);
            Assert.Equal(ReviewStatus.Rejected, q.Find(1, "christmas")!.Status);
            Assert.True(q.Reset(1, "christmas"));
            Assert.Equal(ReviewStatus.Pending, q.Find(1, "christmas")!.Status);
            Assert.False(q.Reset(9, "christmas"));
        }

        [Fact]
        public void QueueSurvivesRestartAndListsByScore()
        {
            var q = new ReviewQueue(_dir);
            q.Upsert(new ReviewEntry { ItemId = 1, Holiday = "christmas", Name = "Low", Score = 0.4 });
            q.Upsert(new ReviewEntry { ItemId = 2, Holiday = "christmas", Name = "High", Score = 0.6 });
            q.Save();
            var again = new ReviewQueue(_dir).List(ReviewStatus.Pending);
            Assert.Equal(new[] { "High", "Low" }, again.Select(e => e.Name).ToArray());
        }

        [Fact]
        public void DecideUnknownEntryReturnsFalse()
            => Assert.False(new ReviewQueue(_dir).Decide(9, "christmas", true));

        [Fact]
        public void CorruptFileStartsEmpty()
        {
            Directory.CreateDirectory(_dir);
            File.WriteAllText(Path.Combine(_dir, "SeasonalPass.review.json"), "{ not json");
            Assert.Empty(new ReviewQueue(_dir).List(null));
        }
    }
}

namespace SeasonalPass.Tests
{
    public class QueuePagingTests : System.IDisposable
    {
        private readonly string _dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "sp-tests-" + System.Guid.NewGuid().ToString("N"));

        public void Dispose()
        {
            if (System.IO.Directory.Exists(_dir))
            {
                System.IO.Directory.Delete(_dir, true);
            }
        }

        [Fact]
        public void PageReturnsSliceAndTotal()
        {
            var q = new ReviewQueue(_dir);
            for (var i = 1; i <= 7; i++)
            {
                q.Upsert(new ReviewEntry { ItemId = i, Holiday = i % 2 == 0 ? "christmas" : "halloween", Name = "N" + i, Score = i / 10.0 });
            }

            var (items, total) = q.Page(ReviewStatus.Pending, null, 2, 3);
            Assert.Equal(7, total);
            Assert.Equal(new[] { "N5", "N4", "N3" }, items.Select(e => e.Name).ToArray());
            var (only, t2) = q.Page(ReviewStatus.Pending, "christmas", 0, 50);
            Assert.Equal(3, t2);
            Assert.All(only, e => Assert.Equal("christmas", e.Holiday));
        }

        [Fact]
        public void PageClampsBadInput()
        {
            var q = new ReviewQueue(_dir);
            q.Upsert(new ReviewEntry { ItemId = 1, Holiday = "christmas", Name = "A", Score = 0.5 });
            var (items, total) = q.Page(null, null, -5, 0);
            Assert.Equal(1, total);
            Assert.Single(items);
        }
    }
}
