// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Every statement names the table that it cannot find.</summary>
public sealed class SqlMissingTableTests
{
    /// <summary>A present table and a schema.</summary>
    private const string Setup = "CREATE TABLE t (a INTEGER); CREATE SCHEMA s;";

    /// <summary>The failure keeps its type and has the name as it was written.</summary>
    /// <param name="sql">Statement.</param>
    /// <param name="name">Missing name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT a FROM nope", "nope")]
    [Arguments("SELECT a FROM \"no pe\"", "no pe")]
    [Arguments("SELECT a FROM \"no.pe\"", "no.pe")]
    [Arguments("SELECT a FROM s.nope", "s.nope")]
    [Arguments("SELECT t.a FROM t JOIN nope n ON n.a = t.a", "nope")]
    [Arguments("SELECT (SELECT max(a) FROM nope)", "nope")]
    [Arguments("INSERT INTO nope VALUES (1)", "nope")]
    [Arguments("INSERT INTO t SELECT a FROM nope", "nope")]
    [Arguments("UPDATE nope x SET a = 1", "nope")]
    [Arguments("DELETE FROM \"no pe\"", "no pe")]
    [Arguments("TRUNCATE nope", "nope")]
    [Arguments("DROP TABLE nope", "nope")]
    [Arguments("ALTER TABLE nope ADD COLUMN b INTEGER", "nope")]
    [Arguments("CREATE INDEX i ON nope (a)", "nope")]
    [Arguments("MERGE INTO nope USING t ON nope.a = t.a WHEN MATCHED THEN DELETE", "nope")]
    public async Task NamesTheTable(string sql, string name)
    {
        var database = new Database();
        await SetupAsync(database, Setup);
        var error = await Assert.That(async () => await RunAsync(database, sql)).Throws<KeyNotFoundException>();
        await Assert.That(error!.Message).IsEqualTo($"Unknown table '{name}'.");
    }

    /// <summary>IF EXISTS accepts a missing table, and a foreign key names its missing parent.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OptionalAndReferencedTables()
    {
        var database = new Database();
        await RunAsync(database, "DROP TABLE IF EXISTS \"no pe\"");
        await Assert.That(database.Current.Tables.Count).IsEqualTo(0);
        var error = await Assert.That(async () => await RunAsync(database, "CREATE TABLE c (a INTEGER REFERENCES \"no pe\" (a))")).Throws<FormatException>();
        await Assert.That(error!.Message).IsEqualTo("Expected a referenced SQL table 'no pe'.");
    }

    /// <summary>Statistics name a missing table and reject a view.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Statistics()
    {
        var token = CancellationToken.None;
        var database = new Database();
        await SetupAsync(database, "CREATE TABLE \"t t\" (a INTEGER); CREATE VIEW \"v v\" AS SELECT a FROM \"t t\"");
        await Assert.That(await database.ExecuteSqlAsync("ANALYZE \"t t\"", token)).IsEqualTo(0L);
        var missing = await Assert.That(async () => await database.ExecuteSqlAsync("ANALYZE \"no pe\"", token)).Throws<KeyNotFoundException>();
        await Assert.That(missing!.Message).IsEqualTo("Unknown table 'no pe'.");
        var view = await Assert.That(async () => await database.ExecuteSqlAsync("ANALYZE \"v v\"", token)).Throws<InvalidOperationException>();
        await Assert.That(view!.Message).IsEqualTo("ANALYZE requires a SQL table: 'v v'.");
    }
}
