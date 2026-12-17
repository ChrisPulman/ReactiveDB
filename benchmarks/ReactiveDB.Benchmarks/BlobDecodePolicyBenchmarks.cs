// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures binary decoding with malformed UTF-8 policies.</summary>
[MemoryDiagnoser]
public class BlobDecodePolicyBenchmarks
{
    /// <summary>Materializes replaced and ignored invalid sequences.</summary>
    /// <returns>Projected rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> DecodePolicies() =>
        new Database().Current.QuerySql("SELECT decode(unhex('61FF62'), 'replace') AS r, decode(unhex('61FF62'), 'ignore') AS i FROM range(1024) r(n)", CancellationToken.None).ToArrayAsync().AsTask();
}
