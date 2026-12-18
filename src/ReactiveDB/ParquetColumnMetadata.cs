// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Column chunk metadata in row group order.</summary>
/// <param name="RowGroupIndex">Zero based row group index.</param>
/// <param name="Path">Schema path components.</param>
/// <param name="Codec">Compression codec identifier.</param>
/// <param name="CompressedSize">Compressed chunk bytes.</param>
/// <param name="UncompressedSize">Uncompressed chunk bytes.</param>
/// <param name="NumValues">Number of encoded values, including nulls.</param>
/// <param name="DataPageOffset">First data page offset.</param>
/// <param name="DictionaryPageOffset">Optional dictionary page offset.</param>
/// <param name="Encodings">Encoding identifiers.</param>
[System.Diagnostics.DebuggerDisplay("{RowGroupIndex}: {NumValues} values")]
public sealed record ParquetColumnMetadata(
    int RowGroupIndex,
    IReadOnlyList<string> Path,
    long Codec,
    long CompressedSize,
    long UncompressedSize,
    long NumValues,
    long DataPageOffset,
    long? DictionaryPageOffset,
    IReadOnlyList<long> Encodings)
{
    /// <summary>Gets the zero based column position within its row group.</summary>
    public int ColumnId { get; init; }

    /// <summary>Gets the decoded legacy lower bound when its schema and representation are supported.</summary>
    public object? Minimum { get; init; }

    /// <summary>Gets the decoded legacy upper bound when its schema and representation are supported.</summary>
    public object? Maximum { get; init; }

    /// <summary>Gets the decoded effective lower bound when its schema and representation are supported.</summary>
    public object? MinimumValue { get; init; }

    /// <summary>Gets the decoded effective upper bound when its schema and representation are supported.</summary>
    public object? MaximumValue { get; init; }

    /// <summary>Gets optional stored column statistics; null means the structure was absent.</summary>
    public ParquetColumnStatistics? Statistics { get; init; }

    /// <summary>Gets the stored physical type when present.</summary>
    internal long? PhysicalType { get; init; }
}
