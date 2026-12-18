// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures materialized JSON traversal queries.</summary>
[MemoryDiagnoser]
public class JsonTableBenchmarks
{
    /// <summary>Traverses a nested constant document.</summary>
    /// <returns>All projected traversal rows.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> Tree() =>
        new Database().Current.QuerySql("""SELECT * FROM json_tree('{"family":"birds","species":["duck","goose"],"active":true}')""", CancellationToken.None).ToArrayAsync();
}
