// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB;

/// <summary>Accounts for encoded column streams and the stripe footer together.</summary>
/// <param name="token">Cancellation during nested traversal.</param>
internal sealed class OrcWriteBudget(CancellationToken token = default)
{
    /// <summary>Bytes available in the current stripe.</summary>
    private int _remaining = OrcFile.MaxStreamBytes;

    /// <summary>Additional values beyond the first entry reserved for every column.</summary>
    private int _additional;

    /// <summary>Gets the strict, BOM-free encoder shared by columns and schema validation.</summary>
    internal static UTF8Encoding Utf8 { get; } = new(false, true);

    /// <summary>Gets the physical field count excluding the root.</summary>
    internal int ColumnCount { get; private set; }

    /// <summary>Assigns the next one-based physical identifier.</summary>
    /// <returns>Column identifier.</returns>
    /// <exception cref="ArgumentException">The field limit has been reached.</exception>
    internal int ReserveColumn()
    {
        if (ColumnCount == OrcFile.MaximumExportFields)
        {
            throw new ArgumentException("Too many physical ORC fields.");
        }

        ColumnCount++;
        return ColumnCount;
    }

    /// <summary>Accounts for repeat entries while reserving one slot per physical column.</summary>
    /// <exception cref="InvalidDataException">The decoded stripe would exceed the reader limit.</exception>
    internal void Repeat()
    {
        const int limit = 16 * OrcFile.MaxValues;
        token.ThrowIfCancellationRequested();
        _additional++;
        if (_additional > limit - ColumnCount)
        {
            throw new InvalidDataException("ORC stripe exceeds the decoded cell limit.");
        }
    }

    /// <summary>Reserves space before appending the next payload.</summary>
    /// <param name="count">Payload size.</param>
    /// <exception cref="InvalidDataException">The encoded stripe is too large.</exception>
    internal void Consume(int count)
    {
        if (count > _remaining)
        {
            throw new InvalidDataException("ORC stripe exceeds 64 MiB. Reduce the stripe row count.");
        }

        _remaining -= count;
    }

    /// <summary>Starts the next stripe.</summary>
    internal void Reset()
    {
        _remaining = OrcFile.MaxStreamBytes;
        _additional = 0;
    }
}
