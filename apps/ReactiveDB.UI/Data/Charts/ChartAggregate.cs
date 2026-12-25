// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Charts;

/// <summary>How the values of one group become one number.</summary>
internal enum ChartAggregate
{
    /// <summary>Every value is drawn.</summary>
    None = 0,

    /// <summary>Number of rows.</summary>
    Count = 1,

    /// <summary>Total of the values.</summary>
    Sum = 2,

    /// <summary>Mean value.</summary>
    Average = 3,

    /// <summary>Smallest value.</summary>
    Minimum = 4,

    /// <summary>Largest value.</summary>
    Maximum = 5,
}
