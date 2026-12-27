// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;
using ReactiveDB.UI.Data;
using ReactiveUI.Primitives;

namespace ReactiveDB.UI.State.Charts;

/// <summary>Runs the queries of a dashboard, one after another and never while the dashboard is hidden.</summary>
/// <param name="find">Finds the open source of a tile.</param>
/// <param name="show">Receives every changed state on a worker thread.</param>
/// <param name="time">Clock.</param>
internal sealed class DashboardFeed(Func<TileSource, IDataSession?> find, Action<TileState> show, TimeProvider time) : IAsyncDisposable
{
    /// <summary>Text of a tile that shows earlier rows while its connection is lost.</summary>
    private const string Interrupted = "The connection was lost. You see the earlier rows until it is back.";

    /// <summary>Text of a tile whose shared query ended without an error.</summary>
    private const string Ended = "The shared query ended. It starts again shortly.";

    /// <summary>Time between two looks at the schedule.</summary>
    private static readonly TimeSpan Tick = TimeSpan.FromMilliseconds(250);

    /// <summary>Protects the list of tiles.</summary>
    private readonly Lock _gate = new();

    /// <summary>Subscriptions by source. Only the running loop uses them.</summary>
    private readonly Dictionary<IDataSession, LiveSource?> _live = [];

    /// <summary>Owns the pushed query subscription of each remote tile.</summary>
    private readonly Dictionary<TileSchedule, (DashboardTile Settings, LinkSession Session, CancellationTokenSource Stop, Task Task)> _remote = [];

    /// <summary>Tiles in reading order.</summary>
    private List<TileSchedule> _tiles = [];

    /// <summary>Stops the running loop.</summary>
    private CancellationTokenSource? _stop;

    /// <summary>Running loop.</summary>
    private Task _loop = Task.CompletedTask;

    /// <summary>Gets the longest time of a query. A query that waits for a lock must not stop every other tile.</summary>
    internal TimeSpan Limit { get; init; } = TimeSpan.FromMinutes(1);

    /// <summary>Gets a value indicating whether the queries run.</summary>
    internal bool IsRunning => _stop is { IsCancellationRequested: false };

