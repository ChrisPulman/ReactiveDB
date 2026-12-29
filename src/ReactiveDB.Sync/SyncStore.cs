// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Text.Json;

namespace ReactiveDB.Sync;

/// <summary>Owns an append-only durable application change set and deterministic last-writer-wins projection.</summary>
/// <remarks>All mutations must use this API. The host owns authentication and authorization of remote changes.</remarks>
[System.Diagnostics.DebuggerDisplay("Replica = {Replica}")]
public sealed partial class SyncStore : IAsyncDisposable
{
    /// <summary>Retained immutable change table.</summary>
    internal static readonly TableDefinition<string, SyncChange> Changes = new TableDefinition<string, SyncChange>("sync_changes", static change => change.Id)
        .WithColumn("payload", static change => JsonSerializer.Serialize(change, SyncJson.Default.SyncChange));

    /// <summary>Durable local identity table.</summary>
    internal static readonly TableDefinition<Guid, SyncReplica> Replicas = new("sync_replica", static replica => replica.Id);

    /// <summary>Owned persistent file.</summary>
    private readonly DatabaseFile _file;

    /// <summary>Serializes local edits and remote imports.</summary>
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>Wall clock that limits remote clocks.</summary>
    private readonly TimeProvider _time;

    /// <summary>Facts about the committed history, or null when they must be read again. Used only inside the gate.</summary>
    private SyncHistory? _history;

    /// <summary>Initializes a new instance of the <see cref="SyncStore"/> class.</summary>
    /// <param name="file">Owned file.</param>
    /// <param name="replica">Local identity.</param>
    /// <param name="time">Wall clock.</param>
    private SyncStore(DatabaseFile file, Guid replica, TimeProvider time)
    {
        _file = file;
        _time = time;
        Replica = replica;
    }

    /// <summary>Gets the query exposing the complete retained change set as JSON payloads.</summary>
    public static string SnapshotSql => "SELECT payload FROM sync_changes";

    /// <summary>Gets the durable local identity. Never use one identity concurrently on different files.</summary>
    public Guid Replica { get; }

    /// <summary>Gets how often the complete history was read to find positions and clocks.</summary>
    internal int HistoryReads { get; private set; }

    /// <summary>Opens a sync file without cancellation.</summary>
    /// <param name="path">Local path.</param>
    /// <param name="replica">Unique local identity.</param>
    /// <returns>The owned store.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static ValueTask<SyncStore> OpenAsync(string path, Guid replica) => OpenAsync(path, replica, CancellationToken.None);

    /// <summary>Opens a sync file and verifies that its persisted identity matches the requested replica.</summary>
    /// <param name="path">Local .dbrx path.</param>
    /// <param name="replica">Stable, nonempty identity unique to this file.</param>
    /// <param name="cancellationToken">Operation cancellation.</param>
    /// <returns>The owned sync store.</returns>
    /// <exception cref="ArgumentException">Replica identity is empty.</exception>
    /// <exception cref="InvalidOperationException">Persisted identity does not match.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static ValueTask<SyncStore> OpenAsync(string path, Guid replica, CancellationToken cancellationToken) =>
        OpenAsync(path, replica, TimeProvider.System, cancellationToken);

    /// <summary>Returns all retained immutable changes, including tombstones and losing conflicts.</summary>
    /// <returns>A consistent complete change set.</returns>
    public ImmutableArray<SyncChange> Export() => [.. Rows().Values];

    /// <summary>Returns winning changes by application key, including tombstones.</summary>
    /// <returns>A consistent projection with ordinal keys.</returns>
    public ImmutableDictionary<string, SyncChange> Snapshot()
    {
        var result = ImmutableDictionary.CreateBuilder<string, SyncChange>(StringComparer.Ordinal);
        foreach (var change in Export())
        {
            if (!result.TryGetValue(change.Key, out var previous) || Compare(change, previous) > 0)
            {
                result[change.Key] = change;
            }
        }

        return result.ToImmutable();
    }

    /// <summary>Stores a local change without cancellation.</summary>
    /// <param name="key">Application key.</param>
    /// <param name="value">Value or null to delete.</param>
    /// <returns>The committed change.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<SyncChange> SetAsync(string key, string? value) => SetAsync(key, value, CancellationToken.None);

