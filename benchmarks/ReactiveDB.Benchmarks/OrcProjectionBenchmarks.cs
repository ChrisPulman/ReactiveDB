// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;
using ReactiveDB.Tests;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares full telemetry materialization with an identifier-only projection.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("ORC telemetry projection")]
public class OrcProjectionBenchmarks
{
    /// <summary>Number of telemetry samples.</summary>
    private const int RowCount = 4096;

    /// <summary>Number of numeric fields including the sample identifier.</summary>
    private const int ColumnCount = 32;

    /// <summary>ORC long type identifier.</summary>
    private const int LongKind = 4;

    /// <summary>ORC structure type identifier.</summary>
    private const int StructKind = 12;

    /// <summary>Maximum literal run size for RLEv1.</summary>
    private const int LiteralRunLength = 128;

    /// <summary>Reusable telemetry container.</summary>
    private byte[] _file = [];

    /// <summary>Creates varying sensor streams and validates both scan shapes.</summary>
    /// <returns>The asynchronous setup operation.</returns>
    [GlobalSetup]
    public async Task Setup()
    {
        var children = new int[ColumnCount];
        var names = new string[ColumnCount];
        var types = new (int Kind, int[] Children, string[] Names)[ColumnCount + 1];
        var streams = new (int Column, int Kind, byte[] Bytes)[ColumnCount];
        var encodings = new (int Encoding, int DictionarySize)[ColumnCount + 1];
        for (var column = 0; column < ColumnCount; column++)
        {
            children[column] = column + 1;
            names[column] = column == 0 ? "id" : $"sensor_{column:D2}";
            types[column + 1] = (LongKind, [], []);
            await using var data = new MemoryStream();
            for (var start = 0; start < RowCount; start += LiteralRunLength)
            {
                var length = Math.Min(LiteralRunLength, RowCount - start);
                data.WriteByte(unchecked((byte)-length));
                for (var offset = 0; offset < length; offset++)
                {
                    var value = (ulong)Sample(start + offset, column) << 1;
                    const int continuation = 128;
                    const int shift = 7;
                    while (value >= continuation)
                    {
                        data.WriteByte((byte)((value & (continuation - 1)) | continuation));
                        value >>= shift;
                    }

                    data.WriteByte((byte)value);
                }
            }

            streams[column] = (column + 1, 1, data.ToArray());
        }

        types[0] = (StructKind, children, names);
        await using var fixture = OrcFixture.Create(RowCount, types, streams, encodings);
        _file = fixture.ToArray();
        await ValidateAsync(false);
        await ValidateAsync(true);
    }

    /// <summary>Materializes every telemetry field.</summary>
    /// <returns>The identifier checksum.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<long> Full() => ScanAsync(false);

    /// <summary>Materializes only the sample identifier.</summary>
    /// <returns>The identifier checksum.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<long> Narrow() => ScanAsync(true);

    /// <summary>Computes a deterministic telemetry sample.</summary>
    /// <param name="row">Sample index.</param>
    /// <param name="column">Sensor index.</param>
    /// <returns>The expected numeric value.</returns>
    private static long Sample(int row, int column) => column == 0 ? row : ((long)row * (column + 1)) + column;

    /// <summary>Consumes decoded identifiers to keep both scans observable.</summary>
    /// <param name="narrow">Whether to select only the identifier.</param>
    /// <returns>The identifier checksum.</returns>
    private async Task<long> ScanAsync(bool narrow)
    {
        await using var stream = new MemoryStream(_file, writable: false);
        var rows = narrow
            ? OrcFile.ReadAsync(stream, new OrcReadOptions { Columns = ["id"] }, CancellationToken.None)
            : OrcFile.ReadAsync(stream, CancellationToken.None);
        long checksum = 0;
        await foreach (var row in rows)
        {
            checksum += Convert.ToInt64(row["id"]);
        }

        return checksum;
    }

    /// <summary>Checks every selected value and the number of decoded samples.</summary>
    /// <param name="narrow">Whether to validate the identifier projection.</param>
    /// <returns>The validation operation.</returns>
    /// <exception cref="InvalidOperationException">The fixture decodes incorrectly.</exception>
    private async Task ValidateAsync(bool narrow)
    {
        await using var stream = new MemoryStream(_file, writable: false);
        var rows = narrow
            ? OrcFile.ReadAsync(stream, new OrcReadOptions { Columns = ["id"] }, CancellationToken.None)
            : OrcFile.ReadAsync(stream, CancellationToken.None);
        var count = 0;
        await foreach (var row in rows)
        {
            var expectedColumns = narrow ? 1 : ColumnCount;
            if (row.Count != expectedColumns)
            {
                throw new InvalidOperationException("Unexpected telemetry projection width.");
            }

            for (var column = 0; column < expectedColumns; column++)
            {
                var name = column == 0 ? "id" : $"sensor_{column:D2}";
                if (Convert.ToInt64(row[name]) != Sample(count, column))
                {
                    throw new InvalidOperationException("Unexpected telemetry sample value.");
                }
            }

            count++;
        }

        if (count != RowCount)
        {
            throw new InvalidOperationException("Unexpected telemetry sample count.");
        }
    }
}
