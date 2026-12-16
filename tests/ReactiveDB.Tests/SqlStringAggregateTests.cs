// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises string reductions and their aliases.</summary>
public sealed class SqlStringAggregateTests
{
    /// <summary>Column containing the joined output.</summary>
    private const string ResultColumn = "result";

    /// <summary>Tests an aggregation alias with its default and explicit delimiters.</summary>
    /// <param name="name">Aggregate function name.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("STRING_AGG")]
    [Arguments("GROUP_CONCAT")]
    [Arguments("LISTAGG")]
    public async Task AliasSupportsDelimiters(string name)
    {
        var sql = $"SELECT {name}(v) AS default_value, {name}(v, ' | ') AS explicit_value FROM (VALUES ('b'), (NULL), ('a'), ('')) t(v)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["default_value"]).IsEqualTo("b,a,");
        await Assert.That(row["explicit_value"]).IsEqualTo("b | a | ");
    }

    /// <summary>Returns null for empty inputs and for groups containing only nulls.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task EmptyAndNullInputs()
    {
        const string sql = "SELECT STRING_AGG(CASE WHEN i > 0 THEN 'x' END) AS null_values,"
            + " STRING_AGG('x') FILTER (FALSE) AS empty_values FROM range(1) t(i)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["null_values"]).IsNull();
        await Assert.That(row["empty_values"]).IsNull();

        var empty = await new Database().Current.QuerySql("SELECT STRING_AGG('x') AS value FROM range(0)", CancellationToken.None).SingleAsync();
        await Assert.That(empty["value"]).IsNull();
    }

    /// <summary>Orders values with a separate key and explicit null placement.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task OrderedStringUsesKeyAndNullPlacement()
    {
        const string sql = "SELECT STRING_AGG(v, '|' ORDER BY rank DESC NULLS FIRST) AS result"
            + " FROM (VALUES ('a', 1), ('c', 3), ('b', 2), ('n', NULL), (NULL, 4)) t(v, rank)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row[ResultColumn]).IsEqualTo("n|c|b|a");
    }

    /// <summary>Deduplicates values before concatenation and orders the remaining values.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task DistinctAndOrderedValues()
    {
        const string sql = "SELECT STRING_AGG(DISTINCT v, '/' ORDER BY v DESC) AS result"
            + " FROM (VALUES ('b'), ('a'), ('b'), (NULL), ('c')) t(v)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row[ResultColumn]).IsEqualTo("c/b/a");
    }

    /// <summary>Applies a filter to each group independently and keeps groups with no matches.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task GroupedFilterAndOrdering()
    {
        const int twoGroups = 2;
        const string sql = "SELECT g, GROUP_CONCAT(v, '-' ORDER BY v) FILTER (WHERE include = TRUE) AS result"
            + " FROM (VALUES ('a', 'z', TRUE), ('a', 'b', TRUE), ('a', 'q', FALSE), ('b', 'x', FALSE)) t(g, v, include)"
            + " GROUP BY g ORDER BY g";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(twoGroups);
        await Assert.That(rows[0]["g"]).IsEqualTo("a");
        await Assert.That(rows[0][ResultColumn]).IsEqualTo("b-z");
        await Assert.That(rows[1]["g"]).IsEqualTo("b");
        await Assert.That(rows[1][ResultColumn]).IsNull();
    }
}
