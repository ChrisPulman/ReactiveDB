// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks logical reader overloads, cancellation and caller-owned streams.</summary>
public sealed class AvroResolvedLogicalStreamTests
{
    /// <summary>Physical writer schema for epoch-day values.</summary>
    private const string Writer = """{"type":"record","name":"Data","fields":[{"name":"v","type":"int"}]}""";

    /// <summary>Reader schema applying the date logical type.</summary>
    private const string Reader = """{"type":"record","name":"Data","fields":[{"name":"v","type":{"type":"int","logicalType":"date"}}]}""";

    /// <summary>One record per block so cancellation can be observed between records.</summary>
    private const int BlockRecords = 1;

    /// <summary>Year of the Avro date epoch.</summary>
    private const int EpochYear = 1970;

    /// <summary>Number of rows across both blocks.</summary>
    private const int RowCount = 2;

    /// <summary>Both public overloads produce dates and leave the source open after full enumeration.</summary>
    /// <param name="explicitToken">Whether to use the overload accepting a cancellation token.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task BothOverloadsLeaveStreamOpen(bool explicitToken)
    {
        await using var stream = await CreateAsync();
        var sequence = explicitToken
            ? AvroFile.ReadResolvedLogicalAsync(stream, Reader, CancellationToken.None)
            : AvroFile.ReadResolvedLogicalAsync(stream, Reader);
        var rows = await sequence.ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await Assert.That(rows[0]["v"]).IsEqualTo(new DateOnly(EpochYear, 1, 1));
        await Assert.That(rows[1]["v"]).IsEqualTo(new DateOnly(EpochYear, 1, 1).AddDays(1));
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Both overloads reject null sources and reader schemas.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullArgumentsAreRejected()
    {
        await using var stream = new MemoryStream();
        await Assert.That(static () => AvroFile.ReadResolvedLogicalAsync(null!, Reader)).Throws<ArgumentNullException>();
        await Assert.That(static () => AvroFile.ReadResolvedLogicalAsync(null!, Reader, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => AvroFile.ReadResolvedLogicalAsync(stream, null!)).Throws<ArgumentNullException>();
        await Assert.That(() => AvroFile.ReadResolvedLogicalAsync(stream, null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Disposing an enumeration early leaves the input available to its owner.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EarlyDisposalLeavesStreamOpen()
    {
        await using var stream = await CreateAsync();
        await using (var cursor = AvroFile.ReadResolvedLogicalAsync(stream, Reader).GetAsyncEnumerator())
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            await Assert.That(cursor.Current["v"]).IsEqualTo(new DateOnly(EpochYear, 1, 1));
        }

        await Assert.That(stream.CanRead).IsTrue();
        stream.Position = 0;
        var rows = await AvroFile.ReadResolvedLogicalAsync(stream, Reader).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
    }

    /// <summary>Honors either the operation token or enumeration token between records.</summary>
    /// <param name="operationToken">Whether cancellation is passed to the method rather than the enumerator.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task CancellationBetweenRecordsLeavesStreamOpen(bool operationToken)
    {
        await using var stream = await CreateAsync();
        using var cancellation = new CancellationTokenSource();
        var sequence = operationToken
            ? AvroFile.ReadResolvedLogicalAsync(stream, Reader, cancellation.Token)
            : AvroFile.ReadResolvedLogicalAsync(stream, Reader);
        await using var cursor = sequence.GetAsyncEnumerator(operationToken ? CancellationToken.None : cancellation.Token);
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await cancellation.CancelAsync();
        await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Pre-canceled reads leave the caller-owned source open.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PreCanceledReadLeavesStreamOpen()
    {
        await using var stream = await CreateAsync();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(async () => await AvroFile.ReadResolvedLogicalAsync(stream, Reader, cancellation.Token).ToArrayAsync()).Throws<OperationCanceledException>();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Leaves the source open when a physical value cannot be converted to a date.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidLogicalValueLeavesStreamOpen()
    {
        const int outOfRangeDays = 2_932_897;
        IReadOnlyDictionary<string, object?>[] rows = [new Dictionary<string, object?> { ["v"] = outOfRangeDays }];
        await using var stream = new MemoryStream();
        await AvroFile.WriteAsync(stream, Writer, rows.ToAsyncEnumerable());
        stream.Position = 0;
        await Assert.That(async () => await AvroFile.ReadResolvedLogicalAsync(stream, Reader).ToArrayAsync()).Throws<InvalidDataException>();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Writes two physical date values into separate object-container blocks.</summary>
    /// <returns>A stream positioned at its beginning.</returns>
    private static async Task<MemoryStream> CreateAsync()
    {
        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?> { ["v"] = 0 },
            new Dictionary<string, object?> { ["v"] = 1 },
        ];
        var stream = new MemoryStream();
        await AvroFile.WriteAsync(stream, Writer, rows.ToAsyncEnumerable(), AvroCodec.None, BlockRecords, CancellationToken.None);
        stream.Position = 0;
        return stream;
    }
}
