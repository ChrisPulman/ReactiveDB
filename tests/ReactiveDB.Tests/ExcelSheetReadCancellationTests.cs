// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks sheet discovery and all-sheet reader cancellation and stream ownership.</summary>
public sealed class ExcelSheetReadCancellationTests
{
    /// <summary>Workbook worksheet count.</summary>
    private const int SheetCount = 2;

    /// <summary>First worksheet name.</summary>
    private const string First = "First";

    /// <summary>Second worksheet name.</summary>
    private const string Second = "Second";

    /// <summary>Discovery and row enumeration reject null streams.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullStreamsAreRejected()
    {
        await Assert.That(static async () => await ExcelWorkbook.ReadSheetNamesAsync(null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(static async () => await ExcelWorkbook.ReadAllAsync(null!, CancellationToken.None).ToArrayAsync()).Throws<ArgumentNullException>();
    }

    /// <summary>Pre-cancellation stops discovery and row reads while leaving the workbook stream open.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PreCancellationLeavesWorkbookOpen()
    {
        await using var stream = await WorkbookAsync();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(async () => await ExcelWorkbook.ReadSheetNamesAsync(stream, cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(stream.CanRead).IsTrue();
        stream.Position = 0;
        await Assert.That(async () => await ExcelWorkbook.ReadAllAsync(stream, cancellation.Token).ToArrayAsync()).Throws<OperationCanceledException>();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Cancellation between physical rows or immediately before the next sheet interrupts enumeration.</summary>
    /// <param name="rowsBeforeCancellation">Rows consumed before cancellation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(2)]
    public async Task CancellationBetweenRowsAndSheets(int rowsBeforeCancellation)
    {
        await using var stream = await WorkbookAsync();
        using var cancellation = new CancellationTokenSource();
        await using var cursor = ExcelWorkbook.ReadAllAsync(stream, cancellation.Token).GetAsyncEnumerator();
        for (var index = 0; index < rowsBeforeCancellation; index++)
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            await Assert.That(cursor.Current.SheetName).IsEqualTo(First);
        }

        await cancellation.CancelAsync();
        await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Early disposal releases reader resources without taking ownership of the source.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PartialEnumerationDisposalLeavesSourceReusable()
    {
        await using var stream = await WorkbookAsync();
        using var execution = new CancellationTokenSource();
        using var enumeration = new CancellationTokenSource();
        await using (var cursor = ExcelWorkbook.ReadAllAsync(stream, execution.Token).GetAsyncEnumerator(enumeration.Token))
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            await Assert.That(cursor.Current.SheetName).IsEqualTo(First);
        }

        await Assert.That(stream.CanRead).IsTrue();
        stream.Position = 0;
        var names = await ExcelWorkbook.ReadSheetNamesAsync(stream, CancellationToken.None);
        await Assert.That(names.Count).IsEqualTo(SheetCount);
        await Assert.That(names[0]).IsEqualTo(First);
        await Assert.That(names[1]).IsEqualTo(Second);
    }

    /// <summary>Builds two worksheets so cancellation can occur at a sheet boundary.</summary>
    /// <returns>Workbook positioned at its beginning.</returns>
    private static async Task<MemoryStream> WorkbookAsync()
    {
        var stream = new MemoryStream();
        object?[][] first = [["header"], ["value"]];
        object?[][] second = [["other"]];
        ExcelWorksheet[] sheets = [new(First, first.ToAsyncEnumerable()), new(Second, second.ToAsyncEnumerable())];
        await ExcelWorkbook.WriteSheetsAsync(stream, sheets, CancellationToken.None);
        stream.Position = 0;
        return stream;
    }
}
