// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures materialized composition of extracted JSON documents.</summary>
[MemoryDiagnoser]
public class JsonExtractionCompositionBenchmarks
{
    /// <summary>Embeds wildcard extraction results through a derived projection.</summary>
    /// <returns>Materialized constructor results.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> Compose() =>
        new Database().Current.QuerySql("""SELECT json_array(v) FROM (SELECT json_extract('{"a":[1,true,null]}', '$.a[*]') AS v FROM range(1000)) t""", CancellationToken.None).ToArrayAsync();
}
