using System;

namespace SeasonalPass.Core
{
    /// <summary>How a holiday's active window is defined.</summary>
    public enum WindowKind
    {
        /// <summary>A fixed calendar range, e.g. Oct 1 to Oct 31 (may wrap the year end).</summary>
        FixedDates = 0,

        /// <summary>The Nth weekday of a month (e.g. 4th Thursday of November), padded by days before and after.</summary>
        NthWeekday = 1,

        /// <summary>Western Easter Sunday, padded by days before and after.</summary>
        Easter = 2,
    }

    /// <summary>Describes when a holiday row is shown. Pure date logic, no server dependencies.</summary>
    public sealed class HolidayWindow
    {
        public WindowKind Kind { get; set; }

        // FixedDates
        public int StartMonth { get; set; }
        public int StartDay { get; set; }
        public int EndMonth { get; set; }
        public int EndDay { get; set; }

        // NthWeekday
        public int Month { get; set; }
        public DayOfWeek Weekday { get; set; }

        /// <summary>1..4 for first..fourth, 5 means the last such weekday in the month.</summary>
        public int Nth { get; set; }

        // NthWeekday and Easter padding
        public int DaysBefore { get; set; }
        public int DaysAfter { get; set; }

        /// <summary>Returns true when <paramref name="date"/> (local date, time ignored) is inside the window.</summary>
        public bool IsActive(DateTime date)
        {
            var d = date.Date;
            switch (Kind)
            {
                case WindowKind.FixedDates:
                    return InFixedRange(d);
                case WindowKind.NthWeekday:
                    return InAround(d, NthWeekdayOf(d.Year, Month, Weekday, Nth))
                        || InAround(d, NthWeekdayOf(d.Year - 1, Month, Weekday, Nth))
                        || InAround(d, NthWeekdayOf(d.Year + 1, Month, Weekday, Nth));
                case WindowKind.Easter:
                    return InAround(d, EasterSunday(d.Year))
                        || InAround(d, EasterSunday(d.Year - 1))
                        || InAround(d, EasterSunday(d.Year + 1));
                default:
                    return false;
            }
        }

        /// <summary>
        /// The window that is running on <paramref name="today"/>, or the next one to start (this year or the next).
        /// Returns inclusive first and last days. Used by the settings page to say "showing until Dec 31" or "next: Oct 1 to Oct 31".
        /// </summary>
        public (DateTime Start, DateTime End) NextRange(DateTime today)
        {
            var t = today.Date;
            var ranges = new System.Collections.Generic.List<(DateTime Start, DateTime End)>();
            for (var year = t.Year - 1; year <= t.Year + 1; year++)
            {
                switch (Kind)
                {
                    case WindowKind.FixedDates:
                        var start = new DateTime(year, StartMonth, Math.Min(StartDay, DateTime.DaysInMonth(year, StartMonth)));
                        var endYear = (StartMonth * 100) + StartDay <= (EndMonth * 100) + EndDay ? year : year + 1;
                        var end = new DateTime(endYear, EndMonth, Math.Min(EndDay, DateTime.DaysInMonth(endYear, EndMonth)));
                        ranges.Add((start, end));
                        break;
                    case WindowKind.NthWeekday:
                        var nth = NthWeekdayOf(year, Month, Weekday, Nth);
                        ranges.Add((nth.AddDays(-DaysBefore), nth.AddDays(DaysAfter)));
                        break;
                    case WindowKind.Easter:
                        var easter = EasterSunday(year);
                        ranges.Add((easter.AddDays(-DaysBefore), easter.AddDays(DaysAfter)));
                        break;
                }
            }

            ranges.Sort((a, b) => a.Start.CompareTo(b.Start));
            foreach (var r in ranges)
            {
                if (r.End >= t)
                {
                    return r;
                }
            }

            return (t, t);
        }

        private bool InAround(DateTime d, DateTime anchor)
            => d >= anchor.AddDays(-DaysBefore) && d <= anchor.AddDays(DaysAfter);

        private bool InFixedRange(DateTime d)
        {
            var key = (d.Month * 100) + d.Day;
            var start = (StartMonth * 100) + StartDay;
            var end = (EndMonth * 100) + EndDay;
            return start <= end ? key >= start && key <= end : key >= start || key <= end;
        }

        /// <summary>Nth (1..4) or last (5) occurrence of a weekday in a month.</summary>
        public static DateTime NthWeekdayOf(int year, int month, DayOfWeek weekday, int nth)
        {
            if (nth >= 5)
            {
                var last = new DateTime(year, month, DateTime.DaysInMonth(year, month));
                var back = ((int)last.DayOfWeek - (int)weekday + 7) % 7;
                return last.AddDays(-back);
            }

            var first = new DateTime(year, month, 1);
            var forward = ((int)weekday - (int)first.DayOfWeek + 7) % 7;
            return first.AddDays(forward + ((nth - 1) * 7));
        }

        /// <summary>Western (Gregorian) Easter Sunday, anonymous Gregorian algorithm.</summary>
        public static DateTime EasterSunday(int year)
        {
            var a = year % 19;
            var b = year / 100;
            var c = year % 100;
            var d = b / 4;
            var e = b % 4;
            var f = (b + 8) / 25;
            var g = (b - f + 1) / 3;
            var h = ((19 * a) + b - d - g + 15) % 30;
            var i = c / 4;
            var k = c % 4;
            var l = (32 + (2 * e) + (2 * i) - h - k) % 7;
            var m = (a + (11 * h) + (22 * l)) / 451;
            var month = (h + l - (7 * m) + 114) / 31;
            var day = ((h + l - (7 * m) + 114) % 31) + 1;
            return new DateTime(year, month, day);
        }
    }
}
