// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Charts.Plans;

/// <summary>Kind of work in a plan.</summary>
internal enum PlanStep
{
    /// <summary>Other work.</summary>
    Other = 0,

    /// <summary>Reads every row of a table.</summary>
    Scan = 1,

    /// <summary>Finds rows through an index.</summary>
    Index = 2,

    /// <summary>Combines the rows of two inputs.</summary>
    Join = 3,

    /// <summary>Sorts rows.</summary>
    Sort = 4,

    /// <summary>Groups rows or calculates totals.</summary>
    Group = 5,
}
