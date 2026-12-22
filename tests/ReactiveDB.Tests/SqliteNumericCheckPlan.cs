// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Translates a three-column sensor range without a backing file.</summary>
internal static class SqliteNumericCheckPlan
{
    /// <summary>Imported sensor table.</summary>
    private const string TableName = "readings";

    /// <summary>Fixture reading column.</summary>
    private const string Reading = "value";

    /// <summary>First reading.</summary>
    private const int Initial = 10;

    /// <summary>Second reading.</summary>
    private const int Upper = 20;

    /// <summary>Source row count.</summary>
    private const int SourceRows = 2;

    /// <summary>Builds the destination declaration for a single source check.</summary>
    /// <param name="predicate">Source predicate.</param>
    /// <returns>The complete destination declaration.</returns>
    internal static string Declare(string predicate)
    {
        const int rootPage = 2;
        var ddl = $"CREATE TABLE readings(low INTEGER, reading INTEGER, high INTEGER, CHECK({predicate}))";
        var plan = new SqliteImportPlan(new("table", TableName, TableName, rootPage, ddl));
        return plan.Declaration([default, default, default], []);
    }

    /// <summary>Imports the SQLite fixture into a new destination.</summary>
    /// <param name="ddl">Readings table declaration.</param>
    /// <returns>The imported database.</returns>
    internal static async Task<Database> ImportAsync(string ddl)
    {
        await using var stream = SqliteCheckFixture.Open(ddl);
        await using var source = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var db = new Database();
        var result = await SqliteMigration.ImportTablesAsync(db, source, [TableName], 1, CancellationToken.None);
        await Assert.That(result.Rows).IsEqualTo((long)SourceRows);
        return db;
    }

    /// <summary>Checks all fields of the original rows after rejected writes.</summary>
    /// <param name="db">Imported database.</param>
    /// <returns>Test completion.</returns>
    internal static async Task AssertOriginalRowsAsync(Database db)
    {
        var rows = await db.Current.QuerySql("SELECT id, value, label FROM readings ORDER BY id", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(SourceRows);
        await Assert.That(Convert.ToInt64(rows[0]["id"])).IsEqualTo(1L);
        await Assert.That(Convert.ToInt64(rows[0][Reading])).IsEqualTo((long)Initial);
        await Assert.That(rows[0]["label"]).IsEqualTo("a");
        await Assert.That(Convert.ToInt64(rows[1]["id"])).IsEqualTo((long)SourceRows);
        await Assert.That(Convert.ToInt64(rows[1][Reading])).IsEqualTo((long)Upper);
        await Assert.That(rows[1]["label"]).IsNull();
    }
}
