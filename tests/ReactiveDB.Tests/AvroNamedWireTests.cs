// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks named enum and fixed references against independently encoded data.</summary>
public sealed class AvroNamedWireTests
{
    /// <summary>Record defining both names and using them directly and in collections.</summary>
    private const string FieldSchema = """{"type":"record","name":"Named","namespace":"example","fields":[{"name":"choice","type":{"type":"enum","name":"Choice","symbols":["A","B","C"]}},{"name":"digest","type":{"type":"fixed","name":"Digest","size":3}},{"name":"otherChoice","type":"Choice"},{"name":"otherDigest","type":"example.Digest"},{"name":"choices","type":{"type":"array","items":"example.Choice"}},{"name":"digests","type":{"type":"map","values":"Digest"}}]}""";

    /// <summary>Independent encoding of the sample named values and collection blocks.</summary>
    private const string Payload = "02AABBCC0401020304000400020278FF008000";

    /// <summary>The record field containing the fixed map.</summary>
    private const string DigestsName = "digests";

    /// <summary>Number of encoded enum array items.</summary>
    private const int ChoiceCount = 2;

    /// <summary>Container schema wrapping the named record.</summary>
    private const string Schema = $$"""{"type":"record","name":"sample","fields":[{"name":"v","type":{{FieldSchema}}}]}""";

    /// <summary>Reads named definitions and references from an independently encoded payload.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadsNamedValuesAndCollections()
    {
        await using var stream = AvroFixture.Open(FieldSchema, Convert.FromHexString(Payload));
        var row = await AvroFile.ReadAsync(stream, CancellationToken.None).SingleAsync(CancellationToken.None);
        var named = (IReadOnlyDictionary<string, object?>)row["v"]!;
        await Assert.That(named["choice"]).IsEqualTo("B");
        await Assert.That(Convert.ToHexString((byte[])named["digest"]!)).IsEqualTo("AABBCC");
        await Assert.That(named["otherChoice"]).IsEqualTo("C");
        await Assert.That(Convert.ToHexString((byte[])named["otherDigest"]!)).IsEqualTo("010203");
        var choices = (object?[])named["choices"]!;
        await Assert.That(choices.Length).IsEqualTo(ChoiceCount);
        await Assert.That(choices[0]).IsEqualTo("A");
        await Assert.That(choices[1]).IsEqualTo("C");
        var digests = (IReadOnlyDictionary<string, object?>)named[DigestsName]!;
        await Assert.That(digests.Count).IsEqualTo(1);
        await Assert.That(Convert.ToHexString((byte[])digests["x"]!)).IsEqualTo("FF0080");
    }

    /// <summary>Checks the actual uncompressed block against the expected datum bytes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WritesNamedValuesAndCollections()
    {
        IReadOnlyDictionary<string, object?>[] rows = [new Dictionary<string, object?> { ["v"] = Sample() }];
        await using var stream = new MemoryStream();
        await AvroFile.WriteAsync(stream, Schema, rows.ToAsyncEnumerable(), deflate: false, cancellationToken: CancellationToken.None);
        var bytes = stream.ToArray();
        var expected = Convert.FromHexString($"0226{Payload}");
        const int syncLength = 16;
        await Assert.That(Convert.ToHexString(bytes.AsSpan(bytes.Length - syncLength - expected.Length, expected.Length))).IsEqualTo(Convert.ToHexString(expected));
    }

    /// <summary>Rejects an invalid ordinal through a named array item reference.</summary>
    /// <param name="ordinal">Encoded invalid ordinal.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments((byte)1)]
    [Arguments((byte)6)]
    public async Task RejectsInvalidReferencedEnumOrdinal(byte ordinal)
    {
        var payload = Convert.FromHexString(Payload);
        payload[9] = ordinal;
        await using var stream = AvroFixture.Open(FieldSchema, payload);
        await Assert.That(async () => await AvroFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync(CancellationToken.None)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a truncated fixed value through a named map value reference.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsTruncatedReferencedFixed()
    {
        await using var stream = AvroFixture.Open(FieldSchema, Convert.FromHexString("02AABBCC0401020304000400020278FF00"));
        await Assert.That(async () => await AvroFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync(CancellationToken.None)).Throws<EndOfStreamException>();
    }

    /// <summary>Rejects an incorrectly sized fixed value through a named reference.</summary>
    /// <param name="length">Invalid fixed value length.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(2)]
    [Arguments(4)]
    public async Task RejectsInvalidReferencedFixedLength(int length)
    {
        var named = Sample();
        named[DigestsName] = new Dictionary<string, object?> { ["x"] = new byte[length] };
        IReadOnlyDictionary<string, object?>[] rows = [new Dictionary<string, object?> { ["v"] = named }];
        await using var stream = new MemoryStream();
        await Assert.That(async () => await AvroFile.WriteAsync(stream, Schema, rows.ToAsyncEnumerable(), cancellationToken: CancellationToken.None)).Throws<InvalidDataException>();
    }

    /// <summary>Creates a record corresponding to the independent wire datum.</summary>
    /// <returns>The sample record.</returns>
    private static Dictionary<string, object?> Sample() => new()
    {
        ["choice"] = "B",
        ["digest"] = Convert.FromHexString("AABBCC"),
        ["otherChoice"] = "C",
        ["otherDigest"] = Convert.FromHexString("010203"),
        ["choices"] = new object?[] { "A", "C" },
        [DigestsName] = new Dictionary<string, object?> { ["x"] = Convert.FromHexString("FF0080") },
    };
}
