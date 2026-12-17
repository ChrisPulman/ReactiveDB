// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures materialization of DATE annotated Parquet values.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Input size = {_file.Length} bytes")]
public class ParquetDateBenchmarks
{
    /// <summary>Encoded input.</summary>
    private byte[] _file = [];

    /// <summary>Adds a legacy DATE annotation to a flat integer fixture.</summary>
    /// <returns>Fixture setup completion.</returns>
    /// <exception cref="InvalidOperationException">The integer fixture schema changed.</exception>
    [GlobalSetup]
    public async Task Setup()
    {
        const int trailerBytes = 8;
        const int annotationBytes = 2;
        var source = await new ParquetWriteBenchmarks().Write();
        var footerLength = BinaryPrimitives.ReadInt32LittleEndian(source.AsSpan(source.Length - trailerBytes));
        var footerStart = source.Length - trailerBytes - footerLength;
        ReadOnlySpan<byte> leaf = [0x15, 0x02, 0x25, 0x02, 0x18, 0x01, 0x78, 0x00];
        var relative = source.AsSpan(footerStart, footerLength).IndexOf(leaf);
        if (relative < 0)
        {
            throw new InvalidOperationException("Integer fixture schema was changed.");
        }

        var insertion = footerStart + relative + leaf.Length - 1;
        _file = new byte[source.Length + annotationBytes];
        source.AsSpan(0, insertion).CopyTo(_file);
        _file[insertion] = 0x25;
        _file[insertion + 1] = 0x0c;
        source.AsSpan(insertion).CopyTo(_file.AsSpan(insertion + annotationBytes));
        BinaryPrimitives.WriteInt32LittleEndian(_file.AsSpan(_file.Length - trailerBytes), footerLength + annotationBytes);
    }

    /// <summary>Reads all dates and returns their Gregorian day checksum.</summary>
    /// <returns>The materialized date checksum.</returns>
    [Benchmark]
    public async Task<long> ReadDates()
    {
        await using var stream = new MemoryStream(_file, writable: false);
        var checksum = 0L;
        await foreach (var row in Parquet.ReadAsync(stream, default))
        {
            checksum += ((DateOnly)row["x"]!).DayNumber;
        }

        return checksum;
    }
}
