// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies schema discovery over attachments without reading a live provider.</summary>
public sealed class SqlLiveAttachmentMetadataTests
{
    /// <summary>Granted table name.</summary>
    private const string TableName = "items";

    /// <summary>Descriptions report the granted declaration for explicit and selected catalogs.</summary>
    /// <param name="select">Optional catalog selection.</param>
    /// <param name="statement">Description statement.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("", "DESCRIBE remote.items")]
    [Arguments("", "SHOW remote.items")]
    [Arguments("USE remote", "DESCRIBE items")]
    [Arguments("USE remote", "DESC remote.items")]
    public async Task DescribeReadsGrantedColumns(string select, string statement)
    {
        await using var provider = new RecordingConnection { Results = new() };
        await using var connection = await ConnectAsync(provider);
        await SelectAsync(connection, select);
        var rows = await connection.QuerySql(statement, CancellationToken.None).ToArrayAsync();

        string[] expected =
        [
            "id INTEGER YES", "total BIGINT YES", "active BOOLEAN YES", "price DECIMAL(18,3) YES", "ratio DOUBLE YES", "label VARCHAR YES",
        ];
        await Assert.That(Array.ConvertAll(rows, static row => $"{row["column_name"]} {row["column_type"]} {row["null"]}")).IsEquivalentTo(expected);
        await Assert.That(provider.Commands.Count).IsEqualTo(0);
    }

    /// <summary>Unknown live tables stay unknown to descriptions.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DescribeRejectsUnknownTables()
    {
        await using var provider = new RecordingConnection { Results = new() };
        await using var connection = await ConnectAsync(provider);
        await Assert.That(() => connection.QuerySql("DESCRIBE remote.missing", CancellationToken.None)).Throws<KeyNotFoundException>();
        await SelectAsync(connection, "USE remote");
        await Assert.That(() => connection.QuerySql("DESCRIBE missing", CancellationToken.None)).Throws<KeyNotFoundException>();
    }

    /// <summary>The information schema lists live grants in the selected and in the explicit catalog.</summary>
    /// <param name="select">Optional catalog selection.</param>
    /// <param name="source">Metadata relation.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("USE remote", "information_schema.tables")]
    [Arguments("USE remote", "remote.information_schema.tables")]
    [Arguments("", "remote.information_schema.tables")]
    public async Task InformationSchemaListsLiveTables(string select, string source)
    {
        await using var provider = new RecordingConnection { Results = new() };
        await using var connection = await ConnectAsync(provider);
        await SelectAsync(connection, select);
        var rows = await connection.QuerySql($"SELECT table_schema, table_name, table_type, is_insertable_into FROM {source}", CancellationToken.None).ToArrayAsync();

        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["table_schema"]).IsEqualTo("main");
        await Assert.That(rows[0]["table_name"]).IsEqualTo(TableName);
        await Assert.That(rows[0]["table_type"]).IsEqualTo("BASE TABLE");
        await Assert.That(rows[0]["is_insertable_into"]).IsEqualTo("NO");
        await Assert.That(provider.Commands.Count).IsEqualTo(0);
    }

    /// <summary>Column metadata uses the same types as DESCRIBE, also behind a join.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task InformationSchemaListsLiveColumns()
    {
        await using var provider = new RecordingConnection { Results = new() };
        await using var connection = await ConnectAsync(provider);
        await SelectAsync(connection, "USE remote");
        const string sql = "SELECT c.column_name, c.data_type FROM information_schema.columns c JOIN information_schema.tables t ON c.table_name = t.table_name "
            + "WHERE c.column_name = 'total'";
        var rows = await connection.QuerySql(sql, CancellationToken.None).ToArrayAsync();

        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["data_type"]).IsEqualTo("BIGINT");
    }

    /// <summary>The information schema follows USE of an ordinary attached database.</summary>
    /// <param name="source">Metadata relation.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("information_schema.tables")]
    [Arguments("archive.information_schema.tables")]
    public async Task InformationSchemaFollowsAttachedDatabase(string source)
    {
        var archive = new Database();
        _ = await archive.ExecuteSqlAsync("CREATE TABLE stored (id INTEGER)", CancellationToken.None);
        await using var provider = new RecordingConnection { Results = new() };
        await using var connection = await ConnectAsync(provider);
        await connection.AttachAsync("archive", archive, true, CancellationToken.None);
        await SelectAsync(connection, "USE archive");
        var rows = await connection.QuerySql($"SELECT table_name FROM {source}", CancellationToken.None).ToArrayAsync();

        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["table_name"]).IsEqualTo("stored");
    }

    /// <summary>Runs an optional catalog selection.</summary>
    /// <param name="connection">Open connection.</param>
    /// <param name="select">USE statement or empty text.</param>
    /// <returns>Completion.</returns>
    private static async Task SelectAsync(DatabaseConnection connection, string select)
    {
        if (select.Length != 0)
        {
            _ = await connection.ExecuteSqlAsync(select, CancellationToken.None);
        }
    }

    /// <summary>Attaches one granted table of the recording provider.</summary>
    /// <param name="provider">Provider that records any command.</param>
    /// <returns>Open connection.</returns>
    private static async Task<DatabaseConnection> ConnectAsync(RecordingConnection provider)
    {
        var remote = SqliteLive.Connect(() => provider);
        var function = RelationalSqlTable.Create(
            [
                new("id", typeof(int)), new("total", typeof(long)), new("active", typeof(bool)), new("price", typeof(decimal)), new("ratio", typeof(double)),
                new("label", typeof(string)),
            ],
            (scan, token) => SqliteLive.ScanAsync(remote, TableName, "main", scan, token));
        var connection = new DatabaseConnection(new Database());
        await connection.RegisterLiveDatabaseAsync("source", new([new(TableName, function)]), CancellationToken.None);
        _ = await connection.ExecuteSqlAsync("ATTACH 'live:source' AS remote (READ_ONLY)", CancellationToken.None);
        return connection;
    }
}
