// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures UUID generation and version extraction.</summary>
[MemoryDiagnoser]
public class UuidBenchmarks
{
    /// <summary>Extracts versions across a thousand UUIDs.</summary>
    /// <returns>Result rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Count() =>
        new Database().Current.QuerySql("SELECT uuid_extract_version(uuidv7()) AS value FROM range(1000) r(i)", CancellationToken.None).ToArrayAsync().AsTask();
}
