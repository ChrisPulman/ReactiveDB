// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>How rows are written to a file. A format ignores the options it does not use.</summary>
internal sealed record ExportOptions
{
    /// <summary>Rows in a Parquet row group unless the user chooses otherwise.</summary>
    internal const int DefaultGroupRows = 50_000;

    /// <summary>Gets the usual options.</summary>
    internal static ExportOptions Default { get; } = new();

    /// <summary>Gets the character between fields.</summary>
    internal char Delimiter { get; init; } = ',';

    /// <summary>Gets a value indicating whether the first line names the columns.</summary>
    internal bool HasHeader { get; init; } = true;

    /// <summary>Gets the text for missing values.</summary>
    internal string NullText { get; init; } = string.Empty;

    /// <summary>Gets the pattern of dates with a time, or an empty string for ISO dates. The part before the hour formats dates without a time.</summary>
    internal string TimePattern { get; init; } = string.Empty;

    /// <summary>Gets the decimal sign.</summary>
    internal char DecimalSign { get; init; } = '.';

    /// <summary>Gets the compression of the file, or null.</summary>
    internal QueryCompression? Compression { get; init; }

    /// <summary>Gets the codec of Parquet pages.</summary>
    internal ParquetCompression ParquetCodec { get; init; } = ParquetCompression.Snappy;

    /// <summary>Gets the number of rows in a Parquet row group.</summary>
    internal int GroupRows { get; init; } = DefaultGroupRows;

    /// <summary>Gets a value indicating whether each Parquet row group has filters that rule out missing values.</summary>
    internal bool HasFilters { get; init; }

    /// <summary>Gets a value indicating whether Parquet pages have checksums that reveal damage.</summary>
    internal bool HasChecksums { get; init; }

    /// <summary>Gets the codec of Avro blocks.</summary>
    internal AvroCodec AvroCodec { get; init; } = AvroCodec.Deflate;

    /// <summary>Gets the codec of ORC streams.</summary>
    internal OrcCompression OrcCodec { get; init; } = OrcCompression.Zstandard;

    /// <summary>Gets the codec of Arrow buffers.</summary>
    internal ArrowIpcCompression ArrowCodec { get; init; }

    /// <summary>Gets a value indicating whether each worksheet is a table with filters.</summary>
    internal bool IsTable { get; init; } = true;

    /// <summary>Gets a value indicating whether exact numbers stay exact. Otherwise they become floating point numbers, which more programs read.</summary>
    internal bool KeepsNumbers { get; init; } = true;

    /// <summary>Gets a value indicating whether JSON is written on several lines.</summary>
    internal bool IsIndented { get; init; } = true;

    /// <summary>Gets the adapter whose SQL is written, or null for ReactiveDB.</summary>
    internal ProviderDialect? Provider { get; init; }

    /// <summary>Gets a value indicating whether a SQL script also creates the table.</summary>
    internal bool HasDefinition { get; init; }

    /// <summary>Gets the largest number of rows in one file, or zero for one file.</summary>
    internal long PartRows { get; init; }
}
