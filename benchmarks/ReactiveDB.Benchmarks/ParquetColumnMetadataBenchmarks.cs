// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures footer-only column metadata materialization.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Input size = {_file.Length} bytes")]
public class ParquetColumnMetadataBenchmarks
{
    /// <summary>Encoded fixture.</summary>
    private byte[] _file = [];

    /// <summary>Builds a column fixture.</summary>
    /// <returns>Setup completion.</returns>
    [GlobalSetup]
    public async Task Setup() => _file = await new ParquetWriteBenchmarks().Write();

    /// <summary>Materializes the column metadata.</summary>
    /// <returns>Metadata results.</returns>
    [Benchmark]
    public async Task<IReadOnlyList<ParquetColumnMetadata>> ReadColumns()
    {
        await using var stream = new MemoryStream(_file, writable: false);
        return await Parquet.ReadColumnMetadataAsync(stream, default);
    }
}
