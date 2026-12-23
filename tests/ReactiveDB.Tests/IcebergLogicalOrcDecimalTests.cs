// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Checks logical Avro equality keys against real ORC decimal streams.</summary>
public sealed class IcebergLogicalOrcDecimalTests
{
    /// <summary>Number of decimal rows.</summary>
    private const int RowCount = 3;

    /// <summary>Scale encoded by the ORC secondary stream.</summary>
    private const int Scale = 2;

    /// <summary>ORC decimal type kind.</summary>
    private const int DecimalKind = 14;

    /// <summary>ORC root struct kind.</summary>
    private const int StructKind = 12;

    /// <summary>ORC secondary stream kind.</summary>
    private const int SecondaryKind = 5;

    /// <summary>Data manifest sequence number.</summary>
    private const long DataSequence = 2;

    /// <summary>Deletes positive, negative and zero values despite differing decimal scales.</summary>
    /// <param name="key">Big-endian Avro decimal coefficient at scale three.</param>
    /// <param name="removed">ORC coefficient removed by the equality key.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("0A", 1)]
    [Arguments("F6", -1)]
    [Arguments("00", 0)]
    public async Task AppliesLogicalAvroDecimalKeys(string key, int removed)
    {
        const string keySchema = """{"type":"record","name":"decimal_key","fields":[{"name":"old_id","type":{"type":"bytes","logicalType":"decimal","precision":12,"scale":3}}]}""";
        const string manifestSchema = """{"type":"record","name":"entry","fields":[{"name":"status","type":"int"},{"name":"sequence_number","type":"long"},{"name":"data_file","type":{"type":"record","name":"file","fields":[{"name":"content","type":"int"},{"name":"file_path","type":"string"},{"name":"file_format","type":"string"},{"name":"record_count","type":"long"},{"name":"file_size_in_bytes","type":"long"}]}}]}""";
        var files = await IcebergEqualityFixture.CreateAsync();
        await using var data = OrcFixture.Create(
            RowCount,
            [(StructKind, [1], ["v"]), (DecimalKind, [], [])],
            [(1, 1, [0x02, 1, 0]), (1, SecondaryKind, [0, 0, 0x04])],
            [(0, 0), (0, 0)]);
        files["data"] = data.ToArray();
        IReadOnlyDictionary<string, object?>[] entries =
        [
            new Dictionary<string, object?>
            {
                ["status"] = 1,
                ["sequence_number"] = DataSequence,
                ["data_file"] = new Dictionary<string, object?>
                {
                    ["content"] = 0,
                    ["file_path"] = "data",
                    ["file_format"] = "ORC",
                    ["record_count"] = (long)RowCount,
                    ["file_size_in_bytes"] = data.Length,
                },
            },
        ];
        await using var manifest = new MemoryStream();
        await AvroFile.WriteAsync(manifest, manifestSchema, entries.ToAsyncEnumerable(), AvroCodec.None, CancellationToken.None);
        files["records"] = manifest.ToArray();
        IReadOnlyDictionary<string, object?>[] keys = [new Dictionary<string, object?> { ["old_id"] = Convert.FromHexString(key) }];
        await using var deletes = new MemoryStream();
        await AvroFile.WriteAsync(deletes, keySchema, keys.ToAsyncEnumerable(), AvroCodec.None, CancellationToken.None);
        files["keys"] = deletes.ToArray();

        var rows = await IcebergTable.ReadAsync(IcebergMixedFixture.Snapshot, Open, Resolve, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount - 1);
        var index = 0;
        foreach (var coefficient in new[] { 1, -1, 0 })
        {
            if (coefficient == removed)
            {
                continue;
            }

            await Assert.That(rows[index]["v"]).IsEqualTo(new OrcDecimal(new BigInteger(coefficient), Scale));
            index++;
        }

        ValueTask<Stream> Open(string path, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            return ValueTask.FromResult<Stream>(new MemoryStream(files[path], false));
        }

        static IReadOnlyList<string>? Resolve(string path, int fieldId) => fieldId == 1 ? [path == "keys" ? "old_id" : "v"] : null;
    }
}
