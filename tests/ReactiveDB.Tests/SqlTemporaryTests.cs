// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Verifies temporary tables and views: shadowing, handle isolation and exclusion from storage.</summary>
public sealed class SqlTemporaryTests
{
    /// <summary>Reads column i of the unqualified table t.</summary>
    private const string SelectT = "SELECT i FROM t";

    /// <summary>Persistent and temporary tables named t holding 1 and 2.</summary>
    private const string Shadowed = "CREATE TABLE t (i INTEGER); INSERT INTO t VALUES (1); CREATE TEMP TABLE t (i INTEGER); INSERT INTO t VALUES (2)";

    /// <summary>Temporary objects shadow persistent ones for unqualified names.</summary>
    /// <param name="setup">Setup script.</param>
    /// <param name="query">Query.</param>
    /// <param name="expected">First column values.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(Shadowed, "SELECT i FROM t", "2")]
    [Arguments(Shadowed, "SELECT i FROM main.t", "1")]
    [Arguments(Shadowed, "SELECT i FROM reactivedb.main.t", "1")]
    [Arguments(Shadowed, "SELECT i FROM temp.t", "2")]
    [Arguments($"{Shadowed}; DROP TABLE t", "SELECT i FROM t", "1")]
    [Arguments(Shadowed, "SELECT table_type FROM information_schema.tables ORDER BY table_type", "BASE TABLE,LOCAL TEMPORARY")]
    [Arguments(Shadowed, "SELECT count(*) FROM reactivedb_tables() WHERE temporary", "1")]
    [Arguments("CREATE TABLE temp.x (i INTEGER); INSERT INTO x VALUES (3)", "SELECT table_schema FROM information_schema.tables", "temp")]
    [Arguments("CREATE TEMPORARY TABLE x AS SELECT 4 AS i", "SELECT i FROM x", "4")]
    [Arguments("CREATE OR REPLACE TEMP TABLE x (i INTEGER); CREATE TEMP VIEW v AS SELECT i FROM x; INSERT INTO x VALUES (5)", "SELECT i FROM v", "5")]
    [Arguments("CREATE TEMP TABLE x (i INTEGER); ALTER TABLE x RENAME TO y; INSERT INTO y VALUES (6)", "SELECT i FROM temp.y", "6")]
    [Arguments("BEGIN; CREATE TEMP TABLE x (i INTEGER); INSERT INTO x VALUES (1); ABORT", "SELECT count(*) FROM information_schema.tables", "0")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Reads(string setup, string query, string expected) => ReadsAsync(setup, query, expected);

    /// <summary>Invalid temporary placement and dependencies fail.</summary>
    /// <param name="setup">Setup script.</param>
    /// <param name="sql">Failing statement.</param>
    /// <param name="error">Exception type.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("CREATE SCHEMA s", "CREATE TEMP TABLE s.x (i INTEGER)", typeof(FormatException))]
    [Arguments("CREATE TEMP TABLE x (i INTEGER)", "CREATE VIEW v AS SELECT i FROM x", typeof(InvalidOperationException))]
    [Arguments("", "CREATE TEMP SEQUENCE q", typeof(FormatException))]
    [Arguments("", "CREATE SCHEMA temp", typeof(InvalidOperationException))]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Rejects(string setup, string sql, Type error) => RejectsAsync(setup, sql, error);

    /// <summary>Temporary tables belong to one handle and never reach the checkpoint or journal.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task TemporaryTablesAreNotPersisted() => WithPathAsync(static async path =>
    {
        var token = CancellationToken.None;
        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await database.ExecuteBatchAsync(Shadowed, token);
            _ = await database.ExecuteSqlAsync("CREATE TEMP TABLE gone (i INTEGER)", token);
            _ = await database.ExecuteSqlAsync("DROP TABLE gone", token);
            await Assert.That(await ReadAsync(database.Current, SelectT)).IsEqualTo("2");
            await database.CheckpointAsync(token);
            _ = await database.ExecuteSqlAsync("INSERT INTO temp.t VALUES (3)", token);
        }

        await using var reopened = await DatabaseFile.OpenAsync(path, new(), token);
        await Assert.That(await ReadAsync(reopened.Current, SelectT)).IsEqualTo("1");
        await Assert.That(await ReadAsync(reopened.Current, "SELECT count(*) FROM information_schema.tables")).IsEqualTo("1");
    });

    /// <summary>Another database handle cannot see a temporary table.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TemporaryTablesAreIsolatedPerHandle()
    {
        var first = new Database();
        var second = new Database();
        await SetupAsync(first, "CREATE TEMP TABLE x (i INTEGER)");
        await SetupAsync(second, "CREATE TABLE x (i INTEGER); INSERT INTO x VALUES (9)");
        await Assert.That(await ReadAsync(first.Current, "SELECT count(*) FROM x")).IsEqualTo("0");
        await Assert.That(await ReadAsync(second.Current, "SELECT i FROM x")).IsEqualTo("9");
    }

    /// <summary>Dropping the last temporary table in a later commit lets unqualified names reach persistent tables again.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DroppingLastTemporaryTableClearsTheFlag()
    {
        var database = new Database();
        await SetupAsync(database, "CREATE TABLE t (i INTEGER); INSERT INTO t VALUES (1)");
        await SetupAsync(database, "CREATE TEMP TABLE t (i INTEGER); INSERT INTO t VALUES (2)");
        await Assert.That(database.Current.HasTemporary).IsTrue();
        _ = await database.ExecuteSqlAsync("DROP TABLE t", CancellationToken.None);
        await Assert.That(database.Current.HasTemporary).IsFalse();
        await Assert.That(await ReadAsync(database.Current, SelectT)).IsEqualTo("1");
    }
}
