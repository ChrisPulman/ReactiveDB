// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks logical Avro timestamp precision and equality-delete kinds.</summary>
public sealed class IcebergLogicalAvroTimeTests
{
    /// <summary>UTC microsecond annotation.</summary>
    private const string Utc = "timestamp-micros";

    /// <summary>Naive microsecond annotation.</summary>
    private const string Naive = "local-timestamp-micros";

    /// <summary>Physical timestamp with microsecond precision beyond milliseconds.</summary>
    private const long Microseconds = 1_123_456;

    /// <summary>Ticks in one microsecond.</summary>
    private const long TicksPerMicrosecond = 10;

    /// <summary>Number of rows described by the data manifest.</summary>
    private const int RowCount = 4;

    /// <summary>Data column bound to the equality field identifier.</summary>
    private const string Id = "id";

    /// <summary>Renamed delete column bound to the same equality field identifier.</summary>
    private const string OldId = "old_id";

    /// <summary>Deletes equal timestamps only when their logical kinds also match.</summary>
    /// <param name="dataLogical">Data timestamp annotation.</param>
    /// <param name="keyLogical">Delete timestamp annotation.</param>
    /// <param name="matches">Whether the equality key should remove the first row.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(Utc, Utc, true)]
    [Arguments(Naive, Naive, true)]
    [Arguments(Naive, Utc, false)]
    [Arguments(Utc, Naive, false)]
    public async Task EqualityDeletesPreserveTimestampKindAndMicroseconds(string dataLogical, string keyLogical, bool matches)
    {
        var files = await IcebergEqualityFixture.CreateAsync();
        var data = new IReadOnlyDictionary<string, object?>[RowCount];
        for (var index = 0; index < data.Length; index++)
        {
            data[index] = new Dictionary<string, object?> { [Id] = Microseconds + index };
        }

        IReadOnlyDictionary<string, object?>[] keys = [new Dictionary<string, object?> { [OldId] = Microseconds }];
        files["data"] = await EncodeAsync(Schema(Id, dataLogical), data);
        files["keys"] = await EncodeAsync(Schema(OldId, keyLogical), keys);

        var rows = await IcebergEqualityFixture.ReadAsync(files).ToArrayAsync();

        var firstIndex = matches ? 1 : 0;
        await Assert.That(rows.Length).IsEqualTo(RowCount - firstIndex);
        var kind = dataLogical == Utc ? DateTimeKind.Utc : DateTimeKind.Unspecified;
        for (var index = 0; index < rows.Length; index++)
        {
            var timestamp = (DateTime)rows[index][Id]!;
            var expectedTicks = DateTime.UnixEpoch.Ticks + ((Microseconds + firstIndex + index) * TicksPerMicrosecond);
            await Assert.That(timestamp.Ticks).IsEqualTo(expectedTicks);
            await Assert.That(timestamp.Kind).IsEqualTo(kind);
        }
    }

    /// <summary>Creates a timestamp record schema for a file-specific column name.</summary>
    /// <param name="field">Timestamp column name.</param>
    /// <param name="logical">Timestamp logical annotation.</param>
    /// <returns>Avro schema JSON.</returns>
    private static string Schema(string field, string logical) =>
        $"{{\"type\":\"record\",\"name\":\"timestamp_row\",\"fields\":[{{\"name\":\"{field}\",\"type\":{{\"type\":\"long\",\"logicalType\":\"{logical}\"}}}}]}}";

    /// <summary>Encodes physical microseconds using an annotated Avro schema.</summary>
    /// <param name="schema">Annotated Avro schema.</param>
    /// <param name="rows">Physical records.</param>
    /// <returns>Encoded Avro object container.</returns>
    private static async Task<byte[]> EncodeAsync(string schema, IReadOnlyDictionary<string, object?>[] rows)
    {
        await using var output = new MemoryStream();
        await AvroFile.WriteAsync(output, schema, rows.ToAsyncEnumerable(), AvroCodec.None, CancellationToken.None);
        return output.ToArray();
    }
}
