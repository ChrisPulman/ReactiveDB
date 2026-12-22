// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks pragma table discovery after selecting a catalog and schema.</summary>
public sealed class SqlPragmaSelectedTablesTests
{
    /// <summary>The table function follows the current selection and returns to the primary catalog.</summary>
    /// <param name="selection">Attached catalog or schema selection.</param>
    /// <param name="expected">Names in the selected scope.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("USE archive", "attached_main,shared")]
    [Arguments("USE archive.reporting", "attached_reporting,shared")]
    public async Task ShowTablesFollowsSelection(string selection, string expected)
    {
        var token = CancellationToken.None;
        var primary = new Database();
        var archive = new Database();
        _ = await primary.ExecuteBatchAsync("CREATE TABLE shared (i INTEGER); CREATE TABLE primary_only (i INTEGER)", token);
        _ = await archive.ExecuteBatchAsync(
            "CREATE TABLE shared (i INTEGER); CREATE TABLE attached_main (i INTEGER); CREATE SCHEMA reporting; "
            + "CREATE TABLE reporting.shared (i INTEGER); CREATE TABLE reporting.attached_reporting (i INTEGER)", token);
        await using var connection = new DatabaseConnection(primary);
        await connection.AttachAsync("archive", archive, false, token);

        await Assert.That(await ReadNamesAsync(connection)).IsEqualTo("primary_only,shared");
        _ = await connection.ExecuteSqlAsync(selection, token);
        await Assert.That(await ReadNamesAsync(connection)).IsEqualTo(expected);
        _ = await connection.ExecuteSqlAsync("USE reactivedb", token);
        await Assert.That(await ReadNamesAsync(connection)).IsEqualTo("primary_only,shared");
    }

    /// <summary>Reads the names exposed by the table function.</summary>
    /// <param name="connection">Connection whose selection is queried.</param>
    /// <returns>Sorted, comma-separated names.</returns>
    private static async Task<string> ReadNamesAsync(DatabaseConnection connection)
    {
        var names = new List<string>();
        await foreach (var row in connection.QuerySql("SELECT name FROM pragma_show_tables()", CancellationToken.None))
        {
            names.Add((string)row["name"]!);
        }

        names.Sort(StringComparer.Ordinal);
        return string.Join(',', names);
    }
}
