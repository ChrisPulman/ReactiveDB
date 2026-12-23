// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks ORC batch row cardinality for empty projections and empty selections.</summary>
public sealed class OrcBatchEmptyTests
{
    /// <summary>ORC byte column kind.</summary>
    private const int ByteKind = 1;

    /// <summary>Physical fixture row count.</summary>
    private const int RowCount = 3;

    /// <summary>Zero projected columns still carry the selected physical row count without decoding values.</summary>
    /// <param name="offset">Rows skipped before batching.</param>
    /// <param name="limit">Maximum selected rows.</param>
    /// <param name="expected">Expected total batch row count.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0L, null, RowCount)]
    [Arguments(1L, 1L, 1)]
    [Arguments(3L, null, 0)]
    public async Task ZeroProjectionPreservesRowCount(long offset, long? limit, int expected)
    {
        await using var stream = OrcFixture.Single(ByteKind, RowCount, []);
        var options = new OrcReadOptions { Columns = [], Offset = offset, Limit = limit };
        var count = 0;
        await foreach (var batch in OrcFile.ReadBatchesAsync(stream, options, CancellationToken.None))
        {
            await Assert.That(batch.RowCount > 0).IsTrue();
            await Assert.That(batch.FieldNames.Count).IsEqualTo(0);
            count += batch.RowCount;
        }

        await Assert.That(count).IsEqualTo(expected);
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>A zero limit yields no batches even when column data would not decode.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ZeroLimitDoesNotDecodeData()
    {
        await using var stream = OrcFixture.Single(ByteKind, RowCount, []);
        var batches = await OrcFile.ReadBatchesAsync(stream, new OrcReadOptions { Limit = 0 }, CancellationToken.None).ToArrayAsync();
        await Assert.That(batches).IsEmpty();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>A valid zero-row ORC file produces no empty placeholder batches.</summary>
    /// <param name="emptyProjection">Whether to request no columns.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task EmptyFileYieldsNoBatches(bool emptyProjection)
    {
        await using var stream = OrcFixture.Single(ByteKind, 0, []);
        var options = new OrcReadOptions { Columns = emptyProjection ? [] : null };
        var batches = await OrcFile.ReadBatchesAsync(stream, options, CancellationToken.None).ToArrayAsync();
        await Assert.That(batches.Length).IsEqualTo(0);
        await Assert.That(stream.CanRead).IsTrue();
    }
}
