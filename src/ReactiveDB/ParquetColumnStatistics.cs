// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Stored column bounds and counts. Binary values retain their Parquet PLAIN representation.</summary>
[System.Diagnostics.DebuggerDisplay("Nulls = {NullCount}, Distinct = {DistinctCount}")]
public sealed class ParquetColumnStatistics
{
    /// <summary>Deprecated signed minimum field identifier.</summary>
    private const int LegacyMinimumField = 2;

    /// <summary>Modern maximum field identifier.</summary>
    private const int MaximumField = 5;

    /// <summary>Modern minimum field identifier.</summary>
    private const int MinimumField = 6;

    /// <summary>Maximum exactness field identifier.</summary>
    private const int MaximumExactField = 7;

    /// <summary>Minimum exactness field identifier.</summary>
    private const int MinimumExactField = 8;

    /// <summary>Null count field identifier.</summary>
    private const int NullCountField = 3;

    /// <summary>Distinct count field identifier.</summary>
    private const int DistinctCountField = 4;

    /// <summary>Initializes a new instance of the <see cref="ParquetColumnStatistics"/> class.</summary>
    private ParquetColumnStatistics()
    {
    }

    /// <summary>Gets the modern minimum, or the legacy signed minimum when absent. Null differs from empty bytes.</summary>
    public IReadOnlyList<byte>? MinValue { get; private init; }

    /// <summary>Gets the modern maximum, or the legacy signed maximum when absent. Null differs from empty bytes.</summary>
    public IReadOnlyList<byte>? MaxValue { get; private init; }

    /// <summary>Gets the deprecated signed minimum exactly as stored.</summary>
    public IReadOnlyList<byte>? LegacyMin { get; private init; }

    /// <summary>Gets the deprecated signed maximum exactly as stored.</summary>
    public IReadOnlyList<byte>? LegacyMax { get; private init; }

    /// <summary>Gets the stored null count, or null when unknown.</summary>
    public long? NullCount { get; private init; }

    /// <summary>Gets the stored distinct count, or null when unknown.</summary>
    public long? DistinctCount { get; private init; }

    /// <summary>Gets the optional exactness flag for the modern minimum; null does not imply exactness.</summary>
    public bool? IsMinValueExact { get; private init; }

    /// <summary>Gets the optional exactness flag for the modern maximum; null does not imply exactness.</summary>
    public bool? IsMaxValueExact { get; private init; }

    /// <summary>Parses stored statistics without converting their binary representation.</summary>
    /// <param name="fields">Decoded compact fields.</param>
    /// <param name="numValues">Encoded value count including nulls.</param>
    /// <returns>Owned immutable statistics.</returns>
    /// <exception cref="ArgumentNullException">Fields are null.</exception>
    /// <exception cref="FormatException">A known field has an invalid type or count.</exception>
    internal static ParquetColumnStatistics Parse(Dictionary<int, object> fields, long numValues)
    {
        ArgumentNullException.ThrowIfNull(fields);
        var legacyMax = Binary(fields, 1);
        var legacyMin = Binary(fields, LegacyMinimumField);
        return new()
        {
            MinValue = Binary(fields, MinimumField) ?? legacyMin,
            MaxValue = Binary(fields, MaximumField) ?? legacyMax,
            LegacyMin = legacyMin,
            LegacyMax = legacyMax,
            NullCount = Count(fields, NullCountField, numValues),
            DistinctCount = Count(fields, DistinctCountField, numValues),
            IsMinValueExact = Exact(fields, MinimumExactField),
            IsMaxValueExact = Exact(fields, MaximumExactField),
        };
    }

    /// <summary>Copies an optional binary field.</summary>
    /// <param name="fields">Stored fields.</param>
    /// <param name="id">Field identifier.</param>
    /// <returns>Owned read-only bytes, or null.</returns>
    /// <exception cref="FormatException">The field is not binary.</exception>
    private static System.Collections.ObjectModel.ReadOnlyCollection<byte>? Binary(Dictionary<int, object> fields, int id)
    {
        if (!fields.TryGetValue(id, out var value))
        {
            return null;
        }

        return value is byte[] bytes ? Array.AsReadOnly((byte[])bytes.Clone()) : throw new FormatException("Invalid statistics binary field.");
    }

    /// <summary>Reads an optional count.</summary>
    /// <param name="fields">Stored fields.</param>
    /// <param name="id">Field identifier.</param>
    /// <param name="limit">Encoded value count.</param>
    /// <returns>The count, or null.</returns>
    /// <exception cref="FormatException">The count is invalid.</exception>
    private static long? Count(Dictionary<int, object> fields, int id, long limit)
    {
        if (!fields.TryGetValue(id, out var value))
        {
            return null;
        }

        return value is long count && count >= 0 && count <= limit ? count : throw new FormatException("Invalid statistics count.");
    }

    /// <summary>Reads an optional boolean encoded in the compact field header.</summary>
    /// <param name="fields">Stored fields.</param>
    /// <param name="id">Field identifier.</param>
    /// <returns>The exactness flag, or null.</returns>
    /// <exception cref="FormatException">The field is not boolean.</exception>
    private static bool? Exact(Dictionary<int, object> fields, int id)
    {
        if (!fields.TryGetValue(id, out var value))
        {
            return null;
        }

        return value is bool exact ? exact : throw new FormatException("Invalid statistics exactness flag.");
    }
}
