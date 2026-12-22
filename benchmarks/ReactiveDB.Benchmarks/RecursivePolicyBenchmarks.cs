// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures recursive duplicate tracking with default and case-insensitive seed policies.</summary>
[MemoryDiagnoser]
public class RecursivePolicyBenchmarks
{
    /// <summary>Default-policy recursive query.</summary>
    private const string DefaultQuery =
        "WITH RECURSIVE t(k, n) AS (SELECT CASE WHEN range < 1000 THEN 'key' ELSE 'KEY' END AS k, range % 1000 AS n FROM range(2000) "
        + "UNION SELECT k, n FROM t) SELECT k, n FROM t";

    /// <summary>Case-insensitive seed-policy recursive query.</summary>
    private const string NoCaseQuery =
        "WITH RECURSIVE t(k, n) AS (SELECT (CASE WHEN range < 1000 THEN 'key' ELSE 'KEY' END) COLLATE nocase AS k, range % 1000 AS n FROM range(2000) "
        + "UNION SELECT k, n FROM t) SELECT k, n FROM t";

    /// <summary>Reusable catalog for both queries.</summary>
    private static readonly DatabaseSnapshot Snapshot = new Database().Current;

    /// <summary>Checks that each policy produces the intended number of distinct rows.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">A query returns an unexpected row count.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        const int pairs = 1000;
        const int rows = 2000;
        if (await DefaultAsync() != rows || await NoCaseAsync() != pairs)
        {
            throw new InvalidOperationException("Unexpected recursive collation result count.");
        }
    }

    /// <summary>Tracks case-paired keys with the default policy.</summary>
    /// <returns>Number of distinct rows.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> DefaultAsync() => Snapshot.QuerySql(DefaultQuery, CancellationToken.None).CountAsync();

    /// <summary>Tracks case-paired keys with a case-insensitive seed policy.</summary>
    /// <returns>Number of distinct rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> NoCaseAsync() => Snapshot.QuerySql(NoCaseQuery, CancellationToken.None).CountAsync();
}
