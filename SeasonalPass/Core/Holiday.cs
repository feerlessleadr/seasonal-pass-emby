using System;
using System.Collections.Generic;

namespace SeasonalPass.Core
{
    /// <summary>How a holiday appears on the home screen.</summary>
    public enum RowLayout
    {
        /// <summary>Separate Movies row and Episodes row (default).</summary>
        TwoRows = 0,

        /// <summary>One mixed row of movies and episodes.</summary>
        OneRow = 1,
    }

    /// <summary>One holiday: its tag, window and layout.</summary>
    public sealed class Holiday
    {
        /// <summary>Stable key, e.g. "christmas". Used in tag and journal names; never change once shipped.</summary>
        public string Key { get; set; } = string.Empty;

        public string DisplayName { get; set; } = string.Empty;

        public bool Enabled { get; set; } = true;

        public RowLayout Layout { get; set; } = RowLayout.TwoRows;

        public HolidayWindow Window { get; set; } = new HolidayWindow();

        /// <summary>
        /// Removes repeated holidays in place, keeping the LAST one per key (the saved copy beats the default).
        /// Emby's XML loader adds saved items to a list that already holds the defaults, so without this every load doubles it.
        /// </summary>
        public static void RemoveDuplicates(List<Holiday> list)
        {
            if (list == null || list.Count < 2) { return; }
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var i = list.Count - 1; i >= 0; i--)
            {
                if (list[i] == null || !seen.Add(list[i].Key ?? string.Empty)) { list.RemoveAt(i); }
            }
        }

        /// <summary>The defaults shipped with Phase 1: Christmas, Halloween, Thanksgiving.</summary>
        public static List<Holiday> Defaults() => new()
        {
            new Holiday
            {
                Key = "christmas",
                DisplayName = "Christmas",
                Window = new HolidayWindow { Kind = WindowKind.FixedDates, StartMonth = 12, StartDay = 1, EndMonth = 12, EndDay = 31 },
            },
            new Holiday
            {
                Key = "halloween",
                DisplayName = "Halloween",
                Window = new HolidayWindow { Kind = WindowKind.FixedDates, StartMonth = 10, StartDay = 1, EndMonth = 10, EndDay = 31 },
            },
            new Holiday
            {
                Key = "thanksgiving",
                DisplayName = "Thanksgiving",
                Window = new HolidayWindow { Kind = WindowKind.NthWeekday, Month = 11, Weekday = DayOfWeek.Thursday, Nth = 4, DaysBefore = 14, DaysAfter = 3 },
            },
        };
    }
}
