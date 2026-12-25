// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Concurrent;
using System.Runtime.CompilerServices;

namespace ReactiveDB.UI.Data.Hub;

/// <summary>The reads of one script, which end with it and with the rows of its last query.</summary>
/// <param name="hub">Combined sources.</param>
/// <param name="all">Every active read by its number.</param>
internal sealed class HubScans(HubSession hub, ConcurrentDictionary<long, HubScan> all)
{
    /// <summary>Number of the latest read of any script.</summary>
    private static long _last;

    /// <summary>Reads of this script by their number.</summary>
    private readonly Dictionary<long, HubScan> _own = [];

    /// <summary>Whether the script has ended.</summary>
    private bool _isComplete;

    /// <summary>Whether the rows of the latest query were not read to their end.</summary>
    private bool _isUnread;

    /// <summary>Rewrites a statement for the engine.</summary>
    /// <param name="sql">Statement.</param>
    /// <param name="options">How it runs.</param>
    /// <returns>Statement for the engine.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal string Bind(string sql, ExecutionOptions options) =>
        CreateBinder().Bind(sql, options.Parameters is null && SqlScript.Classify(sql) is StatementKind.Query);

    /// <summary>Writes a query that returns a complete table.</summary>
    /// <param name="table">Table.</param>
    /// <param name="progress">Receives the number of rows read.</param>
    /// <returns>A query.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal string Everything(HubTable table, IProgress<long> progress) => CreateBinder().Everything(table, progress);

    /// <summary>Notices when the rows of a query were read, because the rows of the last query can be read after the script ended.</summary>
    /// <param name="result">Result of the query.</param>
    /// <returns>The same rows.</returns>
    internal ResultSet Follow(ResultSet result)
    {
        _isUnread = true;
        return result with { Rows = ReadAsync(result.Rows) };
    }

    /// <summary>Ends the reads of a completed script, or leaves that to the rows of its last query when nobody has read them yet.</summary>
    internal void Complete()
    {
        _isComplete = true;
        if (!_isUnread)
        {
            End();
        }
    }

    /// <summary>Forgets the reads without a record, because they did not belong to a query of the user.</summary>
    internal void Forget()
    {
        foreach (var id in _own.Keys)
        {
            _ = all.TryRemove(id, out _);
        }

        _own.Clear();
    }

    /// <summary>Forgets the reads and records how many rows they returned.</summary>
    internal void End()
    {
        var rows = new Dictionary<HubTable, long>();
        foreach (var scan in _own.Values)
        {
            rows[scan.Table] = rows.GetValueOrDefault(scan.Table) + scan.Rows;
        }

        Forget();
        var isRead = _isComplete;
        foreach (var count in rows.Values)
        {
            isRead |= count != 0;
        }

        // A statement that failed before it read anything has nothing to tell.
        if (!isRead || rows.Count == 0)
        {
            return;
        }

        foreach (var table in hub.Tables)
        {
            table.Record(rows.GetValueOrDefault(table));
        }

        hub.Report([.. rows.Keys]);
    }

    /// <summary>Creates what rewrites statements.</summary>
    /// <returns>Binder that remembers its reads here.</returns>
    private HubBinder CreateBinder() => new(hub.Find, Add, hub.ListTables);

    /// <summary>Reads rows and ends the reads afterwards when the script has already ended.</summary>
    /// <param name="rows">Rows of a query.</param>
    /// <param name="cancellationToken">Stops reading.</param>
    /// <returns>The same rows.</returns>
    private async IAsyncEnumerable<object?[]> ReadAsync(IAsyncEnumerable<object?[]> rows, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        try
        {
            await foreach (var row in rows.WithCancellation(cancellationToken).ConfigureAwait(false))
            {
                yield return row;
            }
        }
        finally
        {
            _isUnread = false;
            if (_isComplete)
            {
                End();
            }
        }
    }

    /// <summary>Remembers a read.</summary>
    /// <param name="scan">Read.</param>
    /// <returns>Its number.</returns>
    private long Add(HubScan scan)
    {
        var id = Interlocked.Increment(ref _last);
        _own.Add(id, scan);
        all[id] = scan;
        return id;
    }
}
