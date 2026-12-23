// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks cancellation and caller-owned streams for typed Excel reads.</summary>
public sealed class ExcelTemporalLifetimeTests
{
    /// <summary>Number of rows in the fixture.</summary>
    private const int RowCount = 2;

    /// <summary>Year of the fixture dates.</summary>
    private const int Year = 2024;

    /// <summary>First typed date.</summary>
    private static readonly DateOnly First = new(Year, 1, 1);

    /// <summary>Second typed date.</summary>
    private static readonly DateOnly Second = new(Year, 1, RowCount);

    /// <summary>Cancellation before or between rows releases the caller stream for reuse.</summary>
    /// <param name="range">Whether to use the typed range reader.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task CancellationLeavesStreamOpen(bool range)
    {
        await using var stream = await CreateAsync();
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();
        await Assert.That(async () => await Select(stream, range, canceled.Token).ToArrayAsync()).Throws<OperationCanceledException>();
        await Assert.That(stream.CanRead).IsTrue();

        stream.Position = 0;
        using var cancellation = new CancellationTokenSource();
        await using (var cursor = Select(stream, range, cancellation.Token).GetAsyncEnumerator())
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            await Assert.That(cursor.Current[0]).IsEqualTo(First);
            await cancellation.CancelAsync();
            await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
        }

        await Assert.That(stream.CanRead).IsTrue();
        stream.Position = 0;
        var rows = await Select(stream, range, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await Assert.That(rows[1][0]).IsEqualTo(Second);
    }

    /// <summary>Stopping the all-sheet reader early leaves the workbook stream reusable.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EarlyDisposalLeavesStreamOpen()
    {
        await using var stream = await CreateAsync();
        await using (var cursor = ExcelWorkbook.ReadAllTypedAsync(stream, CancellationToken.None).GetAsyncEnumerator())
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            await Assert.That(cursor.Current.SheetName).IsEqualTo("Sheet1");
            await Assert.That(cursor.Current.Values[0]).IsEqualTo(First);
        }

        await Assert.That(stream.CanRead).IsTrue();
        stream.Position = 0;
        var rows = await ExcelWorkbook.ReadTypedAsync(stream, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await Assert.That(rows[0][0]).IsEqualTo(First);
        await Assert.That(rows[1][0]).IsEqualTo(Second);
    }

    /// <summary>Selects a typed sheet or typed range reader.</summary>
    /// <param name="stream">Input workbook.</param>
    /// <param name="range">Whether to read the range.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Typed rows.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static IAsyncEnumerable<object?[]> Select(Stream stream, bool range, CancellationToken token) => range
        ? ExcelWorkbook.ReadRangeTypedAsync(stream, "A1:A2", token)
        : ExcelWorkbook.ReadTypedAsync(stream, token);

    /// <summary>Writes two styled date rows to a caller-owned stream.</summary>
    /// <returns>Workbook stream positioned at its beginning.</returns>
    private static async Task<MemoryStream> CreateAsync()
    {
        object?[][] rows = [[First], [Second]];
        var stream = new MemoryStream();
        await ExcelWorkbook.WriteTypedAsync(stream, rows.ToAsyncEnumerable(), CancellationToken.None);
        stream.Position = 0;
        return stream;
    }
}
