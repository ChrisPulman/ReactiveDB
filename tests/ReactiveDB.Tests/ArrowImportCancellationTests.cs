// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies atomic import when a projector cancels or fails during a record batch.</summary>
public sealed class ArrowImportCancellationTests
{
    /// <summary>Number of cells in the single-column fixture.</summary>
    private const int Rows = 2;

    /// <summary>Cancellation during projection stops work before a second callback or publication.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task CancelsFromFirstProjection()
    {
        using var cancellation = new CancellationTokenSource();
        await using var input = new MemoryStream();
        _ = await ArrowIpc.WriteStreamAsync(CreateBatch(), input, CancellationToken.None);
        input.Position = 0;
        var limits = new ArrowReadLimits(input.Length, Rows, Rows);
        var table = new Table<int, int>(static key => key);
        var calls = 0;
        await Assert.That(async () => await table.InsertArrowStreamAsync(
            input,
            limits,
            (_, index) =>
            {
                calls++;
                cancellation.Cancel();
                return index;
            },
            cancellation.Token)).Throws<OperationCanceledException>();

        await Assert.That(calls).IsEqualTo(1);
        await Assert.That(table.Version).IsEqualTo(0L);
        await Assert.That(table.Current.Rows.Count).IsEqualTo(0);
        await Assert.That(input.CanRead).IsTrue();
    }

    /// <summary>Failure on the second file row rolls back the earlier projection and leaves the source open.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsFailedSecondProjection()
    {
        await using var input = new MemoryStream();
        _ = await ArrowIpc.WriteFileAsync(CreateBatch(), input, CancellationToken.None);
        input.Position = 0;
        var limits = new ArrowReadLimits(input.Length, Rows, Rows);
        var table = new Table<int, int>(static key => key);
        var calls = 0;
        await Assert.That(async () => await table.InsertArrowFileAsync(
            input,
            limits,
            (_, index) =>
            {
                calls++;
                return index == 0 ? index : throw new InvalidOperationException("Projection failed.");
            },
            CancellationToken.None)).Throws<InvalidOperationException>();

        await Assert.That(calls).IsEqualTo(Rows);
        await Assert.That(table.Version).IsEqualTo(0L);
        await Assert.That(table.Current.Rows.Count).IsEqualTo(0);
        await Assert.That(input.CanRead).IsTrue();
    }

    /// <summary>Creates two distinct rows in one record batch.</summary>
    /// <returns>Input for both IPC encodings.</returns>
    private static ArrowManagedBatch CreateBatch() => new([new("id", false, sizeof(int), true, false)], [[0, 1]], 0, Rows);
}
