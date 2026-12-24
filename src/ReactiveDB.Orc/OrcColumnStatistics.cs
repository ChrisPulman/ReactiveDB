// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Optional statistics for one physical ORC column.</summary>
[System.Diagnostics.DebuggerDisplay("Values = {NumberOfValues}, HasNull = {HasNull}, Bytes = {BytesOnDisk}")]
public sealed record OrcColumnStatistics
{
    /// <summary>Gets or initializes the number of non-null values.</summary>
    public ulong? NumberOfValues { get; init; }

    /// <summary>Gets or initializes whether the column contains null values.</summary>
    public bool? HasNull { get; init; }

    /// <summary>Gets or initializes the number of bytes on disk.</summary>
    public ulong? BytesOnDisk { get; init; }

    /// <summary>Gets or initializes the number of true Boolean values.</summary>
    public ulong? TrueCount { get; init; }

    /// <summary>Gets or initializes the total length of binary values.</summary>
    public long? BinarySum { get; init; }

    /// <summary>Gets or initializes integer statistics.</summary>
    public OrcRangeStatistics<long?>? Integer { get; init; }

    /// <summary>Gets or initializes floating-point statistics.</summary>
    public OrcRangeStatistics<double?>? FloatingPoint { get; init; }

    /// <summary>Gets or initializes decimal statistics as encoded text.</summary>
    public OrcRangeStatistics<string?>? Decimal { get; init; }

    /// <summary>Gets or initializes text statistics.</summary>
    public OrcStringStatistics? Text { get; init; }

    /// <summary>Gets or initializes date statistics.</summary>
    public OrcDateStatistics? Date { get; init; }

    /// <summary>Gets or initializes timestamp statistics.</summary>
    public OrcTimestampStatistics? Timestamp { get; init; }

    /// <summary>Gets or initializes collection length statistics.</summary>
    public OrcRangeStatistics<ulong?>? Collection { get; init; }
}
