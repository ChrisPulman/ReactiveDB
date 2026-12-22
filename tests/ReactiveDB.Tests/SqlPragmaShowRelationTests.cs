// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks the pragma_show_tables table function as a SQL relation.</summary>
public sealed class SqlPragmaShowRelationTests
{
    /// <summary>Create apples.</summary>
    private const string CreateApples = "CREATE TABLE apples (id INTEGER)";

    /// <summary>Create berries.</summary>
    private const string CreateBerries = "CREATE TABLE berries (id INTEGER)";

    /// <summary>Relation count.</summary>
    private const int RelationCount = 3;

    /// <summary>An empty snapshot exposes no table names.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EmptySnapshotReturnsNoRows()
    {
        var snapshot = new Database().Current;
        var rows = await snapshot.QuerySql("SELECT * FROM pragma_show_tables()", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows).IsEmpty();
    }

    /// <summary>The relation lists tables and views with their names.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ListsTablesAndViews()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync(CreateApples, CancellationToken.None);
        _ = await database.ExecuteSqlAsync(CreateBerries, CancellationToken.None);
        _ = await database.ExecuteSqlAsync("CREATE VIEW fruit_view AS SELECT id FROM apples", CancellationToken.None);

        var rows = await database.Current.QuerySql("SELECT * FROM pragma_show_tables()", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RelationCount);
        await Assert.That(string.Join(',', Array.ConvertAll(rows, static row => (string)row["name"]!))).IsEqualTo("apples,berries,fruit_view");
        await Assert.That(Array.TrueForAll(rows, static row => row.Count == 1)).IsTrue();
    }

    /// <summary>Names can be projected, aliased, and filtered as ordinary relation columns.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ProjectionAndFilterUseNameColumn()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync(CreateApples, CancellationToken.None);
        _ = await database.ExecuteSqlAsync(CreateBerries, CancellationToken.None);

        var rows = await database.Current.QuerySql("SELECT name AS relation_name FROM pragma_show_tables() WHERE name = 'berries'", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["relation_name"]).IsEqualTo("berries");
        await Assert.That(rows[0].Count).IsEqualTo(1);
    }

    /// <summary>The function can feed a CTE and aggregate its rows.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CteAndAggregationConsumeRelation()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync(CreateApples, CancellationToken.None);
        _ = await database.ExecuteSqlAsync(CreateBerries, CancellationToken.None);
        _ = await database.ExecuteSqlAsync("CREATE VIEW fruit_view AS SELECT id FROM apples", CancellationToken.None);

        const long filteredCount = 2;
        const string query = "WITH names AS (SELECT name FROM pragma_show_tables()) SELECT COUNT(*) AS total FROM names WHERE name <> 'berries'";
        var row = await database.Current.QuerySql(query, CancellationToken.None).SingleAsync();
        await Assert.That(Convert.ToInt64(row["total"])).IsEqualTo(filteredCount);
    }

    /// <summary>Staged DDL is visible to the transaction while the captured snapshot remains unchanged.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TransactionSeesStagedTablesAndViews()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE existing (id INTEGER)", CancellationToken.None);
        var snapshot = database.Current;
        var transaction = new DatabaseTransaction(snapshot, false);
        _ = await transaction.ExecuteSqlAsync("CREATE TABLE staged (id INTEGER)", CancellationToken.None);
        _ = await transaction.ExecuteSqlAsync("CREATE VIEW staged_view AS SELECT id FROM staged", CancellationToken.None);

        const string sql = "SELECT name FROM pragma_show_tables()";
        var staged = await transaction.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        var original = await snapshot.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        var frozen = await transaction.Freeze().QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(string.Join(',', Array.ConvertAll(staged, static row => (string)row["name"]!))).IsEqualTo("existing,staged,staged_view");
        await Assert.That(string.Join(',', Array.ConvertAll(original, static row => (string)row["name"]!))).IsEqualTo("existing");
        await Assert.That(string.Join(',', Array.ConvertAll(frozen, static row => (string)row["name"]!))).IsEqualTo("existing,staged,staged_view");
    }
}
