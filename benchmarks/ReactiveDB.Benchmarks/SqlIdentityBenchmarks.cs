// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares SQL identity predicates on nullable integer and text columns.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("SQL identity predicates")]
public class SqlIdentityBenchmarks
{
    /// <summary>Integer distinctness query.</summary>
    private const string IntegerQuery = "SELECT COUNT(*) AS c FROM t WHERE number IS DISTINCT FROM 7";

    /// <summary>Text identity query.</summary>
    private const string TextQuery = "SELECT COUNT(*) AS c FROM t WHERE label IS NOT DISTINCT FROM 'alpha'";

    /// <summary>Database containing nullable benchmark values.</summary>
    private Database _database = null!;

    /// <summary>Gets or sets the number of input rows.</summary>
    [Params(65_536)]
    public int Rows { get; set; }

    /// <summary>Creates data and verifies both execution paths against independently counted results.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">An execution path returns an incorrect count.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _database = new();
        _ = await _database.ExecuteSqlAsync("CREATE TABLE t (number INTEGER, label TEXT)", CancellationToken.None);
        _ = await _database.ExecuteSqlAsync(
            "INSERT INTO t SELECT CASE WHEN i % 11 = 0 THEN NULL ELSE i % 16 END, "
            + $"CASE WHEN i % 11 = 0 THEN NULL WHEN i % 3 = 0 THEN 'alpha' WHEN i % 3 = 1 THEN 'Alpha' ELSE 'beta' END FROM range({Rows}) r(i)",
            CancellationToken.None);
        const int nullPeriod = 11;
        const int textPeriod = 3;
        const int numberMask = 15;
        const int excluded = 7;
        long integerExpected = 0;
        long textExpected = 0;
        for (var i = 0; i < Rows; i++)
        {
            if (i % nullPeriod == 0 || (i & numberMask) != excluded)
            {
                integerExpected++;
            }

            if (i % nullPeriod != 0 && i % textPeriod == 0)
            {
                textExpected++;
            }
        }

        foreach (var enabled in new[] { false, true })
        {
            if (await RunAsync(IntegerQuery, enabled) != integerExpected || await RunAsync(TextQuery, enabled) != textExpected)
            {
                throw new InvalidOperationException("SQL identity predicate returned an unexpected count.");
            }
        }
    }

    /// <summary>Measures integer distinctness through row execution.</summary>
    /// <returns>The selected count.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<long> IntegerRow() => RunAsync(IntegerQuery, false);

    /// <summary>Measures integer distinctness through vector execution.</summary>
    /// <returns>The selected count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<long> IntegerVector() => RunAsync(IntegerQuery, true);

    /// <summary>Measures nullable text identity through row execution.</summary>
    /// <returns>The selected count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<long> TextRow() => RunAsync(TextQuery, false);

    /// <summary>Measures nullable text identity through vector execution.</summary>
    /// <returns>The selected count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<long> TextVector() => RunAsync(TextQuery, true);

    /// <summary>Consumes an aggregate and restores execution settings.</summary>
    /// <param name="sql">Aggregate query.</param>
    /// <param name="enabled">Whether vector lowering is enabled.</param>
    /// <returns>The selected count.</returns>
    private async Task<long> RunAsync(string sql, bool enabled)
    {
        var previousEnabled = SqlVectorization.Enabled;
        var previousMode = SqlVectorization.Mode;
        SqlVectorization.Enabled = enabled;
        SqlVectorization.Mode = VectorExecution.Vector;
        try
        {
            var rows = await _database.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
            return Convert.ToInt64(rows[0]["c"], CultureInfo.InvariantCulture);
        }
        finally
        {
            SqlVectorization.Enabled = previousEnabled;
            SqlVectorization.Mode = previousMode;
        }
    }
}
