// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Checks logical Avro values read through Iceberg manifests.</summary>
public sealed class IcebergLogicalDataTests
{
    /// <summary>Decimal field name.</summary>
    private const string Amount = "amount";

    /// <summary>Date field name.</summary>
    private const string Day = "day";

    /// <summary>UTC timestamp field name.</summary>
    private const string Utc = "utc";

    /// <summary>Local timestamp field name.</summary>
    private const string Local = "local";

    /// <summary>UUID field name.</summary>
    private const string Id = "id";

    /// <summary>UUID with distinguishable bytes.</summary>
    private const string Uuid = "00112233-4455-6677-8899-aabbccddeeff";

    /// <summary>Avro schema with nullable logical fields.</summary>
    private const string Schema = """
        {"type":"record","name":"logical_data","fields":[
          {"name":"amount","type":["null",{"type":"bytes","logicalType":"decimal","precision":12,"scale":2}]},
          {"name":"day","type":["null",{"type":"int","logicalType":"date"}]},
          {"name":"utc","type":["null",{"type":"long","logicalType":"timestamp-micros"}]},
          {"name":"local","type":["null",{"type":"long","logicalType":"local-timestamp-micros"}]},
          {"name":"id","type":["null",{"type":"string","logicalType":"uuid"}]}
        ]}
        """;

    /// <summary>Reads physical Avro records as logical values through an actual Iceberg scan.</summary>
    /// <param name="codec">Avro data block codec.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(AvroCodec.None)]
    [Arguments(AvroCodec.Zstandard)]
    public async Task ReadsLogicalAvroData(AvroCodec codec)
    {
        const long secondMicros = 1_000_000;
        const int rowCount = 2;
        IReadOnlyDictionary<string, object?>[] input =
        [
            new Dictionary<string, object?> { [Amount] = Convert.FromHexString("04D2"), [Day] = 1, [Utc] = secondMicros, [Local] = -secondMicros, [Id] = Uuid },
            new Dictionary<string, object?> { [Amount] = null, [Day] = null, [Utc] = null, [Local] = null, [Id] = null },
        ];
        await using var output = new MemoryStream();
        await AvroFile.WriteAsync(output, Schema, input.ToAsyncEnumerable(), codec, CancellationToken.None);
        var files = await IcebergMixedFixture.FilesAsync(("logical.bin", "aVrO", output.ToArray(), rowCount));
        var rows = await IcebergMixedFixture.ReadAsync(files, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(rowCount);

        const int coefficient = 1234;
        const int scale = 2;
        await Assert.That(rows[0][Amount]).IsEqualTo(new AvroDecimal(new BigInteger(coefficient), scale));
        await Assert.That(rows[0][Day]).IsEqualTo(DateOnly.FromDateTime(DateTime.UnixEpoch).AddDays(1));
        var utc = (DateTime)rows[0][Utc]!;
        var local = (DateTime)rows[0][Local]!;
        await Assert.That(utc).IsEqualTo(DateTime.UnixEpoch.AddSeconds(1));
        await Assert.That(utc.Kind).IsEqualTo(DateTimeKind.Utc);
        await Assert.That(local).IsEqualTo(DateTime.SpecifyKind(DateTime.UnixEpoch, DateTimeKind.Unspecified).AddSeconds(-1));
        await Assert.That(local.Kind).IsEqualTo(DateTimeKind.Unspecified);
        await Assert.That(rows[0][Id]).IsEqualTo(Guid.Parse(Uuid));
        foreach (var name in new[] { Amount, Day, Utc, Local, Id })
        {
            await Assert.That(rows[1][name]).IsNull();
        }
    }
}
