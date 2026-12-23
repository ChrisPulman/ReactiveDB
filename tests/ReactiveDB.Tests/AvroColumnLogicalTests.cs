// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks logical conversion during projected Avro reads.</summary>
public sealed class AvroColumnLogicalTests
{
    /// <summary>Number of fixture records.</summary>
    private const int RecordCount = 5;

    /// <summary>Number of records per block.</summary>
    private const int BlockRecords = 2;

    /// <summary>First record in the cross-block range.</summary>
    private const int RangeStart = 1;

    /// <summary>Number of records in the cross-block range.</summary>
    private const int RangeCount = 3;

    /// <summary>First record in the second block.</summary>
    private const int SecondBlockStart = 2;

    /// <summary>Last record in the second block.</summary>
    private const int SecondBlockLast = 3;

    /// <summary>Offset placing dates before and after the epoch.</summary>
    private const int DateOffset = 2;

    /// <summary>Milliseconds per fixture time step.</summary>
    private const int Milliseconds = 1000;

    /// <summary>Identifier field name.</summary>
    private const string Id = "id";

    /// <summary>Date field name.</summary>
    private const string Day = "day";

    /// <summary>Time field name.</summary>
    private const string Clock = "clock";

    /// <summary>UUID field name.</summary>
    private const string Key = "key";

    /// <summary>Expected order of the date and UUID projection.</summary>
    private const string DateOrder = "key,day";

    /// <summary>Expected order of the time and identifier projection.</summary>
    private const string TimeOrder = "clock,id";

    /// <summary>UUID as stored in the physical string field.</summary>
    private const string Uuid = "00112233-4455-6677-8899-aabbccddeeff";

    /// <summary>Schema with physical primitives carrying logical annotations.</summary>
    private const string Schema = """
        {"type":"record","name":"ProjectedLogical","fields":[
          {"name":"id","type":"int"},
          {"name":"day","type":{"type":"int","logicalType":"date"}},
          {"name":"clock","type":{"type":"int","logicalType":"time-millis"}},
          {"name":"key","type":{"type":"string","logicalType":"uuid"}}]}
        """;

