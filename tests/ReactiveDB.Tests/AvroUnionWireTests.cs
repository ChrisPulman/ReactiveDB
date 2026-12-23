// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks general Avro union branch tags against independently specified wire bytes.</summary>
public sealed class AvroUnionWireTests
{
    /// <summary>Union order establishes the zero-based wire tags.</summary>
    private const string FieldSchema = "[\"null\",\"int\",\"string\",\"boolean\",\"long\"]";

    /// <summary>Length of the trailing container synchronization marker.</summary>
    private const int SyncLength = 16;

    /// <summary>Zigzag scale for nonnegative values.</summary>
    private const int ZigzagScale = 2;

    /// <summary>Avro field name.</summary>
    private const string Field = "v";

    /// <summary>Reads independent branch bytes and verifies the writer emits those exact tag and datum bytes.</summary>
    /// <param name="branch">Zero-based union branch.</param>
    /// <param name="value">Branch datum.</param>
    /// <param name="hex">Independent zigzag tag and encoded datum.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0, null, "00")]
    [Arguments(1, 42, "0254")]
    [Arguments(2, "A", "040241")]
    [Arguments(3, true, "0601")]
    [Arguments(4, -1L, "0801")]
    public async Task KnownBranchPayloads(int branch, object? value, string hex)
    {
        var payload = Convert.FromHexString(hex);
        await using var independent = AvroFixture.Open(FieldSchema, payload);
        var row = await AvroFile.ReadAsync(independent).SingleAsync();
        var tagged = (AvroUnion)row[Field]!;
        await Assert.That(tagged.BranchIndex).IsEqualTo(branch);
        await Assert.That(tagged.Value).IsEqualTo(value);
        if (value is not null)
        {
            await Assert.That(tagged.Value!.GetType()).IsEqualTo(value.GetType());
        }

        const string schema = $$"""{"type":"record","name":"sample","fields":[{"name":"v","type":{{FieldSchema}}}]}""";
        await using var encoded = new MemoryStream();
        await AvroFile.WriteAsync(encoded, schema, Records(new(branch, value)));
        var bytes = encoded.ToArray();
        var actual = bytes.AsSpan(bytes.Length - SyncLength - payload.Length, payload.Length);
        await Assert.That(Convert.ToHexString(actual)).IsEqualTo(hex);
        var countOffset = bytes.Length - SyncLength - payload.Length - ZigzagScale;
        await Assert.That(bytes[countOffset]).IsEqualTo((byte)ZigzagScale);
        await Assert.That(bytes[countOffset + 1]).IsEqualTo((byte)(payload.Length * ZigzagScale));
    }

    /// <summary>Supplies a single tagged record without writer-derived expectations.</summary>
    /// <param name="value">Explicit branch and datum.</param>
    /// <returns>Single record sequence.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Records(AvroUnion value)
    {
        await Task.CompletedTask;
        yield return new Dictionary<string, object?> { [Field] = value };
    }
}
