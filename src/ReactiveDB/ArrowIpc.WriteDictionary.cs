// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Arrow IPC writing with dictionary encoding.</summary>
public static partial class ArrowIpc
{
    /// <summary>Writes rows as a dictionary-encoded Arrow IPC stream.</summary>
    /// <param name="rows">Input rows, such as query results.</param>
    /// <param name="schema">Ordered column names and exact CLR types.</param>
    /// <param name="encoding">Dictionary encoding and compression options.</param>
    /// <param name="destination">Writable stream, which remains open.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>The number of rows written.</returns>
    /// <exception cref="ArgumentException">The stream is not writable, or the schema or a value is invalid.</exception>
    /// <exception cref="ArgumentNullException">An argument or row is null.</exception>
    public static ValueTask<long> WriteDictionaryStreamAsync(
        IAsyncEnumerable<IReadOnlyDictionary<string, object?>> rows,
        IReadOnlyDictionary<string, Type> schema,
        ArrowDictionaryEncoding encoding,
        Stream destination,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(encoding);
        return WriteIpcAsync(rows, schema, destination, false, cancellationToken, null, (encoding.Codec, encoding));
    }

    /// <summary>Writes a dictionary-encoded IPC stream with explicit decimal field metadata.</summary>
    /// <param name="rows">Source rows.</param>
    /// <param name="schema">Column names and CLR types including <see cref="ArrowDecimalValue"/>.</param>
    /// <param name="decimalTypes">One descriptor per decimal column, keyed by name.</param>
    /// <param name="encoding">Dictionary encoding and compression options.</param>
    /// <param name="destination">Writable stream to leave open.</param>
    /// <param name="cancellationToken">Enumeration and output cancellation.</param>
    /// <returns>Written row count.</returns>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    public static ValueTask<long> WriteDictionaryStreamAsync(
        IAsyncEnumerable<IReadOnlyDictionary<string, object?>> rows,
        IReadOnlyDictionary<string, Type> schema,
        IReadOnlyDictionary<string, ArrowDecimalType> decimalTypes,
        ArrowDictionaryEncoding encoding,
        Stream destination,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(decimalTypes);
        ArgumentNullException.ThrowIfNull(encoding);
        return WriteIpcAsync(rows, schema, destination, false, cancellationToken, decimalTypes, (encoding.Codec, encoding));
    }

    /// <summary>Writes the visible rows of a managed batch as a dictionary-encoded IPC stream.</summary>
    /// <param name="batch">Decoded batch or slice.</param>
    /// <param name="encoding">Dictionary encoding and compression options.</param>
    /// <param name="destination">Writable output, which remains open.</param>
    /// <param name="cancellationToken">Write cancellation.</param>
    /// <returns>The number of rows written.</returns>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="ArgumentException">The output is not writable.</exception>
    public static ValueTask<long> WriteDictionaryStreamAsync(
        ArrowManagedBatch batch,
        ArrowDictionaryEncoding encoding,
        Stream destination,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(encoding);
        return ExportAsync(batch, destination, false, encoding.Codec, cancellationToken, encoding);
    }

    /// <summary>Writes rows as a dictionary-encoded Arrow IPC file.</summary>
    /// <param name="rows">Input rows, such as query results.</param>
    /// <param name="schema">Ordered column names and exact CLR types.</param>
    /// <param name="encoding">Dictionary encoding and compression options.</param>
    /// <param name="destination">Writable stream, which remains open.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>The number of rows written.</returns>
    /// <exception cref="ArgumentException">The stream is not writable, or the schema or a value is invalid.</exception>
    /// <exception cref="ArgumentNullException">An argument or row is null.</exception>
    public static ValueTask<long> WriteDictionaryFileAsync(
        IAsyncEnumerable<IReadOnlyDictionary<string, object?>> rows,
        IReadOnlyDictionary<string, Type> schema,
        ArrowDictionaryEncoding encoding,
        Stream destination,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(encoding);
        return WriteIpcAsync(rows, schema, destination, true, cancellationToken, null, (encoding.Codec, encoding));
    }

    /// <summary>Writes a dictionary-encoded IPC file with explicit decimal field metadata.</summary>
    /// <param name="rows">Source rows.</param>
    /// <param name="schema">Column names and CLR types including <see cref="ArrowDecimalValue"/>.</param>
    /// <param name="decimalTypes">One descriptor per decimal column, keyed by name.</param>
    /// <param name="encoding">Dictionary encoding and compression options.</param>
    /// <param name="destination">Writable stream to leave open.</param>
    /// <param name="cancellationToken">Enumeration and output cancellation.</param>
    /// <returns>Written row count.</returns>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    public static ValueTask<long> WriteDictionaryFileAsync(
        IAsyncEnumerable<IReadOnlyDictionary<string, object?>> rows,
        IReadOnlyDictionary<string, Type> schema,
        IReadOnlyDictionary<string, ArrowDecimalType> decimalTypes,
        ArrowDictionaryEncoding encoding,
        Stream destination,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(decimalTypes);
        ArgumentNullException.ThrowIfNull(encoding);
        return WriteIpcAsync(rows, schema, destination, true, cancellationToken, decimalTypes, (encoding.Codec, encoding));
    }

    /// <summary>Writes the visible rows of a managed batch as a dictionary-encoded IPC file.</summary>
    /// <param name="batch">Decoded batch or slice.</param>
    /// <param name="encoding">Dictionary encoding and compression options.</param>
    /// <param name="destination">Writable output, which remains open.</param>
    /// <param name="cancellationToken">Write cancellation.</param>
    /// <returns>The number of rows written.</returns>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="ArgumentException">The output is not writable.</exception>
    public static ValueTask<long> WriteDictionaryFileAsync(
        ArrowManagedBatch batch,
        ArrowDictionaryEncoding encoding,
        Stream destination,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(encoding);
        return ExportAsync(batch, destination, true, encoding.Codec, cancellationToken, encoding);
    }
}
