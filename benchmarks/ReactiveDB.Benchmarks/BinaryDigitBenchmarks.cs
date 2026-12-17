// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures conversion of multi-byte text and blobs into bit sequences.</summary>
[MemoryDiagnoser]
public class BinaryDigitBenchmarks
{
    /// <summary>Materializes both representations.</summary>
    /// <returns>Projected rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> ConvertDigits() =>
        new Database().Current.QuerySql("SELECT bin('Aé😀') AS b, bin(encode('Aé😀')) AS c FROM range(1024) r(i)", CancellationToken.None).ToArrayAsync().AsTask();
}
