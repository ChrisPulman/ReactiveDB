// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Files;

/// <summary>Formats of data files and lake tables.</summary>
internal enum FileKind
{
    /// <summary>Text with fields between delimiters.</summary>
    Text = 0,

    /// <summary>JSON documents or lines.</summary>
    Json = 1,

    /// <summary>Apache Parquet.</summary>
    Parquet = 2,

    /// <summary>Apache Avro.</summary>
    Avro = 3,

    /// <summary>Apache ORC.</summary>
    Orc = 4,

    /// <summary>Apache Arrow file or stream.</summary>
    Arrow = 5,

    /// <summary>Excel workbook.</summary>
    Excel = 6,

    /// <summary>Delta Lake table.</summary>
    Delta = 7,

    /// <summary>Apache Iceberg table.</summary>
    Iceberg = 8,
}
