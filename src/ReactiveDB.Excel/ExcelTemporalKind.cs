// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Describes the temporal meaning of a numeric worksheet cell.</summary>
internal enum ExcelTemporalKind
{
    /// <summary>Ordinary numeric value.</summary>
    Number = 0,

    /// <summary>Calendar date.</summary>
    Date = 1,

    /// <summary>Time within a day.</summary>
    Time = 2,

    /// <summary>Calendar date and time.</summary>
    Timestamp = 3,

    /// <summary>Elapsed duration.</summary>
    Duration = 4,
}
