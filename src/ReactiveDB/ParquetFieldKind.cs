// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Shape of a written Parquet field.</summary>
internal enum ParquetFieldKind
{
    /// <summary>A primitive column declared by its exact CLR type.</summary>
    Scalar = 0,

    /// <summary>A DECIMAL column.</summary>
    Decimal = 1,

    /// <summary>A TIMESTAMP column.</summary>
    Timestamp = 2,

    /// <summary>A TIME column.</summary>
    Time = 3,

    /// <summary>A three-level LIST group.</summary>
    List = 4,

    /// <summary>A STRUCT group.</summary>
    Struct = 5,

    /// <summary>A three-level MAP group.</summary>
    Map = 6,
}
