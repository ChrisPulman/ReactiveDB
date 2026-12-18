// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies equivalent source spellings and empty result schemas.</summary>
public sealed class SqlSourceFormTests
{
    /// <summary>The description field containing the column name.</summary>
    private const string ColumnName = "column_name";

    /// <summary>The description field containing the column type.</summary>
    private const string ColumnType = "column_type";

    /// <summary>The expected second value and field count.</summary>
    private const int Two = 2;

    /// <summary>The expected third value.</summary>
    private const int Three = 3;

    /// <summary>All source spellings retain the declared column types when no rows match.</summary>
    /// <param name="query">The source spelling.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT * FROM empty_forms WHERE FALSE")]
    [Arguments("FROM empty_forms SELECT * WHERE FALSE")]
    [Arguments("FROM empty_forms WHERE FALSE")]
    public async Task EmptySourceSchema(string query)
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE empty_forms (id INTEGER, label VARCHAR)", token);
        await Assert.That(await db.Current.QuerySql(query, token).ToArrayAsync(token)).IsEmpty();
        var fields = await db.Current.QuerySql($"DESCRIBE {query}", token).ToArrayAsync(token);
        await Assert.That(fields.Length).IsEqualTo(Two);
        await Assert.That(fields[0][ColumnName]).IsEqualTo("id");
        await Assert.That(fields[0][ColumnType]).IsEqualTo("INTEGER");
        await Assert.That(fields[1][ColumnName]).IsEqualTo("label");
        await Assert.That(fields[1][ColumnType]).IsEqualTo("VARCHAR");
    }

    /// <summary>The three source forms produce the expected rows from the same input.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SourceFormsProduceRows()
    {
        const string selectFirst = "SELECT a + 1 AS b FROM (VALUES (1),(2)) t(a) ORDER BY b";
        const string fromFirst = "FROM (VALUES (1),(2)) t(a) SELECT a + 1 AS b ORDER BY b";
        const string implicitProjection = "FROM (VALUES (1),(2)) t(a) ORDER BY a";
        await GroupingAssertions.CheckAsync(selectFirst, [[Two], [Three]]);
        await GroupingAssertions.CheckAsync(fromFirst, [[Two], [Three]]);
        await GroupingAssertions.CheckAsync(implicitProjection, [[1], [Two]]);
    }

    /// <summary>A filtered implicit row retains the projected integer column metadata.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptySourceFreeSchema()
    {
        const string query = "SELECT 42 AS answer WHERE FALSE";
        var snapshot = new Database().Current;
        var token = CancellationToken.None;
        await Assert.That(await snapshot.QuerySql(query, token).ToArrayAsync(token)).IsEmpty();
        var field = await snapshot.QuerySql($"DESCRIBE {query}", token).SingleAsync(token);
        await Assert.That(field[ColumnName]).IsEqualTo("answer");
        await Assert.That(field[ColumnType]).IsEqualTo("INTEGER");
    }
}
