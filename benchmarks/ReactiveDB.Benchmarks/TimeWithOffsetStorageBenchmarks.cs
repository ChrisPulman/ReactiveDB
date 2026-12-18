// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures materialized offset-time conversion used by SQL storage.</summary>
[MemoryDiagnoser]
public class TimeWithOffsetStorageBenchmarks
{
    /// <summary>Converts an offset with second precision to its storage text.</summary>
    /// <returns>The materialized scalar row.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Convert() =>
        new Database().Current.QuerySql("SELECT CAST('12:34:56.123456+01:02:03' AS TIMETZ)::VARCHAR AS value", CancellationToken.None).SingleAsync();
}
