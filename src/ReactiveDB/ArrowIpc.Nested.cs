// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Arrow IPC writing with explicit nested field descriptions.</summary>
public static partial class ArrowIpc
{
    /// <summary>Writes rows to an Arrow IPC stream using an explicit nested schema.</summary>
    /// <param name="rows">Source rows keyed by top-level field name.</param>
    /// <param name="schema">Ordered column names and field descriptions.</param>
    /// <param name="destination">Writable stream, which remains open.</param>
    /// <param name="cancellationToken">Enumeration and output cancellation.</param>
    /// <returns>The number of rows written.</returns>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="ArgumentException">The schema or destination is invalid.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ValueTask<long> WriteNestedStreamAsync(
        IAsyncEnumerable<IReadOnlyDictionary<string, object?>> rows,
        IReadOnlyDictionary<string, ArrowNestedType> schema,
        Stream destination,
        CancellationToken cancellationToken) =>
        WriteNestedIpcAsync(rows, schema, ArrowIpcCompression.None, destination, false, cancellationToken);

    /// <summary>Writes compressed rows to an Arrow IPC stream using an explicit nested schema.</summary>
    /// <param name="rows">Source rows keyed by top-level field name.</param>
    /// <param name="schema">Ordered column names and field descriptions.</param>
    /// <param name="compression">Per-buffer compression policy.</param>
    /// <param name="destination">Writable stream, which remains open.</param>
    /// <param name="cancellationToken">Enumeration and output cancellation.</param>
    /// <returns>The number of rows written.</returns>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="ArgumentException">The schema or destination is invalid.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The compression policy is unknown.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ValueTask<long> WriteNestedStreamAsync(
        IAsyncEnumerable<IReadOnlyDictionary<string, object?>> rows,
        IReadOnlyDictionary<string, ArrowNestedType> schema,
        ArrowIpcCompression compression,
        Stream destination,
        CancellationToken cancellationToken) =>
        WriteNestedIpcAsync(rows, schema, compression, destination, false, cancellationToken);

    /// <summary>Writes rows to an Arrow IPC file using an explicit nested schema.</summary>
    /// <param name="rows">Source rows keyed by top-level field name.</param>
    /// <param name="schema">Ordered column names and field descriptions.</param>
    /// <param name="destination">Writable stream, which remains open.</param>
    /// <param name="cancellationToken">Enumeration and output cancellation.</param>
    /// <returns>The number of rows written.</returns>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="ArgumentException">The schema or destination is invalid.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ValueTask<long> WriteNestedFileAsync(
        IAsyncEnumerable<IReadOnlyDictionary<string, object?>> rows,
        IReadOnlyDictionary<string, ArrowNestedType> schema,
        Stream destination,
        CancellationToken cancellationToken) =>
        WriteNestedIpcAsync(rows, schema, ArrowIpcCompression.None, destination, true, cancellationToken);

    /// <summary>Writes compressed rows to an Arrow IPC file using an explicit nested schema.</summary>
    /// <param name="rows">Source rows keyed by top-level field name.</param>
    /// <param name="schema">Ordered column names and field descriptions.</param>
    /// <param name="compression">Per-buffer compression policy.</param>
    /// <param name="destination">Writable stream, which remains open.</param>
    /// <param name="cancellationToken">Enumeration and output cancellation.</param>
    /// <returns>The number of rows written.</returns>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="ArgumentException">The schema or destination is invalid.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The compression policy is unknown.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ValueTask<long> WriteNestedFileAsync(
        IAsyncEnumerable<IReadOnlyDictionary<string, object?>> rows,
        IReadOnlyDictionary<string, ArrowNestedType> schema,
        ArrowIpcCompression compression,
        Stream destination,
        CancellationToken cancellationToken) =>
        WriteNestedIpcAsync(rows, schema, compression, destination, true, cancellationToken);

    /// <summary>Validates nested field descriptions and starts the shared IPC writer.</summary>
    /// <param name="rows">Source rows.</param>
    /// <param name="schema">Ordered nested field descriptions.</param>
    /// <param name="compression">Per-buffer compression policy.</param>
    /// <param name="destination">Writable output.</param>
    /// <param name="file">Whether to include file framing and footer.</param>
    /// <param name="cancellationToken">Enumeration and output cancellation.</param>
    /// <returns>The number of rows written.</returns>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="ArgumentException">The schema or destination is invalid.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The compression policy is unknown.</exception>
    private static ValueTask<long> WriteNestedIpcAsync(
        IAsyncEnumerable<IReadOnlyDictionary<string, object?>> rows,
        IReadOnlyDictionary<string, ArrowNestedType> schema,
        ArrowIpcCompression compression,
        Stream destination,
        bool file,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(destination);
        if (!destination.CanWrite)
        {
            throw new ArgumentException("Stream must be writable.", nameof(destination));
        }

        byte? codec = compression switch
        {
            ArrowIpcCompression.None => null,
            ArrowIpcCompression.Lz4 => Lz4Codec,
            ArrowIpcCompression.Zstandard => ZstdCodec,
            _ => throw new ArgumentOutOfRangeException(nameof(compression)),
        };

        var columns = new List<KeyValuePair<string, Type>>();
        var descriptors = new List<ArrowIpcField>();
        var nodeCount = 0;
        foreach (var column in schema)
        {
            ArgumentException.ThrowIfNullOrEmpty(column.Key, nameof(schema));
            ArgumentNullException.ThrowIfNull(column.Value);
            var field = column.Value.Field with { Name = column.Key };
            if (field.SchemaNodeCount > MaximumFields - nodeCount)
            {
                throw new ArgumentException("Schema contains too many fields.", nameof(schema));
            }

            nodeCount += field.SchemaNodeCount;
            columns.Add(new(column.Key, ExportType(field)));
            descriptors.Add(field);
        }

        if (columns.Count == 0)
        {
            throw new ArgumentException("Schema must contain columns.", nameof(schema));
        }

        return new WriteOutput([.. columns], destination, cancellationToken, [.. descriptors]).Run(rows, file, codec);
    }
}
