// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Tracks remaining work for a single Parquet enumeration.</summary>
/// <param name="limits">Caller limits, or null to use only the format safeguards.</param>
internal sealed class ParquetReadBudget(ParquetReadLimits? limits)
{
    /// <summary>Maximum input length before reading the footer.</summary>
    private readonly long _fileBytes = limits?.MaxFileBytes ?? long.MaxValue;

    /// <summary>Remaining rows across selected groups.</summary>
    private long _rows = limits?.MaxRows ?? long.MaxValue;

    /// <summary>Remaining physical positions and dictionary entries.</summary>
    private long _values = limits?.MaxValues ?? long.MaxValue;

    /// <summary>Remaining uncompressed page payload bytes.</summary>
    private long _bytes = limits?.MaxDecodedBytes ?? long.MaxValue;

    /// <summary>Gets a value indicating whether a budget violation caused the read to fail.</summary>
    internal bool Exceeded { get; private set; }

    /// <summary>Checks the file size before reading the footer.</summary>
    /// <param name="length">Input length in bytes.</param>
    /// <exception cref="InvalidDataException">The file exceeds the configured limit.</exception>
    internal void CheckFile(long length)
    {
        if (length <= _fileBytes)
        {
            return;
        }

        Exceeded = true;
        throw new InvalidDataException("Parquet file exceeds the input byte limit.");
    }

    /// <summary>Charges rows in a selected group against the remaining allowance.</summary>
    /// <param name="count">Validated number of rows in a selected group.</param>
    /// <exception cref="InvalidDataException">The read exceeds the configured row limit.</exception>
    internal void ConsumeRows(long count)
    {
        if (count > _rows)
        {
            Exceeded = true;
            throw new InvalidDataException("Parquet read exceeds the row limit.");
        }

        _rows -= count;
    }

    /// <summary>Charges physical positions or dictionary entries against the remaining allowance.</summary>
    /// <param name="count">Validated number of physical positions or dictionary entries.</param>
    /// <exception cref="InvalidDataException">The read exceeds the configured value limit.</exception>
    internal void ConsumeValues(long count)
    {
        if (count > _values)
        {
            Exceeded = true;
            throw new InvalidDataException("Parquet read exceeds the value limit.");
        }

        _values -= count;
    }

    /// <summary>Charges uncompressed bytes in a page payload against the remaining allowance.</summary>
    /// <param name="count">Validated number of uncompressed bytes in a page payload.</param>
    /// <exception cref="InvalidDataException">The read exceeds the configured decoded byte limit.</exception>
    internal void ConsumeBytes(int count)
    {
        if (count > _bytes)
        {
            Exceeded = true;
            throw new InvalidDataException("Parquet read exceeds the decoded byte limit.");
        }

        _bytes -= count;
    }
}
