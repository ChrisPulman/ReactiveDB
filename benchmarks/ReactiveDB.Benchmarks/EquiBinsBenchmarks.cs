// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures histogram boundary creation.</summary>
[MemoryDiagnoser]
public class EquiBinsBenchmarks
{
    /// <summary>Creates rounded histogram boundaries.</summary>
    /// <returns>Query results.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Rounded() =>
        new Database().Current.QuerySql("SELECT equi_width_bins(0.1,2.7,4,true)", CancellationToken.None).ToArrayAsync().AsTask();
}
