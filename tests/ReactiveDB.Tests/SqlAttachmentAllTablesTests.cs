// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks expanded table discovery across captured attached catalogs.</summary>
public sealed class SqlAttachmentAllTablesTests
{
    /// <summary>Expanded discovery command.</summary>
    private const string Show = "SHOW ALL TABLES";

    /// <summary>Expanded discovery pragma.</summary>
    private const string Pragma = "PRAGMA show_tables_expanded";

    /// <summary>First attached database in ordinal order.</summary>
    private const string Alpha = "alpha";

    /// <summary>Second attached database in ordinal order.</summary>
    private const string Zeta = "zeta";

    /// <summary>Relation-name output column.</summary>
    private const string Name = "name";

    /// <summary>Database-name output column.</summary>
    private const string DatabaseName = "database";

    /// <summary>Primary database name.</summary>
    private const string Primary = "reactivedb";

    /// <summary>Default schema name.</summary>
    private const string Main = "main";

    /// <summary>Attached user schema name.</summary>
    private const string Reporting = "reporting";

    /// <summary>Temporary schema name.</summary>
    private const string Temp = "temp";

    /// <summary>Types of the fixture's two-column relations.</summary>
    private const string ItemTypes = "INTEGER,VARCHAR";

    /// <summary>Captured relation metadata in expected catalog and relation order.</summary>
    private static readonly (string Database, string Schema, string Name, string Columns, string Types, bool Temporary)[] Expected =
    [
        (Primary, Main, "local_items", "id,label", ItemTypes, false),
        (Primary, Main, "local_view", "code,caption", ItemTypes, false),
        (Primary, Temp, "scratch", "flag", "BOOLEAN", true),
        (Alpha, Reporting, "a_view", "code,caption", ItemTypes, false),
        (Alpha, Reporting, "z_items", "id,label", ItemTypes, false),
        (Alpha, Temp, "temp_view", "id", "INTEGER", true),
        (Zeta, Main, "z_table", "amount", "BIGINT", false),
    ];

    /// <summary>Both commands retain captured primary and attached schemas, view types, and temporary flags.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExpandedDiscoveryUsesCapturedCatalogs()
    {
        var primary = new Database();
        var alpha = new Database();
        var zeta = new Database();
        var replacement = new Database();
        var token = CancellationToken.None;
        _ = await primary.ExecuteBatchAsync(
            "CREATE TABLE local_items (id INTEGER, label VARCHAR); "
            + "CREATE VIEW local_view (code, caption) AS SELECT id, label FROM local_items", token);
        _ = await alpha.ExecuteBatchAsync(
            "CREATE SCHEMA reporting; CREATE TABLE reporting.z_items (id INTEGER, label VARCHAR); "
            + "CREATE VIEW reporting.a_view (code, caption) AS SELECT id, label FROM reporting.z_items", token);
        _ = await zeta.ExecuteSqlAsync("CREATE TABLE z_table (amount BIGINT)", token);
        _ = await replacement.ExecuteSqlAsync("CREATE TABLE replacement (value INTEGER)", token);
        await using var connection = new DatabaseConnection(primary);
        await connection.AttachAsync(Zeta, zeta, false, token);
        await connection.AttachAsync(Alpha, alpha, false, token);
        _ = await connection.ExecuteScriptAsync(
            "CREATE TEMP TABLE scratch (flag BOOLEAN); USE alpha; "
            + "CREATE TEMP VIEW temp_view AS SELECT id FROM reporting.z_items; USE reactivedb", token);
        var capturedShow = connection.QuerySql(Show, token);
        var capturedPragma = connection.QuerySql(Pragma, token);

        _ = await primary.ExecuteSqlAsync("CREATE TABLE later (id INTEGER)", token);
        _ = await alpha.ExecuteSqlAsync("CREATE TABLE reporting.later (id INTEGER)", token);
        await connection.DetachAsync(Alpha, token);
        await connection.AttachAsync(Alpha, replacement, false, token);

        await CheckRowsAsync(await capturedShow.ToArrayAsync(token));
        await CheckRowsAsync(await capturedPragma.ToArrayAsync(token));
        var current = await connection.QuerySql(Show, token).ToArrayAsync(token);
        const int currentCount = 6;
        const int alphaIndex = 4;
        const int zetaIndex = 5;
        await Assert.That(current.Length).IsEqualTo(currentCount);
        await Assert.That(current[0][Name]).IsEqualTo("later");
        await Assert.That(current[alphaIndex][DatabaseName]).IsEqualTo(Alpha);
        await Assert.That(current[alphaIndex][Name]).IsEqualTo("replacement");
        await Assert.That(current[zetaIndex][DatabaseName]).IsEqualTo(Zeta);
    }

    /// <summary>Checks metadata and column/type alignment in order.</summary>
    /// <param name="rows">Captured expanded rows.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckRowsAsync(IReadOnlyDictionary<string, object?>[] rows)
    {
        await Assert.That(rows.Length).IsEqualTo(Expected.Length);
        for (var index = 0; index < Expected.Length; index++)
        {
            var row = rows[index];
            var expected = Expected[index];
            var columns = (IReadOnlyList<string>)row["column_names"]!;
            var types = (IReadOnlyList<string?>)row["column_types"]!;
            await Assert.That(row[DatabaseName]).IsEqualTo(expected.Database);
            await Assert.That(row["schema"]).IsEqualTo(expected.Schema);
            await Assert.That(row[Name]).IsEqualTo(expected.Name);
            await Assert.That(row["temporary"]).IsEqualTo(expected.Temporary);
            await Assert.That(columns.Count).IsEqualTo(types.Count);
            await Assert.That(string.Join(',', columns)).IsEqualTo(expected.Columns);
            await Assert.That(string.Join(',', types)).IsEqualTo(expected.Types);
        }
    }
}
