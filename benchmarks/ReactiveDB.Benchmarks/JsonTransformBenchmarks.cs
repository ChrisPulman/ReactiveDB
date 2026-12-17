// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures recursive JSON conversion.</summary>
[MemoryDiagnoser]
public class JsonTransformBenchmarks
{
    /// <summary>Materializes typed JSON values.</summary>
    /// <returns>Inserted rows.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Transform() => new Database().ExecuteSqlAsync(
        "CREATE TABLE t AS SELECT struct_extract(json_transform('{\"a\":[1,2]}', '{\"a\":[\"INTEGER\"]}'), 'a')[1] AS v FROM range(1024)",
        CancellationToken.None);
}
