// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Portable flat Parquet serialization.</summary>
public static partial class Parquet
{
    /// <summary>Buffer size for asynchronous file output.</summary>
    private const int ExportBufferSize = 4096;

    /// <summary>Writes a complete file beside the destination and atomically replaces the destination after successful serialization.</summary>
    /// <param name="rows">Input rows.</param>
    /// <param name="schema">Ordered column names and exact CLR types.</param>
    /// <param name="path">Destination file path.</param>
    /// <param name="cancellationToken">Cancellation signal checked before publication.</param>
    /// <returns>The number of rows written.</returns>
    /// <remarks>
    /// A successful return is a durable acknowledgement: the staged file was flushed to stable storage, renamed over the destination,
    /// and its directory was flushed. An <see cref="IOException"/> after the rename means the new file is visible but its survival
    /// after power loss is indeterminate; the barrier is not retried. See docs/durability.md.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ValueTask<long> ExportAsync(
        IAsyncEnumerable<IReadOnlyDictionary<string, object?>> rows,
        IReadOnlyDictionary<string, Type> schema,
        string path,
        CancellationToken cancellationToken) =>
        ExportAsync(rows, schema, path, StorageBarrier.Platform, cancellationToken);

    /// <summary>Writes a complete file beside the destination and durably replaces the destination through a supplied stable-storage barrier.</summary>
    /// <param name="rows">Input rows.</param>
    /// <param name="schema">Ordered column names and exact CLR types.</param>
    /// <param name="path">Destination file path.</param>
    /// <param name="barrier">Stable-storage barrier for the staged file and its directory.</param>
    /// <param name="cancellationToken">Cancellation signal checked before publication.</param>
    /// <returns>The number of rows written.</returns>
    internal static async ValueTask<long> ExportAsync(
        IAsyncEnumerable<IReadOnlyDictionary<string, object?>> rows,
        IReadOnlyDictionary<string, Type> schema,
        string path,
        StorageBarrier barrier,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        cancellationToken.ThrowIfCancellationRequested();
        var destination = Path.GetFullPath(path);
        var temporary = Path.Combine(Path.GetDirectoryName(destination)!, $"{Guid.NewGuid():N}.tmp");
        var ownsTemporary = false;
        try
        {
            long count;
            await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, ExportBufferSize, FileOptions.Asynchronous | FileOptions.WriteThrough))
            {
                ownsTemporary = true;
                count = await WriteAsync(rows, schema, stream, cancellationToken).ConfigureAwait(false);
                await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
            }

            cancellationToken.ThrowIfCancellationRequested();
            barrier.Publish(temporary, destination, overwrite: true, cancellationToken);
            ownsTemporary = false;
            return count;
        }
        finally
        {
            if (ownsTemporary)
            {
                File.Delete(temporary);
            }
        }
    }
}
