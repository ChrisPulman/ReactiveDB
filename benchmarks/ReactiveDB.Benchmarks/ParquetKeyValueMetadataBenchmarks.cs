// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures binary key/value footer reading.</summary>
[MemoryDiagnoser]
public class ParquetKeyValueMetadataBenchmarks
{
    /// <summary>Reads a materialized entry list from an independently encoded footer.</summary>
    /// <returns>The decoded entries.</returns>
    [Benchmark]
    public async Task<IReadOnlyList<KeyValuePair<string, byte[]?>>> Read()
    {
        await using var source = new MemoryStream();
        var footer = Convert.FromHexString("591C18016B180300FF800000");
        source.Write("PAR1"u8);
        source.Write(footer);
        var size = new byte[sizeof(int)];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(size, footer.Length);
        source.Write(size);
        source.Write("PAR1"u8);
        return await Parquet.ReadKeyValueMetadataAsync(source, CancellationToken.None);
    }
}
