// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures enumeration of a flat integer column.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Input size = {_file.Length} bytes")]
public class ParquetQueryBenchmarks
{
    /// <summary>Encoded fixture shared across iterations.</summary>
    private byte[] _file = [];

    /// <summary>Encodes the 1,024 input rows outside the measured loop.</summary>
    /// <returns>The fixture initialization task.</returns>
    [GlobalSetup]
    public async Task Setup() => _file = await new ParquetWriteBenchmarks().Write();

    /// <summary>Reads each integer and accumulates a checksum.</summary>
    /// <returns>The sum across all rows.</returns>
    [Benchmark]
    public async Task<int> Read()
    {
        await using var stream = new MemoryStream(_file, writable: false);
        var sum = 0;
        await foreach (var row in stream.QueryParquetAsync("SELECT x FROM read_parquet('input') WHERE x >= 0", CancellationToken.None))
        {
            sum += (int)row["x"]!;
        }

        return sum;
    }
}