    /// <summary>Projects logical values in requested order and leaves physical reads unchanged.</summary>
    /// <param name="codec">Container compression mode.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(AvroCodec.None)]
    [Arguments(AvroCodec.Deflate)]
    [Arguments(AvroCodec.Snappy)]
    [Arguments(AvroCodec.Zstandard)]
    public async Task ProjectsLogicalAndPhysicalFields(AvroCodec codec)
    {
        await using var stream = await CreateAsync(codec, invalidDates: false);
        var index = await AvroFile.ReadIndexAsync(stream, CancellationToken.None);
        string[] fields = [Key, Day];
        var logical = await AvroFile.ReadColumnsLogicalAsync(stream, index, fields, CancellationToken.None).ToArrayAsync();
        var physical = await AvroFile.ReadColumnsAsync(stream, index, fields, CancellationToken.None).ToArrayAsync();
        await Assert.That(logical.Length).IsEqualTo(RecordCount);
        await Assert.That(physical.Length).IsEqualTo(RecordCount);
        for (var row = 0; row < RecordCount; row++)
        {
            await Assert.That(string.Join(',', logical[row].Keys)).IsEqualTo(DateOrder);
            await Assert.That(string.Join(',', physical[row].Keys)).IsEqualTo(DateOrder);
            await Assert.That(logical[row][Key]).IsEqualTo(Guid.Parse(Uuid));
            await Assert.That(physical[row][Key]).IsEqualTo(Uuid);
            await Assert.That(logical[row][Day]).IsEqualTo(DateOnly.FromDateTime(DateTime.UnixEpoch).AddDays(row - DateOffset));
            await Assert.That(physical[row][Day]).IsEqualTo(row - DateOffset);
        }

        string[] rangeFields = [Clock, Id];
        var logicalRange = await AvroFile.ReadRangeColumnsLogicalAsync(stream, index, RangeStart, RangeCount, rangeFields, CancellationToken.None).ToArrayAsync();
        var physicalRange = await AvroFile.ReadRangeColumnsAsync(stream, index, RangeStart, RangeCount, rangeFields, CancellationToken.None).ToArrayAsync();
        await Assert.That(logicalRange.Length).IsEqualTo(RangeCount);
        await Assert.That(physicalRange.Length).IsEqualTo(RangeCount);
        for (var row = 0; row < RangeCount; row++)
        {
            var original = row + RangeStart;
            await Assert.That(string.Join(',', logicalRange[row].Keys)).IsEqualTo(TimeOrder);
            await Assert.That(string.Join(',', physicalRange[row].Keys)).IsEqualTo(TimeOrder);
            await Assert.That(logicalRange[row][Id]).IsEqualTo(original);
            await Assert.That(physicalRange[row][Id]).IsEqualTo(original);
            await Assert.That(logicalRange[row][Clock]).IsEqualTo(TimeOnly.FromTimeSpan(TimeSpan.FromMilliseconds(original * Milliseconds)));
            await Assert.That(physicalRange[row][Clock]).IsEqualTo(original * Milliseconds);
        }

        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Validates skipped logical dates in selected and preceding records, but not later records.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task SkippedLogicalDatesAreValidatedWithinRangePrefix()
    {
        await using var stream = await CreateAsync(AvroCodec.None, invalidDates: true);
        var index = await AvroFile.ReadIndexAsync(stream, CancellationToken.None);
        string[] fields = [Id];
        await Assert.That(async () => await AvroFile.ReadRangeColumnsLogicalAsync(stream, index, 0, 1, fields, CancellationToken.None).ToArrayAsync())
            .Throws<InvalidDataException>();
        await Assert.That(async () => await AvroFile.ReadRangeColumnsLogicalAsync(stream, index, RangeStart, 1, fields, CancellationToken.None).ToArrayAsync())
            .Throws<InvalidDataException>();
        await Assert.That(async () => await AvroFile.ReadRangeColumnsLogicalAsync(stream, index, SecondBlockLast, 1, fields, CancellationToken.None).ToArrayAsync())
            .Throws<InvalidDataException>();

        var valid = await AvroFile.ReadRangeColumnsLogicalAsync(stream, index, SecondBlockStart, 1, fields, CancellationToken.None).SingleAsync();
        await Assert.That(valid[Id]).IsEqualTo(SecondBlockStart);
        var physical = await AvroFile.ReadRangeColumnsAsync(stream, index, 0, RecordCount, fields, CancellationToken.None).ToArrayAsync();
        await Assert.That(physical.Length).IsEqualTo(RecordCount);
        for (var row = 0; row < physical.Length; row++)
        {
            await Assert.That(physical[row][Id]).IsEqualTo(row);
        }
    }

    /// <summary>Writes independently chosen physical values into multiple blocks.</summary>
    /// <param name="codec">Container compression mode.</param>
    /// <param name="invalidDates">Whether to include out-of-range logical dates.</param>
    /// <returns>An open seekable container.</returns>
    private static async Task<MemoryStream> CreateAsync(AvroCodec codec, bool invalidDates)
    {
        var rows = new IReadOnlyDictionary<string, object?>[RecordCount];
        for (var row = 0; row < rows.Length; row++)
        {
            rows[row] = new Dictionary<string, object?>
            {
                [Id] = row,
                [Day] = invalidDates && (row is 0 or SecondBlockLast) ? int.MaxValue : row - DateOffset,
                [Clock] = row * Milliseconds,
                [Key] = Uuid,
            };
        }

        var stream = new MemoryStream();
        await AvroFile.WriteAsync(stream, Schema, rows.ToAsyncEnumerable(), codec, BlockRecords, CancellationToken.None);
        return stream;
    }
}
