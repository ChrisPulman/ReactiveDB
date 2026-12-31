// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Browser;

/// <summary>Stores .dbrx images as Uint8Array values in real IndexedDB transactions.</summary>
[System.Diagnostics.DebuggerDisplay("Read = {_read}, Write = {_write}")]
public sealed class IndexedDbCheckpointStore : IVersionedBrowserCheckpointStore
{
    /// <summary>Separates revisions from the image. Base64 text never contains it.</summary>
    private const char Separator = ':';

    /// <summary>Message of the storage module for a refused revision.</summary>
    private const string ConflictMessage = "REACTIVEDB_CHECKPOINT_CONFLICT";

    /// <summary>Read binding.</summary>
    private readonly Func<string, Task<string>> _read;

    /// <summary>Write binding.</summary>
    private readonly Func<string, string, Task> _write;

    /// <summary>Initializes a new instance of the <see cref="IndexedDbCheckpointStore"/> class.</summary>
    /// <param name="read">Read binding to the storage module's readImage export.</param>
    /// <param name="write">Write binding to the storage module's writeImage export.</param>
    /// <remarks>The browser application loads reactivedb-storage.js of the same package version before supplying its JavaScript bindings.</remarks>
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
        var value = await ReadTextAsync(name, cancellationToken).ConfigureAwait(false);
        return Decode(value, value.IndexOf(Separator, StringComparison.Ordinal));
    }

    /// <inheritdoc/>
    /// <remarks>This replaces every stored image. Later saves of other handles report a conflict.</remarks>
    public async ValueTask WriteAsync(string name, ReadOnlyMemory<byte> checkpoint, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        cancellationToken.ThrowIfCancellationRequested();
        await _write(name, Convert.ToBase64String(checkpoint.Span)).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">The storage module belongs to an older package and has no revisions.</exception>
    public async ValueTask<BrowserCheckpoint> ReadVersionedAsync(string name, CancellationToken cancellationToken)
    {
        var value = await ReadTextAsync(name, cancellationToken).ConfigureAwait(false);
        var separator = value.IndexOf(Separator, StringComparison.Ordinal);
        if (separator < 0)
        {
            throw new InvalidOperationException("The storage module has no revisions, so another tab could lose data. Use reactivedb-storage.js of this package version.");
        }

        return new(Decode(value, separator), value[..separator]);
    }

    /// <inheritdoc/>
    public async ValueTask<string> WriteVersionedAsync(string name, ReadOnlyMemory<byte> checkpoint, string expectedRevision, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(expectedRevision);
        cancellationToken.ThrowIfCancellationRequested();
        var revision = Guid.NewGuid().ToString("N");
        try
        {
            await _write(name, $"{expectedRevision}{Separator}{revision}{Separator}{Convert.ToBase64String(checkpoint.Span)}").ConfigureAwait(false);
        }
        catch (Exception error) when (error.Message.Contains(ConflictMessage, StringComparison.Ordinal))
        {
            throw BrowserCheckpointConflictException.Create(name, error);
        }

        return revision;
    }

    /// <summary>Decodes the image behind the revision.</summary>
    /// <param name="value">Text of the storage module.</param>
    /// <param name="separator">Position of the separator, or a negative number without a revision.</param>
    /// <returns>The image, or null when the key is absent.</returns>
    private static byte[]? Decode(string value, int separator)
    {
        var image = value[(separator + 1)..];
        return image.Length == 0 ? null : Convert.FromBase64String(image);
    }

    /// <summary>Reads the text of one key.</summary>
    /// <param name="name">Logical database key.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Text of the storage module.</returns>
    private async ValueTask<string> ReadTextAsync(string name, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        cancellationToken.ThrowIfCancellationRequested();
        var value = await _read(name).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        return value;
    }
}
