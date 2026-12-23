// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB.Tests;

/// <summary>Checks nested JSON COPY records across output buffers.</summary>
public sealed class CopyNestedLargeTests
{
    /// <summary>Number of exported records.</summary>
    private const int RowCount = 257;

    /// <summary>Identifier of the record with a large payload.</summary>
    private const int LargeId = 128;

    /// <summary>Payload length exceeding 64 KiB.</summary>
    private const int PayloadLength = 70_001;

    /// <summary>Second nested array index.</summary>
    private const int Second = 2;

    /// <summary>Identifier property.</summary>
    private const string Id = "id";

    /// <summary>Nested-array property.</summary>
    private const string Items = "items";

    /// <summary>Payload property.</summary>
    private const string Payload = "payload";

    /// <summary>Ordinary row payload.</summary>
    private const string Small = "small";

    /// <summary>Round-trips many nested records and a large record in both JSON framings.</summary>
    /// <param name="array">Whether to emit an enclosing JSON array.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task NestedRowsRoundTripWithoutTruncation(bool array)
    {
        using var root = new TransferRoot();
        const string schema = "id INTEGER, items BIGINT[][], payload VARCHAR";
        _ = await root.ExecuteAsync($"CREATE TABLE src ({schema})");
        const string insert = "INSERT INTO src SELECT i, [[i,NULL],[i+1,i+2]], "
            + "CASE WHEN i = 128 THEN repeat('x',70001) ELSE 'small' END FROM range(257) t(i)";
        _ = await root.ExecuteAsync(insert);
        var file = array ? "records.json" : "records.jsonl";
        var options = array ? "(FORMAT json, ARRAY true)" : "(FORMAT json)";
        await Assert.That(await root.ExecuteAsync($"COPY (SELECT * FROM src ORDER BY id) TO '{file}' {options}")).IsEqualTo((long)RowCount);
        var text = await File.ReadAllTextAsync(root.Combine(file));
        await CheckFramingAsync(text, array);

        _ = await root.ExecuteAsync($"CREATE TABLE dst ({schema})");
        await Assert.That(await root.ExecuteAsync($"COPY dst FROM '{file}' (FORMAT json)")).IsEqualTo((long)RowCount);
        const string sql = "SELECT id, items[1][1] AS first, items[1][2] AS missing, items[2][1] AS next, items[2][2] AS last, payload FROM dst ORDER BY id";
        var rows = await root.Database.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        var largePayload = new string('x', PayloadLength);
        for (var index = 0; index < rows.Length; index++)
        {
            var row = rows[index];
            await Assert.That(row[Id]).IsEqualTo(index);
            await Assert.That(row["first"]).IsEqualTo((long)index);
            await Assert.That(row["missing"]).IsNull();
            await Assert.That(row["next"]).IsEqualTo((long)index + 1);
            await Assert.That(row["last"]).IsEqualTo((long)index + Second);
            await Assert.That(row[Payload]).IsEqualTo(index == LargeId ? largePayload : Small);
        }
    }

    /// <summary>Validates the enclosing array or each independent JSONL record.</summary>
    /// <param name="text">Complete exported file.</param>
    /// <param name="array">Expected framing.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckFramingAsync(string text, bool array)
    {
        if (array)
        {
            using var document = JsonDocument.Parse(text);
            await Assert.That(document.RootElement.ValueKind).IsEqualTo(JsonValueKind.Array);
            await Assert.That(document.RootElement.GetArrayLength()).IsEqualTo(RowCount);
            for (var index = 0; index < RowCount; index++)
            {
                await CheckJsonRowAsync(document.RootElement[index], index);
            }

            return;
        }

        var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        await Assert.That(lines.Length).IsEqualTo(RowCount);
        for (var index = 0; index < lines.Length; index++)
        {
            using var document = JsonDocument.Parse(lines[index]);
            await CheckJsonRowAsync(document.RootElement, index);
        }
    }

    /// <summary>Checks one parsed record and the boundaries of each nested list.</summary>
    /// <param name="row">JSON record.</param>
    /// <param name="index">Expected identifier.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckJsonRowAsync(JsonElement row, int index)
    {
        var items = row.GetProperty(Items);
        await Assert.That(row.GetProperty(Id).GetInt32()).IsEqualTo(index);
        await Assert.That(items.GetArrayLength()).IsEqualTo(Second);
        await Assert.That(items[0].GetArrayLength()).IsEqualTo(Second);
        await Assert.That(items[0][0].GetInt64()).IsEqualTo((long)index);
        await Assert.That(items[0][1].ValueKind).IsEqualTo(JsonValueKind.Null);
        await Assert.That(items[1].GetArrayLength()).IsEqualTo(Second);
        await Assert.That(items[1][0].GetInt64()).IsEqualTo((long)index + 1);
        await Assert.That(items[1][1].GetInt64()).IsEqualTo((long)index + Second);
        var payload = row.GetProperty(Payload).GetString();
        await Assert.That(payload).IsEqualTo(index == LargeId ? new string('x', PayloadLength) : Small);
    }
}
