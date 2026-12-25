// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Guides;

/// <summary>Periods into which dates are grouped.</summary>
internal enum DatePeriod
{
    /// <summary>The exact value.</summary>
    None = 0,

    /// <summary>The first day of the year.</summary>
    Year = 1,

    /// <summary>The first day of the quarter.</summary>
    Quarter = 2,

    /// <summary>The first day of the month.</summary>
    Month = 3,

    /// <summary>The Monday of the week.</summary>
    Week = 4,

    /// <summary>The day without the time.</summary>
    Day = 5,

    /// <summary>The start of the hour.</summary>
    Hour = 6,

    /// <summary>The number of the month from 1 to 12, whatever the year.</summary>
    MonthOfYear = 7,

    /// <summary>The number of the weekday from 1 for Monday to 7 for Sunday.</summary>
    DayOfWeek = 8,

    /// <summary>The hour from 0 to 23, whatever the day.</summary>
    HourOfDay = 9,
}
