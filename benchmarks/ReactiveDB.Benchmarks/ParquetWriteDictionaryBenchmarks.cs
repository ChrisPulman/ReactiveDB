// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures repeated string dictionary output.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("{Compression}")]
public class ParquetWriteDictionaryBenchmarks
{
    /// <summary>Benchmark row count.</summary>
    private const int RowCount = 1024;

    /// <summary>Dictionary cardinality.</summary>
    private const int DistinctCount = 16;

    /// <summary>Gets or sets whether to use dictionaries.</summary>
    [Params(false, true)]
    public bool DictionaryEncoding { get; set; }

    /// <summary>Gets or sets the page codec.</summary>
    [Params(ParquetCompression.Uncompressed, ParquetCompression.Snappy, ParquetCompression.Gzip, ParquetCompression.Brotli, ParquetCompression.Lz4Raw)]
    public ParquetCompression Compression { get; set; }

    /// <summary>Writes a complete file to memory.</summary>
    /// <returns>Materialized file bytes.</returns>
    [Benchmark]
    public async Task<byte[]> Write()
    {
        await using var output = new MemoryStream();
        await Parquet.WriteAsync(Rows(), new Dictionary<string, Type> { ["x"] = typeof(string) }, output, Compression, false, DictionaryEncoding, CancellationToken.None);
        return output.ToArray();
    }

    /// <summary>Produces repeated string rows.</summary>
    /// <returns>Input rows.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Rows()
    {
        await Task.CompletedTask;
        for (var i = 0; i < RowCount; i++)
        {
            yield return new Dictionary<string, object?> { ["x"] = (i % DistinctCount).ToString(System.Globalization.CultureInfo.InvariantCulture) };
        }
    }
}
