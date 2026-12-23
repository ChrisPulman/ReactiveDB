// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks indexed logical reads against their physical representations.</summary>
public sealed class AvroIndexLogicalTests
{
    /// <summary>Records spanning two complete blocks and a tail.</summary>
    private const int RecordCount = 5;

    /// <summary>Number of records per complete block.</summary>
    private const int BlockRecords = 2;

    /// <summary>First record in the cross-block range.</summary>
    private const int RangeStart = 1;

    /// <summary>Length of the cross-block range.</summary>
    private const int RangeCount = 3;

    /// <summary>Index of the middle block.</summary>
    private const int MiddleBlock = 1;

    /// <summary>Index of the final partial block.</summary>
    private const int TailBlock = 2;

    /// <summary>Days subtracted from the epoch in the first record.</summary>
    private const int DateOffset = 2;

    /// <summary>Offset for negative decimal coefficients.</summary>
    private const int DecimalOffset = 3;

    /// <summary>Decimal scale used by the fixture.</summary>
    private const int Scale = 2;

    /// <summary>Milliseconds represented by one second.</summary>
    private const int MillisecondsPerSecond = 1000;

    /// <summary>Canonical UUID stored in each record.</summary>
    private const string Uuid = "00112233-4455-6677-8899-aabbccddeeff";

    /// <summary>Date field name.</summary>
    private const string DateField = "date";

    /// <summary>Time field name.</summary>
    private const string TimeField = "time";

    /// <summary>Timestamp field name.</summary>
    private const string TimestampField = "timestamp";

    /// <summary>UUID field name.</summary>
    private const string UuidField = "uuid";

    /// <summary>Decimal field name.</summary>
    private const string AmountField = "amount";

    /// <summary>Record with multiple logical types and distinct physical encodings.</summary>
    private const string Schema = """
        {"type":"record","name":"LogicalRow","fields":[
          {"name":"date","type":{"type":"int","logicalType":"date"}},
          {"name":"time","type":{"type":"int","logicalType":"time-millis"}},
          {"name":"timestamp","type":{"type":"long","logicalType":"timestamp-millis"}},
          {"name":"uuid","type":{"type":"string","logicalType":"uuid"}},
          {"name":"amount","type":{"type":"bytes","logicalType":"decimal","precision":8,"scale":2}}]}
        """;

    /// <summary>Reads individual blocks and a cross-block range through both indexed APIs.</summary>
    /// <param name="codec">Container compression mode.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(AvroCodec.None)]
    [Arguments(AvroCodec.Deflate)]
    [Arguments(AvroCodec.Snappy)]
    [Arguments(AvroCodec.Zstandard)]
    public async Task IndexedLogicalAndPhysicalValues(AvroCodec codec)
    {
        var records = new IReadOnlyDictionary<string, object?>[RecordCount];
        for (var index = 0; index < records.Length; index++)
        {
            records[index] = new Dictionary<string, object?>
            {
                [DateField] = index - DateOffset,
                [TimeField] = index * MillisecondsPerSecond,
                [TimestampField] = (long)(index - DateOffset) * MillisecondsPerSecond,
                [UuidField] = Uuid,
                [AmountField] = new[] { unchecked((byte)(index - DecimalOffset)) },
            };
        }

        await using var stream = new MemoryStream();
        await AvroFile.WriteAsync(stream, Schema, records.ToAsyncEnumerable(), codec, BlockRecords, CancellationToken.None);
        var indexFile = await AvroFile.ReadIndexAsync(stream, CancellationToken.None);
        await Assert.That(indexFile.RecordCount).IsEqualTo((long)RecordCount);
        await Assert.That(indexFile.Blocks.Count).IsEqualTo(RangeCount);

        var logicalBlock = await AvroFile.ReadBlockLogicalAsync(stream, indexFile, MiddleBlock, CancellationToken.None).ToArrayAsync();
        var physicalBlock = await AvroFile.ReadBlockAsync(stream, indexFile, MiddleBlock, CancellationToken.None).ToArrayAsync();
        await AssertRowsAsync(logicalBlock, physicalBlock, BlockRecords, BlockRecords);

        var logicalRange = await AvroFile.ReadRangeLogicalAsync(stream, indexFile, RangeStart, RangeCount, CancellationToken.None).ToArrayAsync();
        var physicalRange = await AvroFile.ReadRangeAsync(stream, indexFile, RangeStart, RangeCount, CancellationToken.None).ToArrayAsync();
        await AssertRowsAsync(logicalRange, physicalRange, RangeStart, RangeCount);

        var tailLogical = await AvroFile.ReadBlockLogicalAsync(stream, indexFile, TailBlock, CancellationToken.None).ToArrayAsync();
        var tailPhysical = await AvroFile.ReadBlockAsync(stream, indexFile, TailBlock, CancellationToken.None).ToArrayAsync();
        await AssertRowsAsync(tailLogical, tailPhysical, RecordCount - 1, 1);

        var empty = await AvroFile.ReadRangeLogicalAsync(stream, indexFile, RecordCount, 0, CancellationToken.None).ToArrayAsync();
        await Assert.That(empty.Length).IsEqualTo(0);
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Asserts the same records are mapped logically and preserved physically.</summary>
    /// <param name="logical">Logically mapped rows.</param>
    /// <param name="physical">Physical rows.</param>
    /// <param name="start">Original first row index.</param>
    /// <param name="count">Expected number of rows.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task AssertRowsAsync(
        IReadOnlyDictionary<string, object?>[] logical,
        IReadOnlyDictionary<string, object?>[] physical,
        int start,
        int count)
    {
        await Assert.That(logical.Length).IsEqualTo(count);
        await Assert.That(physical.Length).IsEqualTo(count);
        for (var offset = 0; offset < count; offset++)
        {
            var row = start + offset;
            var seconds = row * MillisecondsPerSecond;
            var milliseconds = (long)(row - DateOffset) * MillisecondsPerSecond;
            var coefficient = row - DecimalOffset;
            await Assert.That(physical[offset][DateField]).IsEqualTo(row - DateOffset);
            await Assert.That(logical[offset][DateField]).IsEqualTo(DateOnly.FromDateTime(DateTime.UnixEpoch).AddDays(row - DateOffset));
            await Assert.That(physical[offset][TimeField]).IsEqualTo(seconds);
            await Assert.That(logical[offset][TimeField]).IsEqualTo(TimeOnly.FromTimeSpan(TimeSpan.FromMilliseconds(seconds)));
            await Assert.That(physical[offset][TimestampField]).IsEqualTo(milliseconds);
            await Assert.That(logical[offset][TimestampField]).IsEqualTo(DateTime.UnixEpoch.AddMilliseconds(milliseconds));
            await Assert.That(physical[offset][UuidField]).IsEqualTo(Uuid);
            await Assert.That(logical[offset][UuidField]).IsEqualTo(Guid.Parse(Uuid));
            await Assert.That((byte[])physical[offset][AmountField]!).IsEquivalentTo(new[] { unchecked((byte)coefficient) });
            await Assert.That(logical[offset][AmountField]).IsEqualTo(new AvroDecimal(coefficient, Scale));
        }
    }
}
