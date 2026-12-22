// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies worksheet row shapes survive an XLSX export and import.</summary>
public sealed class ExcelExportRowTests
{
    /// <summary>First cell value used in row fixtures.</summary>
    private const string FirstValue = "first";

    /// <summary>Last cell value used in row fixtures.</summary>
    private const string LastValue = "last";

    /// <summary>An empty source produces a readable workbook without rows.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task WriteAsync_EmptySource_ReadsNoRows()
    {
        await using var stream = new MemoryStream();
        object?[][] source = [];
        await ExcelWorkbook.WriteAsync(stream, source.ToAsyncEnumerable());

        stream.Position = 0;
        var actual = await ExcelWorkbook.ReadAsync(stream).ToArrayAsync();
        await Assert.That(actual.Length).IsEqualTo(0);
    }

    /// <summary>An empty physical row remains distinct from an absent row.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task WriteAsync_EmptyRow_PreservesRow()
    {
        await using var stream = new MemoryStream();
        object?[][] source = [[]];
        await ExcelWorkbook.WriteAsync(stream, source.ToAsyncEnumerable());

        stream.Position = 0;
        var actual = await ExcelWorkbook.ReadAsync(stream).ToArrayAsync();
        await Assert.That(actual.Length).IsEqualTo(1);
        await Assert.That(actual[0].Length).IsEqualTo(0);
    }

    /// <summary>Rows of different lengths retain their values and null slots.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task WriteAsync_RaggedRows_PreservesEachShape()
    {
        const int rowCount = 4;
        const int wideLength = 3;
        const int lastLength = 2;
        await using var stream = new MemoryStream();
        object?[][] source = [[FirstValue], ["left", null, "right"], [], [LastValue, null]];
        await ExcelWorkbook.WriteAsync(stream, source.ToAsyncEnumerable());

        stream.Position = 0;
        var actual = await ExcelWorkbook.ReadAsync(stream).ToArrayAsync();
        await Assert.That(actual.Length).IsEqualTo(rowCount);
        await Assert.That(actual[0].Length).IsEqualTo(1);
        await Assert.That(actual[0][0]).IsEqualTo(FirstValue);
        await Assert.That(actual[1].Length).IsEqualTo(wideLength);
        await Assert.That(actual[1][0]).IsEqualTo("left");
        await Assert.That(actual[1][1]).IsNull();
        await Assert.That(actual[1][2]).IsEqualTo("right");
        await Assert.That(actual[2].Length).IsEqualTo(0);
        await Assert.That(actual[3].Length).IsEqualTo(lastLength);
        await Assert.That(actual[3][0]).IsEqualTo(LastValue);
        await Assert.That(actual[3][1]).IsNull();
    }

    /// <summary>The last legal Excel column retains its position and value.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task WriteAsync_MaximumColumns_ReadsLastColumn()
    {
        const int maximumColumns = 16_384;
        await using var stream = new MemoryStream();
        var row = new object?[maximumColumns];
        row[0] = FirstValue;
        row[^1] = LastValue;
        await ExcelWorkbook.WriteAsync(stream, new[] { row }.ToAsyncEnumerable());

        stream.Position = 0;
        var actual = await ExcelWorkbook.ReadAsync(stream).ToArrayAsync();
        await Assert.That(actual.Length).IsEqualTo(1);
        await Assert.That(actual[0].Length).IsEqualTo(maximumColumns);
        await Assert.That(actual[0][0]).IsEqualTo(FirstValue);
        await Assert.That(actual[0][1]).IsNull();
        await Assert.That(actual[0][^1]).IsEqualTo(LastValue);
    }
}