    /// <summary>Durably stores a local application value; null creates a retained deletion tombstone.</summary>
    /// <param name="key">Application key.</param>
    /// <param name="value">Opaque value, or null to delete.</param>
    /// <param name="cancellationToken">Operation cancellation.</param>
    /// <returns>The committed change, safe to resend.</returns>
    /// <exception cref="OverflowException">An earlier version accepted a clock that is so large that peers would refuse this edit.</exception>
    public async ValueTask<SyncChange> SetAsync(string key, string? value, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var history = ReadHistory();
            var sequence = history.Origins.GetValueOrDefault(Replica)?.Last ?? 0;
            var next = new SyncChange(Replica, checked(sequence + 1), SyncClock.Next(history.Clock, _time), key, value, value is null);
            await InsertAsync([next], cancellationToken).ConfigureAwait(false);
            return next;
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    /// <summary>Imports a batch without cancellation.</summary>
    /// <param name="changes">Remote changes.</param>
    /// <returns>Number of new changes.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> ApplyAsync(IEnumerable<SyncChange> changes) => ApplyAsync(changes, CancellationToken.None);

    /// <summary>Atomically imports a batch. Exact duplicates are ignored; reused identities with different content are rejected.</summary>
    /// <param name="changes">Remote complete or incremental change set.</param>
    /// <param name="cancellationToken">Operation cancellation.</param>
    /// <returns>Number of newly committed changes.</returns>
    /// <exception cref="ArgumentException">A change is invalid, or its clock exceeds 2^52 plus 2^20 for each second since 1970-01-01 UTC.</exception>
    /// <exception cref="InvalidOperationException">An identity has different content.</exception>
    public async ValueTask<int> ApplyAsync(IEnumerable<SyncChange> changes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(changes);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var rows = Rows();
            var limit = SyncClock.Limit(_time);
            var pending = new Dictionary<string, SyncChange>(StringComparer.Ordinal);
            foreach (var change in changes)
            {
                Validate(change, nameof(changes));
                var id = change.Id;
                if (rows.TryGetValue(id, out var previous) || pending.TryGetValue(id, out previous))
                {
                    if (previous != change)
                    {
                        throw new InvalidOperationException("A change identity was reused with different content.");
                    }
                }
                else if (change.Clock > limit)
                {
                    throw new ArgumentException("The clock of a remote change is unreasonable.", nameof(changes));
                }
                else
                {
                    pending.Add(id, change);
                }
            }

            if (pending.Count > 0)
            {
                await InsertAsync(pending.Values, cancellationToken).ConfigureAwait(false);
            }

            return pending.Count;
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    /// <summary>Creates an allowlisted reactive endpoint for pulling retained changes over the existing authenticated link.</summary>
    /// <param name="operation">Registered operation name.</param>
    /// <param name="authorize">Host certificate identity and operation authorization policy.</param>
    /// <returns>A host-served endpoint; it does not own this store.</returns>
    public DatabaseLinkServer CreateServer(string operation, Func<string, string, CancellationToken, ValueTask<bool>> authorize)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(operation);
        ArgumentNullException.ThrowIfNull(authorize);
        return new(_file, new Dictionary<string, string>(StringComparer.Ordinal) { [operation] = SnapshotSql }, new Dictionary<string, string>(StringComparer.Ordinal), authorize, [operation]);
    }

    /// <summary>Imports snapshot streams without cancellation.</summary>
    /// <param name="observations">Complete snapshots.</param>
    /// <returns>The pump operation.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task PullAsync(IAsyncEnumerable<QueryObservation> observations) => PullAsync(observations, CancellationToken.None);

    /// <summary>Imports successive complete snapshots, including fresh snapshots delivered after reconnection.</summary>
    /// <param name="observations">A physical or reconnecting link's WatchQueryAsync stream.</param>
    /// <param name="cancellationToken">Pump cancellation.</param>
    /// <returns>A task that completes when the stream ends.</returns>
    /// <exception cref="InvalidDataException">A snapshot contains a null payload.</exception>
    public Task PullAsync(IAsyncEnumerable<QueryObservation> observations, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(observations);
        return PumpAsync(observations, ImportAsync, cancellationToken);
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        await _file.DisposeAsync().ConfigureAwait(false);
        _gate.Dispose();
    }

    /// <summary>Opens a sync file with the supplied wall clock.</summary>
    /// <param name="path">Local .dbrx path.</param>
    /// <param name="replica">Stable, nonempty identity unique to this file.</param>
    /// <param name="time">Wall clock that limits remote clocks.</param>
    /// <param name="cancellationToken">Operation cancellation.</param>
    /// <returns>The owned sync store.</returns>
    /// <exception cref="ArgumentException">Replica identity is empty.</exception>
    /// <exception cref="InvalidOperationException">Persisted identity does not match.</exception>
    internal static async ValueTask<SyncStore> OpenAsync(string path, Guid replica, TimeProvider time, CancellationToken cancellationToken)
    {
        if (replica == Guid.Empty)
        {
            throw new ArgumentException("A nonempty replica identity is required.", nameof(replica));
        }

        var schema = new DatabaseSchema().Register(Changes, SyncJson.Default.SyncChangeArray).Register(Replicas, SyncJson.Default.SyncReplicaArray);
        var file = await DatabaseFile.OpenAsync(path, schema, cancellationToken).ConfigureAwait(false);
        Exception failure;
        try
        {
            if (file.Current.Version == 0)
            {
                _ = await file.WriteAsync(
                    async (transaction, token) =>
                {
                    _ = transaction.Create(Changes);
                    _ = await transaction.Create(Replicas).InsertAsync([new(replica)], token).ConfigureAwait(false);
                },
                    cancellationToken).ConfigureAwait(false);
            }
            else if (!file.Current.Open(Replicas).Current.Rows.ContainsKey(replica))
            {
                throw new InvalidOperationException("This sync file belongs to a different replica.");
            }

            return new(file, replica, time);
        }
        catch (Exception exception)
        {
            failure = exception;
        }

        await file.DisposeAsync().ConfigureAwait(false);
        return await ValueTask.FromException<SyncStore>(failure).ConfigureAwait(false);
    }

    /// <summary>Imports each observation, and releases the stream before a failure is reported.</summary>
    /// <param name="observations">Remote stream.</param>
    /// <param name="import">Imports one observation.</param>
    /// <param name="cancellationToken">Pump cancellation.</param>
    /// <returns>A task that completes when the stream ends.</returns>
    private static async Task PumpAsync(
        IAsyncEnumerable<QueryObservation> observations,
        Func<QueryObservation, CancellationToken, Task> import,
        CancellationToken cancellationToken)
    {
        var enumerator = observations.GetAsyncEnumerator(cancellationToken);
        Exception? failure = null;
        try
        {
            while (await enumerator.MoveNextAsync().ConfigureAwait(false))
            {
                await import(enumerator.Current, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (Exception exception)
        {
            failure = exception;
        }

        await enumerator.DisposeAsync().ConfigureAwait(false);
        if (failure is not null)
        {
            await Task.FromException(failure).ConfigureAwait(false);
        }
    }

    /// <summary>Orders conflicts deterministically.</summary>
    /// <param name="left">Candidate.</param>
    /// <param name="right">Previous value.</param>
    /// <returns>The ordering.</returns>
    private static int Compare(SyncChange left, SyncChange right)
    {
        var clock = left.Clock.CompareTo(right.Clock);
        if (clock != 0)
        {
            return clock;
        }

        var replica = StringComparer.Ordinal.Compare(left.Replica.ToString("N"), right.Replica.ToString("N"));
        return replica != 0 ? replica : left.Sequence.CompareTo(right.Sequence);
    }

    /// <summary>Checks the content of a remote change.</summary>
    /// <param name="change">Remote change.</param>
    /// <param name="parameter">Name of the batch parameter.</param>
    /// <exception cref="ArgumentException">The change is invalid.</exception>
    private static void Validate(SyncChange change, string parameter)
    {
        ArgumentNullException.ThrowIfNull(change);
        ArgumentException.ThrowIfNullOrWhiteSpace(change.Key);
        if (change.Replica == Guid.Empty || change.Sequence <= 0 || change.Clock < change.Sequence || change.Deleted != (change.Value is null))
        {
            throw new ArgumentException("Invalid change identity, clock, or tombstone.", parameter);
        }
    }

    /// <summary>Imports a complete snapshot.</summary>
    /// <param name="observation">Remote history.</param>
    /// <param name="cancellationToken">Import cancellation.</param>
    /// <returns>Import completion.</returns>
    /// <exception cref="InvalidDataException">The snapshot contains a null payload.</exception>
    private async Task ImportAsync(QueryObservation observation, CancellationToken cancellationToken)
    {
        var batch = new List<SyncChange>();
        foreach (var row in observation.Rows)
        {
            batch.Add(JsonSerializer.Deserialize((string)row[SyncPages.PayloadColumn]!, SyncJson.Default.SyncChange)
                ?? throw new InvalidDataException("A sync payload cannot be null."));
        }

        _ = await ApplyAsync(batch, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Gets the committed changes without reading them.</summary>
    /// <returns>Changes by identity.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private ImmutableDictionary<string, SyncChange> Rows() => _file.Current.Open(Changes).Current.Rows;

    /// <summary>Gets the facts about the committed history. The caller holds the gate.</summary>
    /// <returns>Positions and clock, read from all changes only once after an open or a failed commit.</returns>
    private SyncHistory ReadHistory()
    {
        if (_history is { } known)
        {
            return known;
        }

        var history = new SyncHistory();
        foreach (var change in Rows().Values)
        {
            history.Add(change);
        }

        HistoryReads++;
        _history = history;
        return history;
    }

    /// <summary>Commits new change rows atomically and records them.</summary>
    /// <param name="changes">Validated changes.</param>
    /// <param name="cancellationToken">Commit cancellation.</param>
    /// <returns>The commit operation.</returns>
    private async ValueTask InsertAsync(IReadOnlyCollection<SyncChange> changes, CancellationToken cancellationToken)
    {
        // A failed commit can still be visible, so its outcome must be read again.
        var history = ReadHistory();
        _history = null;
        _ = await _file.WriteAsync(
            async (transaction, token) =>
        {
            _ = await transaction.Open(Changes).InsertAsync(changes, token).ConfigureAwait(false);
        },
            cancellationToken).ConfigureAwait(false);
        foreach (var change in changes)
        {
            history.Add(change);
        }

        _history = history;
    }
}
