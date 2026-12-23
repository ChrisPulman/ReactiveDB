// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using System.Text.Json;

namespace ReactiveDB.Tests;

/// <summary>Exercises Avro container metadata and schema validation.</summary>
public sealed class AvroSchemaCoverageTests
{
    /// <summary>Minimum valid record schema.</summary>
    private const string EmptyRecord = """{"type":"record","name":"r","fields":[]} """;

    /// <summary>Synchronization marker length.</summary>
    private const int SyncLength = 16;

    /// <summary>Number of entries when a key is duplicated.</summary>
    private const int DuplicateCount = 2;

    /// <summary>Variable integer payload bits.</summary>
    private const int VarintBits = 7;

    /// <summary>Variable integer continuation bit.</summary>
    private const ulong Continuation = 128;

    /// <summary>Variable integer payload mask.</summary>
    private const ulong Mask = 127;

    /// <summary>Zero-filled fixture synchronization marker.</summary>
    private static readonly byte[] Sync = new byte[SyncLength];

    /// <summary>Rejects unsupported roots, invalid fields, malformed unions and duplicate fields.</summary>
    /// <param name="schema">Schema embedded in the container.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("""{"type":"record","name":"r","fields":[{"name":"x","type":["null","null"]}]}""")]
    [Arguments("""{"type":"record","name":"r","fields":[{"name":"x","type":["null",["null","int"]]}]}""")]
    [Arguments("""{"type":"record","name":"r","fields":[{"name":"x","type":"fixed"}]}""")]
    [Arguments("\"int\"")]
    [Arguments("\"unresolved\"")]
    [Arguments("""{"type":"record","name":"r","fields":[{"name":"x","type":"unknown"}]}""")]
    [Arguments("""{"type":"record","name":"r","fields":[{"name":"x","type":{"type":null}}]}""")]
    [Arguments("""{"type":"record","name":"r","fields":[{"name":"x","type":"int"},{"name":"x","type":"long"}]}""")]
    [Arguments("""{"type":"record","name":"r","fields":[{"name":"x","type":[]}]}""")]
    [Arguments("""{"type":"record","name":"r","fields":[{"name":"x","type":{"type":"array","items":"unknown"}}]}""")]
    public async Task RejectsUnsupportedSchemas(string schema)
    {
        await using var stream = Container(schema);
        await Assert.That(async () => await AvroFile.ReadAsync(stream).ToArrayAsync()).Throws<InvalidDataException>();
    }

    /// <summary>Accepts valid singleton and general union schemas without requiring a record block.</summary>
    /// <param name="schema">Valid record schema containing a union.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("""{"type":"record","name":"r","fields":[{"name":"x","type":["null"]}]}""")]
    [Arguments("""{"type":"record","name":"r","fields":[{"name":"x","type":["int","long"]}]}""")]
    public async Task AcceptsGeneralUnionSchemas(string schema)
    {
        await using var stream = Container(schema);
        await Assert.That(await AvroFile.ReadAsync(stream).CountAsync()).IsEqualTo(0);
    }

    /// <summary>Rejects absent or malformed schema metadata.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsMissingAndMalformedSchema()
    {
        await using var missing = Container(null);
        await Assert.That(async () => await AvroFile.ReadAsync(missing).ToArrayAsync()).Throws<InvalidDataException>();
        await using var malformed = Container("{");
        await Assert.That(async () => await AvroFile.ReadAsync(malformed).ToArrayAsync()).Throws<JsonException>();
    }

    /// <summary>Accepts a sized metadata block and rejects duplicate keys or trailing bytes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ChecksMetadataBlocks()
    {
        await using var valid = Header(EmptyRecord, false, true, false);
        var rows = await AvroFile.ReadAsync(valid).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(0);
        await using var duplicate = Header(EmptyRecord, true, false, false);
        await Assert.That(async () => await AvroFile.ReadAsync(duplicate).ToArrayAsync()).Throws<InvalidDataException>();
        await using var extra = Header(EmptyRecord, false, true, true);
        await Assert.That(async () => await AvroFile.ReadAsync(extra).ToArrayAsync()).Throws<InvalidDataException>();
    }

    /// <summary>Builds a container with optional schema and optional single-record payload.</summary>
    /// <param name="schema">Schema JSON, or null to omit the metadata.</param>
    /// <param name="payload">Encoded record payload, or null for no record block.</param>
    /// <returns>Container stream positioned at its start.</returns>
    private static MemoryStream Container(string? schema, byte[]? payload = null)
    {
        var output = Header(schema, false, false, false);
        if (payload is not null)
        {
            output.Position = output.Length;
            WriteLong(output, 1);
            WriteBytes(output, payload);
            output.Write(Sync);
            output.Position = 0;
        }

        return output;
    }

    /// <summary>Creates a container header with configurable metadata encoding.</summary>
    /// <param name="schema">Schema JSON, or null for no entries.</param>
    /// <param name="duplicate">Whether to write a duplicate key.</param>
    /// <param name="sized">Whether the entry block is size-delimited.</param>
    /// <param name="trailing">Whether to append an extra byte inside the sized block.</param>
    /// <returns>Header stream positioned at its start.</returns>
    private static MemoryStream Header(string? schema, bool duplicate, bool sized, bool trailing)
    {
        var output = new MemoryStream();
        output.Write("Obj\u0001"u8);
        if (schema is not null)
        {
            using var entries = new MemoryStream();
            WriteEntry(entries, schema);
            if (duplicate)
            {
                WriteEntry(entries, schema);
            }

            if (trailing)
            {
                entries.WriteByte(0);
            }

            var count = duplicate ? DuplicateCount : 1;
            WriteLong(output, sized ? -count : count);
            if (sized)
            {
                WriteBytes(output, entries.ToArray());
            }
            else
            {
                output.Write(entries.ToArray());
            }
        }

        WriteLong(output, 0);
        output.Write(Sync);
        output.Position = 0;
        return output;
    }

    /// <summary>Writes one schema metadata entry.</summary>
    /// <param name="output">Destination stream.</param>
    /// <param name="schema">Schema JSON.</param>
    private static void WriteEntry(Stream output, string schema)
    {
        WriteBytes(output, "avro.schema"u8);
        WriteBytes(output, Encoding.UTF8.GetBytes(schema));
    }

    /// <summary>Writes a length-prefixed byte sequence.</summary>
    /// <param name="output">Destination stream.</param>
    /// <param name="bytes">Bytes to encode.</param>
    private static void WriteBytes(Stream output, ReadOnlySpan<byte> bytes)
    {
        WriteLong(output, bytes.Length);
        output.Write(bytes);
    }

    /// <summary>Writes a zigzag variable integer.</summary>
    /// <param name="output">Destination stream.</param>
    /// <param name="value">Signed input value.</param>
    private static void WriteLong(Stream output, long value)
    {
        var encoded = (ulong)((value << 1) ^ (value >> 63));
        while (encoded >= Continuation)
        {
            output.WriteByte((byte)((encoded & Mask) | Continuation));
            encoded >>= VarintBits;
        }

        output.WriteByte((byte)encoded);
    }
}
