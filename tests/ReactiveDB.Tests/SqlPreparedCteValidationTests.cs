// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks read-only validation across prepared WITH scopes and headings.</summary>
public sealed class SqlPreparedCteValidationTests
{
    /// <summary>Second positional parameter value.</summary>
    private const int SecondParameter = 2;

    /// <summary>Definition bodies must be queries and only an outer insertion can write.</summary>
    /// <param name="sql">Rejected statement.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("WITH c AS (DELETE FROM items WHERE id = ?) SELECT * FROM c")]
    [Arguments("WITH c AS (INSERT INTO items VALUES (?)) SELECT * FROM c")]
    [Arguments("WITH c AS (UPDATE items SET id = ?) SELECT * FROM c")]
    [Arguments("WITH c AS (CREATE TABLE x (id INTEGER)) SELECT ?")]
    [Arguments("WITH c AS (SELECT ?) DELETE FROM items")]
    [Arguments("WITH c AS (SELECT ?)")]
    [Arguments("WITH c AS () SELECT ?")]
    [Arguments("WITH c SELECT ?")]
    [Arguments("WITH c AS (SELECT ?), SELECT 1")]
    [Arguments("WITH c AS (SELECT ?), C AS (SELECT 2) SELECT * FROM c")]
    [Arguments("WITH outer_cte AS (WITH inner_cte AS (DELETE FROM items) SELECT ?) SELECT * FROM outer_cte")]
    [Arguments("WITH outer_cte AS (WITH inner_cte AS (SELECT ?) UPDATE items SET id = 1) SELECT * FROM outer_cte")]
    [Arguments("WITH c AS (WITH d AS (SELECT ?) INSERT INTO items SELECT * FROM d) SELECT * FROM c")]
    [Arguments("WITH c AS (SELECTOR ?) SELECT * FROM c")]
    [Arguments("WITH c AS (VALUES_extra (?)) SELECT * FROM c")]
    [Arguments("WITH_extra c AS (SELECT ?) SELECT * FROM c")]
    public async Task RejectsMalformedOrMutatingBodies(string sql) =>
        await Assert.That(() => SqlParameters.Prepare(sql)).Throws<FormatException>();

    /// <summary>Recursive, aliased, materialized and nested headings retain parameter slots.</summary>
    /// <param name="sql">Accepted query template.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("WITH RECURSIVE c(n) AS (SELECT ? UNION ALL SELECT n + 1 FROM c WHERE n < ?) SELECT n FROM c")]
    [Arguments("WITH c(alias) AS (VALUES (?)) SELECT alias FROM c WHERE alias = ?")]
    [Arguments("WITH c AS MATERIALIZED (SELECT ? AS n) SELECT n + ? FROM c")]
    [Arguments("WITH c AS NOT MATERIALIZED (SELECT ? AS n) SELECT n + ? FROM c")]
    [Arguments("WITH c AS (WITH c AS (SELECT ? AS n) SELECT n FROM c) SELECT n + ? FROM c")]
    [Arguments("WITH RECURSIVE outer_cte(n) AS (WITH RECURSIVE inner_cte(v) AS (SELECT ?) SELECT v FROM inner_cte) SELECT n + ? FROM outer_cte")]
    [Arguments("WITH a AS (SELECT ? AS n), b AS (SELECT ? AS n) VALUES (1)")]
    public async Task AcceptsQueryOnlyScopes(string sql)
    {
        var template = SqlParameters.Prepare(sql);
        var bound = template.Bind(1, SecondParameter);
        await Assert.That(bound).IsNotNull();
        await Assert.That(() => template.Bind(1)).Throws<ArgumentException>();
    }

    /// <summary>Headings with aliases execute using values bound through the public API.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExecutesAliasedNestedQuery()
    {
        var database = new Database();
        var template = SqlParameters.Prepare("WITH outer_cte AS (WITH inner_cte AS (SELECT ? AS value) SELECT value FROM inner_cte) SELECT value AS result FROM outer_cte");
        var rows = await template.Bind(1).Query(database.Current, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(Convert.ToInt32(rows[0]["result"])).IsEqualTo(1);
    }
}
