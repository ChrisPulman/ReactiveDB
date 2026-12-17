// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures row-local conditional errors.</summary>
[MemoryDiagnoser]
public class SqlErrorBenchmarks
{
    /// <summary>Shared read-only catalog.</summary>
    private static readonly DatabaseSnapshot Snapshot = new Database().Current;

    /// <summary>Materializes the evaluated results.</summary>
    /// <returns>Result rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> Evaluate() => Snapshot.QuerySql(
        "SELECT CASE WHEN i >= 0 THEN i ELSE ERROR('failure') END, TRY(ERROR('failure')) FROM range(100) t(i)",
        CancellationToken.None).ToArrayAsync();
}
