// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>ORC column kinds and their exact managed input representations.</summary>
public enum OrcColumnKind
{
    /// <summary>A <see cref="bool"/> value.</summary>
    Boolean = 0,

    /// <summary>A signed <see cref="sbyte"/> value.</summary>
    Byte = 1,

    /// <summary>A signed <see cref="short"/> value.</summary>
    Short = 2,

    /// <summary>A signed <see cref="int"/> value.</summary>
    Int = 3,

    /// <summary>A signed <see cref="long"/> value.</summary>
    Long = 4,

    /// <summary>A single-precision <see cref="float"/> value.</summary>
    Float = 5,

    /// <summary>A double-precision <see cref="double"/> value.</summary>
    Double = 6,

    /// <summary>A <see cref="string"/> encoded as strict UTF-8.</summary>
    String = 7,

    /// <summary>A byte array consumed before advancing to the next row.</summary>
    Binary = 8,

    /// <summary>An <see cref="OrcTimestamp"/> with IsInstant false and writer time zone UTC.</summary>
    Timestamp = 9,

    /// <summary>An object array with nullable elements.</summary>
    List = 10,

    /// <summary>A dictionary with non-null object keys and nullable object values.</summary>
    Map = 11,

    /// <summary>A dictionary with string field names and nullable object values.</summary>
    Struct = 12,

    /// <summary>An <see cref="OrcUnion"/> with a zero-based tag and nullable value.</summary>
    Union = 13,

    /// <summary>An <see cref="OrcDecimal"/> matching the declared scale and fitting the precision.</summary>
    Decimal = 14,

    /// <summary>A calendar <see cref="DateOnly"/> value.</summary>
    Date = 15,

    /// <summary>An <see cref="OrcTimestamp"/> with IsInstant true and no writer time zone.</summary>
    TimestampInstant = 18,
}
