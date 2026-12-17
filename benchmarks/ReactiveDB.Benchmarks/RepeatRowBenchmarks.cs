// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures materialized repeated row generation.</summary>
[MemoryDiagnoser]
public class RepeatRowBenchmarks
{
    /// <summary>Materializes repeated typed cells.</summary>
    /// <returns>Inserted row count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Rows() => new Database().ExecuteSqlAsync("CREATE TABLE t AS SELECT * FROM repeat_row(42, 'value', NULL, num_rows=1024)", CancellationToken.None);
}
