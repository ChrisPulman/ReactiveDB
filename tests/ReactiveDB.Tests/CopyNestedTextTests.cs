// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB.Tests;

/// <summary>Checks nested JSON COPY text escaping, canonical temporal strings and null distinctions.</summary>
public sealed class CopyNestedTextTests
{
    /// <summary>Nested source and destination schema.</summary>
    private const string Schema = "id INTEGER, payload STRUCT(text VARCHAR, literal VARCHAR, absent VARCHAR, day DATE, stamp TIMESTAMP)";

    /// <summary>Decoded Unicode and escaped fixture text.</summary>
    private const string Text = "雪 😀 \"quoted\" \\ path\nline\ttab";

    /// <summary>Copies nested text through array and newline JSON without changing decoded characters.</summary>
    /// <param name="array">Whether the output is a JSON array.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task NestedTextAndTemporalValuesRoundTrip(bool array)
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync($"CREATE TABLE src ({Schema})");
        _ = await root.ExecuteAsync("INSERT INTO src VALUES (1, STRUCT_PACK(text := '雪 😀 \"quoted\" \\ path' || chr(10) || 'line' || chr(9) || 'tab',"
            + " literal := 'null', absent := NULL, day := DATE '2024-02-29', stamp := TIMESTAMP '2024-02-29 12:34:56.123456'))");
        var options = array ? "(FORMAT JSON, ARRAY)" : "(FORMAT JSON)";
        _ = await root.ExecuteAsync($"COPY src TO 'nested.json' {options}");
        var json = await File.ReadAllTextAsync(root.Combine("nested.json"));
        using var document = JsonDocument.Parse(json);
        var record = array ? document.RootElement[0] : document.RootElement;
        var payload = record.GetProperty("payload");
        await Assert.That(payload.GetProperty("text").GetString()).IsEqualTo(Text);
        await Assert.That(payload.GetProperty("literal").GetString()).IsEqualTo("null");
        await Assert.That(payload.GetProperty("absent").ValueKind).IsEqualTo(JsonValueKind.Null);
        var canonical = await root.Database.Current.QuerySql(
            "SELECT payload.day::VARCHAR AS day, payload.stamp::VARCHAR AS stamp FROM src",
            CancellationToken.None).SingleAsync();
        await Assert.That(payload.GetProperty("day").GetString()).IsEqualTo(canonical["day"]);
        await Assert.That(payload.GetProperty("stamp").GetString()).IsEqualTo(canonical["stamp"]);
        _ = await root.ExecuteAsync($"CREATE TABLE dst ({Schema})");
        _ = await root.ExecuteAsync("COPY dst FROM 'nested.json' (FORMAT JSON)");
        var source = await TransferRoot.RowsAsync(root.Database.Current, "SELECT payload.text, payload.literal, payload.absent, payload.day, payload.stamp FROM src");
        var restored = await TransferRoot.RowsAsync(root.Database.Current, "SELECT payload.text, payload.literal, payload.absent, payload.day, payload.stamp FROM dst");
        await Assert.That(restored).IsEquivalentTo(source);
    }
}
