// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures materialized JSON line streaming.</summary>
[MemoryDiagnoser]
public class JsonLinesBenchmarks
{
    /// <summary>Record size bound.</summary>
    private const int RecordLimit = 1024;

    /// <summary>Reads all records.</summary>
    /// <returns>Materialized records.</returns>
    [Benchmark]
    public async Task<int[]> Read()
    {
        await using var stream = new MemoryStream("1\n2\n3\n"u8.ToArray());
        return await JsonLines.ReadAsync(stream, JsonLinesBenchmarkContext.Default.Int32, RecordLimit, CancellationToken.None).ToArrayAsync();
    }
}
