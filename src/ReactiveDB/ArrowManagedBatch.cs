// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Licensed under the MIT license. See LICENSE in the project root.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>A managed, immutable row window over a decoded Arrow record batch.</summary>
public sealed class ArrowManagedBatch
{
    private readonly string[] names;
    private readonly object?[][] columns;
    private readonly int offset;

    internal ArrowManagedBatch(string[] names, object?[][] columns, int offset, int length)
    {
        this.names = names;
        this.columns = columns;
        this.offset = offset;
        Length = length;
    }

    /// <summary>Gets the number of rows in this window.</summary>
    public int Length { get; }

    /// <summary>Gets the number of fields.</summary>
    public int ColumnCount => names.Length;

    /// <summary>Returns a field name.</summary>
    /// <param name="column">The field index.</param>
    /// <returns>The field name.</returns>
    public string GetName(int column) => names[column];

    /// <summary>Returns a value, preserving Arrow null validity.</summary>
    /// <param name="row">The window-relative row index.</param>
    /// <param name="column">The field index.</param>
    /// <returns>The value or null.</returns>
    public object? GetValue(int row, int column)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, Length);
        var value = columns[column][offset + row];
        return value is byte[] bytes ? bytes.ToArray() : value;
    }

    /// <summary>Creates a zero-copy row window, retaining the decoded storage.</summary>
    /// <param name="start">The window-relative start.</param>
    /// <param name="length">The number of rows.</param>
    /// <returns>A new managed window.</returns>
    public ArrowManagedBatch Slice(int start, int length)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(start);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(start, Length);
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(length, Length - start);
        return new(names, columns, offset + start, length);
    }
}

/// <summary>Managed Arrow batch import APIs.</summary>
public static partial class ArrowIpc
{
    /// <summary>Imports fully validated managed record batches from a caller-owned stream.</summary>
    /// <param name="source">The readable IPC stream, which remains open.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Decoded batches retaining nulls and variable-width value boundaries.</returns>
    public static async IAsyncEnumerable<ArrowManagedBatch> ReadBatchesAsync(
        Stream source,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!source.CanRead)
        {
            throw new ArgumentException("A readable stream is required.", nameof(source));
        }

        ArrowIpcField[]? fields = null;
        var prefix = new byte[PrefixSize];
        while (await ReadMessageAsync(source, prefix, fields is not null, cancellationToken).ConfigureAwait(false) is { } message)
        {
            if (fields is null)
            {
                fields = ReadSchema(message.Header);
                continue;
            }

            var (length, columns) = ReadBatch(message.Header, message.Body, fields);
            yield return new ArrowManagedBatch(fields.Select(field => field.Name).ToArray(), columns, 0, length);
        }

        if (fields is null)
        {
            throw new FormatException("The Arrow IPC stream ended before its schema message.");
        }
    }
}
