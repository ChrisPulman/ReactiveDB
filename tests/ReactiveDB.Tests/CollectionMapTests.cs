// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks declared result types and values of map collection operations.</summary>
public sealed class CollectionMapTests
{
    /// <summary>A nullable map with a non-default value type.</summary>
    private const string SourceSchema = "CREATE TABLE source (m MAP(VARCHAR, BIGINT))";

    /// <summary>The expected map value.</summary>
    private const long Seven = 7;

    /// <summary>The expected map entry count.</summary>
    private const long Two = 2;

    /// <summary>Preserves operation declarations for empty and entirely null CTAS inputs.</summary>
    /// <param name="expression">Map operation projection.</param>
    /// <param name="expected">Expected SQL declaration.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("map_keys(m)", "VARCHAR[]")]
    [Arguments("map_values(m)", "BIGINT[]")]
    [Arguments("map_entries(m)", "STRUCT(key VARCHAR, value BIGINT)[]")]
    [Arguments("map_extract(m,'a')", "BIGINT[]")]
    [Arguments("element_at(m,'a')", "BIGINT[]")]
    [Arguments("map_extract_value(m,'a')", "BIGINT")]
    [Arguments("cardinality(m)", "BIGINT")]
    [Arguments("map_contains(m,'a')", "BOOLEAN")]
    public async Task EmptyAndNullDeclarations(string expression, string expected)
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync(SourceSchema, token);
        _ = await db.ExecuteSqlAsync($"CREATE TABLE empty_result AS SELECT {expression} AS value FROM source", token);
        var empty = await db.Current.QuerySql("DESCRIBE empty_result", token).SingleAsync();
        await Assert.That(empty["column_type"]).IsEqualTo(expected);
        _ = await db.ExecuteSqlAsync("INSERT INTO source VALUES (NULL)", token);
        _ = await db.ExecuteSqlAsync($"CREATE TABLE null_result AS SELECT {expression} AS value FROM source", token);
        var nullable = await db.Current.QuerySql("DESCRIBE null_result", token).SingleAsync();
        await Assert.That(nullable["column_type"]).IsEqualTo(expected);
        var value = await db.Current.QuerySql("SELECT value FROM null_result", token).SingleAsync();
        await Assert.That(value["value"]).IsNull();
    }

    /// <summary>Metadata propagation preserves insertion order, null values and missing-key semantics.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ValuesAndMissingKeys()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync(SourceSchema, token);
        _ = await db.ExecuteSqlAsync("INSERT INTO source VALUES (MAP(['a','b'],[CAST(7 AS BIGINT),NULL]))", token);
        const string sql = "SELECT map_keys(m)[1] AS key, map_values(m)[1] AS value, "
            + "map_entries(m)[2]['value'] AS nullable, map_extract(m,'a')[1] AS extracted, "
            + "map_extract_value(m,'missing') AS missing, cardinality(m) AS size, "
            + "length(element_at(m,'missing')) AS absent_count FROM source";
        var row = await db.Current.QuerySql(sql, token).SingleAsync();
        await Assert.That(row["key"]).IsEqualTo("a");
        await Assert.That(row["value"]).IsEqualTo(Seven);
        await Assert.That(row["nullable"]).IsNull();
        await Assert.That(row["extracted"]).IsEqualTo(Seven);
        await Assert.That(row["missing"]).IsNull();
        await Assert.That(row["size"]).IsEqualTo(Two);
        await Assert.That(row["absent_count"]).IsEqualTo(0L);
    }
}
