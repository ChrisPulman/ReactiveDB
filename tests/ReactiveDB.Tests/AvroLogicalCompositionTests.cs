// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks logical types within composite and recursive Avro schemas.</summary>
public sealed class AvroLogicalCompositionTests
{
    /// <summary>One record per block exercises codec framing independently.</summary>
    private const int RecordsPerBlock = 1;

    /// <summary>Expected number of top-level records.</summary>
    private const int RecordCount = 2;

    /// <summary>One second in Avro microseconds.</summary>
    private const long SecondMicros = 1_000_000L;

    /// <summary>Last index in the date array.</summary>
    private const int LastDateIndex = 2;

    /// <summary>Year of the Avro epoch.</summary>
    private const int EpochYear = 1970;

    /// <summary>Record field names.</summary>
    private const string Day = "day";

    /// <summary>Date array field.</summary>
    private const string Dates = "dates";

    /// <summary>Time map field.</summary>
    private const string Times = "times";

    /// <summary>Recursive child field.</summary>
    private const string Next = "next";

    /// <summary>Map key with a time.</summary>
    private const string Early = "early";

    /// <summary>Map key with a null.</summary>
    private const string Missing = "missing";

    /// <summary>Recursive record with nullable logical fields, arrays and maps.</summary>
    private const string Schema = """
        {"type":"record","name":"Node","fields":[
          {"name":"day","type":["null",{"type":"int","logicalType":"date"}]},
          {"name":"dates","type":{"type":"array","items":["null",{"type":"int","logicalType":"date"}]}},
          {"name":"times","type":{"type":"map","values":["null",{"type":"long","logicalType":"time-micros"}]}},
          {"name":"next","type":["null","Node"]}]}
        """;

    /// <summary>Reference dates for signed epoch-day encoding.</summary>
    private static readonly DateOnly Epoch = new(EpochYear, 1, 1);

    /// <summary>Positive epoch-day value.</summary>
    private static readonly DateOnly FirstDay = Epoch.AddDays(1);

    /// <summary>Negative epoch-day value.</summary>
    private static readonly DateOnly PreviousDay = Epoch.AddDays(-1);

    /// <summary>One-second time value.</summary>
    private static readonly TimeOnly Second = new(0, 0, 1);

    /// <summary>Retains logical composition and physical wire types across all block codecs.</summary>
    /// <param name="codec">Container codec.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(AvroCodec.None)]
    [Arguments(AvroCodec.Deflate)]
    [Arguments(AvroCodec.Snappy)]
    [Arguments(AvroCodec.Zstandard)]
    public async Task NestedLogicalAndPhysicalRoundTrips(AvroCodec codec)
    {
        var token = CancellationToken.None;
        await using var logicalFile = new MemoryStream();
        await AvroFile.WriteLogicalAsync(logicalFile, Schema, Records(logical: true).ToAsyncEnumerable(), codec, RecordsPerBlock, token);
        logicalFile.Position = 0;
        await CheckLogicalAsync(await AvroFile.ReadLogicalAsync(logicalFile, token).ToArrayAsync());
        logicalFile.Position = 0;
        await CheckPhysicalAsync(await AvroFile.ReadAsync(logicalFile, token).ToArrayAsync());

        await using var physicalFile = new MemoryStream();
        await AvroFile.WriteAsync(physicalFile, Schema, Records(logical: false).ToAsyncEnumerable(), codec, RecordsPerBlock, token);
        physicalFile.Position = 0;
        await CheckPhysicalAsync(await AvroFile.ReadAsync(physicalFile, token).ToArrayAsync());
        physicalFile.Position = 0;
        await CheckLogicalAsync(await AvroFile.ReadLogicalAsync(physicalFile, token).ToArrayAsync());
    }

    /// <summary>Builds matching logical or physical records with nested nullable values.</summary>
    /// <param name="logical">Whether to use logical CLR values.</param>
    /// <returns>Two independently framed records.</returns>
    private static IReadOnlyDictionary<string, object?>[] Records(bool logical)
    {
        object firstDay = logical ? FirstDay : 1;
        object epoch = logical ? Epoch : 0;
        object previous = logical ? PreviousDay : -1;
        object second = logical ? Second : SecondMicros;
        var child = new Dictionary<string, object?> { [Day] = previous, [Dates] = Array.Empty<object?>(), [Times] = new Dictionary<string, object?>(), [Next] = null };
        return
        [
            new Dictionary<string, object?>
            {
                [Day] = firstDay,
                [Dates] = new object?[] { epoch, null, previous },
                [Times] = new Dictionary<string, object?> { [Early] = second, [Missing] = null },
                [Next] = child,
            },
            new Dictionary<string, object?> { [Day] = null, [Dates] = Array.Empty<object?>(), [Times] = new Dictionary<string, object?>(), [Next] = null },
        ];
    }

    /// <summary>Checks logical fields at each nesting level.</summary>
    /// <param name="rows">Decoded records.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckLogicalAsync(IReadOnlyDictionary<string, object?>[] rows)
    {
        await Assert.That(rows.Length).IsEqualTo(RecordCount);
        await Assert.That(rows[0][Day]).IsEqualTo(FirstDay);
        var dates = (object?[])rows[0][Dates]!;
        const int dateCount = 3;
        await Assert.That(dates.Length).IsEqualTo(dateCount);
        await Assert.That(dates[0]).IsEqualTo(Epoch);
        await Assert.That(dates[1]).IsNull();
        await Assert.That(dates[LastDateIndex]).IsEqualTo(PreviousDay);
        var times = (IReadOnlyDictionary<string, object?>)rows[0][Times]!;
        await Assert.That(times[Early]).IsEqualTo(Second);
        await Assert.That(times[Missing]).IsNull();
        var child = (IReadOnlyDictionary<string, object?>)rows[0][Next]!;
        await Assert.That(child[Day]).IsEqualTo(PreviousDay);
        await Assert.That(child[Next]).IsNull();
        await Assert.That(rows[1][Day]).IsNull();
        await Assert.That(rows[1][Next]).IsNull();
    }

    /// <summary>Checks that the legacy API still exposes physical integers.</summary>
    /// <param name="rows">Decoded physical records.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckPhysicalAsync(IReadOnlyDictionary<string, object?>[] rows)
    {
        await Assert.That(rows.Length).IsEqualTo(RecordCount);
        await Assert.That(rows[0][Day]).IsEqualTo(1);
        var dates = (object?[])rows[0][Dates]!;
        await Assert.That(dates[0]).IsEqualTo(0);
        await Assert.That(dates[1]).IsNull();
        await Assert.That(dates[LastDateIndex]).IsEqualTo(-1);
        var times = (IReadOnlyDictionary<string, object?>)rows[0][Times]!;
        await Assert.That(times[Early]).IsEqualTo(SecondMicros);
        await Assert.That(times[Missing]).IsNull();
        var child = (IReadOnlyDictionary<string, object?>)rows[0][Next]!;
        await Assert.That(child[Day]).IsEqualTo(-1);
        await Assert.That(child[Next]).IsNull();
        await Assert.That(rows[1][Day]).IsNull();
        await Assert.That(rows[1][Next]).IsNull();
    }
}
