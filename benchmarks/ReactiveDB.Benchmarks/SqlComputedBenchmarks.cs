// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares SQL execution paths for nullable IoT temperature calibration.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("SQL computed calibration")]
public class SqlComputedBenchmarks
{
    /// <summary>Calibration projection shared by every execution path.</summary>
    private const string Query = "SELECT d * 1.8 + 32 AS fahrenheit FROM t";

    /// <summary>Fixed-point calibration of sensor readings recorded in tenths of a degree.</summary>
    private const string DecimalQuery = "SELECT d * 0.18 + 32.00 AS fahrenheit FROM t";

    /// <summary>Database holding the sensor measurements.</summary>
    private Database _database = null!;

    /// <summary>Gets or sets the row count, including a partial batch tail.</summary>
    [Params(4097)]
    public int Rows { get; set; }

    /// <summary>Gets or sets a value indicating whether measurements include missing values.</summary>
    [Params(false, true)]
    public bool Nullable { get; set; }

    /// <summary>Gets or sets a value indicating whether integer readings use exact decimal calibration.</summary>
    [Params(false, true)]
    public bool FixedPoint { get; set; }

    /// <summary>Creates representative measurements outside the timed operation.</summary>
    /// <returns>Setup completion.</returns>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _database = new();
        var schema = FixedPoint ? "CREATE TABLE t (d INTEGER)" : "CREATE TABLE t (d DOUBLE)";
        _ = await _database.ExecuteSqlAsync(schema, CancellationToken.None);
        var input = FixedPoint ? "i" : "i / 8.0";
        var measurement = Nullable ? $"CASE WHEN i % 11 = 0 THEN NULL ELSE {input} END" : input;
        _ = await _database.ExecuteSqlAsync(
            $"INSERT INTO t SELECT {measurement} FROM range({Rows}) r(i)",
            CancellationToken.None);
    }

    /// <summary>Evaluates calibration through the SQL row interpreter.</summary>
    /// <returns>Materialized result count.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<int> RowEngine() => RunAsync(false, VectorExecution.Scalar);

    /// <summary>Evaluates calibration through lowered scalar kernels.</summary>
    /// <returns>Materialized result count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<int> LoweredScalar() => RunAsync(true, VectorExecution.Scalar);

    /// <summary>Evaluates calibration through lowered vector kernels.</summary>
    /// <returns>Materialized result count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<int> Vectorized() => RunAsync(true, VectorExecution.Vector);

    /// <summary>Materializes the identical query with the selected execution path.</summary>
    /// <param name="lowered">Whether SQL lowering is enabled.</param>
    /// <param name="mode">Kernel execution mode.</param>
    /// <returns>Materialized result count.</returns>
    private async Task<int> RunAsync(bool lowered, VectorExecution mode)
    {
        var previousEnabled = SqlVectorization.Enabled;
        var previousMode = SqlVectorization.Mode;
        try
        {
            SqlVectorization.Enabled = lowered;
            SqlVectorization.Mode = mode;
            var rows = await _database.Current.QuerySql(FixedPoint ? DecimalQuery : Query, CancellationToken.None).ToArrayAsync();
            return rows.Length;
        }
        finally
        {
            SqlVectorization.Enabled = previousEnabled;
            SqlVectorization.Mode = previousMode;
        }
    }
}
