// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures flat Parquet output materialization.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("{Compression}")]
public class ParquetWriteBenchmarks
{
    /// <summary>Benchmark row count.</summary>
    private const int RowCount = 1024;

    /// <summary>Gets or sets the page codec.</summary>
    [Params(ParquetCompression.Uncompressed, ParquetCompression.Snappy, ParquetCompression.Gzip, ParquetCompression.Brotli, ParquetCompression.Lz4Raw)]
    public ParquetCompression Compression { get; set; }

    /// <summary>Writes a complete file to memory.</summary>
    /// <returns>Materialized file bytes.</returns>
    [Benchmark]
    public async Task<byte[]> Write()
    {
        await using var output = new MemoryStream();
        await Parquet.WriteAsync(Rows(), new Dictionary<string, Type> { ["x"] = typeof(int) }, output, Compression, CancellationToken.None);
        return output.ToArray();
    }

    /// <summary>Produces integer rows.</summary>
    /// <returns>Input rows.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Rows()
    {
        await Task.CompletedTask;
        for (var i = 0; i < RowCount; i++)
        {
            yield return new Dictionary<string, object?> { ["x"] = i };
        }
    }
}
