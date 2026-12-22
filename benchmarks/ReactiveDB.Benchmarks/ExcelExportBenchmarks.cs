// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures XLSX export throughput and allocation for mixed telemetry rows.</summary>
[System.Diagnostics.DebuggerDisplay("Excel telemetry export")]
[MemoryDiagnoser]
public class ExcelExportBenchmarks
{
    /// <summary>Number of telemetry records exported per operation.</summary>
    private const int RowCount = 4096;

    /// <summary>Prepared telemetry rows shared across measurements.</summary>
    private object?[][] _rows = [];

    /// <summary>Prepares deterministic telemetry and verifies the export round trip.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">The exported telemetry failed to round trip.</exception>
    [GlobalSetup]
    public async Task Setup()
    {
        const int sensors = 32;
        const decimal scale = 4M;
        const int period = 2;
        const int missing = 5;
        _rows = new object?[RowCount][];
        for (var index = 0; index < _rows.Length; index++)
        {
            _rows[index] = [(decimal)index, $"sensor-{index % sensors}", index / scale, index % period == 0, index % missing == 0 ? null : "nominal"];
        }

        await using var stream = new MemoryStream();
        await ExcelWorkbook.WriteAsync(stream, _rows.ToAsyncEnumerable());
        stream.Position = 0;
        var count = 0;
        await foreach (var row in ExcelWorkbook.ReadAsync(stream))
        {
            if (count >= _rows.Length || !row.SequenceEqual(_rows[count]))
            {
                throw new InvalidOperationException("Excel export changed a telemetry row.");
            }

            count++;
        }

        if (count != RowCount)
        {
            throw new InvalidOperationException("Excel export changed the telemetry row count.");
        }
    }

    /// <summary>Exports mixed telemetry values to a caller-owned memory stream.</summary>
    /// <returns>The complete XLSX package size in bytes.</returns>
    [Benchmark]
    public async Task<long> Export()
    {
        await using var stream = new MemoryStream();
        await ExcelWorkbook.WriteAsync(stream, _rows.ToAsyncEnumerable());
        return stream.Length;
    }
}
