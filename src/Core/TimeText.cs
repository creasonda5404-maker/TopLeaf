using System;
using System.Globalization;

namespace TopLeaf.Core
{
    /// <summary>
    /// Clock and calendar text. The app always derives local time from UTC through a TimeZoneInfo, so daylight-saving
    /// changes and time-zone switches show the correct wall-clock time on the very next tick.
    /// </summary>
    public static class TimeText
    {
        public static DateTime ToLocal(DateTime utc, TimeZoneInfo tz)
        {
            return TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), tz);
        }

        /// <summary>"9:41", "21:41", "9:41 PM" or with seconds "9:41:07".</summary>
        public static string Time(DateTime local, bool use24h, bool seconds, bool amPm, CultureInfo c)
        {
            string f;
            if (use24h) f = seconds ? "H:mm:ss" : "H:mm";
            else f = seconds ? "h:mm:ss" : "h:mm";
            string s = local.ToString(f, c);
            if (!use24h && amPm)
            {
                string d = local.Hour < 12 ? c.DateTimeFormat.AMDesignator : c.DateTimeFormat.PMDesignator;
                if (string.IsNullOrEmpty(d)) d = local.Hour < 12 ? "AM" : "PM";
                s += " " + d;
            }
            return s;
        }

        /// <summary>Short day and date in the culture's own order: "Sat Nov 14" (en-US), "Sat 14 Nov" (en-GB).</summary>
        public static string Date(DateTime local, CultureInfo c)
        {
            string md = c.DateTimeFormat.MonthDayPattern ?? "MMMM d";
            md = md.Replace("MMMM", "MMM");
            if (!md.Contains("MMM")) md = "MMM d";
            return local.ToString("ddd", c) + " " + local.ToString(md, c);
        }

        /// <summary>Long form for the calendar header and accessibility: "Saturday, November 14, 2026".</summary>
        public static string LongDate(DateTime local, CultureInfo c)
        {
            return local.ToString(c.DateTimeFormat.LongDatePattern, c);
        }

        /// <summary>Delay until just after the next whole second/minute (in real elapsed time, so DST jumps cannot stall it).</summary>
        public static TimeSpan UntilNextTick(DateTime utcNow, bool seconds)
        {
            long unit = seconds ? TimeSpan.TicksPerSecond : TimeSpan.TicksPerMinute;
            long rem = unit - (utcNow.Ticks % unit);
            // UTC offsets are whole minutes everywhere today except a few historic zones; local minute boundaries
            // therefore coincide with UTC minute boundaries for every zone with a :00/:15/:30/:45 offset.
            return TimeSpan.FromTicks(rem) + TimeSpan.FromMilliseconds(20);
        }

        /// <summary>6 x 7 grid of dates for a month view, starting on the culture's first day of the week.</summary>
        public static DateTime[,] MonthGrid(int year, int month, DayOfWeek firstDay)
        {
            var first = new DateTime(year, month, 1);
            int offset = ((int)first.DayOfWeek - (int)firstDay + 7) % 7;
            DateTime start = first.AddDays(-offset);
            var g = new DateTime[6, 7];
            for (int r = 0; r < 6; r++)
                for (int col = 0; col < 7; col++)
                    g[r, col] = start.AddDays((double)(r * 7 + col));
            return g;
        }

        /// <summary>Narrow weekday headers in grid order ("M T W T F S S" for Monday-first cultures).</summary>
        public static string[] WeekdayHeaders(DayOfWeek firstDay, CultureInfo c)
        {
            var r = new string[7];
            for (int i = 0; i < 7; i++)
            {
                string n = c.DateTimeFormat.ShortestDayNames[((int)firstDay + i) % 7];
                r[i] = string.IsNullOrEmpty(n) ? c.DateTimeFormat.AbbreviatedDayNames[((int)firstDay + i) % 7] : n;
            }
            return r;
        }

        public static string MonthTitle(int year, int month, CultureInfo c)
        {
            return new DateTime(year, month, 1).ToString(c.DateTimeFormat.YearMonthPattern, c);
        }

        /// <summary>ISO-8601 week number (used for the optional week label in the calendar).</summary>
        public static int IsoWeek(DateTime d)
        {
            DayOfWeek day = CultureInfo.InvariantCulture.Calendar.GetDayOfWeek(d);
            if (day >= DayOfWeek.Monday && day <= DayOfWeek.Wednesday) d = d.AddDays(3);
            return CultureInfo.InvariantCulture.Calendar.GetWeekOfYear(d, CalendarWeekRule.FirstFourDayWeek, DayOfWeek.Monday);
        }
    }
}
