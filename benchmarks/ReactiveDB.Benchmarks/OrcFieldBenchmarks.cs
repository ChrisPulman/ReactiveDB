// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;
using ReactiveDB.Tests;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares full nested ORC decoding with physical projection of one struct child.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("ORC nested field projection")]
public class OrcFieldBenchmarks
{
    /// <summary>Struct column name.</summary>
    private const string Device = "device";

    /// <summary>Number of telemetry records.</summary>
    private const int RowCount = 4096;

    /// <summary>ORC structure kind.</summary>
    private const int StructKind = 12;

    /// <summary>ORC long kind.</summary>
    private const int LongKind = 4;

    /// <summary>Physical sibling column identifier.</summary>
    private const int SiblingColumn = 3;

    /// <summary>Maximum literal run size.</summary>
    private const int RunLength = 128;

    /// <summary>Nested path options reused by every projected scan.</summary>
    private static readonly OrcReadOptions Projection = new() { FieldPaths = [[Device, "x"]] };

    /// <summary>Independently encoded ORC fixture.</summary>
    private byte[] _file = [];

    /// <summary>Encodes a signed RLEv1 integer series without using the production writer.</summary>
    /// <param name="increment">Added value distinguishing sibling streams.</param>
    /// <returns>Encoded integer data stream.</returns>
    public static byte[] Integers(int increment)
    {
        using var stream = new MemoryStream();
        for (var first = 0; first < RowCount; first += RunLength)
        {
            stream.WriteByte(unchecked((byte)-RunLength));
            for (var offset = 0; offset < RunLength; offset++)
            {
                var value = (ulong)(first + offset + increment) << 1;
                const int shift = 7;
                while (value >= RunLength)
                {
                    stream.WriteByte((byte)((value & (RunLength - 1)) | RunLength));
                    value >>= shift;
                }

                stream.WriteByte((byte)value);
            }
        }

        return stream.ToArray();
    }

    /// <summary>Builds a nested telemetry fixture and checks selected values and physical result shape.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">Nested projection changes values or fields.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        const int selectedColumn = 2;
        await using var fixture = OrcFixture.Create(
            RowCount,
            [(StructKind, [1], [Device]), (StructKind, [selectedColumn, SiblingColumn], ["x", "y"]), (LongKind, [], []), (LongKind, [], [])],
            [(selectedColumn, 1, Integers(0)), (SiblingColumn, 1, Integers(1))],
            [(0, 0), (0, 0), (0, 0), (0, 0)]);
        _file = fixture.ToArray();
        const int divisor = 2;
        const long expected = (long)RowCount * (RowCount - 1) / divisor;
        if (await Full() != expected || await Nested() != expected)
        {
            throw new InvalidOperationException("Unexpected ORC nested field checksum.");
        }

        await using var stream = new MemoryStream(_file, writable: false);
        var first = await OrcFile.ReadAsync(stream, Projection, CancellationToken.None).FirstAsync();
        var device = (IReadOnlyDictionary<string, object?>)first[Device]!;
        if (device.Count != 1 || !device.ContainsKey("x"))
        {
            throw new InvalidOperationException("Unexpected ORC nested field shape.");
        }
    }

    /// <summary>Decodes all nested struct children and consumes the selected child's checksum.</summary>
    /// <returns>Selected child checksum.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<long> Full() => ScanAsync(false);

    /// <summary>Decodes only the requested nested struct child and consumes the identical checksum.</summary>
    /// <returns>Selected child checksum.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<long> Nested() => ScanAsync(true);

    /// <summary>Consumes a complete scan using the selected physical projection.</summary>
    /// <param name="projected">Whether to request only device.x.</param>
    /// <returns>Selected child checksum.</returns>
    private async Task<long> ScanAsync(bool projected)
    {
        await using var stream = new MemoryStream(_file, writable: false);
        var rows = projected ? OrcFile.ReadAsync(stream, Projection, CancellationToken.None) : OrcFile.ReadAsync(stream, CancellationToken.None);
        long sum = 0;
        await foreach (var row in rows)
        {
            var device = (IReadOnlyDictionary<string, object?>)row[Device]!;
            sum += Convert.ToInt64(device["x"], CultureInfo.InvariantCulture);
        }

        return sum;
    }
}
