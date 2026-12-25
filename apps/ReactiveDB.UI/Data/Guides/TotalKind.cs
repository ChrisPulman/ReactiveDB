// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Guides;

/// <summary>Totals of a group of rows.</summary>
internal enum TotalKind
{
    /// <summary>Not a total. The value itself forms the groups.</summary>
    None = 0,

    /// <summary>Number of rows.</summary>
    Rows = 1,

    /// <summary>Number of different values.</summary>
    Distinct = 2,

    /// <summary>Sum of the values.</summary>
    Sum = 3,

    /// <summary>Average of the values.</summary>
    Average = 4,

    /// <summary>Smallest value.</summary>
    Minimum = 5,

    /// <summary>Largest value.</summary>
    Maximum = 6,
}
