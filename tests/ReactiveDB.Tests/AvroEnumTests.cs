// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises enum schemas, ordinals and writer values.</summary>
public sealed class AvroEnumTests
{
    /// <summary>Field schema with three distinct valid symbols.</summary>
    private const string EnumSchema = """{"type":"enum","name":"choice","symbols":["FIRST","_second","Third3"]}""";

    /// <summary>Record schema containing an enum field.</summary>
    private const string RecordSchema = """{"type":"record","name":"r","fields":[{"name":"v","type":{"type":"enum","name":"choice","symbols":["FIRST","_second","Third3"]}}]}""";

    /// <summary>Reads independently encoded ordinal values.</summary>
    /// <param name="ordinal">Zigzag-encoded ordinal.</param>
    /// <param name="symbol">Expected symbol.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments((byte)0, "FIRST")]
    [Arguments((byte)2, "_second")]
    [Arguments((byte)4, "Third3")]
    public async Task ReadsSymbols(byte ordinal, string symbol)
    {
        await using var stream = AvroFixture.Open(EnumSchema, [ordinal]);
        var rows = await AvroFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync(CancellationToken.None);
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["v"]).IsEqualTo(symbol);
    }

    /// <summary>Round-trips enum symbols with each supported codec.</summary>
    /// <param name="deflate">Whether to compress the data block.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RoundTripsSymbols(bool deflate)
    {
        IReadOnlyDictionary<string, object?>[] input =
        [
            new Dictionary<string, object?> { ["v"] = "FIRST" },
            new Dictionary<string, object?> { ["v"] = "_second" },
            new Dictionary<string, object?> { ["v"] = "Third3" },
        ];
        await using var stream = new MemoryStream();
        await AvroFile.WriteAsync(stream, RecordSchema, input.ToAsyncEnumerable(), deflate, cancellationToken: CancellationToken.None);
        stream.Position = 0;
        var rows = await AvroFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync(CancellationToken.None);
        await Assert.That(rows.Length).IsEqualTo(input.Length);
        for (var index = 0; index < input.Length; index++)
        {
            await Assert.That(rows[index]["v"]).IsEqualTo(input[index]["v"]);
        }
    }

    /// <summary>Rejects missing, empty, duplicate and malformed symbol definitions.</summary>
    /// <param name="schema">Invalid field schema.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("""{"type":"enum","name":"choice","symbols":false}""")]
    [Arguments("""{"type":"enum","name":"choice"}""")]
    [Arguments("""{"type":"enum","name":"choice","symbols":[]}""")]
    [Arguments("""{"type":"enum","name":"choice","symbols":["A","A"]}""")]
    [Arguments("""{"type":"enum","name":"choice","symbols":[""]}""")]
    [Arguments("""{"type":"enum","name":"choice","symbols":["1bad"]}""")]
    [Arguments("""{"type":"enum","name":"choice","symbols":["bad-name"]}""")]
    [Arguments("""{"type":"enum","name":"choice","symbols":[1]}""")]
    public async Task RejectsInvalidSymbols(string schema)
    {
        await using var stream = AvroFixture.Open(schema, [0]);
        await Assert.That(async () => await AvroFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync(CancellationToken.None)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects negative and out-of-range symbol ordinals.</summary>
    /// <param name="ordinal">Zigzag-encoded invalid ordinal.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments((byte)1)]
    [Arguments((byte)6)]
    public async Task RejectsInvalidOrdinal(byte ordinal)
    {
        await using var stream = AvroFixture.Open(EnumSchema, [ordinal]);
        await Assert.That(async () => await AvroFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync(CancellationToken.None)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects undeclared symbols and values of an incorrect CLR type.</summary>
    /// <param name="value">Value to write.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("unknown")]
    [Arguments("first")]
    [Arguments(1)]
    [Arguments(null)]
    public async Task RejectsInvalidWriterValue(object? value)
    {
        IReadOnlyDictionary<string, object?>[] input = [new Dictionary<string, object?> { ["v"] = value }];
        await using var stream = new MemoryStream();
        await Assert.That(async () => await AvroFile.WriteAsync(stream, RecordSchema, input.ToAsyncEnumerable(), cancellationToken: CancellationToken.None)).Throws<InvalidDataException>();
    }
}
