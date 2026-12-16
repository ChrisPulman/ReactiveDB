// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures storing the same four values per input row using scalar and list layouts.</summary>
[MemoryDiagnoser]
public class ListStorageBenchmarks
{
    /// <summary>Copies four scalar columns.</summary>
    /// <returns>Inserted row count.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Scalars() => new Database().ExecuteSqlAsync("CREATE TABLE t AS SELECT i, i AS a, i AS b, i AS c FROM range(1024) r(i)", CancellationToken.None);

    /// <summary>Copies lists with an inferred element type.</summary>
    /// <returns>Inserted row count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Inferred() => new Database().ExecuteSqlAsync("CREATE TABLE t AS SELECT [i,i,i,i] AS v FROM range(1024) r(i)", CancellationToken.None);

    /// <summary>Inserts the same lists with a known schema.</summary>
    /// <returns>Inserted row count.</returns>
    [Benchmark]
    public async ValueTask<long> Declared()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (v BIGINT[])", CancellationToken.None).ConfigureAwait(false);
        return await db.ExecuteSqlAsync("INSERT INTO t SELECT [i,i,i,i] AS v FROM range(1024) r(i)", CancellationToken.None).ConfigureAwait(false);
    }
}