    /// <summary>Gets the running loop, which completes when no query runs after a pause.</summary>
    internal Task Loop => _loop;

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        Pause();
        await _loop.ConfigureAwait(false);
        _stop?.Dispose();
    }

    /// <summary>Uses other tiles. Known tiles keep their rows.</summary>
    /// <param name="tiles">Tiles in reading order.</param>
    internal void Replace(IReadOnlyList<DashboardTile> tiles)
    {
        lock (_gate)
        {
            var schedules = new List<TileSchedule>(tiles.Count);
            foreach (var tile in tiles)
            {
                var schedule = _tiles.Find(entry => entry.Tile.Id == tile.Id);
                schedule?.Change(tile);
                schedules.Add(schedule ?? new(tile));
            }

            _tiles = schedules;
        }
    }

    /// <summary>Returns what a tile shows.</summary>
    /// <param name="id">Identity.</param>
    /// <returns>The last state.</returns>
    internal TileState State(string id)
    {
        lock (_gate)
        {
            return _tiles.Find(entry => entry.Tile.Id == id)?.State ?? new(id);
        }
    }

    /// <summary>Runs tiles at the next opportunity.</summary>
    /// <param name="id">Identity, or null for every tile.</param>
    internal void Refresh(string? id = null)
    {
        lock (_gate)
        {
            foreach (var tile in _tiles)
            {
                if (id is null || tile.Tile.Id == id)
                {
                    tile.Force();
                }
            }
        }
    }

    /// <summary>Starts the queries.</summary>
    internal void Resume()
    {
        if (IsRunning)
        {
            return;
        }

        var (earlier, earlierStop) = (_loop, _stop);
        var stop = new CancellationTokenSource();
        _stop = stop;
        _loop = Task.Run(async () =>
        {
            // Two loops must never use the same subscriptions.
            await earlier.ConfigureAwait(false);
            earlierStop?.Dispose();
            await RunAsync(stop.Token).ConfigureAwait(false);
        });
    }

    /// <summary>Stops the queries, including a running one.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Pause() => _stop?.Cancel();

    /// <summary>Looks at the schedule until the dashboard is hidden.</summary>
    /// <param name="cancellationToken">Stops the loop.</param>
    /// <returns>A task that completes with the loop.</returns>
    private async Task RunAsync(CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(Tick, time);
        try
        {
            do
            {
                await RefreshAsync(cancellationToken).ConfigureAwait(false);
            }
            while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false));
        }
        catch (OperationCanceledException)
        {
            // The dashboard is hidden or closed.
            return;
        }
        finally
        {
            foreach (var source in _live.Values)
            {
                source?.Dispose();
            }

            _live.Clear();
            await StopRemoteAsync().ConfigureAwait(false);
            lock (_gate)
            {
                foreach (var tile in _tiles)
                {
                    tile.Forget();
                }
            }
        }
    }

    /// <summary>Ends every remote subscription when the dashboard becomes hidden.</summary>
    /// <returns>Completion after all watches have released their resources.</returns>
    private async Task StopRemoteAsync()
    {
        foreach (var watch in _remote.Values)
        {
            await watch.Stop.CancelAsync().ConfigureAwait(false);
        }

        foreach (var watch in _remote.Values)
        {
            await watch.Task.ConfigureAwait(false);
            watch.Stop.Dispose();
        }

        _remote.Clear();
    }

    /// <summary>Ends watches whose source or tile settings have changed, and those that failed long enough ago to try again.</summary>
    /// <param name="tiles">Current tiles.</param>
    /// <returns>Completion after obsolete subscriptions have ended.</returns>
    private async Task PruneRemoteAsync(TileSchedule[] tiles)
    {
        KeyValuePair<TileSchedule, (DashboardTile Settings, LinkSession Session, CancellationTokenSource Stop, Task Task)>[] watches = [.. _remote];
        foreach (var (tile, watch) in watches)
        {
            bool keep;
            lock (_gate)
            {
                keep = !tile.IsForced && tile.Asks(watch.Settings) && Array.IndexOf(tiles, tile) >= 0
                    && !(watch.Task.IsCompleted && tile.IsDue(watch.Session, null, time.GetUtcNow()));
            }

            if (keep && ReferenceEquals(find(watch.Settings.Source), watch.Session))
            {
                continue;
            }

            await watch.Stop.CancelAsync().ConfigureAwait(false);
            await watch.Task.ConfigureAwait(false);
            watch.Stop.Dispose();
            _ = _remote.Remove(tile);
        }
    }

    /// <summary>Runs the tiles that are due, one after another.</summary>
    /// <param name="cancellationToken">Stops the queries.</param>
    /// <returns>A task that completes when every due tile ran.</returns>
    private async Task RefreshAsync(CancellationToken cancellationToken)
    {
        TileSchedule[] tiles;
        lock (_gate)
        {
            tiles = [.. _tiles];
        }

        await PruneRemoteAsync(tiles).ConfigureAwait(false);

        // Tiles of the same database show the same moment.
        var snapshots = new Dictionary<IDataSession, DatabaseSnapshot>();
        var used = new HashSet<IDataSession>();
        foreach (var tile in tiles)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (find(tile.Tile.Source) is not { } session)
            {
                bool isNew;
                lock (_gate)
                {
                    isNew = tile.Miss();
                }

                if (isNew)
                {
                    show(tile.State);
                }

                continue;
            }

            _ = used.Add(session);
            try
            {
                await RunDueAsync(tile, session, snapshots, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                // The source was closed after it was found. The other tiles go on.
                var problem = ErrorText.For(exception);
                if (tile.State.Error == problem)
                {
                    continue;
                }

                lock (_gate)
                {
                    tile.Fail(problem, TimeSpan.Zero, time.GetUtcNow(), true);
                }

                show(tile.State);
            }
        }

        // A closed source must not stay in memory.
        foreach (var (session, source) in _live)
        {
            if (used.Contains(session))
            {
                continue;
            }

            _ = _live.Remove(session);
            source?.Dispose();
        }
    }

    /// <summary>Runs a tile when it is due.</summary>
    /// <param name="tile">Tile.</param>
    /// <param name="session">Source.</param>
    /// <param name="snapshots">States of the databases that this refresh uses.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>A task that completes with the query.</returns>
    private async Task RunDueAsync(TileSchedule tile, IDataSession session, Dictionary<IDataSession, DatabaseSnapshot> snapshots, CancellationToken cancellationToken)
    {
        if (session is LinkSession { SupportsLiveQueries: true } remote)
        {
            if (!_remote.ContainsKey(tile))
            {
                var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                var settings = tile.Tile;
                _remote.Add(tile, (settings, remote, stop, WatchRemoteAsync(tile, settings, remote, stop.Token)));
            }

            return;
        }

        var current = session is NativeSession { Attachments.Items.Count: 0 } database ? database.Snapshot : null;
        var version = current?.Version ?? Version(session);
        if (!tile.IsDue(session, version, time.GetUtcNow()))
        {
            return;
        }

        DatabaseSnapshot? snapshot = null;
        if (current is not null)
        {
            _ = snapshots.TryAdd(session, current);
            snapshot = snapshots[session];
        }

        // Later tiles can share an earlier snapshot even if a commit arrived during this refresh.
        // Remember the version actually queried so the next refresh still sees that commit.
        await RunTileAsync(tile, session, snapshot?.Version ?? version, snapshot, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Runs the query of a tile. A problem stays inside the tile.</summary>
    /// <param name="tile">Tile.</param>
    /// <param name="session">Source.</param>
    /// <param name="version">Version of the queried snapshot or count of reported changes, if available.</param>
    /// <param name="snapshot">State of the database, or null.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>A task that completes with the query.</returns>
    private async Task RunTileAsync(TileSchedule tile, IDataSession session, long? version, DatabaseSnapshot? snapshot, CancellationToken cancellationToken)
    {
        var started = time.GetTimestamp();
        DashboardTile settings;
        lock (_gate)
        {
            // A change at this moment would bring the rows of the earlier query back.
            settings = tile.Tile;
            tile.Start(session, version);
        }

        show(tile.State);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(Limit);
        try
        {
            var result = await TileQuery.RunAsync(settings, session, snapshot, limit.Token).ConfigureAwait(false);
            Record(() => tile.Finish(result, time.GetUtcNow(), version is not null));
        }
        catch (Exception) when (cancellationToken.IsCancellationRequested)
        {
            lock (_gate)
            {
                tile.Stop();
            }

            show(tile.State);
            return;
        }
        catch (Exception exception)
        {
            var problem = limit.IsCancellationRequested ? $"The query was stopped after {StatusText.Duration(Limit)}, so that the other tiles can run." : ErrorText.For(exception);
            Record(() => tile.Fail(problem, time.GetElapsedTime(started), time.GetUtcNow(), version is not null));
        }

        show(tile.State);

        // An answer to settings that changed during the run is of no use for the present ones, which need another run.
        void Record(Action note)
        {
            lock (_gate)
            {
                if (tile.Asks(settings))
                {
                    note();
                }
                else
                {
                    tile.Stop();
                }
            }
        }
    }

    /// <summary>Applies remote snapshots directly as they arrive.</summary>
    /// <param name="tile">Tile state.</param>
    /// <param name="settings">Subscribed settings.</param>
    /// <param name="session">Remote source.</param>
    /// <param name="cancellationToken">Ends the subscription.</param>
    /// <returns>Subscription lifetime.</returns>
    /// <exception cref="InputException">The tile does not name a read-only operation.</exception>
    private async Task WatchRemoteAsync(TileSchedule tile, DashboardTile settings, LinkSession session, CancellationToken cancellationToken)
    {
        try
        {
            lock (_gate)
            {
                tile.Start(session, null);
            }

            if (TileQuery.Problem(session, settings.Sql) is { } problem)
            {
                throw new InputException(problem);
            }

            show(tile.State);
            using var connection = session.ConnectionState!.Subscribe(state => Interrupt(tile, settings, state, cancellationToken));
            await foreach (var observation in session.WatchQueryAsync(settings.Sql, cancellationToken).ConfigureAwait(false))
            {
                var result = await TileQuery.FromObservationAsync(settings, observation, session.Find(settings.Sql)?.Columns ?? [], cancellationToken).ConfigureAwait(false);
                lock (_gate)
                {
                    if (!tile.Asks(settings) || cancellationToken.IsCancellationRequested)
                    {
                        return;
                    }

                    tile.Finish(result, time.GetUtcNow(), true);
                }

                show(tile.State);
            }

            throw new InputException(Ended);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The tile changed or the dashboard was hidden.
        }
        catch (Exception exception)
        {
            lock (_gate)
            {
                if (!tile.Asks(settings) || cancellationToken.IsCancellationRequested)
                {
                    return;
                }

                tile.Fail(ErrorText.For(exception), TimeSpan.Zero, time.GetUtcNow(), true);
            }

            show(tile.State);
        }
    }

    /// <summary>Marks the rows of a tile as earlier ones while its connection is lost.</summary>
    /// <param name="tile">Tile state.</param>
    /// <param name="settings">Subscribed settings.</param>
    /// <param name="state">State of the connection.</param>
    /// <param name="cancellationToken">Signaled after the subscription has ended.</param>
    private void Interrupt(TileSchedule tile, DashboardTile settings, DatabaseLinkConnectionState state, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (cancellationToken.IsCancellationRequested || !tile.Asks(settings) || !tile.Interrupt(Interrupted, state == DatabaseLinkConnectionState.Reconnecting))
            {
                return;
            }
        }

        show(tile.State);
    }

    /// <summary>Counts the changes of a source.</summary>
    /// <param name="session">Source.</param>
    /// <returns>The number, or null when the source reports no changes.</returns>
    private long? Version(IDataSession session)
    {
        ref var source = ref CollectionsMarshal.GetValueRefOrAddDefault(_live, session, out var isKnown);
        source = isKnown ? source : LiveSource.Create(session);
        return source?.Version;
    }
}
