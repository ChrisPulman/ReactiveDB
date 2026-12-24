// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks table export schema snapshots and cancellation preserve producer ownership.</summary>
public sealed class ExcelTableExportSnapshotTests
{
    /// <summary>Value header name.</summary>
    private const string ValueHeader = "Value";

    /// <summary>Exported table name.</summary>
    private const string TableName = "Sensors";

    /// <summary>Schema mutation after source enumeration begins cannot alter emitted table metadata or headers.</summary>
    /// <param name="typed">Whether to use typed sheet export.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ColumnDeclarationsAreSnapshottedBeforeEnumerationAsync(bool typed)
    {
        var columns = new List<string> { "Id", ValueHeader };
        var disposed = false;
        var rows = Rows(
            () =>
            {
                columns[0] = "Changed";
                columns.Clear();
            },
            () => disposed = true);
        ExcelWorksheet[] sheets = [new("Data", rows) { Table = new(TableName, columns) }];
        await using var stream = new MemoryStream();
        await WriteAsync(stream, sheets, typed, CancellationToken.None);
        await Assert.That(disposed).IsTrue();
        stream.Position = 0;
        var tables = await ExcelWorkbook.ReadTablesAsync(stream, CancellationToken.None);
        await Assert.That(tables.Count).IsEqualTo(1);
        await Assert.That(tables[0].Name).IsEqualTo(TableName);
        const int count = 2;
        await Assert.That(tables[0].Columns.Count).IsEqualTo(count);
        await Assert.That(tables[0].Columns[0]).IsEqualTo("Id");
        await Assert.That(tables[0].Columns[1]).IsEqualTo(ValueHeader);
        stream.Position = 0;
        var physical = await ExcelWorkbook.ReadAsync(stream).ToArrayAsync();
        await Assert.That(physical[0][0]).IsEqualTo("Id");
        await Assert.That(physical[0][1]).IsEqualTo(ValueHeader);
    }

    /// <summary>Cancellation while a table producer advances disposes it and leaves the output open.</summary>
    /// <param name="typed">Whether to use typed sheet export.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task SourceCancellationDisposesProducerAsync(bool typed)
    {
        using var cancellation = new CancellationTokenSource();
        var disposed = false;
        var rows = Rows(() => cancellation.Cancel(), () => disposed = true);
        ExcelWorksheet[] sheets = [new("Data", rows) { Table = new(TableName, ["Id", ValueHeader]) }];
        await using var stream = new MemoryStream();
        await Assert.That(async () => await WriteAsync(stream, sheets, typed, cancellation.Token))
            .Throws<OperationCanceledException>();
        await Assert.That(disposed).IsTrue();
        await Assert.That(stream.CanWrite).IsTrue();
    }

    /// <summary>Dispatches to both public table-capable sheet writers.</summary>
    /// <param name="stream">Output stream.</param>
    /// <param name="sheets">Worksheet declarations.</param>
    /// <param name="typed">Typed writer selector.</param>
    /// <param name="token">Cancellation.</param>
    /// <returns>Export completion.</returns>
    private static Task WriteAsync(Stream stream, ExcelWorksheet[] sheets, bool typed, CancellationToken token) => typed
        ? ExcelWorkbook.WriteSheetsTypedAsync(stream, sheets, token)
        : ExcelWorkbook.WriteSheetsAsync(stream, sheets, token);

    /// <summary>Mutates external declarations when enumerated and records cleanup.</summary>
    /// <param name="start">Action before the first row is delivered.</param>
    /// <param name="dispose">Producer cleanup action.</param>
    /// <returns>One data row.</returns>
    private static async IAsyncEnumerable<object?[]> Rows(Action start, Action dispose)
    {
        try
        {
            await Task.Yield();
            start();
            yield return [1, "value"];
        }
        finally
        {
            dispose();
        }
    }
}
