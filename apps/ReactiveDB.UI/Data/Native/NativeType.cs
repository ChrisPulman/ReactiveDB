// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Native;

/// <summary>Groups of ReactiveDB column types whose values are converted in the same way.</summary>
internal enum NativeType
{
    /// <summary>Any type that the database converts from text itself.</summary>
    Other = 0,

    /// <summary>Unbounded text.</summary>
    Text = 1,

    /// <summary>True or false.</summary>
    Boolean = 2,

    /// <summary>Whole numbers.</summary>
    Integer = 3,

    /// <summary>Exact numbers.</summary>
    Decimal = 4,

    /// <summary>Approximate numbers.</summary>
    Real = 5,

    /// <summary>Calendar dates.</summary>
    Date = 6,

    /// <summary>Times of day.</summary>
    Time = 7,

    /// <summary>Dates with times.</summary>
    Timestamp = 8,

    /// <summary>Dates with times and an offset.</summary>
    Instant = 9,

    /// <summary>Unique identifiers.</summary>
    Identifier = 10,

    /// <summary>Sequences of bytes.</summary>
    Binary = 11,

    /// <summary>Lists, structures and maps.</summary>
    Nested = 12,
}
