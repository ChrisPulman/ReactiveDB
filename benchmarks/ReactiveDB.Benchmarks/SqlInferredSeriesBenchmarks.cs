// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares correlated calendar series with column and literal interval steps.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("SQL inferred series benchmarks")]
public class SqlInferredSeriesBenchmarks
{
    /// <summary>Expected number of generated rows.</summary>
    private const int ExpectedRows = 512;

    /// <summary>Query using all three outer columns as arguments.</summary>
    private const string InferredQuery = "SELECT g.i FROM t CROSS JOIN generate_series(t.a,t.b,t.s) g(i)";

    /// <summary>Equivalent query using an explicit interval step.</summary>
    private const string ExplicitQuery = "SELECT g.i FROM t CROSS JOIN generate_series(t.a,t.b,INTERVAL '1 day') g(i)";

    /// <summary>Database containing the input rows.</summary>
    private Database _database = null!;

    /// <summary>Creates the inputs and verifies that both queries produce the same series.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">The two series do not agree.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _database = new();
        _ = await _database.ExecuteSqlAsync("CREATE TABLE t (a DATE, b DATE, s INTERVAL)", CancellationToken.None);
        _ = await _database.ExecuteSqlAsync(
            "INSERT INTO t SELECT DATE '2024-02-27', DATE '2024-03-01', INTERVAL '1 day' FROM range(128)",
            CancellationToken.None);

        var inferred = await InferredAsync();
        var explicitStep = await ExplicitAsync();
        if (inferred.Length != ExpectedRows || explicitStep.Length != ExpectedRows)
        {
            throw new InvalidOperationException("Calendar series returned an unexpected row count.");
        }

        for (var index = 0; index < inferred.Length; index++)
        {
            if (!Equals(inferred[index]["i"], explicitStep[index]["i"]))
            {
                throw new InvalidOperationException("Calendar series queries returned different values.");
            }
        }
    }

    /// <summary>Materializes a series whose step comes from the outer row.</summary>
    /// <returns>Generated rows.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> InferredAsync() =>
        _database.Current.QuerySql(InferredQuery, CancellationToken.None).ToArrayAsync();

    /// <summary>Materializes the same series with a literal interval step.</summary>
    /// <returns>Generated rows.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> ExplicitAsync() =>
        _database.Current.QuerySql(ExplicitQuery, CancellationToken.None).ToArrayAsync();
}
