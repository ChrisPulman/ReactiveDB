// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Arrow IPC readers with per-enumeration limits.</summary>
public static partial class ArrowIpc
{
    /// <summary>Reads rows from an Arrow IPC stream with cumulative limits.</summary>
    /// <param name="source">Readable stream, which remains open.</param>
    /// <param name="limits">Per-enumeration limits on framed bytes consumed, record rows and cells including dictionary entries.</param>
    /// <param name="cancellationToken">Cancels reading and enumeration.</param>
    /// <returns>Rows keyed by top-level field name in stream order.</returns>
    /// <exception cref="ArgumentNullException">The source or limits are null.</exception>
    /// <exception cref="ArgumentException">The stream is unreadable.</exception>
    /// <exception cref="InvalidDataException">A configured read limit is exceeded.</exception>
    /// <exception cref="FormatException">The IPC stream is malformed.</exception>
    /// <exception cref="NotSupportedException">The stream uses an unsupported Arrow feature.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadStreamAsync(Stream source, ArrowReadLimits limits, CancellationToken cancellationToken) =>
        ReadRowsAsync(ReadBatchesAsync(source, limits, cancellationToken), cancellationToken);

    /// <summary>Reads managed record batches from an Arrow IPC stream with cumulative limits.</summary>
    /// <param name="source">Readable stream, which remains open.</param>
    /// <param name="limits">Per-enumeration limits on framed bytes consumed, record rows and cells including dictionary entries.</param>
    /// <param name="cancellationToken">Cancels reading and enumeration.</param>
    /// <returns>Independent batches in stream order.</returns>
    /// <exception cref="ArgumentNullException">The source or limits are null.</exception>
    /// <exception cref="ArgumentException">The stream is unreadable.</exception>
    /// <exception cref="InvalidDataException">A configured read limit is exceeded.</exception>
    /// <exception cref="FormatException">The IPC stream is malformed.</exception>
    /// <exception cref="NotSupportedException">The stream uses an unsupported Arrow feature.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static IAsyncEnumerable<ArrowManagedBatch> ReadBatchesAsync(Stream source, ArrowReadLimits limits, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(limits);
        return ReadBatchesCore(source, limits, cancellationToken);
    }

    /// <summary>Reads rows from an Arrow IPC file with cumulative limits.</summary>
    /// <param name="source">Readable, seekable stream, which remains open.</param>
    /// <param name="limits">Per-enumeration limits on file size, record rows and cells including dictionary entries.</param>
    /// <param name="cancellationToken">Cancels reading and enumeration.</param>
    /// <returns>Rows keyed by top-level field name in footer block order.</returns>
    /// <exception cref="ArgumentNullException">The source or limits are null.</exception>
    /// <exception cref="ArgumentException">The stream is unreadable or not seekable.</exception>
    /// <exception cref="InvalidDataException">A configured read limit is exceeded.</exception>
    /// <exception cref="FormatException">The IPC file is malformed.</exception>
    /// <exception cref="NotSupportedException">The file uses an unsupported Arrow feature.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadFileAsync(Stream source, ArrowReadLimits limits, CancellationToken cancellationToken) =>
        ReadRowsAsync(ReadFileBatchesAsync(source, limits, cancellationToken), cancellationToken);

    /// <summary>Reads managed record batches from an Arrow IPC file with cumulative limits.</summary>
    /// <param name="source">Readable, seekable stream, which remains open.</param>
    /// <param name="limits">Per-enumeration limits on file size, record rows and cells including dictionary entries.</param>
    /// <param name="cancellationToken">Cancels reading and enumeration.</param>
    /// <returns>Independent batches in footer block order.</returns>
    /// <exception cref="ArgumentNullException">The source or limits are null.</exception>
    /// <exception cref="ArgumentException">The stream is unreadable or not seekable.</exception>
    /// <exception cref="InvalidDataException">A configured read limit is exceeded.</exception>
    /// <exception cref="FormatException">The IPC file is malformed.</exception>
    /// <exception cref="NotSupportedException">The file uses an unsupported Arrow feature.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static IAsyncEnumerable<ArrowManagedBatch> ReadFileBatchesAsync(Stream source, ArrowReadLimits limits, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(limits);
        return ReadFileBatchesCore(source, limits, cancellationToken);
    }
}
