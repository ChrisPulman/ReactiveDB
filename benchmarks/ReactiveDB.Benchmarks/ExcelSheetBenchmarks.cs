// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares repeated named-sheet reads with a single workbook-wide scan.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Eight-sheet workbook scan")]
public class ExcelSheetBenchmarks
{
    /// <summary>Number of known sheets in the workbook.</summary>
    private const int SheetCount = 8;

    /// <summary>Number of records in each sheet.</summary>
    private const int RowsPerSheet = 128;

    /// <summary>Workbook encoded outside measurement.</summary>
    private byte[] _workbook = [];

    /// <summary>Known sheet names in workbook order.</summary>
    private string[] _names = [];

    /// <summary>Enumerates numeric values and a repeated string shared across sheets.</summary>
    /// <param name="sheet">Zero-based sheet index.</param>
    /// <returns>Physical worksheet rows.</returns>
    public static async IAsyncEnumerable<object?[]> Rows(int sheet)
    {
        await Task.CompletedTask.ConfigureAwait(false);
        for (var row = 0; row < RowsPerSheet; row++)
        {
            yield return [(decimal)((sheet * RowsPerSheet) + row), "telemetry"];
        }
    }

    /// <summary>Builds eight worksheets and checks counts and checksums on both read paths.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">A read path changes workbook rows.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        var sheets = new ExcelWorksheet[SheetCount];
        _names = new string[SheetCount];
        for (var sheet = 0; sheet < SheetCount; sheet++)
        {
            _names[sheet] = $"sensor-{sheet}";
            sheets[sheet] = new(_names[sheet], Rows(sheet));
        }

        await using var stream = new MemoryStream();
        await ExcelWorkbook.WriteSheetsAsync(stream, sheets, CancellationToken.None);
        _workbook = stream.ToArray();
        var totalRows = SheetCount * RowsPerSheet;
        const int divisor = 2;
        var expected = (long)totalRows * (totalRows - 1) / divisor;
        var repeated = await RepeatedSheets();
        var all = await AllSheets();
        if (repeated.Count != totalRows || all.Count != totalRows || repeated.Sum != expected || all.Sum != expected)
        {
            throw new InvalidOperationException("Unexpected Excel worksheet scan count or checksum.");
        }
    }

    /// <summary>Reopens the workbook for each known sheet and consumes its physical rows.</summary>
    /// <returns>Record count and numeric checksum.</returns>
    [Benchmark(Baseline = true)]
    public async Task<(int Count, long Sum)> RepeatedSheets()
    {
        var count = 0;
        long sum = 0;
        foreach (var name in _names)
        {
            await using var stream = new MemoryStream(_workbook, writable: false);
            await foreach (var row in ExcelWorkbook.ReadAsync(stream, name, CancellationToken.None))
            {
                count++;
                sum += Convert.ToInt64(row[0], CultureInfo.InvariantCulture);
            }
        }

        return (count, sum);
    }

    /// <summary>Consumes every worksheet through one workbook-wide reader.</summary>
    /// <returns>Record count and numeric checksum.</returns>
    [Benchmark]
    public async Task<(int Count, long Sum)> AllSheets()
    {
        var count = 0;
        long sum = 0;
        await using var stream = new MemoryStream(_workbook, writable: false);
        await foreach (var row in ExcelWorkbook.ReadAllAsync(stream, CancellationToken.None))
        {
            count++;
            sum += Convert.ToInt64(row.Values[0], CultureInfo.InvariantCulture);
        }

        return (count, sum);
    }
}
