// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures text and binary SHA-256 projections.</summary>
[MemoryDiagnoser]
public class Sha256Benchmarks
{
    /// <summary>Materializes hash results.</summary>
    /// <returns>Projected rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Hash() =>
        new Database().Current.QuerySql("SELECT sha256('Aé😀') AS a, sha256(encode('Aé😀')) AS b FROM range(1024) r(i)", CancellationToken.None).ToArrayAsync().AsTask();
}
