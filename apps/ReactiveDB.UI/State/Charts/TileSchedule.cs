// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.State.Charts;

/// <summary>Remembers when a tile ran and when it may run again.</summary>
/// <param name="tile">Tile.</param>
internal sealed class TileSchedule(DashboardTile tile)
{
    /// <summary>A tile waits this many times as long as its query took.</summary>
    private const int Rest = 5;

    /// <summary>State of a source whose changes were not counted.</summary>
    private const long Unknown = -1;

    /// <summary>Shortest time between two runs after a problem.</summary>
    private static readonly TimeSpan AfterError = TimeSpan.FromSeconds(10);

    /// <summary>Numbers of earlier runs.</summary>
    private readonly List<double> _history = [];

    /// <summary>Earliest next run.</summary>
    private DateTimeOffset _next;

    /// <summary>Whether the next run ignores the waiting time.</summary>
    private bool _isForced = true;

    /// <summary>Version of the snapshot queried during the last run, or the reported changes of another live source.</summary>
    private long _version = Unknown;

    /// <summary>Source of the last run.</summary>
    private IDataSession? _session;

    /// <summary>Gets the tile.</summary>
    internal DashboardTile Tile { get; private set; } = tile;

    /// <summary>Gets a value indicating whether the next refresh must restart this tile.</summary>
    internal bool IsForced => _isForced;

    /// <summary>Gets what the tile shows.</summary>
    internal TileState State { get; private set; } = new(tile.Id);

    /// <summary>Uses changed settings. Only another query or view needs a new run, and only another query hides the present rows until then.</summary>
    /// <param name="tile">Tile with the same identity.</param>
    internal void Change(DashboardTile tile)
    {
        var isSame = Asks(tile);
        var hasSameRows = (tile.Source, tile.Sql, tile.Kind) == (Tile.Source, Tile.Sql, Tile.Kind);
        Tile = tile;
        if (isSame)
        {
            return;
        }

        if (!hasSameRows)
        {
            _history.Clear();
            State = new(tile.Id);
        }

        Force();
    }

    /// <summary>Reports whether settings ask for the same rows and the same view as the present ones.</summary>
    /// <param name="settings">Settings of this tile.</param>
    /// <returns>Whether only the title or the size can be different.</returns>
    internal bool Asks(DashboardTile settings) => settings with { Title = Tile.Title, Width = Tile.Width, Height = Tile.Height } == Tile;

    /// <summary>Runs the tile at the next opportunity.</summary>
    internal void Force() => _isForced = true;

    /// <summary>Determines whether the tile must run.</summary>
    /// <param name="session">Open source.</param>
    /// <param name="version">Current snapshot version or reported change count, or null for sources without changes.</param>
    /// <param name="now">Present time.</param>
    /// <returns>Whether to run its query.</returns>
    internal bool IsDue(IDataSession session, long? version, DateTimeOffset now) =>
        _isForced || !ReferenceEquals(session, _session) || (now >= _next && (version is null || version != _version));

    /// <summary>Notes the start of a run.</summary>
    /// <param name="session">Source.</param>
    /// <param name="version">Version of the snapshot being queried or reported change count, or null.</param>
    internal void Start(IDataSession session, long? version)
    {
        _isForced = false;
        _session = session;
        _version = version ?? 0;
        State = State with { IsBusy = true, IsMissing = false };
    }

    /// <summary>Notes that changes are no longer counted. The tile runs once when it is visible again.</summary>
    internal void Forget() => _version = Unknown;

    /// <summary>Notes that the source is not open.</summary>
    /// <returns>Whether this is new.</returns>
    internal bool Miss()
    {
        var isNew = !State.IsMissing;
        State = State with { IsMissing = true, IsBusy = false, Error = null };
        _session = null;
        return isNew;
    }

    /// <summary>Notes a good run.</summary>
    /// <param name="result">Rows.</param>
    /// <param name="now">Present time.</param>
    /// <param name="isLive">Whether the source reports changes.</param>
    internal void Finish(TileResult result, DateTimeOffset now, bool isLive)
    {
        // A query with one row has no history of its own.
        if (result is { Value: { } value, Trend.Count: 0 })
        {
            _history.Add(value);
            _history.RemoveRange(0, Math.Max(0, _history.Count - TileQuery.TrendLength));
            result = result with { Trend = [.. _history] };
        }

        State = new(Tile.Id, result, null, now);
        _next = now + Pause(result.Duration, isLive);
    }

    /// <summary>Notes a problem and keeps the last good result.</summary>
    /// <param name="message">Description.</param>
    /// <param name="duration">Time of the failed run.</param>
    /// <param name="now">Present time.</param>
    /// <param name="isLive">Whether the source reports changes.</param>
    internal void Fail(string message, TimeSpan duration, DateTimeOffset now, bool isLive)
    {
        State = State with { Error = message, IsBusy = false };
        var pause = Pause(duration, isLive);
        _next = now + (pause < AfterError ? AfterError : pause);
    }

    /// <summary>Notes that a live source lost its connection, or that it has one again. The present rows stay.</summary>
    /// <param name="message">Description of the interruption.</param>
    /// <param name="isInterrupted">Whether the connection is lost.</param>
    /// <returns>Whether the tile shows something else now.</returns>
    internal bool Interrupt(string message, bool isInterrupted)
    {
        if (isInterrupted == (State.Error == message))
        {
            return false;
        }

        State = State with { Error = isInterrupted ? message : null };
        return true;
    }

    /// <summary>Notes that a run was stopped.</summary>
    internal void Stop()
    {
        State = State with { IsBusy = false };
        Force();
    }

    /// <summary>Finds the time until the next run. A slow tile runs less often.</summary>
    /// <param name="duration">Time of the last run.</param>
    /// <param name="isLive">Whether the source reports changes.</param>
    /// <returns>The waiting time.</returns>
    private TimeSpan Pause(TimeSpan duration, bool isLive)
    {
        var usual = isLive ? TimeSpan.Zero : TimeSpan.FromSeconds(Math.Max(DashboardTile.FewestSeconds, Tile.Seconds));
        var rest = duration * Rest;
        return rest > usual ? rest : usual;
    }
}
