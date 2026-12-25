// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Charts;

/// <summary>Length of time that one group of a chart covers.</summary>
internal enum ChartStep
{
    /// <summary>A length that fits the covered time.</summary>
    Automatic = 0,

    /// <summary>One second.</summary>
    Second = 1,

    /// <summary>One minute.</summary>
    Minute = 2,

    /// <summary>One hour.</summary>
    Hour = 3,

    /// <summary>One day.</summary>
    Day = 4,

    /// <summary>Seven days from Monday.</summary>
    Week = 5,

    /// <summary>One month.</summary>
    Month = 6,

    /// <summary>Three months.</summary>
    Quarter = 7,

    /// <summary>One year.</summary>
    Year = 8,
}
