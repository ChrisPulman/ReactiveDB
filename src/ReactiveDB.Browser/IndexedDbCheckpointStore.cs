// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Browser;

/// <summary>Stores .dbrx images as Uint8Array values in real IndexedDB transactions.</summary>
[System.Diagnostics.DebuggerDisplay("Read = {_read}, Write = {_write}")]
public sealed class IndexedDbCheckpointStore : IBrowserCheckpointStore
{
    /// <summary>Read binding.</summary>
    private readonly Func<string, Task<string>> _read;

    /// <summary>Write binding.</summary>
    private readonly Func<string, string, Task> _write;

    /// <summary>Initializes a new instance of the <see cref="IndexedDbCheckpointStore"/> class.</summary>
    /// <param name="read">Read binding to the storage module's readImage export.</param>
    /// <param name="write">Write binding to the storage module's writeImage export.</param>
    /// <remarks>The browser application loads reactivedb-storage.js before supplying its JavaScript bindings.</remarks>
    public IndexedDbCheckpointStore(Func<string, Task<string>> read, Func<string, string, Task> write)
    {
        ArgumentNullException.ThrowIfNull(read);
        ArgumentNullException.ThrowIfNull(write);
        _read = read;
        _write = write;
    }

    /// <inheritdoc/>
    public async ValueTask<byte[]?> ReadAsync(string name, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        cancellationToken.ThrowIfCancellationRequested();
        var value = await _read(name).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        return value.Length == 0 ? null : Convert.FromBase64String(value);
    }

    /// <inheritdoc/>
    public async ValueTask WriteAsync(string name, ReadOnlyMemory<byte> checkpoint, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        cancellationToken.ThrowIfCancellationRequested();
        await _write(name, Convert.ToBase64String(checkpoint.Span)).ConfigureAwait(false);
    }
}
