// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares row and vector execution for text filtering, text distinct counts and ordered DOUBLE pages.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("SQL vector telemetry")]
public class SqlVectorizedTelemetryBenchmarks
{
    /// <summary>Ordinal text range query.</summary>
    private const string TextRange = "SELECT id, s FROM t WHERE s >= 'beta' AND s < 'delta'";

    /// <summary>Distinct non-null text count.</summary>
    private const string TextDistinct = "SELECT COUNT(DISTINCT s) AS c FROM t";

    /// <summary>Bounded ascending DOUBLE ordering.</summary>
    private const string DoubleTop = "SELECT id, d FROM t ORDER BY d LIMIT 128";

    /// <summary>Expected number of distinct non-null text values.</summary>
    private const long DistinctCount = 4;

    /// <summary>Expected number of rows in the bounded page.</summary>
    private const int PageSize = 128;

    /// <summary>Database shared by the compared paths.</summary>
    private Database _database = null!;

    /// <summary>Gets or sets the query shape.</summary>
    [Params(TextRange, TextDistinct, DoubleTop)]
    public string Query { get; set; } = TextRange;

    /// <summary>Creates a deterministic data set and verifies both output and actual vector batch execution.</summary>
    /// <returns>Setup completion.</returns>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _database = new();
        _ = await _database.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, s VARCHAR, d DOUBLE)", CancellationToken.None);
        _ = await _database.ExecuteSqlAsync(
            "INSERT INTO t SELECT i, CASE WHEN i % 11 = 0 THEN NULL WHEN i % 4 = 0 THEN 'alpha' WHEN i % 4 = 1 THEN 'beta' "
            + "WHEN i % 4 = 2 THEN 'charlie' ELSE 'delta' END, CASE WHEN i % 17 = 0 THEN NULL ELSE (i % 251) / 8.0 END FROM range(16384) r(i)",
            CancellationToken.None);

        var rowResult = await ReadAsync(false);
        var vectorResult = await ReadAsync(true);
        CheckResults(rowResult, vectorResult);
        await CheckDispatchAsync(false);
        await CheckDispatchAsync(true);
    }

    /// <summary>Measures row-engine execution.</summary>
    /// <returns>Number of output rows.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<int> RowEngine() => RunAsync(false);

    /// <summary>Measures vector-enabled execution.</summary>
    /// <returns>Number of output rows.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<int> Vectorized() => RunAsync(true);

    /// <summary>Validates the complete ordered output of equally sized results.</summary>
    /// <param name="expected">Row-engine results.</param>
    /// <param name="actual">Vector-enabled results.</param>
    /// <exception cref="InvalidOperationException">Rows differ.</exception>
    private static void CheckValues(IReadOnlyDictionary<string, object?>[] expected, IReadOnlyDictionary<string, object?>[] actual)
    {
        for (var index = 0; index < expected.Length; index++)
        {
            if (expected[index].Count != actual[index].Count)
            {
                throw new InvalidOperationException("Row and vector result widths differ.");
            }

            foreach (var (name, value) in expected[index])
            {
                if (!actual[index].TryGetValue(name, out var other) || !Equals(value, other))
                {
                    throw new InvalidOperationException("Row and vector results differ.");
                }
            }
        }
    }

    /// <summary>Consumes a result using the selected execution path.</summary>
    /// <param name="enabled">Whether vector lowering is enabled.</param>
    /// <returns>Number of output rows.</returns>
    private async Task<int> RunAsync(bool enabled) => (await ReadAsync(enabled)).Length;

    /// <summary>Materializes one query and restores the flow-local execution settings.</summary>
    /// <param name="enabled">Whether vector lowering is enabled.</param>
    /// <returns>Detached result rows.</returns>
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

    /// <summary>Checks row counts, typed values and ordering before benchmarking.</summary>
    /// <param name="expected">Row-engine results.</param>
    /// <param name="actual">Vector-enabled results.</param>
    /// <exception cref="InvalidOperationException">Results differ or the fixture produced an unexpected shape.</exception>
    private void CheckResults(IReadOnlyDictionary<string, object?>[] expected, IReadOnlyDictionary<string, object?>[] actual)
    {
        if (expected.Length == 0 || expected.Length != actual.Length
            || (Query == TextDistinct && (expected.Length != 1 || !Equals(expected[0]["c"], DistinctCount)))
            || (Query == DoubleTop && expected.Length != PageSize))
        {
            throw new InvalidOperationException("Unexpected benchmark result size or distinct count.");
        }

        CheckValues(expected, actual);
    }

    /// <summary>Requires the intended plan and checks the vector batch counter.</summary>
    /// <param name="enabled">Whether vector lowering is enabled.</param>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">The observed plan or batch count is unexpected.</exception>
    private async Task CheckDispatchAsync(bool enabled)
    {
        var previousEnabled = SqlVectorization.Enabled;
        var previousMode = SqlVectorization.Mode;
        SqlVectorization.Enabled = enabled;
        SqlVectorization.Mode = VectorExecution.Vector;
        try
        {
            var rows = await _database.Current.QuerySql($"EXPLAIN ANALYZE {Query}", CancellationToken.None).ToArrayAsync();
            var expectedPlan = enabled ? Query switch
            {
                TextRange => "scan, filter, projection",
                TextDistinct => "scan, aggregate",
                _ => "scan, top n, projection",
            } : "none";
            string? plan = null;
            string? batches = null;
            foreach (var row in rows)
            {
                if (Equals(row["explain_key"], "vectorized"))
                {
                    plan = row["explain_value"] as string;
                }
                else if (Equals(row["explain_key"], "vectorized_batches"))
                {
                    batches = row["explain_value"] as string;
                }
            }

            var hasBatches = long.TryParse(batches, NumberStyles.Integer, CultureInfo.InvariantCulture, out var count) && count > 0;
            if (plan != expectedPlan || (enabled ? !hasBatches : batches is not null))
            {
                throw new InvalidOperationException($"Expected plan '{expectedPlan}' with the appropriate batch count; got '{plan}' and '{batches}'.");
            }
        }
        finally
        {
            SqlVectorization.Enabled = previousEnabled;
            SqlVectorization.Mode = previousMode;
        }
    }
}
