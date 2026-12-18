// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures binding and materialization of a quoted derived column.</summary>
[MemoryDiagnoser]
public class QuotedValuesAliasBenchmarks
{
    /// <summary>Materializes the quoted identifier result through a table insertion.</summary>
    /// <returns>Inserted row count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> QuotedAlias() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT \"IGNORE NULLS\" AS v FROM (VALUES (9)) source(\"IGNORE NULLS\")",
        CancellationToken.None);
}
