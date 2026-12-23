// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.Tests;

/// <summary>Checks cancellation and row-source disposal during multi-sheet writes.</summary>
public sealed class ExcelSheetWriteCancellationTests
{
    /// <summary>First worksheet name.</summary>
    private const string FirstSheet = "first";

    /// <summary>Second row value.</summary>
    private const int SecondValue = 2;

    /// <summary>Rejects pre-start cancellation before opening any row source.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task PreCanceledWriteDoesNotEnumerateRows()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        var started = false;
        await using var stream = new MemoryStream();
        ExcelWorksheet[] sheets = [new(FirstSheet, Rows())];
        await Assert.That(async () => await ExcelWorkbook.WriteSheetsAsync(stream, sheets, cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(started).IsFalse();
        await Assert.That(stream.CanWrite).IsTrue();

        async IAsyncEnumerable<object?[]> Rows()
        {
            await Task.CompletedTask;
            started = true;
            yield return [1];
        }
    }

    /// <summary>Propagates cancellation into an active source and disposes it.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ActiveSourceReceivesTokenAndIsDisposed()
    {
        using var cancellation = new CancellationTokenSource();
        var received = CancellationToken.None;
        var disposed = false;
        await using var stream = new MemoryStream();
        ExcelWorksheet[] sheets = [new(FirstSheet, Rows())];
        await Assert.That(async () => await ExcelWorkbook.WriteSheetsAsync(stream, sheets, cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(received.CanBeCanceled).IsTrue();
        await Assert.That(received.IsCancellationRequested).IsTrue();
        await Assert.That(disposed).IsTrue();
        await Assert.That(stream.CanWrite).IsTrue();

        async IAsyncEnumerable<object?[]> Rows([EnumeratorCancellation] CancellationToken token = default)
        {
            received = token;
            try
            {
                yield return [1];
                await cancellation.CancelAsync();
                token.ThrowIfCancellationRequested();
                yield return [SecondValue];
            }
            finally
            {
                disposed = true;
            }
        }
    }

    /// <summary>Does not start later worksheets after cancellation when the first source ends.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task BetweenSheetsCancellationSkipsLaterSource()
    {
        using var cancellation = new CancellationTokenSource();
        var firstDisposed = false;
        var secondStarted = false;
        await using var stream = new MemoryStream();
        ExcelWorksheet[] sheets = [new(FirstSheet, First()), new("second", Second())];
        await Assert.That(async () => await ExcelWorkbook.WriteSheetsAsync(stream, sheets, cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(firstDisposed).IsTrue();
        await Assert.That(secondStarted).IsFalse();

        async IAsyncEnumerable<object?[]> First()
        {
            try
            {
                yield return [1];
                await cancellation.CancelAsync();
            }
            finally
            {
                firstDisposed = true;
            }
        }

        async IAsyncEnumerable<object?[]> Second()
        {
            await Task.CompletedTask;
            secondStarted = true;
            yield return [SecondValue];
        }
    }
}
