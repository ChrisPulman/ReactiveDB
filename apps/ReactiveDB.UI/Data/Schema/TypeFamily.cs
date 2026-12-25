// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Groups of types whose values convert to each other.</summary>
internal enum TypeFamily
{
    /// <summary>Any other type.</summary>
    Other = 0,

    /// <summary>Text of any length.</summary>
    Text = 1,

    /// <summary>Whole numbers.</summary>
    Integer = 2,

    /// <summary>Exact numbers with decimals.</summary>
    Decimal = 3,

    /// <summary>Approximate numbers.</summary>
    Real = 4,

    /// <summary>Truth values.</summary>
    Boolean = 5,

    /// <summary>Dates without a time.</summary>
    Date = 6,

    /// <summary>Times of day.</summary>
    Time = 7,

    /// <summary>Dates with a time.</summary>
    Timestamp = 8,

    /// <summary>Points in time.</summary>
    Instant = 9,

    /// <summary>Binary values.</summary>
    Binary = 10,

    /// <summary>Unique identifiers.</summary>
    Identifier = 11,

    /// <summary>JSON documents.</summary>
    Json = 12,
}
