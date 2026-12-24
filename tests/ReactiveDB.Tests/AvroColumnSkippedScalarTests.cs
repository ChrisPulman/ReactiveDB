// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks excluded scalar fields remain validated during indexed projection.</summary>
public sealed class AvroColumnSkippedScalarTests
{
    /// <summary>Last byte of the example pair.</summary>
    private const byte SecondByte = 2;

    /// <summary>Trailing object-container synchronization marker width.</summary>
    private const int SyncLength = 16;

    /// <summary>Zigzag scale for small positive payload lengths.</summary>
    private const int ZigzagScale = 2;

    /// <summary>Rejects malformed skipped fixed, bytes, Boolean, enum and integer datums.</summary>
    /// <param name="kind">Fixture scalar kind.</param>
    /// <param name="hex">Malformed payload including a valid leading keep field.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("fixed", "0001")]
    [Arguments("bytes", "0001")]
    [Arguments("bytes", "000A01")]
    [Arguments("boolean", "0002")]
    [Arguments("enum", "0004")]
    [Arguments("enum", "0001")]
    [Arguments("int", "008080808010")]
    public async Task ProjectionRejectsMalformedExcludedScalar(string kind, string hex)
    {
        var (type, value) = Scalar(kind);
        var schema = $$"""{"type":"record","name":"Data","fields":[{"name":"keep","type":"int"},{"name":"discard","type":{{type}}}]}""";
        await using var original = new MemoryStream();
        await AvroFile.WriteAsync(original, schema, Rows(value));
        original.Position = 0;
        var originalIndex = await AvroFile.ReadIndexAsync(original);
        var block = originalIndex.Blocks[0];
        var payload = Convert.FromHexString(hex);
        var bytes = original.ToArray();
        var lengthOffset = checked((int)block.PayloadOffset - 1);
        byte[] malformed =
        [
            .. bytes.AsSpan(0, lengthOffset),
            (byte)(payload.Length * ZigzagScale),
            .. payload,
            .. bytes.AsSpan(bytes.Length - SyncLength),
        ];
        await using var source = new MemoryStream(malformed);
        var index = await AvroFile.ReadIndexAsync(source);
        var records = AvroFile.ReadColumnsAsync(source, index, ["keep"]);
        if (kind == "fixed" || (kind == "bytes" && hex == "000A01"))
        {
            await Assert.That(async () => await records.ToArrayAsync()).Throws<EndOfStreamException>();
        }
        else
        {
            await Assert.That(async () => await records.ToArrayAsync()).Throws<InvalidDataException>();
        }

        await Assert.That(source.CanRead).IsTrue();
    }

    /// <summary>Supplies a valid scalar schema and physical value for envelope construction.</summary>
    /// <param name="kind">Scalar fixture kind.</param>
    /// <returns>Raw JSON field type and valid datum.</returns>
    /// <exception cref="ArgumentException">The fixture kind is unknown.</exception>
    private static (string Type, object Value) Scalar(string kind) => kind switch
    {
        "fixed" => ("{\"type\":\"fixed\",\"name\":\"Pair\",\"size\":2}", new byte[] { 1, SecondByte }),
        "bytes" => ("\"bytes\"", new byte[] { 1, SecondByte }),
        "boolean" => ("\"boolean\"", true),
        "enum" => ("{\"type\":\"enum\",\"name\":\"Choice\",\"symbols\":[\"A\",\"B\"]}", "A"),
        "int" => ("\"int\"", 1),
        _ => throw new ArgumentException("Unknown scalar fixture.", nameof(kind)),
    };

    /// <summary>Provides one valid root record before its payload is independently replaced.</summary>
    /// <param name="value">Scalar to exclude from the projection.</param>
    /// <returns>One physical record.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Rows(object value)
    {
        await Task.CompletedTask;
        yield return new Dictionary<string, object?> { ["keep"] = 0, ["discard"] = value };
    }
}
