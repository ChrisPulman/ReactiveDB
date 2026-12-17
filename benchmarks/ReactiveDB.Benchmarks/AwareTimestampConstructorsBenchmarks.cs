// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures SQL temporal constructors.</summary>
[MemoryDiagnoser]
public class AwareTimestampConstructorsBenchmarks
{
    /// <summary>Builds timestamps from parts.</summary>
    /// <returns>Rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Parts() =>
        new Database().Current.QuerySql("SELECT make_timestamptz(2024,2,29,13,34,27.123456) AS v FROM range(1000)", CancellationToken.None).ToArrayAsync().AsTask();

    /// <summary>Builds timestamps from epoch microseconds.</summary>
    /// <returns>Rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Epoch() =>
        new Database().Current.QuerySql("SELECT make_timestamptz(i) AS v FROM range(1000) r(i)", CancellationToken.None).ToArrayAsync().AsTask();
}
