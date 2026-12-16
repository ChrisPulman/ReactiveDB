// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures SQL edit distance calculations.</summary>
[MemoryDiagnoser]
public class EditDistancesBenchmarks
{
    /// <summary>Calculates Levenshtein distance.</summary>
    /// <returns>Rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Levenshtein() =>
        new Database().Current.QuerySql("SELECT levenshtein('reactive','relative') AS value FROM range(1000)", CancellationToken.None).ToArrayAsync().AsTask();

    /// <summary>Calculates unrestricted Damerau distance.</summary>
    /// <returns>Rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Damerau() =>
        new Database().Current.QuerySql("SELECT damerau_levenshtein('reactive','relative') AS value FROM range(1000)", CancellationToken.None).ToArrayAsync().AsTask();
}
