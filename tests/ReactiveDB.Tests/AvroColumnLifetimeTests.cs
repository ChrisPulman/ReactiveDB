// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks projected Avro scans preserve inputs and caller-owned streams.</summary>
public sealed class AvroColumnLifetimeTests
{
    /// <summary>Number of records in the fixture.</summary>
    private const int RecordCount = 5;

    /// <summary>First row of the second overlapping range.</summary>
    private const int SecondStart = 2;

    /// <summary>Number of rows in each overlapping range.</summary>
    private const int RangeCount = 3;

    /// <summary>Number of columns in the snapshotted projection.</summary>
    private const int ColumnCount = 2;

    /// <summary>Identifier field name.</summary>
    private const string Id = "id";

    /// <summary>Text field name.</summary>
    private const string Text = "text";

    /// <summary>Projection names are copied when the scan is requested, before enumeration.</summary>
    /// <param name="range">Whether to use the range API.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ColumnListIsSnapshotted(bool range)
    {
        await using var stream = await AvroColumnFixture.OpenAsync();
        var index = await AvroFile.ReadIndexAsync(stream);
        var columns = new List<string> { Text, Id };
        var scan = range
            ? AvroFile.ReadRangeColumnsAsync(stream, index, 0, RecordCount, columns)
            : AvroFile.ReadColumnsAsync(stream, index, columns);
        columns.Clear();
        columns.Add("flag");
        var first = await scan.ToArrayAsync();
        var replay = await scan.ToArrayAsync();
        await Assert.That(first.Length).IsEqualTo(RecordCount);
        await Assert.That(replay.Length).IsEqualTo(RecordCount);
        for (var position = 0; position < RecordCount; position++)
        {
            await Assert.That(first[position].Count).IsEqualTo(ColumnCount);
            await Assert.That(string.Join(",", first[position].Keys)).IsEqualTo($"{Text},{Id}");
            await Assert.That(first[position][Text]).IsEqualTo($"row{position}");
            await Assert.That(replay[position][Id]).IsEqualTo(position);
        }

        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Concurrent projections can share an index while using separate streams.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ConcurrentScansUseIndependentStreams()
    {
        await using var original = await AvroColumnFixture.OpenAsync();
        var index = await AvroFile.ReadIndexAsync(original);
        var bytes = original.ToArray();
        await using var firstStream = new MemoryStream(bytes);
        await using var secondStream = new MemoryStream(bytes);
        var first = AvroFile.ReadRangeColumnsAsync(firstStream, index, 0, RangeCount, [Id]);
        var second = AvroFile.ReadRangeColumnsAsync(secondStream, index, SecondStart, RangeCount, [Text]);
        var firstTask = Task.Run(async () => await first.ToArrayAsync());
        var secondTask = Task.Run(async () => await second.ToArrayAsync());
        var results = await Task.WhenAll(firstTask, secondTask);
        await Assert.That(results[0].Length).IsEqualTo(RangeCount);
        await Assert.That(results[1].Length).IsEqualTo(RangeCount);
        for (var position = 0; position < RangeCount; position++)
        {
            await Assert.That(results[0][position][Id]).IsEqualTo(position);
            await Assert.That(results[1][position][Text]).IsEqualTo($"row{position + SecondStart}");
        }

        await Assert.That(firstStream.CanRead).IsTrue();
        await Assert.That(secondStream.CanRead).IsTrue();
    }

    /// <summary>Disposing a partial projection leaves the stream open and reusable.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PartialScanDisposalAllowsReuse()
    {
        await using var stream = await AvroColumnFixture.OpenAsync();
        var index = await AvroFile.ReadIndexAsync(stream);
        await using (var cursor = AvroFile.ReadColumnsAsync(stream, index, [Id]).GetAsyncEnumerator())
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            await Assert.That(cursor.Current[Id]).IsEqualTo(0);
        }

        await Assert.That(stream.CanRead).IsTrue();
        await Assert.That(stream.Position).IsEqualTo(index.Blocks[1].Offset);
        var replay = await AvroFile.ReadRangeColumnsAsync(stream, index, SecondStart, 1, [Text]).SingleAsync();
        await Assert.That(replay[Text]).IsEqualTo("row2");
    }

    /// <summary>Request and consumer cancellation interrupt a partial scan without closing its source.</summary>
    /// <param name="consumer">Whether cancellation is supplied by the enumerator.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task CancellationInterruptsScan(bool consumer)
    {
        await using var stream = await AvroColumnFixture.OpenAsync();
        var index = await AvroFile.ReadIndexAsync(stream);
        using var cancellation = new CancellationTokenSource();
        var requestToken = consumer ? CancellationToken.None : cancellation.Token;
        var consumerToken = consumer ? cancellation.Token : CancellationToken.None;
        var scan = AvroFile.ReadColumnsAsync(stream, index, [Id], requestToken);
        await using (var cursor = scan.GetAsyncEnumerator(consumerToken))
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            await Assert.That(cursor.Current[Id]).IsEqualTo(0);
            await cancellation.CancelAsync();
            await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
        }

        await Assert.That(stream.CanRead).IsTrue();
        var replay = await AvroFile.ReadRangeColumnsAsync(stream, index, 0, 1, [Id]).SingleAsync();
        await Assert.That(replay[Id]).IsEqualTo(0);
    }
}
