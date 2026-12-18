// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Document annotation compatibility and validation.</summary>
public sealed class ParquetDocumentTests
{
    /// <summary>First BSON fixture document length.</summary>
    private const byte FirstBsonLength = 12;

    /// <summary>Binary physical identifier.</summary>
    private const int Binary = 6;

    /// <summary>Logical metadata field.</summary>
    private const int Logical = 10;

    /// <summary>JSON logical tag.</summary>
    private const int Json = 12;

    /// <summary>BSON logical tag.</summary>
    private const int Bson = 13;

    /// <summary>JSON legacy tag.</summary>
    private const int LegacyJson = 19;

    /// <summary>BSON legacy tag.</summary>
    private const int LegacyBson = 20;

    /// <summary>Preserves JSON text, document nulls and SQL nulls for each annotation form.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task JsonDocuments()
    {
        Dictionary<int, object>[] fields = [Field(Json), new() { [Binary] = LegacyJson }, Field(Json, LegacyJson)];
        foreach (var field in fields)
        {
            object?[] values = ["{\"a\":1}"u8.ToArray(), "{\"a\":1,\"b\":null}"u8.ToArray(), "[1,null,3]"u8.ToArray(), null, "null"u8.ToArray(), " \"é\" "u8.ToArray()];
            await Assert.That(Parquet.ReadDocuments(field, Binary, values)).IsTrue();
            await Assert.That(values[0]).IsEqualTo("{\"a\":1}");
            await Assert.That(values[1]).IsEqualTo("{\"a\":1,\"b\":null}");
            await Assert.That(values[2]).IsEqualTo("[1,null,3]");
            await Assert.That(values[3]).IsNull();
            await Assert.That(values[4]).IsEqualTo("null");
            await Assert.That(values[5]).IsEqualTo(" \"é\" ");
        }

        object?[] routed = ["null"u8.ToArray()];
        Parquet.ReadUuidOrConvert(Field(Json), Binary, 0, routed);
        await Assert.That(routed[0]).IsEqualTo("null");
        await Assert.That(Parquet.ReadDocuments(new(), Binary, [])).IsFalse();
        await Assert.That(Parquet.ReadDocuments(new() { [Logical] = new Dictionary<int, object>() }, Binary, [])).IsFalse();
        await Assert.That(Parquet.ReadDocuments(Field(Json), Binary, [])).IsTrue();
    }

    /// <summary>Binary documents are owned copies with no text conversion.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task BsonDocuments()
    {
        Dictionary<int, object>[] fields = [Field(Bson), new() { [Binary] = LegacyBson }, Field(Bson, LegacyBson)];
        foreach (var field in fields)
        {
            var first = Convert.FromHexString("0C0000001061000100000000");
            var second = Convert.FromHexString("0F000000106100010000000A620000");
            object?[] values = [first, second, null, first];
            await Assert.That(Parquet.ReadDocuments(field, Binary, values)).IsTrue();
            await Assert.That((byte[])values[0]!).IsEquivalentTo(first);
            await Assert.That((byte[])values[1]!).IsEquivalentTo(second);
            await Assert.That(values[2]).IsNull();
            first[0] = 0;
            await Assert.That(((byte[])values[0]!)[0]).IsEqualTo(FirstBsonLength);
            await Assert.That(ReferenceEquals(values[0], values[3])).IsFalse();
        }
    }

    /// <summary>Rejects conflicting tags, malformed unions and invalid values.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task InvalidDocuments()
    {
        await Assert.That(static () => Parquet.ReadDocuments(null!, Binary, [])).Throws<ArgumentNullException>();
        await Assert.That(static () => Parquet.ReadDocuments(new(), Binary, null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => Parquet.ReadDocuments(Field(Json), 1, [])).Throws<FormatException>();
        Dictionary<int, object>[] fields =
        [
            Field(Json, LegacyBson), Field(Bson, LegacyJson), Field(Json, 0), Field(Json, -1),
            Field(1, LegacyJson), new() { [Logical] = 1 }, new() { [Binary] = "bad" },
        ];
        foreach (var field in fields)
        {
            await Assert.That(() => Parquet.ReadDocuments(field, Binary, [])).Throws<FormatException>();
        }

        var union = Field(Json);
        ((Dictionary<int, object>)union[Logical])[Bson] = new Dictionary<int, object>();
        await Assert.That(() => Parquet.ReadDocuments(union, Binary, [])).Throws<FormatException>();
        var payload = Field(Json);
        ((Dictionary<int, object>)payload[Logical])[Json] = new Dictionary<int, object> { [1] = 1 };
        await Assert.That(() => Parquet.ReadDocuments(payload, Binary, [])).Throws<FormatException>();
        ((Dictionary<int, object>)payload[Logical])[Json] = 1;
        await Assert.That(() => Parquet.ReadDocuments(payload, Binary, [])).Throws<FormatException>();
        await Assert.That(static () => Parquet.ReadDocuments(Field(Json), Binary, [1])).Throws<FormatException>();
        foreach (var text in new[] { string.Empty, "{", "null null", "{\"a\":1,}", "/*x*/null" })
        {
            await Assert.That(() => Parquet.ReadDocuments(Field(Json), Binary, [Encoding.UTF8.GetBytes(text)])).Throws<FormatException>();
        }

        await Assert.That(static () => Parquet.ReadDocuments(Field(Json), Binary, [new byte[] { 0xff }])).Throws<FormatException>();
    }

    /// <summary>Creates a document logical union and optional converted tag.</summary>
    /// <param name="tag">Logical union tag.</param>
    /// <param name="converted">Optional legacy tag.</param>
    /// <returns>Schema metadata.</returns>
    private static Dictionary<int, object> Field(int tag, int? converted = null)
    {
        var field = new Dictionary<int, object> { [Logical] = new Dictionary<int, object> { [tag] = new Dictionary<int, object>() } };
        if (converted.HasValue)
        {
            field[Binary] = converted.Value;
        }

        return field;
    }
}
