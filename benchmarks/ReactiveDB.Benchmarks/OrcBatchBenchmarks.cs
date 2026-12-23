// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using BenchmarkDotNet.Attributes;
using ReactiveDB.Tests;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares row dictionaries with column batch consumption of an independently encoded ORC file.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("ORC row versus batch checksum")]
public class OrcBatchBenchmarks
{
    /// <summary>Number of independent integer samples.</summary>
    private const int RowCount = 8192;

    /// <summary>Maximum ORC RLEv1 literal run length.</summary>
    private const int RunLength = 128;

    /// <summary>ORC long type identifier.</summary>
    private const int LongKind = 4;

    /// <summary>Encoded fixture shared by both scans.</summary>
    private byte[] _file = [];

    /// <summary>Encodes integer literal runs and validates both scan counts and checksums.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">A scan changes the encoded sample series.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        await using var data = new MemoryStream();
        for (var first = 0; first < RowCount; first += RunLength)
        {
            data.WriteByte(unchecked((byte)-RunLength));
            for (var offset = 0; offset < RunLength; offset++)
            {
                var value = (ulong)(first + offset) << 1;
                const int shift = 7;
                while (value >= RunLength)
                {
                    data.WriteByte((byte)((value & (RunLength - 1)) | RunLength));
                    value >>= shift;
                }

                data.WriteByte((byte)value);
            }
        }

        await using var fixture = OrcFixture.Single(LongKind, RowCount, data.ToArray());
        _file = fixture.ToArray();
        var rows = await Rows();
        var batches = await Batches();
        const int divisor = 2;
        const long expected = (long)RowCount * (RowCount - 1) / divisor;
        if (rows.Count != RowCount || batches.Count != RowCount || rows.Sum != expected || batches.Sum != expected)
        {
            throw new InvalidOperationException("Unexpected ORC batch fixture count or checksum.");
        }
    }

    /// <summary>Consumes decoded integer values through the row dictionary API.</summary>
    /// <returns>Count and checksum of decoded samples.</returns>
    [Benchmark(Baseline = true)]
    public async Task<(int Count, long Sum)> Rows()
    {
        await using var stream = new MemoryStream(_file, writable: false);
        var count = 0;
        long sum = 0;
        await foreach (var row in OrcFile.ReadAsync(stream, CancellationToken.None))
        {
            count++;
            sum += Convert.ToInt64(row["v"], CultureInfo.InvariantCulture);
        }

        return (count, sum);
    }

    /// <summary>Consumes the same integer values through column batches.</summary>
    /// <returns>Count and checksum of decoded samples.</returns>
    [Benchmark]
    public async Task<(int Count, long Sum)> Batches()
    {
        await using var stream = new MemoryStream(_file, writable: false);
        var count = 0;
        long sum = 0;
        await foreach (var batch in OrcFile.ReadBatchesAsync(stream, CancellationToken.None))
        {
            var values = batch.GetColumn(0);
            for (var index = 0; index < batch.RowCount; index++)
            {
                sum += Convert.ToInt64(values.Span[index], CultureInfo.InvariantCulture);
            }

            count += batch.RowCount;
        }

        return (count, sum);
    }
}
