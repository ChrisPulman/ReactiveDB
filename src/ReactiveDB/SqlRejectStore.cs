// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Retains the most recent CSV rejects of one database handle.</summary>
/// <param name="maximumRejects">Maximum number of rejects.</param>
/// <param name="maximumCharacters">Maximum characters in the descriptions of the files with stored rejects.</param>
/// <remarks>When a limit is reached, the oldest rejects are removed first.</remarks>
internal sealed class SqlRejectStore(int maximumRejects, long maximumCharacters)
{
    /// <summary>Default number of rejects in a session.</summary>
    internal const int DefaultRejects = 10_000;

    /// <summary>Default number of description characters in a session.</summary>
    internal const long DefaultCharacters = 2_097_152;

    /// <summary>Serializes writers and snapshots.</summary>
    private readonly Lock _gate = new();

    /// <summary>Stored rejects in arrival order.</summary>
    private readonly Queue<(SqlRejectScan Scan, CsvReject Reject, long? Line)> _rejects = new();

    /// <summary>Characters in the descriptions of files with stored rejects.</summary>
    private long _characters;

    /// <summary>Last query identifier.</summary>
    private long _queryId;

    /// <summary>Last scan identifier.</summary>
    private long _scanId;

    /// <summary>Starts a file query. Identifiers are not reused after a reset.</summary>
    /// <returns>Factory for the scans of the query.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal SqlRejectQuery BeginQuery() => new(this, Interlocked.Increment(ref _queryId));

    /// <summary>Allocates a scan identifier.</summary>
    /// <returns>Identifier that is unique in the session.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal long NextScan() => Interlocked.Increment(ref _scanId);

    /// <summary>Counts a rejected record and stores it within the limits.</summary>
    /// <param name="scan">Source of the record.</param>
    /// <param name="reject">Position and reason.</param>
    /// <param name="retain">Whether to store the reject.</param>
    /// <param name="line">Physical end line when known.</param>
    internal void Add(SqlRejectScan scan, CsvReject reject, bool retain, long? line = null)
    {
        lock (_gate)
        {
            scan.Rejected++;

            // A description that can never fit must not displace the rejects of other files.
            if (!retain || scan.Characters > maximumCharacters)
            {
                return;
            }

            while (_rejects.Count >= maximumRejects || (scan.Stored == 0 && _characters + scan.Characters > maximumCharacters))
            {
                RemoveOldest();
            }

            _characters += scan.Stored == 0 ? scan.Characters : 0;
            scan.Stored++;
            _rejects.Enqueue((scan, reject, line));
        }
    }

    /// <summary>Removes every stored reject. A running scan can store later rejects.</summary>
    internal void Clear()
    {
        lock (_gate)
        {
            while (_rejects.Count != 0)
            {
                RemoveOldest();
            }
        }
    }

    /// <summary>Removes one query while preserving other queries and the retention counters.</summary>
    /// <param name="queryId">Query whose COPY attempt is being replayed.</param>
    internal void Discard(long queryId)
    {
        lock (_gate)
        {
            var count = _rejects.Count;
            for (var index = 0; index < count; index++)
            {
                if (_rejects.Peek().Scan.QueryId == queryId)
                {
                    RemoveOldest();
                }
                else
                {
                    _rejects.Enqueue(_rejects.Dequeue());
                }
            }
        }
    }

    /// <summary>Materializes masked diagnostic positions from the same bounded queue as the SQL tables.</summary>
    /// <returns>Independent diagnostic snapshot.</returns>
    internal FileDiagnostic[] Diagnostics()
    {
        lock (_gate)
        {
            var result = new FileDiagnostic[_rejects.Count];
            var index = 0;
            foreach (var (scan, reject, line) in _rejects)
            {
                result[index] = scan.Diagnostic(reject, line);
                index++;
            }

            return result;
        }
    }

    /// <summary>Copies the stored rejects in arrival order.</summary>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Independent rows.</returns>
    internal object?[][] Rejects(CancellationToken token)
    {
        lock (_gate)
        {
            var rows = new object?[_rejects.Count][];
            var index = 0;
            foreach (var (scan, reject, _) in _rejects)
            {
                token.ThrowIfCancellationRequested();
                rows[index] = scan.Describe(reject);
                index++;
            }

            return rows;
        }
    }

    /// <summary>Copies the descriptions of the files with stored rejects.</summary>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Independent rows in scan order.</returns>
    internal List<object?[]> Scans(CancellationToken token)
    {
        lock (_gate)
        {
            var scans = new SortedDictionary<long, SqlRejectScan>();
            foreach (var (scan, _, _) in _rejects)
            {
                token.ThrowIfCancellationRequested();
                scans[scan.ScanId] = scan;
            }

            var rows = new List<object?[]>(scans.Count);
            foreach (var scan in scans.Values)
            {
                rows.Add(scan.Describe());
            }

            return rows;
        }
    }

    /// <summary>Removes one reject, and the description of its file after the last one.</summary>
    private void RemoveOldest()
    {
        var scan = _rejects.Dequeue().Scan;
        scan.Stored--;
        _characters -= scan.Stored == 0 ? scan.Characters : 0;
    }
}
