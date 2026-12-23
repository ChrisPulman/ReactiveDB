// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB.Tests;

/// <summary>Checks JSON COPY for maps and nested map values.</summary>
public sealed class CopyNestedMapTests
{
    /// <summary>Number of round-tripped rows.</summary>
    private const long RowCount = 3;

    /// <summary>Schema shared by source and destination.</summary>
    private const string Schema = "id INTEGER, s MAP(VARCHAR, INTEGER), n MAP(INTEGER, STRUCT(label VARCHAR, amount INTEGER))";

    /// <summary>Writes ordered JSON objects and reads their typed keys and nested values back.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RoundTripsMaps()
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync($"CREATE TABLE src ({Schema})");
        _ = await root.ExecuteAsync("INSERT INTO src VALUES "
            + "(1, MAP(['z','A','a'],[3,1,2]), MAP([2,1],[STRUCT_PACK(label := 'two', amount := 2), STRUCT_PACK(label := 'one', amount := 1)])), "
            + "(2, CAST(MAP() AS MAP(VARCHAR, INTEGER)), CAST(MAP() AS MAP(INTEGER, STRUCT(label VARCHAR, amount INTEGER)))), "
            + "(3, NULL, NULL)");
        await Assert.That(await root.ExecuteAsync("COPY (SELECT * FROM src ORDER BY id) TO 'maps.json' (ARRAY true)")).IsEqualTo(RowCount);
        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(root.Combine("maps.json")));
        var records = document.RootElement;
        await Assert.That(records.GetArrayLength()).IsEqualTo((int)RowCount);
        await CheckNamesAsync(records[0].GetProperty("s"), ["z", "A", "a"]);
        await CheckNamesAsync(records[0].GetProperty("n"), ["2", "1"]);
        await Assert.That(records[0].GetProperty("n").GetProperty("2").GetProperty("label").GetString()).IsEqualTo("two");
        await CheckNamesAsync(records[1].GetProperty("s"), []);
        await CheckNamesAsync(records[1].GetProperty("n"), []);
        await Assert.That(records[2].GetProperty("s").ValueKind).IsEqualTo(JsonValueKind.Null);
        await Assert.That(records[2].GetProperty("n").ValueKind).IsEqualTo(JsonValueKind.Null);

        _ = await root.ExecuteAsync($"CREATE TABLE dst ({Schema})");
        await Assert.That(await root.ExecuteAsync("COPY dst FROM 'maps.json'")).IsEqualTo(RowCount);
        const string query = "SELECT map_extract_value(s,'A') AS upper_value, map_extract_value(s,'a') AS lower_value, "
            + "map_extract_value(n,2)['label'] AS label, map_extract_value(n,1)['amount'] AS amount, "
            + "cardinality(s) AS count_s, cardinality(n) AS count_n FROM dst ORDER BY id";
        var rows = await root.Database.Current.QuerySql(query, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo((int)RowCount);
        await Assert.That(rows[0]["upper_value"]).IsEqualTo(1);
        const int two = 2;
        await Assert.That(rows[0]["lower_value"]).IsEqualTo(two);
        await Assert.That(rows[0]["label"]).IsEqualTo("two");
        await Assert.That(rows[0]["amount"]).IsEqualTo(1);
        await Assert.That(rows[1]["count_s"]).IsEqualTo(0L);
        await Assert.That(rows[1]["count_n"]).IsEqualTo(0L);
        await Assert.That(rows[2]["count_s"]).IsNull();
        await Assert.That(rows[2]["count_n"]).IsNull();
    }

    /// <summary>Rejects non-object maps and duplicate ordinal property names.</summary>
    /// <param name="json">Invalid JSON row.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("{\"m\":[]}")]
    [Arguments("{\"m\":42}")]
    [Arguments("{\"m\":{\"x\":1,\"x\":2}}")]
    public async Task RejectsInvalidMaps(string json)
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine("bad.json"), json);
        _ = await root.ExecuteAsync("CREATE TABLE dst (m MAP(VARCHAR, INTEGER))");
        await Assert.That(async () => await root.ExecuteAsync("COPY dst FROM 'bad.json'")).Throws<FormatException>();
    }

    /// <summary>Checks JSON object property names and their order without boxing the enumerator.</summary>
    /// <param name="element">JSON object.</param>
    /// <param name="names">Expected property names.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task CheckNamesAsync(JsonElement element, string[] names)
    {
        var enumerator = element.EnumerateObject();
        foreach (var name in names)
        {
            await Assert.That(enumerator.MoveNext()).IsTrue();
            await Assert.That(enumerator.Current.Name).IsEqualTo(name);
        }

        await Assert.That(enumerator.MoveNext()).IsFalse();
    }
}
