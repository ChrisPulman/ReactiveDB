// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures nested JSON editing.</summary>
[MemoryDiagnoser]
public class JsonEditBenchmarks
{
    /// <summary>Materializes edited documents.</summary>
    /// <returns>Query results.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> Nested() =>
        new Database().Current.QuerySql("""SELECT json_set('{"a":[1,2,3]}','$.a[1]','4') FROM range(1000)""", CancellationToken.None).ToArrayAsync();
}
