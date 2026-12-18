// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures materialized footer metadata SQL results.</summary>
[MemoryDiagnoser]
public class ParquetKeyValueMetadataQueryBenchmarks
{
    /// <summary>Queries a binary metadata entry and materializes its value length.</summary>
    /// <returns>Total selected value bytes.</returns>
    [Benchmark]
    public async Task<int> Query()
    {
        await using var source = new MemoryStream();
        var footer = Convert.FromHexString("591C18016B180300FF800000");
        source.Write("PAR1"u8);
        source.Write(footer);
        var size = new byte[sizeof(int)];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(size, footer.Length);
        source.Write(size);
        source.Write("PAR1"u8);
        var length = 0;
        await foreach (var row in source.QueryKeyValueMetadataAsync("SELECT value FROM parquet_kv_metadata('input') WHERE value IS NOT NULL", CancellationToken.None))
        {
            length += ((byte[])row["value"]!).Length;
        }

        return length;
    }
}
