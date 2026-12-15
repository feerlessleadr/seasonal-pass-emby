using System;
using System.Collections.Generic;

namespace SeasonalPass.Core
{
    /// <summary>Where the seasonal rows go among a person's other home-screen rows.</summary>
    public enum RowPlace
    {
        /// <summary>After everything else (where Emby puts a new row).</summary>
        End = 0,

        /// <summary>Near the top: right after My Media (nothing is ever placed above My Media).</summary>
        Top = 1,

        /// <summary>After the first N other rows, but never above My Media.</summary>
        After = 2,
    }

    /// <summary>Pure placement rule: no Emby types.</summary>
    public static class RowPlacer
    {
        /// <summary>
        /// The index to hand to Emby's MoveHomeSections so the seasonal rows (kept in their current order) sit together at the chosen place,
        /// or null when nothing needs to move. Emby's call treats the index as the final position when moving a row up, and as the position
        /// of the last moved row when moving down, so a downward move is given the start index plus the count minus one.
        /// </summary>
        public static int? NewIndex(IReadOnlyList<string> sectionIds, ISet<string> ours, RowPlace place, int rowsBefore, ISet<string>? mediaIds = null)
        {
            if (place == RowPlace.End)
            {
                return null;
            }

            var at = new List<int>();
            for (var i = 0; i < sectionIds.Count; i++)
            {
                if (ours.Contains(sectionIds[i]))
                {
                    at.Add(i);
                }
            }

            if (at.Count == 0)
            {
                return null;
            }

            var m = at.Count;
            var others = sectionIds.Count - m;
            // Nothing goes above My Media: the rows go right after it (or after the first N rows, whichever is later).
            var floor = 0;
            if (mediaIds != null)
            {
                var pos = 0;
                foreach (var id in sectionIds)
                {
                    if (ours.Contains(id))
                    {
                        continue;
                    }

                    if (mediaIds.Contains(id))
                    {
                        floor = pos + 1;
                        break;
                    }

                    pos++;
                }
            }

            var start = place == RowPlace.Top ? floor : Math.Max(floor, Math.Clamp(rowsBefore, 0, others));
            if (at[0] == start && at[m - 1] == start + m - 1)
            {
                return null;
            }

            return start > at[0] ? start + m - 1 : start;
        }
    }
}
