// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks logical Avro equality keys against encoded ORC instants.</summary>
public sealed class IcebergLogicalOrcTimeTests
{
    /// <summary>ORC root structure kind.</summary>
    private const int StructKind = 12;

    /// <summary>ORC instant kind.</summary>
    private const int InstantKind = 18;

    /// <summary>ORC secondary stream kind.</summary>
    private const int SecondaryStream = 5;

    /// <summary>Number of encoded data rows.</summary>
    private const int RowCount = 2;

    /// <summary>Microseconds since Unix epoch for the first encoded instant.</summary>
    private const long DeleteMicros = 1_420_070_401_000_001;

    /// <summary>Nanosecond fraction in each encoded instant.</summary>
    private const int Fraction = 1_000;

    /// <summary>Matches the instant across differing epochs and preserves the other ORC row.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AvroTimestampMicrosDeletesOrcInstant()
    {
        const string keySchema = """{"type":"record","name":"time_key","fields":[{"name":"old_id","type":{"type":"long","logicalType":"timestamp-micros"}}]}""";
        const string manifestSchema = """{"type":"record","name":"time_manifest","fields":[{"name":"status","type":"int"},{"name":"data_file","type":{"type":"record","name":"time_file","fields":[{"name":"content","type":"int"},{"name":"file_path","type":"string"},{"name":"file_format","type":"string"},{"name":"record_count","type":"long"},{"name":"file_size_in_bytes","type":"long"}]}}]}""";
        var files = await IcebergEqualityFixture.CreateAsync();
        await using var data = OrcFixture.Create(
            RowCount,
            [(StructKind, [1], ["v"]), (InstantKind, [], [])],
            [(1, 1, [0xfe, 0x02, 0x04]), (1, SecondaryStream, [0xfe, 0x0a, 0x0a])],
            [(0, 0), (0, 0)]);
        files["data"] = data.ToArray();
        IReadOnlyDictionary<string, object?>[] keys = [new Dictionary<string, object?> { ["old_id"] = DeleteMicros }];
        files["keys"] = await EncodeAsync(keySchema, keys);
        IReadOnlyDictionary<string, object?>[] manifests =
        [
            new Dictionary<string, object?>
            {
                ["status"] = 1,
                ["data_file"] = new Dictionary<string, object?>
                {
                    ["content"] = 0,
                    ["file_path"] = "data",
                    ["file_format"] = "ORC",
                    ["record_count"] = (long)RowCount,
                    ["file_size_in_bytes"] = (long)files["data"].Length,
                },
            },
        ];
        files["records"] = await EncodeAsync(manifestSchema, manifests);
        var rows = await IcebergTable.ReadAsync(IcebergMixedFixture.Snapshot, Open, Resolve, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        var survivor = (OrcTimestamp)rows[0]["v"]!;
        await Assert.That(survivor.SecondsSince2015).IsEqualTo((long)RowCount);
        await Assert.That(survivor.Nanoseconds).IsEqualTo(Fraction);
        await Assert.That(survivor.IsInstant).IsTrue();

        ValueTask<Stream> Open(string path, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            return ValueTask.FromResult<Stream>(new MemoryStream(files[path], false));
        }
    }

    /// <summary>Resolves the renamed timestamp field for each file.</summary>
    /// <param name="path">File path.</param>
    /// <param name="fieldId">Iceberg field identifier.</param>
    /// <returns>The timestamp column path.</returns>
    private static IReadOnlyList<string>? Resolve(string path, int fieldId) => fieldId == 1 ? [path == "keys" ? "old_id" : "v"] : null;

    /// <summary>Encodes physical Avro rows while preserving their logical annotations.</summary>
    /// <param name="schema">Record schema.</param>
    /// <param name="rows">Physical records.</param>
    /// <returns>Encoded Avro container.</returns>
    private static async Task<byte[]> EncodeAsync(string schema, IReadOnlyDictionary<string, object?>[] rows)
    {
        await using var output = new MemoryStream();
        await AvroFile.WriteAsync(output, schema, rows.ToAsyncEnumerable(), AvroCodec.None, CancellationToken.None);
        return output.ToArray();
    }
}
