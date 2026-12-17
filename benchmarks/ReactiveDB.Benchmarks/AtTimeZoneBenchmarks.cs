// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures named-zone timestamp conversions.</summary>
[MemoryDiagnoser]
public class AtTimeZoneBenchmarks
{
    /// <summary>Converts local timestamps to UTC instants.</summary>
    /// <returns>Result rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Convert() =>
        new Database().Current.QuerySql("SELECT TIMESTAMP '2001-07-16 20:38:40' AT TIME ZONE 'America/Denver' AS value FROM range(1000)", CancellationToken.None).ToArrayAsync().AsTask();
}
