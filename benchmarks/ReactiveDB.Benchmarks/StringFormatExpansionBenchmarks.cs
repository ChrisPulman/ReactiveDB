// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures materialized SQL string formatting.</summary>
[MemoryDiagnoser]
public class StringFormatExpansionBenchmarks
{
    /// <summary>Formats numbered and padded fields for one thousand rows.</summary>
    /// <returns>Materialized formatted rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> Format() =>
        new Database().Current.QuerySql("SELECT format('{0:t_}: {1:{2}.{3}f}', i, i * 1.25, 12, 2) AS result FROM range(1000) t(i)", CancellationToken.None).ToArrayAsync();
}
