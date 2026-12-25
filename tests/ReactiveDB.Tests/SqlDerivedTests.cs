// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises derived tables over mapped asynchronous streams.</summary>
public sealed class SqlDerivedTests
{
    /// <summary>The second input value.</summary>
    private const int Two = 2;

    /// <summary>The third input value.</summary>
    private const int Three = 3;

    /// <summary>Maps stream values to SQL columns.</summary>
    private static readonly IReadOnlyDictionary<string, Func<int, object?>> Columns = new Dictionary<string, Func<int, object?>>
    {
        ["Value"] = static value => value,
        ["Text"] = static value => value == Two ? "it's (inside)" : "outside",
    };

    /// <summary>Bounds recursive binding before consuming any input.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task DepthLimit()
    {
        const int depth = 65;
        var query = new System.Text.StringBuilder();
        for (var index = 0; index < depth; index++)
        {
            _ = query.Append("SELECT * FROM (");
        }

        _ = query.Append("SELECT Value FROM numbers").Append(')', depth);
        await Assert.That(() => Rows().QuerySql(query.ToString(), Columns)).Throws<FormatException>();
    }

    /// <summary>Separates generated input names from user columns and inherited names.</summary>
    /// <param name="sql">Query containing a potentially conflicting name.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("SELECT __derived_0 FROM (SELECT Value AS __derived_0 FROM numbers)")]
    [Arguments("WITH __derived_1 AS (SELECT Value FROM numbers) SELECT Value FROM (SELECT Value FROM numbers)")]
    [Arguments("SELECT Value FROM (SELECT Value, Text FROM numbers WHERE Value IN (1,2,3)) WHERE Text = 'FROM (' OR Value > 0")]
    public async Task GeneratedNames(string sql)
    {
        var rows = await Rows().QuerySql(sql, Columns).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Three);
    }

    /// <summary>Keeps the clauses of a nested query that ends with a line break.</summary>
    /// <param name="sql">Query on several lines.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("SELECT * FROM (\nSELECT Value FROM numbers\n) AS result")]
    [Arguments("SELECT * FROM (\r\nSELECT Value FROM numbers WHERE Value > 0\r\n) AS result")]
    [Arguments("WITH result AS (\nSELECT Value FROM numbers\n) SELECT Value FROM result")]
    [Arguments("SELECT Value FROM numbers WHERE Value IN (\nSELECT Value FROM numbers\n)\n")]
    public async Task LineBreaksEndQueries(string sql)
    {
        var rows = await Rows().QuerySql(sql, Columns).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Three);
        await Assert.That(rows[^1]["Value"]).IsEqualTo(Two);
    }

    /// <summary>Applies outer clauses to the inner projection for each supported alias form.</summary>
    /// <param name="alias">Optional derived table alias.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("")]
    [Arguments(" AS derived")]
    [Arguments(" derived")]
    public async Task DerivedTableSupportsAliases(string alias)
    {
        var rows = await Rows().QuerySql($"SELECT item FROM (SELECT Value AS item FROM numbers WHERE Value >= 2) {alias} WHERE item < 3 ORDER BY item", Columns).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["item"]).IsEqualTo(Two);
        await Assert.That(rows[0].Count).IsEqualTo(1);
    }

    /// <summary>Evaluates nested derived tables with independently projected names.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task NestedDerivedTablesUseInnerProjection()
    {
        const string sql = "SELECT renamed FROM (SELECT item AS renamed FROM (SELECT Value AS item FROM numbers WHERE Value > 1) AS first) AS second WHERE renamed = 3";
        var rows = await Rows().QuerySql(sql, Columns).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["renamed"]).IsEqualTo(Three);
    }

    /// <summary>Retains multiplicity and first-operand column names in an inner set operation.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task DerivedTableAcceptsInnerSetOperation()
    {
        const string sql = "SELECT item FROM (SELECT Value AS item FROM numbers WHERE Value = 2 UNION ALL SELECT Value AS other FROM numbers WHERE Value = 2) AS combined";
        var rows = await Rows().QuerySql(sql, Columns).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Two);
        await Assert.That(rows[0]["item"]).IsEqualTo(Two);
        await Assert.That(rows[1]["item"]).IsEqualTo(Two);
    }

    /// <summary>Ignores parentheses and escaped quotes within string literals while finding the closing parenthesis.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task DerivedTableHandlesQuotedParentheses()
    {
        const string sql = "SELECT Value FROM (SELECT Value FROM numbers WHERE Text = 'it''s (inside)') AS selected WHERE Value = 2";
        var rows = await Rows().QuerySql(sql, Columns).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["Value"]).IsEqualTo(Two);
    }

    /// <summary>Rejects malformed derived table syntax.</summary>
    /// <param name="sql">Malformed query.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("WITH bad AS SELECT Value FROM numbers")]
    [Arguments("WITH a AS (SELECT Value FROM numbers), A AS (SELECT Value FROM numbers) SELECT * FROM a")]
    [Arguments("WITH a(x,y) AS (SELECT Value FROM numbers) SELECT * FROM a")]
    [Arguments("WITH a(x,X) AS (SELECT Value, Text FROM numbers) SELECT * FROM a")]
    [Arguments("SELECT Value FROM (SELECT Value FROM numbers")]
    [Arguments("SELECT Value FROM (SELECT Value FROM numbers)) AS extra")]
    [Arguments("SELECT Value FROM () AS empty")]
    [Arguments("SELECT Value FROM (SELECT Value FROM numbers) AS")]
    public async Task MalformedDerivedTableThrows(string sql) =>
        await Assert.That(() => Rows().QuerySql(sql, Columns)).Throws<FormatException>();

    /// <summary>Provides three distinct input values.</summary>
    /// <returns>The asynchronous stream.</returns>
    private static async IAsyncEnumerable<int> Rows()
    {
        await Task.CompletedTask;
        yield return 1;
        yield return Three;
        yield return Two;
    }
}
