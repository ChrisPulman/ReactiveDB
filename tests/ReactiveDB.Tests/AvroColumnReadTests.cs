// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks indexed Avro column projection over all supported codecs.</summary>
public sealed class AvroColumnReadTests
{
    /// <summary>Number of records in the shared fixture.</summary>
    private const int RecordCount = 5;

    /// <summary>Number of records in the range crossing block boundaries.</summary>
    private const int RangeCount = 3;

    /// <summary>Replacement byte used to check payload ownership.</summary>
    private const byte ChangedByte = 99;

    /// <summary>Identifier field name.</summary>
    private const string IdColumn = "id";

    /// <summary>Byte-array field name.</summary>
    private const string BlobColumn = "blob";

    /// <summary>Columns selected for the full scan in non-schema order.</summary>
    private static readonly string[] FullColumns = ["flag", IdColumn, BlobColumn];

    /// <summary>Columns selected for the range in non-schema order.</summary>
    private static readonly string[] RangeColumns = ["text", IdColumn];

    /// <summary>Projects full and partial scans with requested field order and owned byte values.</summary>
    /// <param name="codec">Container codec.</param>
    /// <param name="logical">Whether to use logical projection APIs.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(AvroCodec.None, false)]
    [Arguments(AvroCodec.Deflate, false)]
    [Arguments(AvroCodec.Snappy, false)]
    [Arguments(AvroCodec.Zstandard, false)]
    [Arguments(AvroCodec.None, true)]
    [Arguments(AvroCodec.Deflate, true)]
    [Arguments(AvroCodec.Snappy, true)]
    [Arguments(AvroCodec.Zstandard, true)]
    public async Task FullAndRangeProjection(AvroCodec codec, bool logical)
    {
        await using var stream = await AvroColumnFixture.OpenAsync(codec);
        var index = await AvroFile.ReadIndexAsync(stream, CancellationToken.None);
        var full = await (logical
            ? AvroFile.ReadColumnsLogicalAsync(stream, index, FullColumns, CancellationToken.None)
            : AvroFile.ReadColumnsAsync(stream, index, FullColumns, CancellationToken.None)).ToArrayAsync();
        await CheckFullAsync(full);

        var range = await (logical
            ? AvroFile.ReadRangeColumnsLogicalAsync(stream, index, 1, RangeCount, RangeColumns, CancellationToken.None)
            : AvroFile.ReadRangeColumnsAsync(stream, index, 1, RangeCount, RangeColumns, CancellationToken.None)).ToArrayAsync();
        await CheckRangeAsync(range);

        var firstBlob = (byte[])full[0][BlobColumn]!;
        firstBlob[0] = ChangedByte;
        await Assert.That(((byte[])full[1][BlobColumn]!)[0]).IsEqualTo((byte)1);
        var reread = await (logical
            ? AvroFile.ReadRangeColumnsLogicalAsync(stream, index, 0, 1, FullColumns, CancellationToken.None)
            : AvroFile.ReadRangeColumnsAsync(stream, index, 0, 1, FullColumns, CancellationToken.None)).SingleAsync();
        await Assert.That(((byte[])reread[BlobColumn]!)[0]).IsEqualTo((byte)0);
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Checks every field and key order in the full projection.</summary>
    /// <param name="rows">Projected rows.</param>
    /// <returns>Verification completion.</returns>
    private static async Task CheckFullAsync(IReadOnlyDictionary<string, object?>[] rows)
    {
        await Assert.That(rows.Length).IsEqualTo(RecordCount);
        for (var number = 0; number < rows.Length; number++)
        {
            var row = rows[number];
            await Assert.That(row.Count).IsEqualTo(FullColumns.Length);
            await Assert.That(string.Join(",", row.Keys)).IsEqualTo("flag,id,blob");
            await Assert.That(row[IdColumn]).IsEqualTo(number);
            await Assert.That(row["flag"]).IsEqualTo((number & 1) == 0);
            var bytes = (byte[])row[BlobColumn]!;
            await Assert.That(bytes.Length).IsEqualTo(1);
            await Assert.That(bytes[0]).IsEqualTo((byte)number);
        }
    }

    /// <summary>Checks the requested range and its independent column order.</summary>
    /// <param name="rows">Projected range rows.</param>
    /// <returns>Verification completion.</returns>
    private static async Task CheckRangeAsync(IReadOnlyDictionary<string, object?>[] rows)
    {
        await Assert.That(rows.Length).IsEqualTo(RangeCount);
        for (var number = 0; number < rows.Length; number++)
        {
            var id = number + 1;
            await Assert.That(rows[number].Count).IsEqualTo(RangeColumns.Length);
            await Assert.That(string.Join(",", rows[number].Keys)).IsEqualTo("text,id");
            await Assert.That(rows[number][IdColumn]).IsEqualTo(id);
            await Assert.That(rows[number]["text"]).IsEqualTo($"row{id}");
        }
    }
}
