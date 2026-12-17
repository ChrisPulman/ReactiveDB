// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures empty series argument binding.</summary>
[MemoryDiagnoser]
public class SeriesNullBenchmarks
{
    /// <summary>Catalog used for series queries.</summary>
    private static readonly DatabaseSnapshot Snapshot = new Database().Current;

    /// <summary>Counts rows in a null-bound series.</summary>
    /// <returns>The aggregate row.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>> NullBounds() => Snapshot.QuerySql("SELECT COUNT(*) FROM generate_series(1, 10, NULL)", CancellationToken.None).SingleAsync();
}
