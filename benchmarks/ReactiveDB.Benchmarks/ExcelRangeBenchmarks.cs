// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares complete worksheet scanning with direct decoding of a small rectangle.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Excel worksheet rectangle")]
public class ExcelRangeBenchmarks
{
    /// <summary>Number of physical worksheet rows.</summary>
    private const int RowCount = 4096;

    /// <summary>Number of physical worksheet columns.</summary>
    private const int ColumnCount = 16;

    /// <summary>First selected one-based row.</summary>
    private const int FirstRow = 17;

    /// <summary>Last selected one-based row.</summary>
    private const int LastRow = 32;

    /// <summary>First selected zero-based column.</summary>
    private const int FirstColumn = 2;

    /// <summary>Exclusive selected column boundary.</summary>
    private const int ColumnEnd = 5;

    /// <summary>Encoded single-sheet workbook shared by both scans.</summary>
    private byte[] _workbook = [];

    /// <summary>Produces deterministic numeric worksheet cells.</summary>
    /// <returns>Physical rows.</returns>
    public static async IAsyncEnumerable<object?[]> Records()
    {
        await Task.CompletedTask.ConfigureAwait(false);
        for (var row = 0; row < RowCount; row++)
        {
            var values = new object?[ColumnCount];
            for (var column = 0; column < values.Length; column++)
            {
                values[column] = (decimal)((row * ColumnCount) + column);
            }

            yield return values;
        }
    }

    /// <summary>Creates the workbook and checks both selected-rectangle checksums independently.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">Selected worksheet values differ.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        await using var stream = new MemoryStream();
        await ExcelWorkbook.WriteAsync(stream, Records(), CancellationToken.None);
        _workbook = stream.ToArray();
        long expected = 0;
        for (var row = FirstRow - 1; row < LastRow; row++)
        {
            for (var column = FirstColumn; column < ColumnEnd; column++)
            {
                expected += (row * ColumnCount) + column;
            }
        }

        if (await FullScan() != expected || await RangeScan() != expected)
        {
            throw new InvalidOperationException("Unexpected Excel rectangle checksum.");
        }
    }

    /// <summary>Decodes all physical rows and selects the rectangle while consuming the scan.</summary>
    /// <returns>Selected cell checksum.</returns>
    [Benchmark(Baseline = true)]
    public async Task<long> FullScan()
    {
        await using var stream = new MemoryStream(_workbook, writable: false);
        var rowIndex = 0;
        long sum = 0;
        await foreach (var row in ExcelWorkbook.ReadAsync(stream, CancellationToken.None))
        {
            rowIndex++;
            if (rowIndex is < FirstRow or > LastRow)
            {
                continue;
            }

            for (var column = FirstColumn; column < ColumnEnd; column++)
            {
                sum += Convert.ToInt64(row[column], CultureInfo.InvariantCulture);
            }
        }

        return sum;
    }

    /// <summary>Decodes only the equivalent C17:E32 rectangle.</summary>
    /// <returns>Selected cell checksum.</returns>
    [Benchmark]
    public async Task<long> RangeScan()
    {
        await using var stream = new MemoryStream(_workbook, writable: false);
        long sum = 0;
        await foreach (var row in ExcelWorkbook.ReadRangeAsync(stream, "C17:E32", CancellationToken.None))
        {
            foreach (var value in row)
            {
                sum += Convert.ToInt64(value, CultureInfo.InvariantCulture);
            }
        }

        return sum;
    }
}
