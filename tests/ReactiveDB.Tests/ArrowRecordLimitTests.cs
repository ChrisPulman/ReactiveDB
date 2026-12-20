// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises cumulative limits across three independent IPC batches, including an empty middle batch.</summary>
public sealed class ArrowRecordLimitTests
{
    /// <summary>Independent fixture with nulls in its ten logical columns.</summary>
    private const string Fixture = "primitives.arrows";

    /// <summary>Number of rows preceding the empty batch.</summary>
    private const int FirstRows = 3;

    /// <summary>Rows across all batches.</summary>
    private const int Rows = 14;

    /// <summary>All logical cells, including nulls.</summary>
    private const int Cells = Rows * 10;

    /// <summary>Reusing the enumerable after rewinding creates a fresh budget.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RewindsWithExactLimits()
    {
        await using var stream = new MemoryStream(await ArrowIpcTests.ReadFixtureAsync(Fixture));
        var limits = new ArrowReadLimits(stream.Length, Rows, Cells);
        var records = ArrowIpc.ReadStreamAsync(stream, limits, CancellationToken.None);
        await ArrowIpcTests.AssertExpectedAsync(await records.ToListAsync());
        stream.Position = 0;
        await ArrowIpcTests.AssertExpectedAsync(await records.ToListAsync());
    }

    /// <summary>A one-unit shortfall rejects the whole final batch before its first row is exposed.</summary>
    /// <param name="rows">Record allowance.</param>
    /// <param name="cells">Logical cell allowance.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(Rows - 1, Cells)]
    [Arguments(Rows, Cells - 1)]
    public async Task RejectsFinalBatch(int rows, int cells)
    {
        await using var stream = new MemoryStream(await ArrowIpcTests.ReadFixtureAsync(Fixture));
        var limits = new ArrowReadLimits(stream.Length, rows, cells);
        var records = ArrowIpc.ReadStreamAsync(stream, limits, CancellationToken.None);
        await using var iterator = records.GetAsyncEnumerator();
        for (var row = 0; row < FirstRows; row++)
        {
            await Assert.That(await iterator.MoveNextAsync()).IsTrue();
        }

        await Assert.That(async () => await iterator.MoveNextAsync()).Throws<InvalidDataException>();
        await Assert.That(stream.CanRead).IsTrue();
    }
}
