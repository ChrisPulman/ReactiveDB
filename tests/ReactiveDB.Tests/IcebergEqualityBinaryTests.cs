// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks equality deletes for binary and floating-point keys.</summary>
public sealed class IcebergEqualityBinaryTests
{
    /// <summary>The data region field.</summary>
    private const string Region = "region";

    /// <summary>The second byte in the matching binary key.</summary>
    private const byte SecondByte = 2;

    /// <summary>The number of rows that survive the binary delete.</summary>
    private const int SurvivingRowCount = 3;

    /// <summary>Matches binary keys by their contents across renamed columns and preserves other values.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task BinaryKeys_MatchByContent()
    {
        const string dataSchema = """{"type":"record","name":"row","fields":[{"name":"id","type":["null","bytes"]},{"name":"region","type":"string"}]}""";
        const string keySchema = """{"type":"record","name":"equality_delete","fields":[{"name":"old_id","type":"bytes"}]}""";
        IReadOnlyDictionary<string, object?>[] data =
        [
            new Dictionary<string, object?> { ["id"] = new byte[] { 1, SecondByte }, [Region] = "deleted" },
            new Dictionary<string, object?> { ["id"] = new byte[] { 1, SecondByte, 0 }, [Region] = "prefix" },
            new Dictionary<string, object?> { ["id"] = Array.Empty<byte>(), [Region] = "empty" },
            new Dictionary<string, object?> { ["id"] = null, [Region] = "null" },
        ];
        IReadOnlyDictionary<string, object?>[] keys = [new Dictionary<string, object?> { ["old_id"] = new byte[] { 1, SecondByte } }];
        var files = await IcebergEqualityFixture.CreateAsync();
        files["data"] = await EncodeAsync(dataSchema, data);
        files["keys"] = await EncodeAsync(keySchema, keys);

        var rows = new List<IReadOnlyDictionary<string, object?>>();
        await foreach (var row in IcebergEqualityFixture.ReadAsync(files))
        {
            rows.Add(row);
        }

        await Assert.That(rows.Count).IsEqualTo(SurvivingRowCount);
        await Assert.That(rows[0][Region]).IsEqualTo("prefix");
        await Assert.That(rows[1][Region]).IsEqualTo("empty");
        await Assert.That(rows[2][Region]).IsEqualTo("null");
    }

    /// <summary>Rejects floating-point values in equality-delete keys.</summary>
    /// <param name="kind">The Avro floating-point type.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("float")]
    [Arguments("double")]
    public async Task FloatingPointKeys_AreRejected(string kind)
    {
        const string floatSchema = """{"type":"record","name":"equality_delete","fields":[{"name":"old_id","type":"float"}]}""";
        const string doubleSchema = """{"type":"record","name":"equality_delete","fields":[{"name":"old_id","type":"double"}]}""";
        const float floatValue = 1.5F;
        const double doubleValue = 1.5D;
        var schema = kind == "float" ? floatSchema : doubleSchema;
        IReadOnlyDictionary<string, object?>[] keys = [new Dictionary<string, object?> { ["old_id"] = kind == "float" ? (object)floatValue : doubleValue }];
        var files = await IcebergEqualityFixture.CreateAsync();
        files["keys"] = await EncodeAsync(schema, keys);
        await using var cursor = IcebergEqualityFixture.ReadAsync(files).GetAsyncEnumerator();

        await Assert.That(async () => await cursor.MoveNextAsync()).Throws<NotSupportedException>();
    }

    /// <summary>Encodes records as an Avro object container.</summary>
    /// <param name="schema">The Avro schema.</param>
    /// <param name="rows">The records to encode.</param>
    /// <returns>The encoded container.</returns>
    private static async Task<byte[]> EncodeAsync(string schema, IReadOnlyDictionary<string, object?>[] rows)
    {
        await using var stream = new MemoryStream();
        await AvroFile.WriteAsync(stream, schema, EnumerateAsync(rows), AvroCodec.None, CancellationToken.None);
        return stream.ToArray();
    }

    /// <summary>Exposes records to the asynchronous Avro writer.</summary>
    /// <param name="rows">The records to enumerate.</param>
    /// <returns>The asynchronous record sequence.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> EnumerateAsync(IReadOnlyDictionary<string, object?>[] rows)
    {
        await Task.CompletedTask;
        foreach (var row in rows)
        {
            yield return row;
        }
    }
}
