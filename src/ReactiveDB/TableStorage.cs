// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace ReactiveDB;

/// <summary>Native AOT compatible JSON snapshot persistence.</summary>
public static class TableStorage
{
    /// <summary>File buffer size in bytes.</summary>
    private const int BufferSize = 4096;

    /// <summary>Saves rows to a sibling temporary file and atomically replaces the destination.</summary>
    /// <typeparam name="TKey">Primary key type.</typeparam>
    /// <typeparam name="TRow">Row type.</typeparam>
    /// <param name="table">Source table.</param>
    /// <param name="path">Snapshot file.</param>
    /// <param name="jsonTypeInfo">Generated array metadata.</param>
    /// <param name="cancellationToken">Cancels the file operation.</param>
    /// <returns>The asynchronous operation.</returns>
    /// <remarks>
    /// A successful return is a durable acknowledgement: the staged snapshot was flushed to stable storage, renamed over the destination,
    /// and its directory was flushed. An <see cref="IOException"/> after the rename means the new snapshot is visible but its survival
    /// after power loss is indeterminate; the barrier is not retried. See docs/durability.md.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ValueTask SaveAsync<TKey, TRow>(
        Table<TKey, TRow> table,
        string path,
        JsonTypeInfo<TRow[]> jsonTypeInfo,
        CancellationToken cancellationToken)
        where TKey : notnull =>
        SaveAsync(table, path, jsonTypeInfo, StorageBarrier.Platform, cancellationToken);

    /// <summary>Loads a complete snapshot into a new table, leaving existing tables untouched on failure.</summary>
    /// <typeparam name="TKey">Primary key type.</typeparam>
    /// <typeparam name="TRow">Row type.</typeparam>
    /// <param name="path">Snapshot file.</param>
    /// <param name="keySelector">Primary key extractor.</param>
    /// <param name="jsonTypeInfo">Generated array metadata.</param>
    /// <param name="cancellationToken">Cancels the file operation.</param>
    /// <returns>A new table with the restored rows.</returns>
    /// <exception cref="JsonException">Invalid snapshot data.</exception>
    public static async ValueTask<Table<TKey, TRow>> LoadAsync<TKey, TRow>(
        string path,
        Func<TRow, TKey> keySelector,
        JsonTypeInfo<TRow[]> jsonTypeInfo,
        CancellationToken cancellationToken)
        where TKey : notnull
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(keySelector);
        ArgumentNullException.ThrowIfNull(jsonTypeInfo);
        cancellationToken.ThrowIfCancellationRequested();
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, FileOptions.Asynchronous | FileOptions.SequentialScan);
        var rows = await JsonSerializer.DeserializeAsync(stream, jsonTypeInfo, cancellationToken).ConfigureAwait(false)
            ?? throw new JsonException("A table snapshot must contain an array of rows.");
        var table = new Table<TKey, TRow>(keySelector);
        try
        {
            _ = await table.InsertAsync(rows, cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException exception)
        {
            throw new JsonException("A table snapshot must not contain duplicate primary keys.", exception);
        }

        cancellationToken.ThrowIfCancellationRequested();
        return table;
    }

    /// <summary>Saves rows to a sibling temporary file and durably replaces the destination through a supplied stable-storage barrier.</summary>
    /// <typeparam name="TKey">Primary key type.</typeparam>
    /// <typeparam name="TRow">Row type.</typeparam>
    /// <param name="table">Source table.</param>
    /// <param name="path">Snapshot file.</param>
    /// <param name="jsonTypeInfo">Generated array metadata.</param>
    /// <param name="barrier">Stable-storage barrier for the staged file and its directory.</param>
    /// <param name="cancellationToken">Cancels the file operation.</param>
    /// <returns>The asynchronous operation.</returns>
    internal static async ValueTask SaveAsync<TKey, TRow>(
        Table<TKey, TRow> table,
        string path,
        JsonTypeInfo<TRow[]> jsonTypeInfo,
        StorageBarrier barrier,
        CancellationToken cancellationToken)
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(jsonTypeInfo);
        cancellationToken.ThrowIfCancellationRequested();
        var rows = CopyRows(table.Current, cancellationToken);
        var fullPath = Path.GetFullPath(path);
        var temporaryPath = $"{fullPath}.{Guid.NewGuid():N}.tmp";
        try
        {
            await using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, BufferSize, FileOptions.Asynchronous | FileOptions.WriteThrough))
            {
                await JsonSerializer.SerializeAsync(stream, rows, jsonTypeInfo, cancellationToken).ConfigureAwait(false);
                await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
            }

            cancellationToken.ThrowIfCancellationRequested();
            barrier.Publish(temporaryPath, fullPath, overwrite: true, cancellationToken);
        }
        finally
        {
            File.Delete(temporaryPath);
        }
    }

    /// <summary>Materializes the rows of a captured index for generated array serializers.</summary>
    /// <typeparam name="TKey">Primary key type.</typeparam>
    /// <typeparam name="TRow">Row value type.</typeparam>
    /// <param name="state">Table snapshot.</param>
    /// <param name="cancellationToken">Cancels copying.</param>
    /// <returns>Array of row values.</returns>
    internal static TRow[] CopyRows<TKey, TRow>(Table<TKey, TRow>.Snapshot state, CancellationToken cancellationToken)
        where TKey : notnull
    {
        cancellationToken.ThrowIfCancellationRequested();
        var index = state.Rows;
        var rows = new TRow[index.Count];
        var position = 0;
        foreach (var pair in index)
        {
            cancellationToken.ThrowIfCancellationRequested();
            rows[position] = pair.Value;
            position++;
        }

        return rows;
    }
}
