// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures mixed-alias source binding and materialization.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Input size = {_file.Length} bytes")]
public class ParquetSourceBindingBenchmarks
{
    /// <summary>Encoded fixture shared across iterations.</summary>
    private byte[] _file = [];

    /// <summary>Creates the fixture outside the measured loop.</summary>
    /// <returns>The initialization task.</returns>
    [GlobalSetup]
    public async Task Setup() => _file = await new ParquetWriteBenchmarks().Write();

    /// <summary>Materializes both aliases into a checksum.</summary>
    /// <returns>The sum of the selected values.</returns>
    [Benchmark]
    public async Task<int> ReadAliases()
    {
        await using var stream = new MemoryStream(_file, writable: false);
        var sum = 0;
        const string query = "SELECT x FROM read_parquet('input') UNION ALL SELECT x FROM PARQUET_SCAN('input')";
        await foreach (var row in stream.QueryParquetAsync(query, CancellationToken.None))
        {
            sum += (int)row["x"]!;
        }

        return sum;
    }
}
