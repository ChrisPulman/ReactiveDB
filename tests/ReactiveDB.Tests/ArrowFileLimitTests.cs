// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks inclusive Arrow file budgets through the batch and row readers.</summary>
public sealed class ArrowFileLimitTests
{
    /// <summary>Rows in the file's only record batch.</summary>
    private const int Rows = 2;

    /// <summary>Cells in the two-column batch, including its null.</summary>
    private const int Cells = Rows * 2;

    /// <summary>Nullable reading field.</summary>
    private const string Reading = "reading";

    /// <summary>Allows the entire file at all three limits and resets counters for each enumeration.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task AcceptsExactLimits()
    {
        await using var file = new MemoryStream();
        _ = await ArrowIpc.WriteFileAsync(CreateBatch(), file, CancellationToken.None);
        var limits = new ArrowReadLimits(file.Length, Rows, Cells);
        var batches = ArrowIpc.ReadFileBatchesAsync(file, limits, CancellationToken.None);
        var batch = await batches.SingleAsync();
        await Assert.That(batch.Length).IsEqualTo(Rows);
        await Assert.That(batch.GetValue(1, 1)).IsNull();
        await Assert.That((await batches.SingleAsync()).Length).IsEqualTo(Rows);

        var rows = await ArrowIpc.ReadFileAsync(file, limits, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Rows);
        await Assert.That(rows[0][Reading]).IsEqualTo(1);
        await Assert.That(rows[1][Reading]).IsNull();
        await Assert.That(file.CanRead).IsTrue();
    }

    /// <summary>Rejects the first record batch before exposing any value when one budget is one unit short.</summary>
    /// <param name="bytes">Bytes withheld from the file budget.</param>
    /// <param name="rows">Rows withheld from the row budget.</param>
    /// <param name="cells">Cells withheld from the cell budget.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(1, 0, 0)]
    [Arguments(0, 1, 0)]
    [Arguments(0, 0, 1)]
    public async Task RejectsShortBudget(int bytes, int rows, int cells)
    {
        await using var file = new MemoryStream();
        _ = await ArrowIpc.WriteFileAsync(CreateBatch(), file, CancellationToken.None);
        var limits = new ArrowReadLimits(file.Length - bytes, Rows - rows, Cells - cells);
        await using var batches = ArrowIpc.ReadFileBatchesAsync(file, limits, CancellationToken.None).GetAsyncEnumerator();
        await Assert.That(async () => await batches.MoveNextAsync()).Throws<InvalidDataException>();
        await using var records = ArrowIpc.ReadFileAsync(file, limits, CancellationToken.None).GetAsyncEnumerator();
        await Assert.That(async () => await records.MoveNextAsync()).Throws<InvalidDataException>();
        await Assert.That(file.CanRead).IsTrue();
    }

    /// <summary>Constructs two integer columns with a trailing null reading.</summary>
    /// <returns>The source batch for the IPC file writer.</returns>
    private static ArrowManagedBatch CreateBatch() => new(
        [new("id", false, sizeof(int), true, false), new(Reading, true, sizeof(int), true, false)],
        [[0, 1], [1, null]],
        0,
        Rows);
}
