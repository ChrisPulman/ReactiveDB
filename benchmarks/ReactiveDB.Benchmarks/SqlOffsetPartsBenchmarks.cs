// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures materialized local clock and offset extraction.</summary>
[MemoryDiagnoser]
public class SqlOffsetPartsBenchmarks
{
    /// <summary>Materializes timezone and microsecond fields.</summary>
    /// <returns>The actual field results.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> Extract() => new Database().Current.QuerySql(
        "SELECT date_part('timezone', TIMETZ '18:19:16.210987-07:30:45') AS offset, extract(microseconds FROM TIMETZ '18:19:16.210987-07:30:45') AS fraction",
        CancellationToken.None).SingleAsync();
}
