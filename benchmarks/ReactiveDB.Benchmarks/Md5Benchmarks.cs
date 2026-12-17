// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures text and binary legacy digest projections.</summary>
[MemoryDiagnoser]
public class Md5Benchmarks
{
    /// <summary>Materializes hash results.</summary>
    /// <returns>Projected rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Hash() =>
        new Database().Current.QuerySql(
            "SELECT md5('Aé😀') AS a, md5_number(encode('Aé😀')) AS b, "
            + "md5_number_lower('abc') AS c, md5_number_upper('abc') AS d FROM range(1024) r(i)", CancellationToken.None).ToArrayAsync().AsTask();
}
