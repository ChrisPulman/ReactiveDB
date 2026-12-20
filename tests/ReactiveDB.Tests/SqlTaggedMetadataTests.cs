// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks declared tuple and tagged union metadata without stored rows.</summary>
public sealed class SqlTaggedMetadataTests
{
    /// <summary>Metadata field containing the column name.</summary>
    private const string ColumnName = "column_name";

    /// <summary>Metadata field containing the described type.</summary>
    private const string ColumnType = "column_type";

    /// <summary>Alias shared by catalog type queries.</summary>
    private const string DeclaredType = "declared_type";

    /// <summary>Schema with aliases, nested aggregates, and mixed case union labels.</summary>
    private const string Create = "CREATE TABLE tagged (pair TUPLE(INT, TEXT) NOT NULL, choice UNION(Number INT, TextValue TEXT), "
        + "nested TUPLE(UNION(Entry TEXT), INT[])[])";

    /// <summary>Canonical tuple declaration.</summary>
    private const string PairType = "TUPLE(INTEGER, VARCHAR)";

    /// <summary>Canonical union declaration with preserved label spelling.</summary>
    private const string ChoiceType = "UNION(Number INTEGER, TextValue VARCHAR)";

    /// <summary>Canonical nested declaration.</summary>
    private const string NestedType = "TUPLE(UNION(Entry VARCHAR), INTEGER[])[]";

    /// <summary>Describes declared types and nullability before any insertion.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task EmptyTableDescription()
    {
        const int columnCount = 3;
        const int nestedIndex = 2;
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync(Create, token);
        var rows = await db.Current.QuerySql("DESCRIBE tagged", token).ToArrayAsync(token);
        await Assert.That(rows.Length).IsEqualTo(columnCount);
        await Assert.That(rows[0][ColumnName]).IsEqualTo("pair");
        await Assert.That(rows[0][ColumnType]).IsEqualTo(PairType);
        await Assert.That(rows[0]["null"]).IsEqualTo("NO");
        await Assert.That(rows[1][ColumnType]).IsEqualTo(ChoiceType);
        await Assert.That(rows[1]["null"]).IsEqualTo("YES");
        await Assert.That(rows[nestedIndex][ColumnType]).IsEqualTo(NestedType);
        await Assert.That(await db.Current.QuerySql("SELECT * FROM tagged", token).AnyAsync(token)).IsFalse();
    }

    /// <summary>Exposes canonical type names consistently through public catalogs.</summary>
    /// <param name="sql">Catalog query returning ordered type names.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("SELECT type AS declared_type FROM pragma_table_info('tagged') ORDER BY cid")]
    [Arguments("SELECT data_type AS declared_type FROM information_schema.columns WHERE table_name = 'tagged' ORDER BY ordinal_position")]
    public async Task CatalogTypes(string sql)
    {
        const int nestedIndex = 2;
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync(Create, token);
        var rows = await db.Current.QuerySql(sql, token).ToArrayAsync(token);
        await Assert.That(rows[0][DeclaredType]).IsEqualTo(PairType);
        await Assert.That(rows[1][DeclaredType]).IsEqualTo(ChoiceType);
        await Assert.That(rows[nestedIndex][DeclaredType]).IsEqualTo(NestedType);
    }

    /// <summary>Preserves declared types through aliases even when projection produces no rows.</summary>
    /// <param name="query">Projection with aliases and no output rows.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("SELECT t.pair AS tuple_alias, t.choice AS union_alias FROM tagged t WHERE FALSE")]
    [Arguments("SELECT q.p AS tuple_alias, q.u AS union_alias FROM (SELECT pair AS p, choice AS u FROM tagged) q WHERE FALSE")]
    public async Task EmptyProjectionDescription(string query)
    {
        const int columnCount = 2;
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync(Create, token);
        await Assert.That(await db.Current.QuerySql(query, token).AnyAsync(token)).IsFalse();
        var rows = await db.Current.QuerySql($"DESCRIBE {query}", token).ToArrayAsync(token);
        await Assert.That(rows.Length).IsEqualTo(columnCount);
        await Assert.That(rows[0][ColumnName]).IsEqualTo("tuple_alias");
        await Assert.That(rows[0][ColumnType]).IsEqualTo(PairType);
        await Assert.That(rows[1][ColumnName]).IsEqualTo("union_alias");
        await Assert.That(rows[1][ColumnType]).IsEqualTo(ChoiceType);
    }
}
