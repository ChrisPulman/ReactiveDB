// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks grouped JSON aggregate declarations in tables created from queries.</summary>
public sealed class JsonGroupedDeclarationTests
{
    /// <summary>Expected populated row count.</summary>
    private const int RowCount = 2;

    /// <summary>Preserves JSON declarations and values for populated and empty grouped queries.</summary>
    /// <param name="expression">JSON aggregate expression.</param>
    /// <param name="first">First group value.</param>
    /// <param name="second">Second group value.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("json_group_array(v)", "[1]", "[2]")]
    [Arguments("json_group_object(k,v)", "{\"a\":1}", "{\"b\":2}")]
    [Arguments("json_group_structure(j)", "{\"x\":\"UBIGINT\"}", "[\"BOOLEAN\"]")]
    public async Task GroupedCtas_PreservesJsonDeclarationAndValues(string expression, string first, string second)
    {
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("CREATE TABLE source (g INTEGER, k VARCHAR, v INTEGER, j VARCHAR)", token);
        _ = await database.ExecuteSqlAsync("INSERT INTO source VALUES (1,'a',1,'{\"x\":1}'),(2,'b',2,'[true]')", token);
        _ = await database.ExecuteSqlAsync($"CREATE TABLE populated AS SELECT g, {expression} AS result FROM source GROUP BY g", token);
        _ = await database.ExecuteSqlAsync($"CREATE TABLE empty AS SELECT g, {expression} AS result FROM source WHERE FALSE GROUP BY g", token);

        foreach (var table in new[] { "populated", "empty" })
        {
            var schema = await database.Current.QuerySql($"SELECT type FROM pragma_table_info('{table}') WHERE name = 'result'", token).SingleAsync();
            await Assert.That(schema["type"]).IsEqualTo("JSON").Because($"{expression} in {table}");
        }

        var rows = await database.Current.QuerySql("SELECT result FROM populated ORDER BY g", token).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await Assert.That(rows[0]["result"]).IsEqualTo(first);
        await Assert.That(rows[1]["result"]).IsEqualTo(second);
        var empty = await database.Current.QuerySql("SELECT result FROM empty", token).ToArrayAsync();
        await Assert.That(empty.Length).IsEqualTo(0);
    }
}
