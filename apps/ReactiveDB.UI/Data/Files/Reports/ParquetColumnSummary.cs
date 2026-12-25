// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;

namespace ReactiveDB.UI.Data.Files.Reports;

/// <summary>Adds up the chunks of one Parquet column.</summary>
internal sealed class ParquetColumnSummary
{
    /// <summary>Compression methods in use.</summary>
    private readonly SortedSet<string> _codecs = new(StringComparer.Ordinal);

    /// <summary>Encodings in use.</summary>
    private readonly SortedSet<string> _encodings = new(StringComparer.Ordinal);

    /// <summary>Smallest value, as long as every chunk stores one.</summary>
    private object? _minimum;

    /// <summary>Largest value, as long as every chunk stores one.</summary>
    private object? _maximum;

    /// <summary>Whether a chunk has no statistics, so that nothing is known about the whole column.</summary>
    private bool _isPartial;

    /// <summary>Whether a chunk does not tell how many values are missing.</summary>
    private bool _hasUnknownNulls;

    /// <summary>Number of missing values.</summary>
    private long _nulls;

    /// <summary>Gets the size in the file.</summary>
    internal long Compressed { get; private set; }

    /// <summary>Gets the size after decompression.</summary>
    internal long Uncompressed { get; private set; }

    /// <summary>Adds one chunk.</summary>
    /// <param name="chunk">Chunk.</param>
    internal void Add(ParquetColumnMetadata chunk)
    {
        Compressed += chunk.CompressedSize;
        Uncompressed += chunk.UncompressedSize;
        _ = _codecs.Add(ParquetNames.Codec(chunk.Codec));
        _ = _encodings.Add(ParquetNames.Encoding(chunk.Encodings));
        _hasUnknownNulls |= chunk.Statistics?.NullCount is null;
        _nulls += chunk.Statistics?.NullCount ?? 0;

        // A chunk that holds only missing values has no smallest and largest value.
        if (chunk.Statistics?.NullCount == chunk.NumValues)
        {
            return;
        }

        var (minimum, maximum) = (chunk.MinimumValue ?? chunk.Minimum, chunk.MaximumValue ?? chunk.Maximum);
        _isPartial |= minimum is null || maximum is null;
        _minimum = Select(_minimum, minimum, -1);
        _maximum = Select(_maximum, maximum, 1);
    }

    /// <summary>Writes the row of the column.</summary>
    /// <param name="name">Path of the column.</param>
    /// <param name="total">Compressed size of all columns.</param>
    /// <returns>Values in column order.</returns>
    internal object?[] Row(string name, long total)
    {
        const int percent = 100;
        return
        [
            name,
            Compressed,
            total == 0 ? 0 : Math.Round((decimal)Compressed * percent / total, 1),
            Uncompressed,
            _hasUnknownNulls ? null : _nulls,
            _isPartial ? null : _minimum,
            _isPartial ? null : _maximum,
            string.Join(", ", _codecs),
            string.Join(" / ", _encodings),
        ];
    }

    /// <summary>Keeps the smaller or larger value.</summary>
    /// <param name="current">Value so far.</param>
    /// <param name="value">New value.</param>
    /// <param name="direction">Negative for the smaller one, positive for the larger one.</param>
    /// <returns>The kept value.</returns>
    private static object? Select(object? current, object? value, int direction)
    {
        if (current is null || value is null)
        {
            return current ?? value;
        }

        var order = current.GetType() == value.GetType() && current is IComparable ? Comparer.DefaultInvariant.Compare(value, current) : 0;
        return Math.Sign(order) == direction ? value : current;
    }
}
