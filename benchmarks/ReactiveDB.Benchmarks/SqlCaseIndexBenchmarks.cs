// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares a case-folded telemetry lookup before and after expression index creation.</summary>
[System.Diagnostics.DebuggerDisplay("SQL case index benchmarks")]
[MemoryDiagnoser]
public class SqlCaseIndexBenchmarks
{
    /// <summary>Point query for a case-folded device label.</summary>
    private const string Point = "SELECT id FROM telemetry WHERE SQLITE_LOWER(label) = 'device-1234'";

    /// <summary>Snapshot before index creation.</summary>
    private DatabaseSnapshot _before = null!;

    /// <summary>Snapshot after index creation.</summary>
    private DatabaseSnapshot _after = null!;

    /// <summary>Creates telemetry and verifies the result and selected access paths.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">The query result or access path is unexpected.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        const long expectedId = 1234;
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE telemetry (id BIGINT PRIMARY KEY, label VARCHAR)", token).ConfigureAwait(false);
        _ = await db.ExecuteSqlAsync("INSERT INTO telemetry SELECT i, 'Device-' || CAST(i AS VARCHAR) FROM range(4096) t(i)", token).ConfigureAwait(false);
        _before = db.Current;
        _ = await db.ExecuteSqlAsync("CREATE INDEX by_lower_label ON telemetry(SQLITE_LOWER(label))", token).ConfigureAwait(false);
        _after = db.Current;

        var before = await _before.QuerySql(Point, token).ToArrayAsync().ConfigureAwait(false);
        var after = await _after.QuerySql(Point, token).ToArrayAsync().ConfigureAwait(false);
        if (before.Length != 1 || after.Length != 1 || !Equals(before[0]["id"], expectedId) || !Equals(before[0]["id"], after[0]["id"])
            || !await HasScanAsync(_before, "sequential").ConfigureAwait(false) || !await HasScanAsync(_after, "lookup index").ConfigureAwait(false))
        {
            throw new InvalidOperationException("Case index benchmark returned an unexpected result or access path.");
        }
    }

    /// <summary>Scans telemetry for the case-folded label.</summary>
    /// <returns>Match count.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Scan() => _before.QuerySql(Point, CancellationToken.None).CountAsync();

    /// <summary>Looks up the case-folded label in the expression index.</summary>
    /// <returns>Match count.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> ExpressionIndex() => _after.QuerySql(Point, CancellationToken.None).CountAsync();

    /// <summary>Checks the query planner's selected scan.</summary>
    /// <param name="snapshot">Snapshot to inspect.</param>
    /// <param name="expected">Expected scan type.</param>
    /// <returns>Whether the expected scan was selected.</returns>
    private static async Task<bool> HasScanAsync(DatabaseSnapshot snapshot, string expected)
    {
        await foreach (var row in snapshot.QuerySql($"EXPLAIN {Point}", CancellationToken.None))
        {
            if (Equals(row["explain_key"], "scan"))
            {
                return Equals(row["explain_value"], expected);
            }
        }

        return false;
    }
}
