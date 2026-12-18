// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures footer-only metadata reading.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Input size = {_file.Length} bytes")]
public class ParquetColumnBoundsBenchmarks
{
    /// <summary>Encoded fixture shared across iterations.</summary>
    private byte[] _file = [];

    /// <summary>Encodes the 1,024 input rows outside the measured loop.</summary>
    /// <returns>The fixture initialization task.</returns>
    [GlobalSetup]
    public async Task Setup() => _file = await new ParquetWriteBenchmarks().Write();

    /// <summary>Reads typed schema metadata without decoding rows.</summary>
    /// <returns>The file metadata.</returns>
    [Benchmark]
    public async Task<IReadOnlyList<ParquetColumnMetadata>> Read()
    {
        await using var stream = new MemoryStream(_file, writable: false);
        return await Parquet.ReadColumnMetadataAsync(stream, CancellationToken.None);
    }
}
