// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures materialized binary UUID round trips.</summary>
[MemoryDiagnoser]
public class UuidConversionBenchmarks
{
    /// <summary>Converts a UUID through its binary representation.</summary>
    /// <returns>Materialized identifiers.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> RoundTrip() =>
        new Database().Current.QuerySql("SELECT uuidv7()::BLOB::UUID AS value FROM range(1000) r(i)", CancellationToken.None).ToArrayAsync().AsTask();
}
