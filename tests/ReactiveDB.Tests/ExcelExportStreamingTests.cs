// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks incremental workbook export and worksheet flush boundaries.</summary>
public sealed class ExcelExportStreamingTests
{
    /// <summary>Number of telemetry columns.</summary>
    private const int Width = 2;

    /// <summary>Payload size for boundary checks.</summary>
    private const int Payload = 128;

    /// <summary>Preserves every value when a producer reuses its row buffer across worksheet flushes.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ReusedRowBufferPreservesEveryExportedRow()
    {
        const int rowCount = 5000;
        await using var stream = new MemoryStream();
        await ExcelWorkbook.WriteAsync(stream, ReusedRowsAsync(rowCount));
        stream.Position = 0;
        var index = 0;
        await foreach (var row in ExcelWorkbook.ReadAsync(stream))
        {
            await Assert.That(row.Length).IsEqualTo(Width);
            await Assert.That(row[0]).IsEqualTo((decimal)index);
            await Assert.That(row[1]).IsEqualTo($"row-{index}: <value> & \"text\" {new string('x', Payload)}");
            index++;
        }

        await Assert.That(index).IsEqualTo(rowCount);
    }

    /// <summary>Produces changing values in one shared array with asynchronous enumeration boundaries.</summary>
    /// <param name="count">The number of rows to produce.</param>
    /// <returns>The reused row buffer for each record.</returns>
    private static async IAsyncEnumerable<object?[]> ReusedRowsAsync(int count)
    {
        var row = new object?[Width];
        for (var index = 0; index < count; index++)
        {
            row[0] = index;
            row[1] = $"row-{index}: <value> & \"text\" {new string('x', Payload)}";
            yield return row;
            await Task.Yield();
        }
    }
}
