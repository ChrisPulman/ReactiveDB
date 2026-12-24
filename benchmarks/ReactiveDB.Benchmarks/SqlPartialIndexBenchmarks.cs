// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares a guarded telemetry point query before and after partial index creation.</summary>
[System.Diagnostics.DebuggerDisplay("SQL partial index benchmarks")]
[MemoryDiagnoser]
public class SqlPartialIndexBenchmarks
{
    /// <summary>Point query restricted to archived telemetry.</summary>
    private string _point = null!;

    /// <summary>Snapshot before index creation.</summary>
    private DatabaseSnapshot _before = null!;

    /// <summary>Snapshot after index creation.</summary>
    private DatabaseSnapshot _after = null!;

    /// <summary>Gets or sets whether to use a signed equality guard instead of a null check.</summary>
    [Params(false, true)]
    public bool IntegerGuard { get; set; }

    /// <summary>Creates telemetry and verifies the results and selected access paths.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">The query result or access path is unexpected.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE telemetry (id BIGINT PRIMARY KEY, tick BIGINT, archived BIGINT)", token).ConfigureAwait(false);
        _ = await db.ExecuteSqlAsync("INSERT INTO telemetry SELECT i AS id, i AS tick, CASE WHEN i % 10 = 0 THEN 1 ELSE NULL END AS archived FROM range(100000) t(i)", token).ConfigureAwait(false);
        var guard = IntegerGuard ? "archived = 1" : "archived IS NOT NULL";
        _point = $"SELECT id FROM telemetry WHERE tick = 40000 AND {guard}";
        _before = db.Current;
        _ = await db.ExecuteSqlAsync($"CREATE INDEX archived_tick ON telemetry(tick) WHERE {guard}", token).ConfigureAwait(false);
        _after = db.Current;

        if (await Scan().ConfigureAwait(false) != 1 || await PartialIndex().ConfigureAwait(false) != 1
            || !await HasScanAsync(_before, "sequential").ConfigureAwait(false) || !await HasScanAsync(_after, "lookup index").ConfigureAwait(false))
        {
            throw new InvalidOperationException("Partial index benchmark returned an unexpected result or access path.");
        }
    }

    /// <summary>Scans the telemetry for the archived point.</summary>
    /// <returns>Match count.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Scan() => _before.QuerySql(_point, CancellationToken.None).CountAsync();

    /// <summary>Looks up the archived point in the partial index.</summary>
    /// <returns>Match count.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> PartialIndex() => _after.QuerySql(_point, CancellationToken.None).CountAsync();

    /// <summary>Checks the query planner's selected scan.</summary>
    /// <param name="snapshot">Snapshot to inspect.</param>
    /// <param name="expected">Expected scan type.</param>
    /// <returns>Whether the expected scan was selected.</returns>
    private async Task<bool> HasScanAsync(DatabaseSnapshot snapshot, string expected)
    {
        await foreach (var row in snapshot.QuerySql($"EXPLAIN {_point}", CancellationToken.None))
        {
            if (Equals(row["explain_key"], "scan"))
            {
                return Equals(row["explain_value"], expected);
            }
        }

        return false;
    }
}
