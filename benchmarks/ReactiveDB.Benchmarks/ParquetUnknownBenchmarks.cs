// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures all-null logical column reads.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Input size = {_file.Length} bytes")]
public class ParquetUnknownBenchmarks
{
    /// <summary>Benchmark row count.</summary>
    private const int RowCount = 1024;

    /// <summary>Encoded input.</summary>
    private byte[] _file = [];

    /// <summary>Builds an all-null file and adds its logical annotation.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">The fixture schema changed.</exception>
    [GlobalSetup]
    public async Task Setup()
    {
        const int trailerBytes = 8;
        const int annotationBytes = 4;
        await using var output = new MemoryStream();
        await Parquet.WriteAsync(Rows(), new Dictionary<string, Type> { ["x"] = typeof(int) }, output, ParquetCompression.Uncompressed, CancellationToken.None);
        var source = output.ToArray();
        var footerLength = BinaryPrimitives.ReadInt32LittleEndian(source.AsSpan(source.Length - trailerBytes));
        var footerStart = source.Length - trailerBytes - footerLength;
        ReadOnlySpan<byte> leaf = [0x15, 0x02, 0x25, 0x02, 0x18, 0x01, 0x78, 0x00];
        var relative = source.AsSpan(footerStart, footerLength).IndexOf(leaf);
        if (relative < 0)
        {
            throw new InvalidOperationException("Integer fixture schema changed.");
        }

        var insertion = footerStart + relative + leaf.Length - 1;
        _file = new byte[source.Length + annotationBytes];
        source.AsSpan(0, insertion).CopyTo(_file);
        ReadOnlySpan<byte> annotation = [0x6c, 0xbc, 0x00, 0x00];
        annotation.CopyTo(_file.AsSpan(insertion));
        source.AsSpan(insertion).CopyTo(_file.AsSpan(insertion + annotationBytes));
        BinaryPrimitives.WriteInt32LittleEndian(_file.AsSpan(_file.Length - trailerBytes), footerLength + annotationBytes);
    }

    /// <summary>Materializes the null values.</summary>
    /// <returns>The number of null values read.</returns>
    [Benchmark]
    public async Task<int> Read()
    {
        await using var input = new MemoryStream(_file, writable: false);
        var count = 0;
        await foreach (var row in Parquet.ReadAsync(input, CancellationToken.None))
        {
            if (row["x"] is null)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>Produces null rows.</summary>
    /// <returns>The input rows.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Rows()
    {
        await Task.CompletedTask;
        for (var index = 0; index < RowCount; index++)
        {
            yield return new Dictionary<string, object?> { ["x"] = null };
        }
    }
}
