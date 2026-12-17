// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures nested comment processing.</summary>
[MemoryDiagnoser]
public class SqlCommentsBenchmarks
{
    /// <summary>Materializes a commented scalar query.</summary>
    /// <returns>Materialized result rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Comments() =>
        new Database().Current.QuerySql("/* outer /* inner */ */ SELECT '--/* literal */' AS value -- tail", CancellationToken.None).ToArrayAsync().AsTask();
}
