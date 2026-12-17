// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures regular expression splitting into rows.</summary>
[MemoryDiagnoser]
public class RegexRowsBenchmarks
{
    /// <summary>Splits three fields per source row.</summary>
    /// <returns>Materialized rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Split() =>
        new Database().Current.QuerySql("SELECT regexp_split_to_table('hello world; 42',';? ') AS part FROM range(1000)", CancellationToken.None).ToArrayAsync().AsTask();
}
