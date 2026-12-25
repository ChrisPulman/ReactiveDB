// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Editing;

/// <summary>How the values of a column are typed and checked.</summary>
internal enum ValueKind
{
    /// <summary>Any text.</summary>
    Text = 0,

    /// <summary>True or false.</summary>
    Boolean = 1,

    /// <summary>A whole number.</summary>
    Integer = 2,

    /// <summary>An exact number with decimals.</summary>
    Number = 3,

    /// <summary>A binary floating point number.</summary>
    Real = 4,

    /// <summary>A calendar date.</summary>
    Date = 5,

    /// <summary>A time of day, or a duration when the source allows it.</summary>
    Time = 6,

    /// <summary>A date and time without a time zone.</summary>
    Timestamp = 7,

    /// <summary>A date and time with an offset.</summary>
    Instant = 8,

    /// <summary>A UUID.</summary>
    Identifier = 9,

    /// <summary>Bytes, typed as hexadecimal digits.</summary>
    Binary = 10,

    /// <summary>A JSON document.</summary>
    Json = 11,

    /// <summary>One of a few names.</summary>
    Choice = 12,

    /// <summary>A list, structure or map, typed as JSON.</summary>
    Nested = 13,

    /// <summary>Text that the source itself converts, such as an interval or a network address.</summary>
    Converted = 14,

    /// <summary>A column without a type, which keeps the type of each value.</summary>
    Untyped = 15,

    /// <summary>Values that cannot be typed.</summary>
    Fixed = 16,
}
