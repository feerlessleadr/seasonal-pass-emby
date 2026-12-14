namespace SeasonalPass.Core
{
    /// <summary>
    /// What is going on with one holiday tag on one title, in words the Review tab shows. Pure: no Emby types.
    /// </summary>
    public static class HolidayStates
    {
        public const string Rejected = "Rejected";       // you said no: our tag is taken off and it is never asked again
        public const string Approved = "Approved";       // you said yes: the tag is kept on
        public const string Manual = "Manual";           // someone added the tag by hand: left alone
        public const string Tagged = "Tagged";           // a sure match that carries the tag
        public const string WillBeTagged = "WillBeTagged"; // a sure match whose tag is added at the next scan
        public const string Waiting = "Waiting";         // a maybe, waiting for you
        public const string NoMatch = "NoMatch";
        public const string Outdated = "Outdated";       // still listed for review, but the current rules no longer call it a maybe (clears on a re-scan)

        public static string StateOf(ReviewStatus? status, bool hasTag, bool ours, Decision decision)
        {
            if (status == ReviewStatus.Rejected)
            {
                return Rejected;
            }

            if (status == ReviewStatus.Approved)
            {
                return Approved;
            }

            if (hasTag && !ours)
            {
                return Manual;
            }

            if (status == ReviewStatus.Pending && decision != Decision.Review)
            {
                return Outdated;
            }

            return decision switch
            {
                Decision.Tag => hasTag ? Tagged : WillBeTagged,
                Decision.Review => Waiting,
                _ => NoMatch,
            };
        }
    }
}
