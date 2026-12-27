// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Logical column types that the reader can represent.</summary>
internal enum IcebergTypeKind
{
    /// <summary>A column without a type, whose values are always null.</summary>
    Unknown = 0,

    /// <summary>True or false.</summary>
    Boolean = 1,

    /// <summary>32-bit integer.</summary>
    Int = 2,

    /// <summary>64-bit integer.</summary>
    Long = 3,

    /// <summary>Single precision number.</summary>
    Float = 4,

    /// <summary>Double precision number.</summary>
    Double = 5,

    /// <summary>Fixed-point number.</summary>
    Decimal = 6,

    /// <summary>Calendar date.</summary>
    Date = 7,

    /// <summary>Time of day.</summary>
    Time = 8,

    /// <summary>Timestamp without a time zone.</summary>
    Timestamp = 9,

    /// <summary>UTC timestamp.</summary>
    TimestampUtc = 10,

    /// <summary>Unicode text.</summary>
    Text = 11,

    /// <summary>Universally unique identifier.</summary>
    Uuid = 12,

    /// <summary>Bytes with a fixed length.</summary>
    Fixed = 13,

    /// <summary>Variable length bytes.</summary>
    Binary = 14,

    /// <summary>Semi-structured value.</summary>
    Variant = 15,

    /// <summary>Nested record.</summary>
    Record = 16,

    /// <summary>List with one element field.</summary>
    List = 17,

    /// <summary>Map with a key and a value field.</summary>
    Map = 18,
}
