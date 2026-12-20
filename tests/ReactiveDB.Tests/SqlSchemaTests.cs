// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Verifies user schemas, qualified names, catalog visibility and the session search path.</summary>
public sealed class SqlSchemaTests
{
    /// <summary>Schema with one table holding 7.</summary>
    private const string Reporting = "CREATE SCHEMA reporting; CREATE TABLE reporting.t (i INTEGER PRIMARY KEY); INSERT INTO reporting.t VALUES (7)";

    /// <summary>Qualified names bind in DDL, DML, queries and catalog relations.</summary>
    /// <param name="setup">Setup script.</param>
    /// <param name="query">Query.</param>
    /// <param name="expected">First column values.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(Reporting, "SELECT i FROM reporting.t", "7")]
    [Arguments(Reporting, "SELECT i FROM reactivedb.reporting.t", "7")]
    [Arguments(Reporting, "SELECT i FROM REPORTING.t", "7")]
    [Arguments($"{Reporting}; UPDATE reporting.t SET i = 8; INSERT INTO reporting.t SELECT i + 1 FROM reporting.t", "SELECT i FROM reporting.t ORDER BY i", "8,9")]
    [Arguments($"{Reporting}; DELETE FROM reporting.t WHERE i = 7", "SELECT count(*) FROM reporting.t", "0")]
    [Arguments($"{Reporting}; TRUNCATE reporting.t", "SELECT count(*) FROM reporting.t", "0")]
    [Arguments($"{Reporting}; TRUNCATE TABLE reporting.t", "SELECT count(*) FROM reporting.t", "0")]
    [Arguments($"{Reporting}; CREATE TABLE t (i INTEGER); INSERT INTO t VALUES (1)", "SELECT a.i FROM reporting.t a JOIN main.t b ON a.i > b.i", "7")]
    [Arguments($"{Reporting}; CREATE TABLE reporting.c (p INTEGER REFERENCES reporting.t(i)); INSERT INTO reporting.c VALUES (7)", "SELECT p FROM reporting.c", "7")]
    [Arguments($"{Reporting}; CREATE INDEX ix ON reporting.t (i); DROP INDEX IF EXISTS ix", "SELECT i FROM reporting.t", "7")]
    [Arguments(
        $"{Reporting}; ALTER TABLE reporting.t ADD COLUMN j INTEGER; ALTER TABLE reporting.t RENAME TO u",
        "SELECT table_schema || '.' || table_name FROM information_schema.tables",
        "reporting.u")]
    [Arguments($"{Reporting}; ALTER TABLE reporting.t RENAME TO main.moved", "SELECT i FROM moved", "7")]
    [Arguments($"{Reporting}; CREATE VIEW reporting.v AS SELECT i FROM reporting.t", "SELECT view_definition FROM information_schema.views", "SELECT i FROM reporting.t")]
    [Arguments($"{Reporting}; CREATE VIEW reporting.v AS SELECT i FROM reporting.t", "SELECT table_type FROM information_schema.tables ORDER BY table_type", "BASE TABLE,VIEW")]
    [Arguments(Reporting, "SELECT schema_name FROM information_schema.schemata ORDER BY schema_name", "information_schema,main,reporting")]
    [Arguments(Reporting, "SELECT table_schema FROM information_schema.columns WHERE table_name = 't'", "reporting")]
    [Arguments(Reporting, "SELECT table_name FROM information_schema.tables WHERE table_name = 't'", "t")]
    [Arguments(Reporting, "SELECT schema_name FROM reactivedb_tables()", "reporting")]
    [Arguments(Reporting, "SELECT sql FROM reactivedb_tables()", "CREATE TABLE reporting.t (i INTEGER PRIMARY KEY)")]
    [Arguments(Reporting, "SELECT table_name FROM reactivedb_columns()", "t")]
    [Arguments(Reporting, "SHOW ALL TABLES", "reactivedb")]
    [Arguments(Reporting, "SHOW TABLES FROM reporting", "t")]
    [Arguments($"{Reporting}; CREATE TABLE m (i INTEGER)", "SHOW TABLES", "m")]
    [Arguments(Reporting, "DESCRIBE reporting.t", "i")]
    [Arguments(Reporting, "SELECT count(*) FROM information_schema.tables WHERE table_schema = 'main'", "0")]
    [Arguments("CREATE SCHEMA IF NOT EXISTS reactivedb.s; CREATE SCHEMA IF NOT EXISTS s; CREATE SCHEMA IF NOT EXISTS main", "SELECT count(*) FROM information_schema.schemata", "3")]
    [Arguments("CREATE SCHEMA s; DROP SCHEMA s; DROP SCHEMA IF EXISTS s; DROP SCHEMA IF EXISTS reactivedb.s RESTRICT", "SELECT count(*) FROM information_schema.schemata", "2")]
    [Arguments(
        $"{Reporting}; CREATE TABLE reporting.c (p INTEGER REFERENCES reporting.t(i)); CREATE VIEW reporting.v AS SELECT 1 AS x; DROP SCHEMA reporting CASCADE",
        "SELECT count(*) FROM information_schema.tables",
        "0")]
    [Arguments("CREATE SCHEMA s; CREATE TABLE s.t (i INTEGER); DROP SCHEMA s CASCADE; CREATE SCHEMA s", "SELECT count(*) FROM information_schema.tables", "0")]
    [Arguments("BEGIN; SAVEPOINT p; CREATE SCHEMA s; ROLLBACK TO SAVEPOINT p; COMMIT", "SELECT count(*) FROM information_schema.schemata", "2")]
    [Arguments(Reporting, "SELECT i FROM information_schema.tables t JOIN reporting.t r ON t.table_name = 't'", "7")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Reads(string setup, string query, string expected) => ReadsAsync(setup, query, expected);

    /// <summary>USE, SET and RESET change unqualified lookup and placement.</summary>
    /// <param name="setup">Setup script.</param>
    /// <param name="query">Query.</param>
    /// <param name="expected">First column values.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments($"{Reporting}; USE reporting", "SELECT i FROM t", "7")]
    [Arguments($"{Reporting}; USE reactivedb.reporting; CREATE TABLE u (x INTEGER)", "SELECT table_schema FROM information_schema.tables WHERE table_name = 'u'", "reporting")]
    [Arguments($"{Reporting}; USE reporting; USE reactivedb", "SELECT current_schema()", "main")]
    [Arguments($"{Reporting}; SET schema = 'reporting'", "SELECT current_schema() || current_schema", "reportingreporting")]
    [Arguments($"{Reporting}; SET search_path TO reporting", "SELECT current_schema()", "reporting")]
    [Arguments($"{Reporting}; CREATE TABLE t (i INTEGER); INSERT INTO t VALUES (1); SET search_path = 'reporting,main'", "SELECT i FROM t", "7")]
    [Arguments($"{Reporting}; CREATE TABLE t (i INTEGER); INSERT INTO t VALUES (1); SET search_path = '\"reporting\" , reactivedb.main'", "SELECT i FROM main.t", "1")]
    [Arguments($"{Reporting}; CREATE TABLE m (i INTEGER); INSERT INTO m VALUES (1); SET search_path = 'reporting,main'", "SELECT i FROM m", "1")]
    [Arguments($"{Reporting}; SET search_path = 'reporting'; RESET search_path; CREATE TABLE t (i INTEGER)", "SELECT count(*) FROM t", "0")]
    [Arguments($"{Reporting}; SET search_path = 'reporting'; ALTER TABLE t RENAME TO renamed", "SELECT i FROM reporting.renamed", "7")]
    [Arguments($"{Reporting}; USE reporting; WITH t AS (SELECT 5 AS i) INSERT INTO t SELECT i FROM t", "SELECT i FROM reporting.t ORDER BY i", "5,7")]
    [Arguments($"{Reporting}; USE reporting", "WITH t(i) AS (SELECT 5) SELECT i FROM t", "5")]
    [Arguments($"{Reporting}; USE reporting", "SELECT current_schema()", "reporting")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Resolves(string setup, string query, string expected) => Reads(setup, query, expected);

    /// <summary>Invalid names, schemas and statements fail with stable exception types.</summary>
    /// <param name="setup">Setup script.</param>
    /// <param name="sql">Failing statement.</param>
    /// <param name="error">Exception type.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("", "SELECT i FROM missing.t", typeof(KeyNotFoundException))]
    [Arguments("", "SELECT i FROM other.main.t", typeof(KeyNotFoundException))]
    [Arguments("", "CREATE TABLE missing.t (i INTEGER)", typeof(KeyNotFoundException))]
    [Arguments("", "CREATE SCHEMA other.s", typeof(KeyNotFoundException))]
    [Arguments("", "CREATE SCHEMA s; CREATE SCHEMA s", typeof(InvalidOperationException))]
    [Arguments("", "CREATE SCHEMA main", typeof(InvalidOperationException))]
    [Arguments("", "CREATE SCHEMA s⁀x", typeof(FormatException))]
    [Arguments("", "DROP SCHEMA missing", typeof(KeyNotFoundException))]
    [Arguments("", "DROP SCHEMA IF EXISTS main", typeof(InvalidOperationException))]
    [Arguments(Reporting, "DROP SCHEMA reporting", typeof(InvalidOperationException))]
    [Arguments($"{Reporting}; CREATE TABLE c (p INTEGER REFERENCES reporting.t(i))", "DROP SCHEMA reporting CASCADE", typeof(InvalidOperationException))]
    [Arguments("", "USE missing", typeof(KeyNotFoundException))]
    [Arguments("", "SET search_path = 'a.b.c'", typeof(FormatException))]
    [Arguments("", "SET search_path = 'main,'", typeof(FormatException))]
    [Arguments("", "SET search_path = 'other.main'", typeof(KeyNotFoundException))]
    [Arguments("CREATE SCHEMA s; USE s; DROP SCHEMA s", "CREATE TABLE t (i INTEGER)", typeof(KeyNotFoundException))]
    [Arguments("", "SHOW TABLES FROM missing", typeof(KeyNotFoundException))]
    [Arguments("", "SET VARIABLE x = 1", typeof(FormatException))]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Rejects(string setup, string sql, Type error) => RejectsAsync(setup, sql, error);

    /// <summary>Session statements run directly on a handle without publishing a version.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SessionStatementsDoNotCommit()
    {
        var token = CancellationToken.None;
        var database = new Database();
        _ = await database.ExecuteBatchAsync(Reporting, token);
        var version = database.Current.Version;
        _ = await database.ExecuteSqlAsync("USE reporting", token);
        _ = await database.ExecuteSqlAsync("INSERT INTO t VALUES (8)", token);
        await Assert.That(database.Current.Version).IsEqualTo(version + 1);
        await Assert.That(await ReadAsync(database.Current, "SELECT i FROM t ORDER BY i")).IsEqualTo("7,8");
        await Assert.That(database.Current.Names).IsEquivalentTo(["reporting.t"]);
    }

    /// <summary>Transaction queries bind staged schema objects.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TransactionQueriesBindStagedSchemas()
    {
        var database = new Database();
        string? read = null;
        _ = await database.WriteAsync(
            async (transaction, token) =>
            {
                _ = await transaction.ExecuteSqlAsync("CREATE SCHEMA s", token);
                _ = await transaction.ExecuteSqlAsync("CREATE TABLE s.t (i INTEGER)", token);
                _ = await transaction.ExecuteSqlAsync("INSERT INTO s.t VALUES (3)", token);
                var row = await transaction.QuerySql("SELECT i FROM s.t", token).SingleAsync(token);
                read = row["i"]?.ToString();
            },
            CancellationToken.None);
        await Assert.That(read).IsEqualTo("3");
    }

    /// <summary>Schemas, qualified tables and session settings survive journal replay and checkpoints, while settings stay per handle.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SchemasSurviveReopen() => WithPathAsync(static async path =>
    {
        var token = CancellationToken.None;
        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await database.ExecuteSqlAsync("CREATE SCHEMA reporting", token);
            _ = await database.ExecuteSqlAsync("CREATE SCHEMA empty", token);
            _ = await database.ExecuteSqlAsync("USE reporting", token);
            _ = await database.ExecuteSqlAsync("CREATE TABLE t (i INTEGER)", token);
            _ = await database.ExecuteSqlAsync("INSERT INTO t VALUES (7)", token);
            _ = await database.ExecuteSqlAsync("CREATE SCHEMA gone", token);
            _ = await database.ExecuteSqlAsync("DROP SCHEMA gone", token);
        }

        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            await Assert.That(await ReadAsync(database.Current, "SELECT i FROM reporting.t")).IsEqualTo("7");
            await Assert.That(await ReadAsync(database.Current, "SELECT current_schema()")).IsEqualTo("main");
            await Assert.That(await ReadAsync(database.Current, "SELECT schema_name FROM information_schema.schemata ORDER BY schema_name"))
                .IsEqualTo("empty,information_schema,main,reporting");
            await database.CheckpointAsync(token);
        }

        await using var reopened = await DatabaseFile.OpenAsync(path, new(), token);
        await Assert.That(await ReadAsync(reopened.Current, "SELECT schema_name FROM information_schema.schemata ORDER BY schema_name"))
            .IsEqualTo("empty,information_schema,main,reporting");
        await Assert.That(await ReadAsync(reopened.Current, "SELECT i FROM reporting.t")).IsEqualTo("7");
    });
}
