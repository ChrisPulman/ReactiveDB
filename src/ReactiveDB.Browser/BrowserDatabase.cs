// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace ReactiveDB.Browser;

/// <summary>Pairs the regular reactive database with explicit browser checkpoint publication.</summary>
[System.Diagnostics.DebuggerDisplay("Name = {_name}, Version = {Database.Current.Version}")]
public sealed class BrowserDatabase : IDisposable
{
    /// <summary>Atomic checkpoint backend.</summary>
    private readonly IBrowserCheckpointStore _store;

    /// <summary>Serialization bindings.</summary>
    private readonly DatabaseSchema _schema;

    /// <summary>Storage key.</summary>
    private readonly string _name;

    /// <summary>Serializes checkpoint publication.</summary>
    private readonly SemaphoreSlim _publication = new(1, 1);

    /// <summary>Stored revision on which this handle is based. Only the owner of the publication gate changes it.</summary>
    private string _revision;

    /// <summary>Initializes a new instance of the <see cref="BrowserDatabase"/> class.</summary>
    /// <param name="database">Recovered catalog.</param>
    /// <param name="store">Storage provider.</param>
    /// <param name="schema">Serialization bindings.</param>
    /// <param name="name">Storage key.</param>
    /// <param name="revision">Stored revision of the catalog.</param>
    private BrowserDatabase(Database database, IBrowserCheckpointStore store, DatabaseSchema schema, string name, string revision)
    {
        Database = database;
        _store = store;
        _schema = schema;
        _name = name;
        _revision = revision;
    }

    /// <summary>Gets the normal database, including WatchAsync, transactions and ToSignal extensions.</summary>
    public Database Database { get; }

    /// <summary>Opens a stored .dbrx image or starts an empty database.</summary>
    /// <param name="store">Browser checkpoint provider.</param>
    /// <param name="name">Logical database key.</param>
    /// <param name="schema">Typed serialization registrations.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The opened database.</returns>
    /// <exception cref="ArgumentNullException">The store, name or schema is null.</exception>
    /// <exception cref="ArgumentException">The name is blank.</exception>
    /// <exception cref="OperationCanceledException">Cancellation was requested before or during recovery.</exception>
    public static async ValueTask<BrowserDatabase> OpenAsync(IBrowserCheckpointStore store, string name, DatabaseSchema schema, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        cancellationToken.ThrowIfCancellationRequested();
        var stored = store is IVersionedBrowserCheckpointStore versioned
            ? await versioned.ReadVersionedAsync(name, cancellationToken).ConfigureAwait(false)
            : new(await store.ReadAsync(name, cancellationToken).ConfigureAwait(false), string.Empty);
        cancellationToken.ThrowIfCancellationRequested();
        var database = stored.Image is null ? new Database() : await Database.FromCheckpointAsync(stored.Image, schema, cancellationToken).ConfigureAwait(false);
        return new(database, store, schema, name, stored.Revision);
    }

    /// <summary>Releases the publication gate after all operations have completed.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _publication.Dispose();

    /// <summary>Opens the stored image again, for example after a save reported a conflict.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A new handle with the stored data. This handle keeps its own data and remains usable for reads.</returns>
    /// <exception cref="OperationCanceledException">Cancellation was requested before or during recovery.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<BrowserDatabase> ReloadAsync(CancellationToken cancellationToken) => OpenAsync(_store, _name, _schema, cancellationToken);

    /// <summary>Serializes a consistent snapshot as a desktop-compatible .dbrx image.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Complete checksummed image.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<byte[]> ExportAsync(CancellationToken cancellationToken) => ExportSnapshotAsync(Database.Current, cancellationToken);

    /// <summary>Publishes the current snapshot. Call after a group of in-memory mutations.</summary>
    /// <param name="cancellationToken">Cancels before storage publication.</param>
    /// <returns>The version persisted by this operation.</returns>
    /// <exception cref="BrowserCheckpointConflictException">Another tab or handle stored newer data. It was not replaced.</exception>
    /// <remarks>
    /// Mutations through Database become durable only after this operation completes. After a conflict every later save
    /// of this handle fails too: use <see cref="ReloadAsync"/>. A store without <see cref="IVersionedBrowserCheckpointStore"/>
    /// cannot detect conflicts and keeps the last save.
    /// </remarks>
    public async ValueTask<long> SaveAsync(CancellationToken cancellationToken)
    {
        await _publication.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var snapshot = Database.Current;
            var image = await ExportSnapshotAsync(snapshot, cancellationToken).ConfigureAwait(false);
            if (_store is IVersionedBrowserCheckpointStore versioned)
            {
                _revision = await versioned.WriteVersionedAsync(_name, image, _revision, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                await _store.WriteAsync(_name, image, cancellationToken).ConfigureAwait(false);
            }

            return snapshot.Version;
        }
        finally
        {
            _ = _publication.Release();
        }
    }

    /// <summary>Serializes the exact captured snapshot for export or publication.</summary>
    /// <param name="snapshot">Immutable captured state.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Complete checkpoint bytes.</returns>
    private async ValueTask<byte[]> ExportSnapshotAsync(DatabaseSnapshot snapshot, CancellationToken cancellationToken)
    {
        await using var stream = new MemoryStream();
        await DatabaseBackup.WriteToStreamAsync(snapshot, stream, _schema, cancellationToken).ConfigureAwait(false);
        return stream.ToArray();
    }
}
