// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures equivalent dates in three input layouts.</summary>
[MemoryDiagnoser]
public class CalendarInputBenchmarks
{
    /// <summary>Reads Gregorian dates.</summary>
    /// <returns>Row count.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Calendar() => new Database().Current.QuerySql(
        "SELECT strptime('2021-01-01','%Y-%m-%d') AS d FROM range(1024)",
        CancellationToken.None).CountAsync();

    /// <summary>Reads ordinal dates.</summary>
    /// <returns>Row count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Ordinal() => new Database().Current.QuerySql(
        "SELECT strptime('2021-001','%Y-%j') AS d FROM range(1024)",
        CancellationToken.None).CountAsync();

    /// <summary>Reads ISO week dates.</summary>
    /// <returns>Row count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Iso() => new Database().Current.QuerySql(
        "SELECT strptime('2020-53-5','%G-%V-%u') AS d FROM range(1024)",
        CancellationToken.None).CountAsync();
}
