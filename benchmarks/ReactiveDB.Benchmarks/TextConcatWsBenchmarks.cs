// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures separator-based scalar concatenation.</summary>
[MemoryDiagnoser]
public class TextConcatWsBenchmarks
{
    /// <summary>Joins non-null values.</summary>
    /// <returns>The materialized result row.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Join() =>
        new Database().Current.QuerySql("SELECT concat_ws('-', 'alpha', NULL, 42, 'omega') AS result", CancellationToken.None).SingleAsync();
}
