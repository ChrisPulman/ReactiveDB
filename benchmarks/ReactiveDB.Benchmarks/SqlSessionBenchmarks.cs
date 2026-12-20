// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares direct SQL, prepared execution and session variable lookup.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("SQL session operations")]
public class SqlSessionBenchmarks
{
    /// <summary>Handle retaining prepared statements and variables between invocations.</summary>
    private readonly Database _database = new();

    /// <summary>Creates session state outside the measured operations.</summary>
    /// <returns>Completion of session initialization.</returns>
    [GlobalSetup]
    public async Task Setup()
    {
        await _database.ExecuteSqlAsync("PREPARE p AS SELECT $1 + $2 AS v", CancellationToken.None).ConfigureAwait(false);
        await _database.ExecuteSqlAsync("SET VARIABLE x = 3", CancellationToken.None).ConfigureAwait(false);
    }

    /// <summary>Parses and materializes the direct constant expression.</summary>
    /// <returns>Materialized query result.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Direct() =>
        _database.Current.QuerySql("SELECT 1+2 AS v", CancellationToken.None).ToArrayAsync().AsTask();

    /// <summary>Binds arguments and materializes a prepared query.</summary>
    /// <returns>Materialized query result.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Prepared() =>
        _database.Current.QuerySql("EXECUTE p(1,2)", CancellationToken.None).ToArrayAsync().AsTask();

    /// <summary>Looks up and materializes a session variable.</summary>
    /// <returns>Materialized query result.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Variable() =>
        _database.Current.QuerySql("SELECT GETVARIABLE('x') AS v", CancellationToken.None).ToArrayAsync().AsTask();
}
