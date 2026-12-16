// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks qualified columns and source aliases.</summary>
public sealed class SqlTableAliasTests
{
    /// <summary>Expected generated values in descending order.</summary>
    private static readonly long[] Descending = [3, 2, 1];

    /// <summary>Expected identifier values from literal inputs.</summary>
    private static readonly int[] Identifiers = [1, 2];

    /// <summary>Resolves qualified source expressions and removes the qualifier from output names.</summary>
    /// <param name="alias">Alias syntax following the source.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("AS numbers")]
    [Arguments("numbers")]
    public async Task QualifiedSeriesExpressionsUseAlias(string alias)
    {
        const int multiplier = 2;
        var sql = $"SELECT numbers.i, numbers.i * 2 AS doubled FROM range(4) {alias}(i) WHERE numbers.i > 0 ORDER BY numbers.i DESC";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Descending.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["i"]).IsEqualTo(Descending[index]);
            await Assert.That(rows[index]["doubled"]).IsEqualTo(Descending[index] * multiplier);
        }
    }

    /// <summary>Expands a qualified wildcard in source column order.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task DerivedWildcardPreservesColumnNames()
    {
        const string sql = "SELECT item.* FROM (VALUES (1, 'a'), (2, 'b')) AS item(id, label) ORDER BY item.id";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Identifiers.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index].Count).IsEqualTo(Identifiers.Length);
            await Assert.That(rows[index]["id"]).IsEqualTo(Identifiers[index]);
        }

        await Assert.That(rows[0]["label"]).IsEqualTo("a");
        await Assert.That(rows[1]["label"]).IsEqualTo("b");
    }

    /// <summary>Resolves aliases in each common table expression query scope.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task CommonTableExpressionHasItsOwnQualifier()
    {
        const string sql = "WITH src AS (SELECT input.i FROM range(4) input(i) WHERE input.i > 0)"
            + " SELECT s.i AS item FROM src AS s WHERE s.i < 3 ORDER BY s.i DESC";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Identifiers.Length);
        await Assert.That(rows[0]["item"]).IsEqualTo(Descending[1]);
        await Assert.That(rows[1]["item"]).IsEqualTo(Descending[2]);
    }

    /// <summary>Rejects unknown qualifiers and references to hidden source names.</summary>
    /// <param name="sql">Invalid qualified query.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("SELECT unknown.i FROM range(2) AS t(i)")]
    [Arguments("SELECT range.i FROM range(2) AS t(i)")]
    [Arguments("SELECT t.missing FROM range(2) AS t(i)")]
    public async Task InvalidQualifierFails(string sql) =>
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<ArgumentException>();
}
