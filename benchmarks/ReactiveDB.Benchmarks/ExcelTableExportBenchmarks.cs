// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares plain and structured-table exports of the same worksheet rows.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Excel structured table export")]
public class ExcelTableExportBenchmarks
{
    /// <summary>Number of data rows in each export.</summary>
    private const int RowCount = 4096;

    /// <summary>Multiplier used for the second column.</summary>
    private const int ValueMultiplier = 2;

    /// <summary>Structured table name.</summary>
    private const string TableName = "Sensors";

    /// <summary>Worksheet name.</summary>
    private const string SheetName = "Data";

    /// <summary>Shared table and plain worksheet headers.</summary>
    private static readonly string[] Headers = ["Id", "Value"];

    /// <summary>Prepared data rows.</summary>
    private object?[][] _data = [];

    /// <summary>Identical data prefixed by the plain worksheet header.</summary>
    private object?[][] _plain = [];

    /// <summary>Prepares rows and checks both workbook variants before measurement.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">A workbook does not match the fixture.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _data = new object?[RowCount][];
        _plain = new object?[RowCount + 1][];
        _plain[0] = [Headers[0], Headers[1]];
        for (var index = 0; index < RowCount; index++)
        {
            _data[index] = [(decimal)index, (decimal)(index * ValueMultiplier)];
            _plain[index + 1] = _data[index];
        }

        await VerifyAsync(false);
        await VerifyAsync(true);
    }

    /// <summary>Writes a plain sheet including the same header and data as the table.</summary>
    /// <returns>The complete workbook size in bytes.</returns>
    [Benchmark(Baseline = true)]
    public async Task<long> PlainAsync()
    {
        await using var output = new MemoryStream();
        await WriteAsync(output, false);
        return output.Length;
    }

    /// <summary>Writes a structured table with a generated header and the same data.</summary>
    /// <returns>The complete workbook size in bytes.</returns>
    [Benchmark]
    public async Task<long> TableAsync()
    {
        await using var output = new MemoryStream();
        await WriteAsync(output, true);
        return output.Length;
    }

    /// <summary>Writes one worksheet with optional table metadata.</summary>
    /// <param name="output">Destination stream.</param>
    /// <param name="table">Whether the worksheet contains a structured table.</param>
    /// <returns>Write completion.</returns>
    private Task WriteAsync(Stream output, bool table)
    {
        var options = table ? new ExcelTableOptions(TableName, Headers) : null;
        var worksheet = new ExcelWorksheet(SheetName, (table ? _data : _plain).ToAsyncEnumerable()) { Table = options };
        return ExcelWorkbook.WriteSheetsAsync(output, [worksheet], CancellationToken.None);
    }

    /// <summary>Checks the workbook's physical rows and table discovery.</summary>
    /// <param name="table">Whether the workbook should contain a table.</param>
    /// <returns>Verification completion.</returns>
    /// <exception cref="InvalidOperationException">The output differs from the prepared input.</exception>
    private async Task VerifyAsync(bool table)
    {
        await using var output = new MemoryStream();
        await WriteAsync(output, table);
        output.Position = 0;
        var tables = await ExcelWorkbook.ReadTablesAsync(output, CancellationToken.None);
        if (tables.Count != (table ? 1 : 0) || (table && tables[0].Name != TableName))
        {
            throw new InvalidOperationException("Excel table discovery did not match the export.");
        }

        output.Position = 0;
        var index = 0;
        await foreach (var row in ExcelWorkbook.ReadAsync(output, SheetName, CancellationToken.None))
        {
            if (index >= _plain.Length || !row.SequenceEqual(_plain[index]))
            {
                throw new InvalidOperationException("Excel worksheet rows did not match the fixture.");
            }

            index++;
        }

        if (index != _plain.Length)
        {
            throw new InvalidOperationException("Excel worksheet row count did not match the fixture.");
        }
    }
}
