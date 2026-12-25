// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>Options that a file format uses.</summary>
[Flags]
internal enum ExportSettings
{
    /// <summary>No options.</summary>
    None = 0,

    /// <summary>Character between fields.</summary>
    Delimiter = 1 << 0,

    /// <summary>First line with the column names.</summary>
    Header = 1 << 1,

    /// <summary>Text for missing values.</summary>
    NullText = 1 << 2,

    /// <summary>Form of dates and of the decimal sign.</summary>
    Culture = 1 << 3,

    /// <summary>Compression of the whole file.</summary>
    Compression = 1 << 4,

    /// <summary>Parquet codec and row groups.</summary>
    Parquet = 1 << 5,

    /// <summary>Avro codec.</summary>
    Avro = 1 << 6,

    /// <summary>Storage of exact numbers.</summary>
    Numbers = 1 << 7,

    /// <summary>Line breaks and indentation of JSON.</summary>
    Indentation = 1 << 8,

    /// <summary>Several tables in one file.</summary>
    SeveralTables = 1 << 9,

    /// <summary>Dialect and definition of a SQL script.</summary>
    Script = 1 << 10,

    /// <summary>Filters and stripes of a worksheet.</summary>
    Table = 1 << 11,

    /// <summary>ORC codec.</summary>
    Orc = 1 << 12,

    /// <summary>Arrow codec.</summary>
    Arrow = 1 << 13,
}
