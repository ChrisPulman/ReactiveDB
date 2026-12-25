// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares timestamp range filtering and reductions across execution paths.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Temporal batch telemetry")]
public class TemporalBatchBenchmarks
{
    /// <summary>Range and reductions shared by both execution paths.</summary>
    private const string Query = "SELECT COUNT(*) AS matches, MIN(observed) AS first, MAX(observed) AS last FROM telemetry "
        + "WHERE observed >= TIMESTAMP '2026-01-01 01:00:00' AND observed < TIMESTAMP '2026-01-01 03:00:00'";

    /// <summary>Database holding four batches of telemetry.</summary>
    private Database _database = null!;

    /// <summary>Creates typed timestamps and verifies results and lowering before measurement.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">Results or the lowered plan are unexpected.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _database = new();
        _ = await _database.ExecuteSqlAsync("CREATE TABLE telemetry (observed TIMESTAMP)", CancellationToken.None);
        _ = await _database.ExecuteSqlAsync(
            "INSERT INTO telemetry SELECT CASE i % 4 WHEN 0 THEN TIMESTAMP '2026-01-01 00:00:00' WHEN 1 THEN TIMESTAMP '2026-01-01 01:00:00' "
            + "WHEN 2 THEN TIMESTAMP '2026-01-01 02:00:00' ELSE TIMESTAMP '2026-01-01 03:00:00' END FROM range(8192) r(i)",
            CancellationToken.None);
        const string matches = "matches";
        const string first = "first";
        const string last = "last";
        const long expectedCount = 4096;
        var expected = await RowEngine();
        var actual = await Vectorized();
        if (expected.Length != 1 || actual.Length != 1
            || !Equals(expected[0][matches], expectedCount)
            || !Equals(expected[0][first], new DateTime(2026, 1, 1, 1, 0, 0, DateTimeKind.Unspecified))
            || !Equals(expected[0][last], new DateTime(2026, 1, 1, 2, 0, 0, DateTimeKind.Unspecified))
            || !Equals(actual[0][matches], expected[0][matches])
            || !Equals(actual[0][first], expected[0][first])
            || !Equals(actual[0][last], expected[0][last]))
        {
            throw new InvalidOperationException("Temporal range results differ from the fixture or between execution paths.");
        }

        var plan = await ReadAsync(true, $"EXPLAIN {Query}");
        if (!Array.Exists(plan, static row => Equals(row["explain_key"], "vectorized") && Equals(row["explain_value"], "scan, filter, aggregate")))
        {
            throw new InvalidOperationException("Temporal query did not lower to a filtered batch aggregate.");
        }
    }

    /// <summary>Measures timestamp filtering and reductions through the row engine.</summary>
    /// <returns>Materialized aggregate result.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> RowEngine() => ReadAsync(false, Query);

    /// <summary>Measures timestamp filtering and reductions through vector batches.</summary>
    /// <returns>Materialized aggregate result.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Vectorized() => ReadAsync(true, Query);

    /// <summary>Executes SQL and restores the previous execution settings.</summary>
    /// <param name="enabled">Whether batch lowering is enabled.</param>
    /// <param name="sql">Query to materialize.</param>
    /// <returns>Materialized rows.</returns>
    private async Task<IReadOnlyDictionary<string, object?>[]> ReadAsync(bool enabled, string sql)
    {
        var previousEnabled = SqlVectorization.Enabled;
        var previousMode = SqlVectorization.Mode;
        try
        {
            SqlVectorization.Enabled = enabled;
            SqlVectorization.Mode = VectorExecution.Vector;
            return await _database.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        }
        finally
        {
            SqlVectorization.Enabled = previousEnabled;
            SqlVectorization.Mode = previousMode;
        }
    }
}
