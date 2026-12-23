// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Comparison operators supported by parameterized relational scans.</summary>
public enum RelationalComparison
{
    /// <summary>Equality, including IS NULL for a null value.</summary>
    Equal = 0,

    /// <summary>Inequality, including IS NOT NULL for a null value.</summary>
    NotEqual = 1,

    /// <summary>Strictly less than the non-null value.</summary>
    LessThan = 2,

    /// <summary>Less than or equal to the non-null value.</summary>
    LessThanOrEqual = 3,

    /// <summary>Strictly greater than the non-null value.</summary>
    GreaterThan = 4,

    /// <summary>Greater than or equal to the non-null value.</summary>
    GreaterThanOrEqual = 5,
}
