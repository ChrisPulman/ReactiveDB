// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures calendar differences over query rows.</summary>
[MemoryDiagnoser]
public class DateDifferenceBenchmarks
{
    /// <summary>Counts calendar month boundaries.</summary>
    /// <returns>Result rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Boundary() =>
        new Database().Current.QuerySql("SELECT date_diff('month',DATE '2023-01-31',DATE '2024-03-30') AS value FROM range(1000)", CancellationToken.None).ToArrayAsync().AsTask();

    /// <summary>Counts complete calendar months.</summary>
    /// <returns>Result rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Complete() =>
        new Database().Current.QuerySql("SELECT date_sub('month',DATE '2023-01-31',DATE '2024-03-30') AS value FROM range(1000)", CancellationToken.None).ToArrayAsync().AsTask();
}
