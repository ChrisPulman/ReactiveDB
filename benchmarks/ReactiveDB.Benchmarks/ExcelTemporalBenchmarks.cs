// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares raw numeric and typed temporal decoding of the same styled workbook.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Excel styled temporal decoding")]
public class ExcelTemporalBenchmarks
{
    /// <summary>Number of temporal telemetry rows.</summary>
    private const int RowCount = 4096;

    /// <summary>Reusable original CLR values for typed read validation.</summary>
    private object?[][] _rows = [];

    /// <summary>Styled workbook encoded once outside measurement.</summary>
    private byte[] _workbook = [];

    /// <summary>Prepares typed date, clock, timestamp and elapsed-duration telemetry.</summary>
    /// <returns>Fixture preparation completion.</returns>
    /// <exception cref="InvalidOperationException">The workbook changes temporal values or raw storage shape.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        const int year = 2025;
        const int hour = 12;
        const int minute = 30;
        var date = new DateOnly(year, 1, 1);
        var time = new TimeOnly(hour, minute);
        var timestamp = date.ToDateTime(time);
        _rows = new object?[RowCount][];
        for (var index = 0; index < RowCount; index++)
        {
            _rows[index] = [date.AddDays(index), time, timestamp.AddSeconds(index), TimeSpan.FromSeconds(index)];
        }

        await using var stream = new MemoryStream();
        await ExcelWorkbook.WriteTypedAsync(stream, Records(), CancellationToken.None);
        _workbook = stream.ToArray();
        var raw = await Raw();
        var typed = await Typed();
        if (raw.Length != RowCount || typed.Length != RowCount)
        {
            throw new InvalidOperationException("Unexpected temporal workbook row count.");
        }

        for (var index = 0; index < RowCount; index++)
        {
            if (raw[index].Length != _rows[index].Length || typed[index].Length != _rows[index].Length)
            {
                throw new InvalidOperationException("Unexpected temporal workbook row width.");
            }

            for (var column = 0; column < _rows[index].Length; column++)
            {
                if (raw[index][column] is not decimal || !Equals(typed[index][column], _rows[index][column]))
                {
                    throw new InvalidOperationException("Unexpected styled temporal workbook value.");
                }
            }
        }
    }

    /// <summary>Materializes numeric serial values through the unchanged raw reader.</summary>
    /// <returns>Raw worksheet rows.</returns>
    [Benchmark(Baseline = true)]
    public async Task<object?[][]> Raw()
    {
        await using var stream = new MemoryStream(_workbook, writable: false);
        return await ExcelWorkbook.ReadAsync(stream, CancellationToken.None).ToArrayAsync();
    }

    /// <summary>Materializes CLR temporal values through style-aware decoding.</summary>
    /// <returns>Typed worksheet rows.</returns>
    [Benchmark]
    public async Task<object?[][]> Typed()
    {
        await using var stream = new MemoryStream(_workbook, writable: false);
        return await ExcelWorkbook.ReadTypedAsync(stream, CancellationToken.None).ToArrayAsync();
    }

    /// <summary>Enumerates prebuilt temporal rows for setup encoding.</summary>
    /// <returns>Telemetry rows.</returns>
    private async IAsyncEnumerable<object?[]> Records()
    {
        await Task.CompletedTask.ConfigureAwait(false);
        foreach (var row in _rows)
        {
            yield return row;
        }
    }
}
