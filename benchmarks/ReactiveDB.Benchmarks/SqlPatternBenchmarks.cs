// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares row and lowered vector SQL pattern filters over shared telemetry labels.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("SQL pattern filters")]
public class SqlPatternBenchmarks
{
    /// <summary>Case-sensitive telemetry prefix filter.</summary>
    private const string PrefixQuery = "SELECT id FROM telemetry WHERE label LIKE 'sensor-%'";

    /// <summary>Case-insensitive Unicode telemetry filter.</summary>
    private const string UnicodeQuery = "SELECT id FROM telemetry WHERE label ILIKE 'télémétrie-%'";

    /// <summary>Database containing the deterministic telemetry fixture.</summary>
    private Database _database = null!;

    /// <summary>Creates a bounded fixture and verifies matching counts on both execution paths.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">The execution paths disagree or match no rows.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _database = new();
        _ = await _database.ExecuteSqlAsync("CREATE TABLE telemetry (id INTEGER, label VARCHAR)", CancellationToken.None);
        _ = await _database.ExecuteSqlAsync(
            "INSERT INTO telemetry SELECT i, CASE WHEN i % 11 = 0 THEN NULL WHEN i % 4 = 0 THEN 'sensor-temperature' "
            + "WHEN i % 4 = 1 THEN 'TÉLÉMÉTRIE-pressure' WHEN i % 4 = 2 THEN 'télémétrie-voltage' ELSE 'other' END FROM range(16384) r(i)",
            CancellationToken.None);

        foreach (var query in new[] { PrefixQuery, UnicodeQuery })
        {
            var rowCount = await RunAsync(query, false);
            var vectorCount = await RunAsync(query, true);
            if (rowCount == 0 || rowCount != vectorCount)
            {
                throw new InvalidOperationException($"Pattern execution counts differ: row={rowCount}, vector={vectorCount}.");
            }
        }
    }

    /// <summary>Measures the row SQL LIKE prefix filter.</summary>
    /// <returns>Matching telemetry row count.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<int> LikePrefixRow() => RunAsync(PrefixQuery, false);

    /// <summary>Measures the lowered vector SQL LIKE prefix filter.</summary>
    /// <returns>Matching telemetry row count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<int> LikePrefixVector() => RunAsync(PrefixQuery, true);

    /// <summary>Measures the row SQL ILIKE Unicode filter.</summary>
    /// <returns>Matching telemetry row count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<int> ILikeUnicodeRow() => RunAsync(UnicodeQuery, false);

    /// <summary>Measures the lowered vector SQL ILIKE Unicode filter.</summary>
    /// <returns>Matching telemetry row count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<int> ILikeUnicodeVector() => RunAsync(UnicodeQuery, true);

    /// <summary>Consumes a filter result while preserving the caller's vector settings.</summary>
    /// <param name="query">SQL pattern filter to execute.</param>
    /// <param name="enabled">Whether to enable vector lowering.</param>
    /// <returns>Matching telemetry row count.</returns>
    private async Task<int> RunAsync(string query, bool enabled)
    {
        var previousEnabled = SqlVectorization.Enabled;
        var previousMode = SqlVectorization.Mode;
        SqlVectorization.Enabled = enabled;
        SqlVectorization.Mode = VectorExecution.Vector;
        try
        {
            return (await _database.Current.QuerySql(query, CancellationToken.None).ToArrayAsync()).Length;
        }
        finally
        {
            SqlVectorization.Enabled = previousEnabled;
            SqlVectorization.Mode = previousMode;
        }
    }
}
