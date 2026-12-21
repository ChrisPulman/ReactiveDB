// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks attachment-scoped table discovery.</summary>
public sealed class SqlAttachmentScopedListingTests
{
    /// <summary>Lists the attached main schema, a quoted attached schema and an empty attached schema.</summary>
    /// <param name="sql">Listing command.</param>
    /// <param name="expected">Sorted relation names.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("SHOW TABLES FROM archive", "remote_a,remote_z")]
    [Arguments("SHOW TABLES FROM ARCHIVE.main", "remote_a,remote_z")]
    [Arguments("SHOW TABLES FROM \"ArChIvE\" . \"REPORTING\"", "report_table,report_view")]
    [Arguments("SHOW TABLES FROM archive.empty_schema", "")]
    [Arguments("SHOW TABLES FROM reactivedb.archive", "local_in_archive")]
    [Arguments("SHOW TABLES", "local_only")]
    [Arguments("SHOW", "local_only")]
    public async Task ScopedListings(string sql, string expected)
    {
        await using var connection = await CreateConnectionAsync();
        await Assert.That(await ReadNamesAsync(connection, sql)).IsEqualTo(expected);
    }

    /// <summary>Unknown aliases and unknown schemas in an attached catalog are rejected.</summary>
    /// <param name="sql">Listing with an unknown scope.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("SHOW TABLES FROM missing")]
    [Arguments("SHOW TABLES FROM missing.main")]
    [Arguments("SHOW TABLES FROM archive.missing")]
    [Arguments("SHOW TABLES FROM \"ARCHIVE\".\"missing.schema\"")]
    public async Task UnknownScope(string sql)
    {
        await using var connection = await CreateConnectionAsync();
        await Assert.That(async () => await ReadNamesAsync(connection, sql)).Throws<KeyNotFoundException>();
    }

    /// <summary>Creates a primary schema colliding with the attachment alias and isolated attached schemas.</summary>
    /// <returns>A connected fixture.</returns>
    private static async Task<DatabaseConnection> CreateConnectionAsync()
    {
        var primary = new Database();
        _ = await primary.ExecuteBatchAsync("CREATE TABLE local_only (i INTEGER); CREATE SCHEMA archive; CREATE TABLE archive.local_in_archive (i INTEGER)", CancellationToken.None);
        var attached = new Database();
        _ = await attached.ExecuteBatchAsync(
            "CREATE TABLE remote_z (i INTEGER); CREATE TABLE remote_a (i INTEGER); CREATE SCHEMA reporting; "
            + "CREATE TABLE reporting.report_table (i INTEGER); CREATE VIEW reporting.report_view AS SELECT i FROM reporting.report_table; CREATE SCHEMA empty_schema",
            CancellationToken.None);
        var connection = new DatabaseConnection(primary);
        await connection.AttachAsync("archive", attached, false, CancellationToken.None);
        return connection;
    }

    /// <summary>Reads listing names in returned order.</summary>
    /// <param name="connection">Catalog connection.</param>
    /// <param name="sql">Listing command.</param>
    /// <returns>Comma-separated names.</returns>
    private static async Task<string> ReadNamesAsync(DatabaseConnection connection, string sql)
    {
        var names = new List<string>();
        await foreach (var row in connection.QuerySql(sql, CancellationToken.None))
        {
            names.Add((string)row["name"]!);
        }

        return string.Join(',', names);
    }
}
