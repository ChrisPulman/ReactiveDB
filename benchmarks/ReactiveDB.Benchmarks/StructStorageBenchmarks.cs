// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares the cost of storing scalar columns and a struct with equivalent fields.</summary>
[MemoryDiagnoser]
public class StructStorageBenchmarks
{
    /// <summary>Stores two integers as separate columns.</summary>
    /// <returns>Inserted row count.</returns>
    [Benchmark(Baseline = true)]
    public async ValueTask<long> Scalars()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE points (x INTEGER, y INTEGER)", CancellationToken.None).ConfigureAwait(false);
        return await db.ExecuteSqlAsync("INSERT INTO points SELECT i AS x, i AS y FROM range(1024) t(i)", CancellationToken.None).ConfigureAwait(false);
    }

    /// <summary>Stores the same two integers as a struct.</summary>
    /// <returns>Inserted row count.</returns>
    [Benchmark]
    public async ValueTask<long> Structs()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE points (p STRUCT(x INTEGER, y INTEGER))", CancellationToken.None).ConfigureAwait(false);
        return await db.ExecuteSqlAsync("INSERT INTO points SELECT struct_pack(x := i, y := i) FROM range(1024) t(i)", CancellationToken.None).ConfigureAwait(false);
    }
}
