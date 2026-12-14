using System;
using System.Collections.Generic;

namespace SeasonalPass.Core
{
    public enum TagAction
    {
        None = 0,
        Add = 1,
        Remove = 2,
    }

    /// <summary>The outcome for one item and one holiday: what to do to the tag and what to do with the review queue.</summary>
    public sealed record TagOutcome(TagAction Action, bool Queue, bool DropPending, ReviewStatus? ExistingStatus);

    /// <summary>Pure decision table: classifier result + current state gives the action. No Emby types.</summary>
    public static class TagPlanner
    {
        /// <param name="decision">Classifier decision.</param>
        /// <param name="hasTag">The item already carries the holiday tag.</param>
        /// <param name="ours">Seasonal Pass added that tag (not the owner).</param>
        /// <param name="status">The owner's earlier review decision for this item and holiday, if any.</param>
        public static TagOutcome Plan(Decision decision, bool hasTag, bool ours, ReviewStatus? status)
        {
            if (status == ReviewStatus.Approved)
            {
                // The owner said yes: keep the tag on, whatever the rules say now.
                return new TagOutcome(hasTag ? TagAction.None : TagAction.Add, false, false, status);
            }

            if (status == ReviewStatus.Rejected)
            {
                // The owner said no: take our own tag off, never ask again, never touch a tag the owner added.
                return new TagOutcome(hasTag && ours ? TagAction.Remove : TagAction.None, false, false, status);
            }

            switch (decision)
            {
                case Decision.Tag:
                    return new TagOutcome(hasTag ? TagAction.None : TagAction.Add, false, true, status);
                case Decision.Review:
                    return new TagOutcome(hasTag && ours ? TagAction.Remove : TagAction.None, !hasTag || ours, false, status);
                default:
                    return new TagOutcome(hasTag && ours ? TagAction.Remove : TagAction.None, false, true, status);
            }
        }
    }
}
