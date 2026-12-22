// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;
using ReactiveDB.Tests;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures integer RLE scans with uncompressed and zlib ORC streams.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("ORC stripe scan")]
public class OrcReaderBenchmarks
{
    /// <summary>The number of repeated integers in each RLE run.</summary>
    private const int RunLength = 130;

    /// <summary>The number of runs in each fixture.</summary>
    private const int RunCount = 100;

    /// <summary>The ORC integer type identifier.</summary>
    private const int IntegerKind = 3;

    /// <summary>The repeated signed integer value.</summary>
    private const int RepeatedValue = 42;

    /// <summary>The uncompressed file.</summary>
    private byte[] _uncompressed = [];

    /// <summary>The compressed file.</summary>
    private byte[] _compressed = [];

    /// <summary>Creates both files and validates every decoded integer before measuring.</summary>
    /// <returns>The asynchronous setup operation.</returns>
    [GlobalSetup]
    public async Task Setup()
    {
        const byte repeatHeader = 127;
        const byte zeroDelta = 0;
        const byte zigzagValue = RepeatedValue * 2;
        const int runBytes = 3;
        var data = new byte[RunCount * runBytes];
        for (var run = 0; run < RunCount; run++)
        {
            var offset = run * runBytes;
            data[offset] = repeatHeader;
            data[offset + 1] = zeroDelta;
            data[offset + (runBytes - 1)] = zigzagValue;
        }

        await using var plain = OrcFixture.Single(IntegerKind, RunCount * RunLength, data);
        await using var zipped = OrcFixture.Single(IntegerKind, RunCount * RunLength, data, compressed: true);
        _uncompressed = plain.ToArray();
        _compressed = zipped.ToArray();
        await ValidateAsync(_uncompressed);
        await ValidateAsync(_compressed);
    }

    /// <summary>Scans the uncompressed integer column.</summary>
    /// <returns>The decoded row count.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<int> Uncompressed() => ScanAsync(_uncompressed);

    /// <summary>Scans the zlib integer column.</summary>
    /// <returns>The decoded row count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<int> Zlib() => ScanAsync(_compressed);

    /// <summary>Consumes an entire ORC file.</summary>
    /// <param name="file">The file bytes.</param>
    /// <returns>The decoded row count.</returns>
    private static async Task<int> ScanAsync(byte[] file)
    {
        await using var stream = new MemoryStream(file, writable: false);
        var count = 0;
        await foreach (var row in OrcFile.ReadAsync(stream, CancellationToken.None))
        {
            count++;
        }

        return count;
    }

    /// <summary>Checks fixture contents outside the measured scan.</summary>
    /// <param name="file">The file bytes.</param>
    /// <returns>The validation operation.</returns>
    /// <exception cref="InvalidOperationException">Unexpected benchmark data.</exception>
    private static async Task ValidateAsync(byte[] file)
    {
        await using var stream = new MemoryStream(file, writable: false);
        var count = 0;
        await foreach (var row in OrcFile.ReadAsync(stream, CancellationToken.None))
        {
            if (Convert.ToInt64(row["v"]) != RepeatedValue)
            {
                throw new InvalidOperationException("ORC benchmark fixture decoded an unexpected integer.");
            }

            count++;
        }

        if (count != RunCount * RunLength)
        {
            throw new InvalidOperationException("ORC benchmark fixture decoded an unexpected row count.");
        }
    }
}
