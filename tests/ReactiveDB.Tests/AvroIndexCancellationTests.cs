// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks indexed Avro cancellation preserves caller stream ownership.</summary>
public sealed class AvroIndexCancellationTests
{
    /// <summary>Logical block read selector.</summary>
    private const int LogicalBlock = 1;

    /// <summary>Physical range read selector.</summary>
    private const int PhysicalRange = 2;

    /// <summary>Logical range read selector.</summary>
    private const int LogicalRange = 3;

    /// <summary>Discovery honors pre-cancellation and leaves its seekable source usable.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PreCanceledDiscoveryLeavesSourceOpenAsync()
    {
        await using var stream = await AvroIndexFixture.OpenAsync();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(async () => await AvroFile.ReadIndexAsync(stream, cancellation.Token))
            .Throws<OperationCanceledException>();
        await Assert.That(stream.CanRead).IsTrue();
        var index = await AvroFile.ReadIndexAsync(stream);
        const long total = 5;
        await Assert.That(index.RecordCount).IsEqualTo(total);
    }

    /// <summary>All indexed physical and logical read forms honor cancellation before delivering rows.</summary>
    /// <param name="mode">Indexed reader selector.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(LogicalBlock)]
    [Arguments(PhysicalRange)]
    [Arguments(LogicalRange)]
    public async Task PreCanceledReadsLeaveSourceOpenAsync(int mode)
    {
        await using var stream = await AvroIndexFixture.OpenAsync();
        var index = await AvroFile.ReadIndexAsync(stream, CancellationToken.None);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(async () => await Read(stream, index, mode, cancellation.Token).ToArrayAsync())
            .Throws<OperationCanceledException>();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Cancellation within a block or at its boundary stops delivery and permits later source reuse.</summary>
    /// <param name="logical">Whether to apply logical decoding.</param>
    /// <param name="consumed">Rows consumed before cancellation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false, 1)]
    [Arguments(false, 2)]
    [Arguments(true, 1)]
    [Arguments(true, 2)]
    public async Task MidRangeCancellationStopsRowsAndLeavesSourceOpenAsync(bool logical, int consumed)
    {
        await using var stream = await AvroIndexFixture.OpenAsync();
        var index = await AvroFile.ReadIndexAsync(stream);
        using var cancellation = new CancellationTokenSource();
        await using (var cursor = Read(stream, index, logical ? LogicalRange : PhysicalRange, cancellation.Token).GetAsyncEnumerator())
        {
            for (var position = 0; position < consumed; position++)
            {
                await Assert.That(await cursor.MoveNextAsync()).IsTrue();
                await Assert.That(cursor.Current["id"]).IsEqualTo(position);
            }

            await cancellation.CancelAsync();
            await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
        }

        await Assert.That(stream.CanRead).IsTrue();
        var replay = await AvroFile.ReadRangeAsync(stream, index, 0, 1, CancellationToken.None).SingleAsync();
        await Assert.That(replay["id"]).IsEqualTo(0);
    }

    /// <summary>Selects an indexed read API without altering cancellation.</summary>
    /// <param name="stream">Caller-owned source.</param>
    /// <param name="index">Validated file index.</param>
    /// <param name="mode">Reader selector.</param>
    /// <param name="token">Cancellation.</param>
    /// <returns>Selected row stream.</returns>
    private static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Read(
        Stream stream,
        AvroFileIndex index,
        int mode,
        CancellationToken token) => mode switch
        {
            0 => AvroFile.ReadBlockAsync(stream, index, 0, token),
            LogicalBlock => AvroFile.ReadBlockLogicalAsync(stream, index, 0, token),
            PhysicalRange => AvroFile.ReadRangeAsync(stream, index, 0, index.RecordCount, token),
            _ => AvroFile.ReadRangeLogicalAsync(stream, index, 0, index.RecordCount, token),
        };
}
