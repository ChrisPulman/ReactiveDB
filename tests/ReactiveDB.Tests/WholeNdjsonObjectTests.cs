// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB.Tests;

/// <summary>Checks whole JSON object readers over granted files.</summary>
public sealed class WholeNdjsonObjectTests
{
    /// <summary>Common file name used by invalid input and cancellation tests.</summary>
    private const string InputName = "input.json";

    /// <summary>JSON output column.</summary>
    private const string JsonColumn = "json";

    /// <summary>Only a complete CRLF belongs to the delimiter at the byte limit.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CarriageReturnFraming()
    {
        const string sql = "SELECT json FROM read_ndjson_objects('input')";
        await using var stream = new MemoryStream("1\r\n2\n"u8.ToArray());
        var rows = await stream.QueryJsonObjectsAsync(1, sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0][JsonColumn]).IsEqualTo("1");
        await Assert.That(rows[1][JsonColumn]).IsEqualTo("2");
        await using var partial = new MemoryStream("1\r"u8.ToArray());
        await Assert.That(async () => await partial.QueryJsonObjectsAsync(1, sql, CancellationToken.None).ToArrayAsync()).Throws<JsonException>();
    }

    /// <summary>Preserves record whitespace and links independently supplied scan tokens.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SeparateJsonTokens()
    {
        using var statement = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        await using var input = new MemoryStream("{\r}\r\n"u8.ToArray());
        var data = SqlFileObjects.Read(input, true, statement.Token);
        var row = await data.Rows.SingleAsync(consumer.Token);
        await Assert.That(row[0]).IsEqualTo("{\r}");
    }

    /// <summary>Combines globbed line-delimited values without flattening arrays or nulls.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task GlobPreservesEachLineAndFilename()
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine("part-a.ndjson"), "{\"id\":1}\r\nnull\n");
        await File.WriteAllTextAsync(root.Combine("part-b.ndjson"), "[2,3]\n\"text\"");
        const string sql = "SELECT filename, json FROM read_ndjson_objects('part-*.ndjson', filename=true)";
        var rows = await root.Database.QueryFilesSqlAsync(sql, CancellationToken.None).ToArrayAsync();
        string[] expected = ["part-a.ndjson:{\"id\":1}", "part-a.ndjson:null", "part-b.ndjson:[2,3]", "part-b.ndjson:\"text\""];
        var actual = new string[rows.Length];
        for (var index = 0; index < rows.Length; index++)
        {
            actual[index] = $"{rows[index]["filename"]}:{rows[index][JsonColumn]}";
        }

        await Assert.That(actual).IsEquivalentTo(expected);
    }

    /// <summary>Rejects malformed and truncated values, including invalid line framing.</summary>
    /// <param name="function">File reader function.</param>
    /// <param name="content">Invalid JSON content.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("read_json_objects", "[1,")]
    [Arguments("read_json_objects", "{\"x\":}")]
    [Arguments("read_ndjson_objects", "{\"x\":1}\n{\"x\":")]
    [Arguments("read_ndjson_objects", "1 2\n")]
    [Arguments("read_ndjson_objects", "\n")]
    public async Task InvalidFramingFails(string function, string content)
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine(InputName), content);
        var sql = $"SELECT json FROM {function}('{InputName}')";
        await Assert.That(async () => await root.Database.QueryFilesSqlAsync(sql, CancellationToken.None).ToArrayAsync()).Throws<JsonException>();
    }

    /// <summary>Rejects invalid UTF-8 in each whole-object reader.</summary>
    /// <param name="function">File reader function.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("read_json_objects")]
    [Arguments("read_ndjson_objects")]
    public async Task InvalidUtf8Fails(string function)
    {
        using var root = new TransferRoot();
        await File.WriteAllBytesAsync(root.Combine(InputName), [(byte)'"', byte.MaxValue, (byte)'"']);
        var sql = $"SELECT json FROM {function}('{InputName}')";
        await Assert.That(async () => await root.Database.QueryFilesSqlAsync(sql, CancellationToken.None).ToArrayAsync()).Throws<JsonException>();
    }

    /// <summary>Honors statement and consumer cancellation after a line has been read.</summary>
    /// <param name="cancelStatement">Whether to cancel the statement rather than the consumer.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task CancellationStopsEnumeration(bool cancelStatement)
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine(InputName), "{}\n{}\n");
        using var statement = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        const string sql = "SELECT json FROM read_ndjson_objects('input.json')";
        await using var cursor = root.Database.QueryFilesSqlAsync(sql, statement.Token).GetAsyncEnumerator(consumer.Token);
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await Assert.That(cursor.Current[JsonColumn]).IsEqualTo("{}");
        await (cancelStatement ? statement : consumer).CancelAsync();
        await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
    }
}
