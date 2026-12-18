// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures materialized SQL Bloom probing of a caller stream.</summary>
[MemoryDiagnoser]
public class ParquetBloomProbeBenchmarks
{
    /// <summary>Serialized bitset bytes.</summary>
    private const int BitsetBytes = 32;

    /// <summary>Materializes an independently encoded filter and its SQL result.</summary>
    /// <returns>Number of probe result rows.</returns>
    [Benchmark]
    public async Task<int> Probe()
    {
        await using var stream = new MemoryStream();
        stream.Write(Convert.FromHexString("5041523115401C1C00001C1C00001C1C000000"));
        stream.Write(new byte[BitsetBytes]);
        stream.Write(Convert.FromHexString("491C191C3C39180178B608155E000000001100000050415231"));
        var count = 0;
        await foreach (var row in stream.QueryBloomProbeAsync("SELECT might_contain FROM parquet_bloom_probe('input')", ["x"], [], default))
        {
            if (row["might_contain"] is false)
            {
                count++;
            }
        }

        return count;
    }
}
