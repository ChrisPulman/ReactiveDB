// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks cancellation while range reads lazily synthesize absent worksheet rows.</summary>
public sealed class ExcelRangeCancellationTests
{
    /// <summary>Large lazy selection used without collecting its rows.</summary>
    private const string Range = "A1:A1048576";

    /// <summary>Pre-canceled range reads leave the caller-owned stream readable.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PreCanceledRangeDoesNotProduceRows()
    {
        await using var stream = ExcelRangeFixture.Create(string.Empty);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await using (var iterator = ExcelWorkbook.ReadRangeAsync(stream, Range, cancellation.Token).GetAsyncEnumerator())
        {
            await Assert.That(async () => await iterator.MoveNextAsync()).Throws<OperationCanceledException>();
        }

        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Linked consumer tokens support both early disposal and successful completion.</summary>
    /// <param name="stopEarly">Whether to close the cursor inside a gap.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task LinkedTokensReleaseAfterScan(bool stopEarly)
    {
        await using var stream = ExcelRangeFixture.Create("<row r='2'/>");
        using var statement = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        var query = ExcelWorkbook.ReadRangeAsync(stream, "A1:A2", statement.Token);
        await using (var cursor = query.GetAsyncEnumerator(consumer.Token))
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            if (!stopEarly)
            {
                await Assert.That(await cursor.MoveNextAsync()).IsTrue();
                await Assert.That(await cursor.MoveNextAsync()).IsFalse();
            }
        }

        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Both statement and consumer cancellation interrupt gap and trailing padding without further I/O.</summary>
    /// <param name="trailing">Whether absent rows follow a physical row or precede one.</param>
    /// <param name="cancelConsumer">Whether to cancel the distinct enumeration token.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task CancellationInterruptsSyntheticRows(bool trailing, bool cancelConsumer)
    {
        var data = trailing
            ? "<row r='1'><c r='A1'><v>1</v></c></row>"
            : "<row r='1048576'><c r='A1048576'><v>1</v></c></row>";
        await using var stream = ExcelRangeFixture.Create(data);
        using var statement = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        var query = ExcelWorkbook.ReadRangeAsync(stream, Range, null, statement.Token);
        await using (var iterator = query.WithCancellation(consumer.Token).GetAsyncEnumerator())
        {
            await Assert.That(await iterator.MoveNextAsync()).IsTrue();
            await Assert.That(iterator.Current.Length).IsEqualTo(1);
            await Assert.That(await iterator.MoveNextAsync()).IsTrue();
            await Assert.That(iterator.Current[0]).IsNull();
            await (cancelConsumer ? consumer : statement).CancelAsync();
            await Assert.That(async () => await iterator.MoveNextAsync()).Throws<OperationCanceledException>();
        }

        await Assert.That(stream.CanRead).IsTrue();
    }
}
