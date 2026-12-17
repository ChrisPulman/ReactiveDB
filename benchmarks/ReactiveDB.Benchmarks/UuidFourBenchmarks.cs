// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures random UUID generation.</summary>
[MemoryDiagnoser]
public class UuidFourBenchmarks
{
    /// <summary>Materializes a thousand generated UUIDs.</summary>
    /// <returns>Result rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Generate() =>
        new Database().Current.QuerySql("SELECT uuid() AS value FROM range(1000) r(i)", CancellationToken.None).ToArrayAsync().AsTask();
}
