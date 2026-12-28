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

    /// <summary>Initializes a new instance of the <see cref="BrowserDatabase"/> class.</summary>
    /// <param name="database">Recovered catalog.</param>
    /// <param name="store">Storage provider.</param>
    /// <param name="schema">Serialization bindings.</param>
    /// <param name="name">Storage key.</param>
    private BrowserDatabase(Database database, IBrowserCheckpointStore store, DatabaseSchema schema, string name)
    {
        Database = database;
        _store = store;
        _schema = schema;
        _name = name;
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
        var bytes = await store.ReadAsync(name, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        var database = bytes is null ? new Database() : await Database.FromCheckpointAsync(bytes, schema, cancellationToken).ConfigureAwait(false);
        return new(database, store, schema, name);
    }

    /// <summary>Releases the publication gate after all operations have completed.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _publication.Dispose();

    /// <summary>Serializes a consistent snapshot as a desktop-compatible .dbrx image.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Complete checksummed image.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<byte[]> ExportAsync(CancellationToken cancellationToken) => ExportSnapshotAsync(Database.Current, cancellationToken);

    /// <summary>Publishes the current snapshot. Call after a group of in-memory mutations.</summary>
    /// <param name="cancellationToken">Cancels before storage publication.</param>
    /// <returns>The version persisted by this operation.</returns>
    /// <remarks>Mutations through Database become durable only after this operation completes. Concurrent handles use last-writer-wins.</remarks>
    public async ValueTask<long> SaveAsync(CancellationToken cancellationToken)
    {
        await _publication.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var snapshot = Database.Current;
            var image = await ExportSnapshotAsync(snapshot, cancellationToken).ConfigureAwait(false);
            await _store.WriteAsync(_name, image, cancellationToken).ConfigureAwait(false);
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
