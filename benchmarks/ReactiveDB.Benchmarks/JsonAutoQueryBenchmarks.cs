// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures JSON sampling and actual projected result materialization.</summary>
[MemoryDiagnoser]
public class JsonAutoQueryBenchmarks
{
    /// <summary>Record byte bound.</summary>
    private const int Limit = 1024;

    /// <summary>Queries two records including sample replay.</summary>
    /// <returns>Materialized projected rows.</returns>
    [Benchmark]
    public async Task<IReadOnlyDictionary<string, object?>[]> Query()
    {
        await using var stream = new MemoryStream("[{\"value\":1},{\"value\":2}]"u8.ToArray());
        return await stream.QueryJsonAutoAsync(1, Limit, "SELECT value FROM read_json_auto('input')", CancellationToken.None).ToArrayAsync();
    }
}
