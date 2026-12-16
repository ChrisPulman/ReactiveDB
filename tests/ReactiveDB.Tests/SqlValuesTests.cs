// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises SQL VALUES queries against an empty database.</summary>
public sealed class SqlValuesTests
{
    /// <summary>The second row value and expected row count.</summary>
    private const int Two = 2;

    /// <summary>The fractional literal expected from the query.</summary>
    private const decimal Fraction = 1.25M;

    /// <summary>Produces default column names and preserves row values including null.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task StandaloneValuesReturnsRowsWithDefaultNames()
    {
        const string sql = "VALUES (1, 'a'), (2, NULL)";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Two);
        await Assert.That(rows[0].Count).IsEqualTo(Two);
        await Assert.That(rows[0]["col0"]).IsEqualTo(1);
        await Assert.That(rows[0]["col1"]).IsEqualTo("a");
        await Assert.That(rows[1]["col0"]).IsEqualTo(Two);
        await Assert.That(rows[1]["col1"]).IsNull();
    }

    /// <summary>Exposes a derived VALUES table through its declared column names.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task DerivedValuesUsesColumnAliases()
    {
        const string sql = "SELECT id, name FROM (VALUES (1, 'a'), (2, NULL)) AS t(id, name) ORDER BY id";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Two);
        await Assert.That(rows[0]["id"]).IsEqualTo(1);
        await Assert.That(rows[0]["name"]).IsEqualTo("a");
        await Assert.That(rows[1]["id"]).IsEqualTo(Two);
        await Assert.That(rows[1]["name"]).IsNull();
    }

    /// <summary>Uses VALUES as the body of a common table expression.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task CommonTableExpressionUsesValues()
    {
        const string sql = "WITH t(id, name) AS (VALUES (1, 'a'), (2, NULL)) SELECT id, name FROM t ORDER BY id";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Two);
        await Assert.That(rows[0]["id"]).IsEqualTo(1);
        await Assert.That(rows[0]["name"]).IsEqualTo("a");
        await Assert.That(rows[1]["id"]).IsEqualTo(Two);
        await Assert.That(rows[1]["name"]).IsNull();
    }

    /// <summary>Decodes escaped quotes and retains the intended numeric literal types.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ValuesParsesStringAndNumericLiterals()
    {
        const string sql = "VALUES ('it''s fine', 1, 1.25)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["col0"]).IsEqualTo("it's fine");
        await Assert.That(row["col1"]).IsEqualTo(1);
        await Assert.That(row["col1"]!.GetType()).IsEqualTo(typeof(int));
        await Assert.That(row["col2"]).IsEqualTo(Fraction);
        await Assert.That(row["col2"]!.GetType()).IsEqualTo(typeof(decimal));
    }

    /// <summary>Rejects inconsistent row widths and malformed VALUES syntax.</summary>
    /// <param name="sql">The malformed query.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("VALUES (1, 2), (3)")]
    [Arguments("VALUES (1), (2, 3)")]
    [Arguments("VALUES (1,)")]
    [Arguments("VALUES (1")]
    [Arguments("VALUES (1),")]
    [Arguments("VALUES ('unterminated)")]
    public async Task InvalidValuesThrowsFormatException(string sql) =>
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).CountAsync()).Throws<FormatException>();
}
