// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Globalization;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares SQL execution paths for ordered DOUBLE calculations.</summary>
[MemoryDiagnoser]
[DebuggerDisplay("Ordered DOUBLE calculations")]
public class OrderedCalculationBenchmarks
{
    /// <summary>Number of input rows.</summary>
    private const int RowCount = 4096;

    /// <summary>Number of rows in a page.</summary>
    private const int PageSize = 128;

    /// <summary>Offset of the integer-key page.</summary>
    private const int PageOffset = 64;

    /// <summary>Divisor used to construct exact binary input values.</summary>
    private const double InputDivisor = 8;

    /// <summary>Multiplier used in the projection.</summary>
    private const double Scale = 2;

    /// <summary>Top-N ordering by a calculated alias.</summary>
    private const string AliasTop = "SELECT id, d * 2.0 + 1.0 AS scaled FROM telemetry ORDER BY scaled LIMIT 128";

    /// <summary>Full ordering by the same calculated alias.</summary>
    private const string AliasFull = "SELECT id, d * 2.0 + 1.0 AS scaled FROM telemetry ORDER BY scaled";

    /// <summary>Calculated projection paged by a direct integer key.</summary>
    private const string IntegerPage = "SELECT id, d * 2.0 + 1.0 AS scaled FROM telemetry ORDER BY id LIMIT 128 OFFSET 64";

    /// <summary>Database shared by the execution paths.</summary>
    private Database _database = null!;

    /// <summary>Gets or sets the ordered query shape.</summary>
    [Params(AliasTop, AliasFull, IntegerPage)]
    public string Query { get; set; } = AliasTop;

    /// <summary>Creates the fixture and validates every output for all execution paths.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">A result differs from the expected ordering or projection.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _database = new();
        _ = await _database.ExecuteSqlAsync("CREATE TABLE telemetry (id INTEGER, d DOUBLE)", CancellationToken.None);
        _ = await _database.ExecuteSqlAsync("INSERT INTO telemetry SELECT i, (4095 - i) / 8.0 FROM range(4096) t(i)", CancellationToken.None);
        Verify(await ReadAsync(false, VectorExecution.Scalar), Query);
        Verify(await ReadAsync(true, VectorExecution.Scalar), Query);
        Verify(await ReadAsync(true, VectorExecution.Vector), Query);
    }

    /// <summary>Measures the scalar row execution path.</summary>
    /// <returns>Materialized row count.</returns>
    [Benchmark(Baseline = true)]
    public async Task<int> ScalarRows() => (await ReadAsync(false, VectorExecution.Scalar)).Length;

    /// <summary>Measures scalar batch execution.</summary>
    /// <returns>Materialized row count.</returns>
    [Benchmark]
    public async Task<int> ScalarBatches() => (await ReadAsync(true, VectorExecution.Scalar)).Length;

    /// <summary>Measures automatic vector execution.</summary>
    /// <returns>Materialized row count.</returns>
    [Benchmark]
    public async Task<int> Auto() => (await ReadAsync(true, VectorExecution.Vector)).Length;

    /// <summary>Checks the complete ordered output against the deterministic input.</summary>
    /// <param name="rows">Materialized result.</param>
    /// <param name="query">Query shape.</param>
    /// <exception cref="InvalidOperationException">A result differs from the fixture.</exception>
    private static void Verify(IReadOnlyDictionary<string, object?>[] rows, string query)
    {
        var isPage = query == IntegerPage;
        if (rows.Length != (query == AliasFull ? RowCount : PageSize))
        {
            throw new InvalidOperationException("Unexpected ordered calculation row count.");
        }

        for (var index = 0; index < rows.Length; index++)
        {
            var expectedId = isPage ? index + PageOffset : RowCount - 1 - index;
            var id = Convert.ToInt32(rows[index]["id"] ?? throw new InvalidOperationException("Unexpected null key."), CultureInfo.InvariantCulture);
            var scaled = Convert.ToDouble(rows[index]["scaled"] ?? throw new InvalidOperationException("Unexpected null calculation."), CultureInfo.InvariantCulture);
            var expected = (((RowCount - 1 - expectedId) / InputDivisor) * Scale) + 1;
            if (id != expectedId || BitConverter.DoubleToInt64Bits(scaled) != BitConverter.DoubleToInt64Bits(expected))
            {
                throw new InvalidOperationException("Unexpected ordered calculation result.");
            }
        }
    }

    /// <summary>Runs a query while restoring flow-local execution settings.</summary>
    /// <param name="enabled">Whether SQL lowering is enabled.</param>
    /// <param name="mode">Batch execution mode.</param>
    /// <returns>Complete ordered result rows.</returns>
    private async Task<IReadOnlyDictionary<string, object?>[]> ReadAsync(bool enabled, VectorExecution mode)
    {
        var previousEnabled = SqlVectorization.Enabled;
        var previousMode = SqlVectorization.Mode;
        try
        {
            SqlVectorization.Enabled = enabled;
            SqlVectorization.Mode = mode;
            return await _database.Current.QuerySql(Query, CancellationToken.None).ToArrayAsync();
        }
        finally
        {
            SqlVectorization.Enabled = previousEnabled;
            SqlVectorization.Mode = previousMode;
        }
    }
}
