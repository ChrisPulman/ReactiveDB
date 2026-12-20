// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares row and lowered aggregation of telemetry by site and device.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("SQL telemetry group keys")]
public class SqlGroupKeyBenchmarks
{
    /// <summary>Telemetry aggregation with deterministic result ordering.</summary>
    private const string Query = "SELECT site, device, AVG(reading) AS average, COUNT(*) AS samples FROM telemetry GROUP BY site, device ORDER BY site, device";

    /// <summary>Database shared by both execution paths.</summary>
    private Database _database = null!;

    /// <summary>Gets or sets the number of distinct site and device pairs.</summary>
    [Params(16, 4096)]
    public int GroupCount { get; set; }

    /// <summary>Creates 16,384 telemetry samples and verifies complete result equivalence.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">The compared results differ.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _database = new();
        _ = await _database.ExecuteSqlAsync("CREATE TABLE telemetry (site TEXT, device INTEGER, reading DOUBLE)", CancellationToken.None);
        _ = await _database.ExecuteSqlAsync(
            "INSERT INTO telemetry SELECT CASE WHEN i % 4 = 0 THEN 'north' WHEN i % 4 = 1 THEN 'south' WHEN i % 4 = 2 THEN 'east' ELSE 'west' END, "
            + $"CAST((i % {GroupCount}) - (i % 4) AS INTEGER), (i % 256) / 8.0 FROM range(16384) r(i)",
            CancellationToken.None);
        var expected = await ReadAsync(false);
        var actual = await ReadAsync(true);
        if (expected.Length != GroupCount || actual.Length != expected.Length)
        {
            throw new InvalidOperationException("Unexpected telemetry group count.");
        }

        for (var index = 0; index < expected.Length; index++)
        {
            foreach (var (name, value) in expected[index])
            {
                if (!actual[index].TryGetValue(name, out var other) || !Equals(value, other))
                {
                    throw new InvalidOperationException("Row and lowered telemetry aggregates differ.");
                }
            }
        }
    }

    /// <summary>Measures row aggregation.</summary>
    /// <returns>Materialized result rows.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> RowEngine() => ReadAsync(false);

    /// <summary>Measures lowered aggregation.</summary>
    /// <returns>Materialized result rows.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Lowered() => ReadAsync(true);

    /// <summary>Materializes the selected execution path and restores its settings.</summary>
    /// <param name="enabled">Whether SQL lowering is enabled.</param>
    /// <returns>Materialized result rows.</returns>
    private async Task<IReadOnlyDictionary<string, object?>[]> ReadAsync(bool enabled)
    {
        var previousEnabled = SqlVectorization.Enabled;
        var previousMode = SqlVectorization.Mode;
        SqlVectorization.Enabled = enabled;
        SqlVectorization.Mode = VectorExecution.Vector;
        try
        {
            return await _database.Current.QuerySql(Query, CancellationToken.None).ToArrayAsync();
        }
        finally
        {
            SqlVectorization.Enabled = previousEnabled;
            SqlVectorization.Mode = previousMode;
        }
    }
}
