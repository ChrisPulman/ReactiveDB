// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies original statement introspection.</summary>
public sealed class CurrentQueryTests
{
    /// <summary>Preserves quoted tokens, whitespace and nested scopes.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task OriginalStatement()
    {
        const string sql = " WITH q AS (SELECT current_query() AS v, 'it''s current_query()' AS token) SELECT v, current_query() AS outer_text, token FROM q";
        var rows = new Database().Current.QuerySql(sql, CancellationToken.None);
        var row = await rows.SingleAsync();
        await Assert.That(row["v"]).IsEqualTo(sql);
        await Assert.That(row["outer_text"]).IsEqualTo(sql);
        await Assert.That(row["token"]).IsEqualTo("it's current_query()");
        await Assert.That((await rows.SingleAsync())["v"]).IsEqualTo(sql);
    }

    /// <summary>Resolves a standalone function.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Standalone()
    {
        const string sql = "SELECT CURRENT_QUERY() AS v";
        await Assert.That((await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync())["v"]).IsEqualTo(sql);
    }

    /// <summary>Keeps the line break after a write.</summary>
    /// <param name="end">End of the statement.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("\n")]
    [Arguments("\r\n")]
    public async Task WritesKeepTheirLineBreak(string end)
    {
        var write = $"INSERT INTO log SELECT current_query(){end}";
        var returning = $"INSERT INTO log VALUES (current_query()) RETURNING v{end}";
        var database = await CreateLogAsync();
        _ = await database.ExecuteSqlAsync(write, CancellationToken.None);
        await Assert.That((await database.Current.QuerySql("SELECT v FROM log", CancellationToken.None).SingleAsync())["v"]).IsEqualTo(write);
        await Assert.That((await database.ExecuteReturningAsync(returning, CancellationToken.None))[0]["v"]).IsEqualTo(returning);
    }

    /// <summary>Keeps the line break after a write to an attached database.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task AttachedWritesKeepTheirLineBreak()
    {
        var attached = await CreateLogAsync();
        await using var connection = new DatabaseConnection(new Database());
        await connection.AttachAsync("side", attached, false, CancellationToken.None);
        _ = await connection.ExecuteSqlAsync("INSERT INTO side.log SELECT current_query()\n", CancellationToken.None);
        await Assert.That((await attached.Current.QuerySql("SELECT v FROM log", CancellationToken.None).SingleAsync())["v"]).IsEqualTo("INSERT INTO main.log SELECT current_query()\n");
    }

    /// <summary>Creates a database with a table for statement texts.</summary>
    /// <returns>Database.</returns>
    private static async Task<Database> CreateLogAsync()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE log (v VARCHAR)", CancellationToken.None);
        return database;
    }
}
