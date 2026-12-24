// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Reads and writes Avro object container files.</summary>
public static partial class AvroFile
{
    /// <summary>Validates a stream used for indexed access.</summary>
    /// <param name="source">Caller-owned source stream.</param>
    /// <exception cref="ArgumentNullException">The source is null.</exception>
    /// <exception cref="ArgumentException">The source is not readable and seekable.</exception>
    private static void ValidateIndexSource(Stream source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!source.CanRead || !source.CanSeek)
        {
            throw new ArgumentException("The source must be readable and seekable.", nameof(source));
        }
    }

    /// <summary>Validates a record range against an index without overflowing.</summary>
    /// <param name="source">Caller-owned source stream.</param>
    /// <param name="index">Container index.</param>
    /// <param name="firstRecord">Zero-based first record.</param>
    /// <param name="recordCount">Number of records to read.</param>
    /// <exception cref="ArgumentNullException">The source or index is null.</exception>
    /// <exception cref="ArgumentException">The source is not readable and seekable.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The range is outside the index.</exception>
    private static void ValidateRange(Stream source, AvroFileIndex index, long firstRecord, long recordCount)
    {
        ValidateIndexSource(source);
        ArgumentNullException.ThrowIfNull(index);
        if (firstRecord < 0 || firstRecord > index.RecordCount)
        {
            throw new ArgumentOutOfRangeException(nameof(firstRecord));
        }

        if (recordCount < 0 || recordCount > index.RecordCount - firstRecord)
        {
            throw new ArgumentOutOfRangeException(nameof(recordCount));
        }
    }

    /// <summary>Validates and returns one indexed block.</summary>
    /// <param name="source">Caller-owned source stream.</param>
    /// <param name="index">Container index.</param>
    /// <param name="blockIndex">Zero-based block index.</param>
    /// <returns>The indexed block.</returns>
    /// <exception cref="ArgumentNullException">The source or index is null.</exception>
    /// <exception cref="ArgumentException">The source is not readable and seekable.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The block index is outside the index.</exception>
    private static AvroBlock ValidateBlock(Stream source, AvroFileIndex index, int blockIndex)
    {
        ValidateIndexSource(source);
        ArgumentNullException.ThrowIfNull(index);
        if (blockIndex < 0 || blockIndex >= index.Blocks.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(blockIndex));
        }

        return index.Blocks[blockIndex];
    }
}
