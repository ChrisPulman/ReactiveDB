// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Stored types of table columns that the vectorized SQL path reads into batches.</summary>
internal enum SqlVectorizedKind
{
    /// <summary>INTEGER, stored as <see cref="int"/> and widened to a 64-bit lane.</summary>
    Int32 = 0,

    /// <summary>BIGINT, stored as <see cref="long"/>.</summary>
    Int64 = 1,

    /// <summary>DOUBLE, stored as <see cref="double"/>.</summary>
    Double = 2,
    /// <summary>Ordinal text lanes.</summary>
    Text = 3,

    /// <summary>TINYINT, stored as <see cref="sbyte"/> and widened to a 64-bit lane.</summary>
    Int8 = 4,

    /// <summary>SMALLINT, stored as <see cref="short"/> and widened to a 64-bit lane.</summary>
    Int16 = 5,

    /// <summary>UTINYINT, stored as <see cref="byte"/> and widened to a 64-bit lane.</summary>
    UInt8 = 6,

    /// <summary>USMALLINT, stored as <see cref="ushort"/> and widened to a 64-bit lane.</summary>
    UInt16 = 7,

    /// <summary>UINTEGER, stored as <see cref="uint"/> and widened to a 64-bit lane.</summary>
    UInt32 = 8,

    /// <summary>BOOLEAN, stored as <see cref="bool"/> and encoded as a zero or one integer lane.</summary>
    Boolean = 9,

    /// <summary>DATE, encoded as Unix epoch days.</summary>
    Date = 10,

    /// <summary>TIMESTAMP, encoded as Unix epoch microseconds.</summary>
    Timestamp = 11,
}
