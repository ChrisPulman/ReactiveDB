// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Arrow IPC writing with LZ4 compression.</summary>
public static partial class ArrowIpc
{
    /// <summary>Writes rows as an LZ4-compressed Arrow IPC stream.</summary>
    /// <param name="rows">Input rows, such as query results.</param>
    /// <param name="schema">Ordered column names and exact CLR types.</param>
    /// <param name="destination">Writable stream, which remains open.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>The number of rows written.</returns>
    /// <exception cref="ArgumentException">The stream is not writable, or the schema or a value is invalid.</exception>
    /// <exception cref="ArgumentNullException">An argument or row is null.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static ValueTask<long> WriteLz4StreamAsync(
        IAsyncEnumerable<IReadOnlyDictionary<string, object?>> rows,
        IReadOnlyDictionary<string, Type> schema,
        Stream destination,
        CancellationToken cancellationToken) => WriteIpcAsync(rows, schema, destination, false, cancellationToken, null, (Lz4Codec, null));

    /// <summary>Writes an LZ4-compressed IPC stream with explicit decimal field metadata.</summary>
    /// <param name="rows">Source rows.</param>
    /// <param name="schema">Column names and CLR types including <see cref="ArrowDecimalValue"/>.</param>
    /// <param name="decimalTypes">One descriptor per decimal column, keyed by name.</param>
    /// <param name="destination">Writable stream to leave open.</param>
    /// <param name="cancellationToken">Enumeration and output cancellation.</param>
    /// <returns>Written row count.</returns>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    public static ValueTask<long> WriteLz4StreamAsync(
        IAsyncEnumerable<IReadOnlyDictionary<string, object?>> rows,
        IReadOnlyDictionary<string, Type> schema,
        IReadOnlyDictionary<string, ArrowDecimalType> decimalTypes,
        Stream destination,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(decimalTypes);
        return WriteIpcAsync(rows, schema, destination, false, cancellationToken, decimalTypes, (Lz4Codec, null));
    }

    /// <summary>Writes the visible rows of a managed batch as an LZ4-compressed IPC stream.</summary>
    /// <param name="batch">Decoded batch or slice.</param>
    /// <param name="destination">Writable output, which remains open.</param>
    /// <param name="cancellationToken">Write cancellation.</param>
    /// <returns>The number of rows written.</returns>
    /// <exception cref="ArgumentNullException">The batch or output is null.</exception>
    /// <exception cref="ArgumentException">The output is not writable.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static ValueTask<long> WriteLz4StreamAsync(ArrowManagedBatch batch, Stream destination, CancellationToken cancellationToken) =>
        ExportAsync(batch, destination, false, Lz4Codec, cancellationToken);

    /// <summary>Writes rows as an LZ4-compressed Arrow IPC file.</summary>
    /// <param name="rows">Input rows, such as query results.</param>
    /// <param name="schema">Ordered column names and exact CLR types.</param>
    /// <param name="destination">Writable stream, which remains open.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>The number of rows written.</returns>
    /// <exception cref="ArgumentException">The stream is not writable, or the schema or a value is invalid.</exception>
    /// <exception cref="ArgumentNullException">An argument or row is null.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static ValueTask<long> WriteLz4FileAsync(
        IAsyncEnumerable<IReadOnlyDictionary<string, object?>> rows,
        IReadOnlyDictionary<string, Type> schema,
        Stream destination,
        CancellationToken cancellationToken) => WriteIpcAsync(rows, schema, destination, true, cancellationToken, null, (Lz4Codec, null));

    /// <summary>Writes an LZ4-compressed IPC file with explicit decimal field metadata.</summary>
    /// <param name="rows">Source rows.</param>
    /// <param name="schema">Column names and CLR types including <see cref="ArrowDecimalValue"/>.</param>
    /// <param name="decimalTypes">One descriptor per decimal column, keyed by name.</param>
    /// <param name="destination">Writable stream to leave open.</param>
    /// <param name="cancellationToken">Enumeration and output cancellation.</param>
    /// <returns>Written row count.</returns>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    public static ValueTask<long> WriteLz4FileAsync(
        IAsyncEnumerable<IReadOnlyDictionary<string, object?>> rows,
        IReadOnlyDictionary<string, Type> schema,
        IReadOnlyDictionary<string, ArrowDecimalType> decimalTypes,
        Stream destination,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(decimalTypes);
        return WriteIpcAsync(rows, schema, destination, true, cancellationToken, decimalTypes, (Lz4Codec, null));
    }

    /// <summary>Writes the visible rows of a managed batch as an LZ4-compressed IPC file.</summary>
    /// <param name="batch">Decoded batch or slice.</param>
    /// <param name="destination">Writable output, which remains open.</param>
    /// <param name="cancellationToken">Write cancellation.</param>
    /// <returns>The number of rows written.</returns>
    /// <exception cref="ArgumentNullException">The batch or output is null.</exception>
    /// <exception cref="ArgumentException">The output is not writable.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static ValueTask<long> WriteLz4FileAsync(ArrowManagedBatch batch, Stream destination, CancellationToken cancellationToken) =>
        ExportAsync(batch, destination, true, Lz4Codec, cancellationToken);
}
