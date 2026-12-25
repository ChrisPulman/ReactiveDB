// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Charts;

/// <summary>How the values of a column are placed on an axis.</summary>
internal enum AxisKind
{
    /// <summary>One place for each different value.</summary>
    Category = 0,

    /// <summary>A continuous number.</summary>
    Number = 1,

    /// <summary>A point in time, counted in seconds since 1970.</summary>
    Time = 2,
}
