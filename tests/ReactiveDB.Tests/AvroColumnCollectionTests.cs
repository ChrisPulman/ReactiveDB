// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks projected skips of independently encoded array and map collection blocks.</summary>
public sealed class AvroColumnCollectionTests
{
    /// <summary>The retained field name.</summary>
    private const string Id = "id";

    /// <summary>The first retained value.</summary>
    private const int FirstId = 42;

    /// <summary>The number of records and items in the fixture.</summary>
    private const int Two = 2;

    /// <summary>The synchronization marker width.</summary>
    private const int SyncLength = 16;

    /// <summary>The variable integer continuation flag.</summary>
    private const ulong Continuation = 128;

    /// <summary>The variable integer payload mask.</summary>
    private const ulong Mask = 127;

    /// <summary>The number of payload bits in one variable integer byte.</summary>
    private const int PayloadBits = 7;

    /// <summary>The nested record shared by array elements and map values.</summary>
    private const string ItemSchema = """
        {"type":"record","name":"Item","fields":[
          {"name":"n","type":"int"},
          {"name":"nested","type":{"type":"map","values":{"type":"array","items":"string"}}}
        ]}
        """;

    /// <summary>Positive, sized negative and mixed repeated blocks preserve the retained value after nested data.</summary>
    /// <param name="map">Whether the skipped collection is a map.</param>
    /// <param name="sized">Whether the first collection block has a negative count and byte size.</param>
    /// <param name="multiple">Whether to split the items across two differently encoded collection blocks.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false, false, false)]
    [Arguments(false, true, false)]
    [Arguments(false, false, true)]
    [Arguments(false, true, true)]
    [Arguments(true, false, false)]
    [Arguments(true, true, false)]
    [Arguments(true, false, true)]
    [Arguments(true, true, true)]
    public async Task NestedCollectionBlocks(bool map, bool sized, bool multiple)
    {
        await using var stream = Open(map, sized, multiple, empty: false);
        await VerifyAsync(stream);
    }

    /// <summary>Empty arrays and maps consume only their terminator before the retained field.</summary>
    /// <param name="map">Whether the skipped collection is a map.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task EmptyCollections(bool map)
    {
        await using var stream = Open(map, sized: false, multiple: false, empty: true);
        await VerifyAsync(stream);
    }

    /// <summary>Checks both excluded-field skipping and logical prefix-record skipping.</summary>
    /// <param name="stream">Independently encoded two-record container.</param>
    /// <returns>Test completion.</returns>
    private static async Task VerifyAsync(Stream stream)
    {
        var index = await AvroFile.ReadIndexAsync(stream, CancellationToken.None);
        var rows = await AvroFile.ReadColumnsAsync(stream, index, [Id], CancellationToken.None).ToArrayAsync(CancellationToken.None);
        await Assert.That(rows.Length).IsEqualTo(Two);
        await Assert.That(rows[0].Count).IsEqualTo(1);
        await Assert.That(rows[0][Id]).IsEqualTo(FirstId);
        await Assert.That(rows[1][Id]).IsEqualTo(FirstId + 1);
        var range = await AvroFile.ReadRangeColumnsLogicalAsync(stream, index, 1, 1, [Id], CancellationToken.None).ToArrayAsync(CancellationToken.None);
        await Assert.That(range.Length).IsEqualTo(1);
        await Assert.That(range[0].Count).IsEqualTo(1);
        await Assert.That(range[0][Id]).IsEqualTo(FirstId + 1);
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Encodes a container whose skipped collection precedes an integer marker in each record.</summary>
    /// <param name="map">Whether to write maps instead of arrays.</param>
    /// <param name="sized">Whether the first collection block includes its byte size.</param>
    /// <param name="multiple">Whether each collection has two blocks.</param>
    /// <param name="empty">Whether collections have no items.</param>
    /// <returns>A caller-owned stream positioned at the container beginning.</returns>
    private static MemoryStream Open(bool map, bool sized, bool multiple, bool empty)
    {
        var collection = map
            ? $$"""{"type":"map","values":{{ItemSchema}}}"""
            : $$"""{"type":"array","items":{{ItemSchema}}}""";
        var schema = $$"""
            {"type":"record","name":"Root","fields":[
              {"name":"skip","type":{{collection}}},{"name":"id","type":"int"}
            ]}
            """;
        using var payload = new MemoryStream();
        for (var row = 0; row < Two; row++)
        {
            if (!empty)
            {
                using var items = new MemoryStream();
                WriteItem(items, map, 1);
                if (multiple)
                {
                    WriteBlock(payload, items.ToArray(), 1, sized);
                    items.SetLength(0);
                    items.Position = 0;
                    WriteItem(items, map, Two);
                    WriteBlock(payload, items.ToArray(), 1, !sized);
                }
                else
                {
                    WriteItem(items, map, Two);
                    WriteBlock(payload, items.ToArray(), Two, sized);
                }
            }

            WriteLong(payload, 0);
            WriteLong(payload, FirstId + row);
        }

        var output = new MemoryStream();
        output.Write("Obj\u0001"u8);
        WriteLong(output, 1);
        WriteText(output, "avro.schema");
        WriteText(output, schema);
        WriteLong(output, 0);
        var sync = new byte[SyncLength];
        output.Write(sync);
        WriteLong(output, Two);
        WriteLong(output, payload.Length);
        payload.Position = 0;
        payload.CopyTo(output);
        output.Write(sync);
        output.Position = 0;
        return output;
    }

    /// <summary>Writes a record containing a nested map of string arrays.</summary>
    /// <param name="output">Collection item buffer.</param>
    /// <param name="map">Whether to prefix a map key.</param>
    /// <param name="value">Record value and map key discriminator.</param>
    private static void WriteItem(Stream output, bool map, int value)
    {
        if (map)
        {
            WriteText(output, value == 1 ? "a" : "b");
        }

        WriteLong(output, value);
        WriteLong(output, 1);
        WriteText(output, "key");
        WriteLong(output, 1);
        WriteText(output, "nested text");
        WriteLong(output, 0);
        WriteLong(output, 0);
    }

    /// <summary>Writes one positive or negative-sized collection block without the collection terminator.</summary>
    /// <param name="output">Record buffer.</param>
    /// <param name="items">Encoded item bytes.</param>
    /// <param name="count">Number of items.</param>
    /// <param name="sized">Whether to emit an explicit byte size.</param>
    private static void WriteBlock(Stream output, byte[] items, int count, bool sized)
    {
        WriteLong(output, sized ? -count : count);
        if (sized)
        {
            WriteLong(output, items.Length);
        }

        output.Write(items);
    }

    /// <summary>Writes an independently length-prefixed UTF-8 string.</summary>
    /// <param name="output">Destination stream.</param>
    /// <param name="value">Text to encode.</param>
    private static void WriteText(Stream output, string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        WriteLong(output, bytes.Length);
        output.Write(bytes);
    }

    /// <summary>Writes a signed zigzag variable-length integer.</summary>
    /// <param name="output">Destination stream.</param>
    /// <param name="value">Signed value.</param>
    private static void WriteLong(Stream output, long value)
    {
        const int signShift = 63;
        var encoded = (ulong)((value << 1) ^ (value >> signShift));
        while (encoded >= Continuation)
        {
            output.WriteByte((byte)((encoded & Mask) | Continuation));
            encoded >>= PayloadBits;
        }

        output.WriteByte((byte)encoded);
    }
}
