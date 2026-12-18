// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using System.Text.Json;

namespace ReactiveDB.Tests;

/// <summary>Whole-document stream query checks.</summary>
public sealed class JsonObjectStreamTests
{
    /// <summary>Per-value byte bound.</summary>
    private const int Limit = 1024;

    /// <summary>Repeated segments in the large document regression.</summary>
    private const int Repetitions = 3000;

    /// <summary>Whole-document SQL projection.</summary>
    private const string ObjectsSql = "SELECT * FROM read_json_objects('input')";

    /// <summary>Preserves heterogeneous document values and caller ownership.</summary>
    /// <param name="text">Input.</param>
    /// <param name="reader">SQL reader.</param>
    /// <param name="count">Expected count.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("[{\"v\":\"😀\"},null,1,[2,3],\"é\",true]", "read_json_objects", 6)]
    [Arguments("{}\n{}", "read_json_objects", 2)]
    [Arguments("{\"v\":1}\r\nnull\n", "read_ndjson_objects", 2)]
    [Arguments("[]", "read_json_objects", 0)]
    [Arguments(" \r\n\t", "read_json_objects", 0)]
    [Arguments("1", "read_json_objects", 1)]
    [Arguments("[1,2]", "read_json_objects", 2)]
    [Arguments("[1 ]", "read_json_objects", 1)]
    [Arguments("[{} , {}]", "read_json_objects", 2)]
    [Arguments("[\"x,y\",{\"a\":[1,2]}]", "read_json_objects", 2)]
    [Arguments("{}  \r\n", "read_json_objects", 1)]
    [Arguments("[1\t,2\r,3\n]", "read_json_objects", 3)]
    [Arguments("", "read_ndjson_objects", 0)]
    public async Task Reads(string text, string reader, int count)
    {
        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes(text));
        var rows = await stream.QueryJsonObjectsAsync(Limit, $"SELECT json AS document FROM {reader}('input')", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(count);
        await Assert.That(stream.CanRead).IsTrue();
        foreach (var row in rows)
        {
            using var document = JsonDocument.Parse((string)row["document"]!);
            await Assert.That(document.RootElement.ValueKind).IsNotEqualTo(JsonValueKind.Undefined);
        }
    }

    /// <summary>Applies SQL filtering and protects quoted source text.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Filters()
    {
        await using var stream = new MemoryStream("[{\"v\":1},{\"v\":2}]"u8.ToArray());
        const string sql = "SELECT json_extract_string(json, '$.v') AS value, 'read_json_objects(''input'')' AS literal "
            + "FROM read_json_objects('input') WHERE json_extract_string(json, '$.v') = '2'";
        var rows = await stream.QueryJsonObjectsAsync(Limit, sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["value"]).IsEqualTo("2");
    }

    /// <summary>Rejects malformed framing, oversized records, and invalid UTF-8.</summary>
    /// <param name="text">Input.</param>
    /// <param name="reader">Reader.</param>
    /// <param name="limit">Bound.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("[1,]", "read_json_objects", Limit)]
    [Arguments("[1", "read_json_objects", Limit)]
    [Arguments("[1 2]", "read_json_objects", Limit)]
    [Arguments("[]x", "read_json_objects", Limit)]
    [Arguments("[", "read_json_objects", Limit)]
    [Arguments("[{}", "read_json_objects", Limit)]
    [Arguments("x", "read_json_objects", Limit)]
    [Arguments("{", "read_json_objects", Limit)]
    [Arguments("}", "read_json_objects", Limit)]
    [Arguments("12345", "read_json_objects", 4)]
    [Arguments("\n", "read_ndjson_objects", Limit)]
    [Arguments(" \t\r\n", "read_ndjson_objects", Limit)]
    [Arguments("1 2\n", "read_ndjson_objects", Limit)]
    [Arguments("12345\n", "read_ndjson_objects", 4)]
    public async Task Rejects(string text, string reader, int limit)
    {
        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes(text));
        await Assert.That(async () => await stream.QueryJsonObjectsAsync(limit, $"SELECT * FROM {reader}('input')", CancellationToken.None).ToArrayAsync()).Throws<JsonException>();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Validates API arguments and cancellation.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Validates()
    {
        const string sql = "SELECT * FROM read_json_objects('input')";
        await using var stream = new MemoryStream("{}"u8.ToArray());
        await Assert.That(static () => ((Stream)null!).QueryJsonObjectsAsync(Limit, sql, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => stream.QueryJsonObjectsAsync(Limit, null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => stream.QueryJsonObjectsAsync(0, sql, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => stream.QueryJsonObjectsAsync(Limit, "SELECT * FROM input", CancellationToken.None)).Throws<FormatException>();
        await Assert.That(async () => await stream.QueryJsonObjectsAsync(Limit, sql, new(true)).ToArrayAsync()).Throws<OperationCanceledException>();
        await using var invalid = new MemoryStream([(byte)'"', byte.MaxValue, (byte)'"']);
        await Assert.That(async () => await invalid.QueryJsonObjectsAsync(Limit, sql, CancellationToken.None).ToArrayAsync()).Throws<JsonException>();
    }

    /// <summary>Stopping enumeration early preserves the caller's stream.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task StopsEarly()
    {
        await using var stream = new MemoryStream("{}{}"u8.ToArray());
        await using (var cursor = stream.QueryJsonObjectsAsync(int.MaxValue, ObjectsSql, CancellationToken.None).GetAsyncEnumerator())
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        }

        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Disposes at the final unterminated scalar without advancing again.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task StopsAfterFinalValue()
    {
        await using var stream = new MemoryStream("1"u8.ToArray());
        await using var cursor = stream.QueryJsonObjectsAsync(Limit, ObjectsSql, CancellationToken.None).GetAsyncEnumerator();
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await Assert.That(cursor.Current["json"]).IsEqualTo("1");
    }

    /// <summary>Combines independent cancellation scopes and asynchronous stream reads.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task LinkedCancellation()
    {
        using var first = new CancellationTokenSource();
        using var second = new CancellationTokenSource();
        await using var stream = new JsonLinesDelayedStream();
        await stream.WriteAsync("{}"u8.ToArray(), first.Token);
        stream.Position = 0;
        var values = await new JsonObjectStream(Limit, false).Read(stream, first.Token).ToArrayAsync(second.Token);
        await Assert.That(values.Length).IsEqualTo(1);
        stream.Position = 0;
        await using var cursor = new JsonObjectStream(Limit, false).Read(stream, first.Token).GetAsyncEnumerator(second.Token);
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await second.CancelAsync();
        await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
    }

    /// <summary>Reads a large escaped, nested document through bounded fragmented reads.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task BufferedFragmentedDocument()
    {
        const string segment = """é😀\\\"[{}]""";
        var text = $$"""{"value":"{{string.Concat(Enumerable.Repeat(segment, Repetitions))}}","nested":[{"v":true}]}""";
        var bytes = Encoding.UTF8.GetBytes(text);
        await using var stream = new JsonObjectCountingStream(bytes);
        var rows = await stream.QueryJsonObjectsAsync(bytes.Length, ObjectsSql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["json"]).IsEqualTo(text);
        var expectedReads = ((bytes.Length + JsonObjectCountingStream.FragmentSize - 1) / JsonObjectCountingStream.FragmentSize) + 1;
        await Assert.That(stream.ReadCalls).IsEqualTo(expectedReads);
        await Assert.That(stream.CanRead).IsTrue();
    }
}
