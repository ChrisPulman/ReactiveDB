// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks tagged union declarations through SQL set operations.</summary>
public sealed class TaggedSetTests
{
    /// <summary>Common union declaration with widened shared and appended tags.</summary>
    private const string ExpectedType = "UNION(Number BIGINT, Text VARCHAR, Flag BOOLEAN)";

    /// <summary>First input with integer and text members.</summary>
    private const string Left = "SELECT CAST(union_value(number := 1) AS UNION(Number INTEGER, Text VARCHAR)) AS item";

    /// <summary>Second input with a differently cased shared member and an additional member.</summary>
    private const string Right = "SELECT CAST(union_value(NUMBER := 2) AS UNION(NUMBER BIGINT, Flag BOOLEAN)) AS item";

    /// <summary>The number of rows in a pair.</summary>
    private const int Pair = 2;

    /// <summary>Reconciles member declarations and canonicalizes the active tag in each row.</summary>
    /// <param name="operation">Union-all operation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("UNION ALL")]
    [Arguments("UNION ALL BY NAME")]
    public async Task SharedTagsWiden(string operation)
    {
        var sql = $"SELECT union_tag(item) AS tag, union_extract(item, 'number') AS member FROM ({Left} {operation} {Right}) t";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Pair);
        await Assert.That(rows[0]["tag"]).IsEqualTo("Number");
        await Assert.That(rows[1]["tag"]).IsEqualTo("Number");
        await Assert.That(rows[0]["member"]).IsEqualTo(1L);
        await Assert.That(rows[1]["member"]).IsEqualTo((long)Pair);
    }

    /// <summary>Preserves appended active tags and pads missing columns in a union by name.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ByNamePadsColumnsAndKeepsDistinctTags()
    {
        const string sql = "SELECT union_tag(item) AS tag, union_extract(item, 'flag') AS flag, extra FROM ("
            + "SELECT CAST(union_value(text := 'x') AS UNION(Number INTEGER, Text VARCHAR)) AS item "
            + "UNION ALL BY NAME SELECT 7 AS extra, CAST(union_value(flag := TRUE) AS UNION(NUMBER BIGINT, Flag BOOLEAN)) AS ITEM) t";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Pair);
        await Assert.That(rows[0]["tag"]).IsEqualTo("Text");
        await Assert.That(rows[0]["flag"]).IsNull();
        await Assert.That(rows[0]["extra"]).IsNull();
        await Assert.That(rows[1]["tag"]).IsEqualTo("Flag");
        await Assert.That(rows[1]["flag"] is true).IsTrue();
        const int extra = 7;
        await Assert.That(rows[1]["extra"]).IsEqualTo(extra);
    }

    /// <summary>Infers the merged declaration even when neither operand produces rows.</summary>
    /// <param name="operation">Set operation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("UNION ALL")]
    [Arguments("UNION ALL BY NAME")]
    [Arguments("UNION")]
    [Arguments("INTERSECT")]
    [Arguments("EXCEPT")]
    public async Task EmptyInputSchema(string operation)
    {
        var sql = $"DESCRIBE SELECT item FROM ({Left} WHERE FALSE {operation} {Right} WHERE FALSE) t";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["column_type"]).IsEqualTo(ExpectedType);
    }

    /// <summary>Compares equal active members after numeric widening and tag canonicalization.</summary>
    /// <param name="operation">Set operation.</param>
    /// <param name="count">Expected row count.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("UNION", 1)]
    [Arguments("INTERSECT", 1)]
    [Arguments("EXCEPT", 0)]
    public async Task EqualTagsAcrossSets(string operation, int count)
    {
        var sql = $"{Left} {operation} SELECT CAST(union_value(NUMBER := 1) AS UNION(NUMBER BIGINT, Flag BOOLEAN)) AS item";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(count);
    }
}
