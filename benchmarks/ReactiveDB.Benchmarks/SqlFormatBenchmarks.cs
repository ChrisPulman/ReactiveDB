// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures bound expression label materialization.</summary>
[MemoryDiagnoser]
public class SqlFormatBenchmarks
{
    /// <summary>Materializes expression names for a generated input.</summary>
    /// <returns>Inserted row count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Format() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT format_sql('select a from t where a=1') AS v FROM range(1024) r(i)",
        CancellationToken.None);
}
