// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures escaped pattern projection.</summary>
[MemoryDiagnoser]
public class LikeEscapeBenchmarks
{
    /// <summary>Materializes 1,024 escaped pattern results.</summary>
    /// <returns>Inserted row count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Match() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT like_escape('a%c','a!%c','!') AS v FROM range(1024) r(i)",
        CancellationToken.None);
}
