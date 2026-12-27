// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>A reserved word that was stored without quotes, as earlier releases stored it, is the same object as its quoted name.</summary>
public sealed class SqlReservedNameLookupTests
{
    /// <summary>Objects stored as plain reserved words.</summary>
    private const string Setup = """
        CREATE SCHEMA s;
        CREATE SCHEMA order;
        CREATE TABLE s.order (i INTEGER);
        CREATE TABLE values (i INTEGER);
        CREATE TABLE order.t (i INTEGER);
        INSERT INTO s."order" VALUES (1);
        INSERT INTO "values" VALUES (2);
        INSERT INTO "order".t VALUES (3);
        """;

    /// <summary>Reads find the object by its quoted name.</summary>
    /// <param name="sql">Query.</param>
    /// <param name="expected">Expected values.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT i FROM s.\"order\"", "1")]
    [Arguments("SELECT i FROM \"values\"", "2")]
    [Arguments("SELECT i FROM main.\"values\"", "2")]
    [Arguments("SELECT i FROM \"order\".t", "3")]
    [Arguments("SELECT column_name FROM pragma_storage_info('s.\"order\"')", "i")]
    [Arguments("SELECT column_name FROM pragma_storage_info('\"values\"')", "i")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Reads(string sql, string expected) => ReadsAsync(Setup, sql, expected);

    /// <summary>Writes and definitions change the stored object.</summary>
    /// <param name="sql">Statements.</param>
    /// <param name="query">Query of the result.</param>
    /// <param name="expected">Expected values.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("INSERT INTO s.\"order\" VALUES (5)", "SELECT sum(i) FROM s.\"order\"", "6")]
    [Arguments("INSERT INTO \"values\" VALUES (5)", "SELECT sum(i) FROM \"values\"", "7")]
    [Arguments("UPDATE s.\"order\" SET i = 8", "SELECT i FROM s.\"order\"", "8")]
    [Arguments("DELETE FROM s.\"order\"", "SELECT count(*) FROM s.\"order\"", "0")]
    [Arguments("ALTER TABLE s.\"order\" ADD COLUMN k INTEGER DEFAULT 4", "SELECT k FROM s.\"order\"", "4")]
    [Arguments("DROP TABLE s.\"order\"", "SELECT count(*) FROM information_schema.tables WHERE table_schema = 's'", "0")]
    [Arguments("DROP TABLE \"values\"", "SELECT count(*) FROM information_schema.tables WHERE table_schema = 'main'", "0")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Writes(string sql, string query, string expected) => ReadsAsync($"{Setup}{sql};", query, expected);

    /// <summary>A second table with the same name is an error and a missing name is reported as written.</summary>
    /// <param name="sql">Statement.</param>
    /// <param name="message">Expected text of the message.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("CREATE TABLE main.\"values\" (i INTEGER)", "already exists")]
    [Arguments("CREATE TABLE s.\"order\" (i INTEGER)", "already exists")]
    [Arguments("DROP TABLE \"group\"", "'group'")]
    [Arguments("SELECT i FROM s.\"group\"", "'s.group'")]
    [Arguments("SELECT i FROM \"group\".t", "'group'")]
    [Arguments("SELECT * FROM pragma_storage_info('s.\"group\"')", "'s.group'")]
    public async Task Rejects(string sql, string message)
    {
        var database = new Database();
        await SetupAsync(database, Setup);
        var error = await Assert.That(async () => await RunAsync(database, sql)).Throws<Exception>();
        await Assert.That(error!.Message).Contains(message);
    }

    /// <summary>A quoted table stays separate from the name that another schema uses.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task QuotedDefinition() => ReadsAsync(
        "CREATE TABLE \"order\" (i INTEGER); CREATE TEMP TABLE \"group\" (i INTEGER); INSERT INTO \"order\" VALUES (1); INSERT INTO \"group\" VALUES (2);",
        "SELECT i FROM \"order\" UNION ALL SELECT i FROM \"group\" ORDER BY i",
        "1,2");

    /// <summary>The API drops a table by its written name and by its catalog key.</summary>
    /// <param name="name">Table name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("t t")]
    [Arguments("order")]
    [Arguments("plain")]
    public async Task DropsByName(string name)
    {
        foreach (var key in (string[])[name, SqlQuotedNames.Encode(name)])
        {
            var database = new Database();
            await SetupAsync(database, $"CREATE TABLE \"{name}\" (i INTEGER);");
            _ = await database.WriteAsync(
                async (transaction, _) =>
                {
                    transaction.Drop(key);
                    await Assert.That(() => transaction.Drop(key)).Throws<KeyNotFoundException>();
                },
                CancellationToken.None);
            await Assert.That(await ReadAsync(database.Current, "SELECT count(*) FROM information_schema.tables WHERE table_schema = 'main'")).IsEqualTo("0");
        }
    }

    /// <summary>Session functions and settings report the written schema name.</summary>
    /// <param name="schema">Schema definition.</param>
    /// <param name="name">Written schema name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("\"my s\"", "my s")]
    [Arguments("\"order\"", "order")]
    [Arguments("order", "order")]
    [Arguments("plain", "plain")]
    public async Task SessionSchema(string schema, string name)
    {
        var token = CancellationToken.None;
        var database = new Database();
        await SetupAsync(database, $"CREATE SCHEMA {schema};");
        await using var connection = new DatabaseConnection(database);
        _ = await connection.ExecuteSqlAsync($"SET schema = '{name}'", token);
        _ = await connection.ExecuteSqlAsync("CREATE TABLE t (i INTEGER)", token);
        foreach (var expression in (string[])["current_schema()", "current_setting('schema')", "current_setting('search_path')", "current_schemas(false)[1]"])
        {
            var row = await connection.QuerySql($"SELECT {expression} AS v", token).SingleAsync(token);
            await Assert.That((string?)row["v"]).IsEqualTo(name);
        }

        await Assert.That(await ReadAsync(database.Current, "SELECT table_schema FROM information_schema.tables WHERE table_name = 't'")).IsEqualTo(name);
        await Assert.That(async () => await connection.ExecuteSqlAsync("SET schema = 'group'", token)).Throws<KeyNotFoundException>();
    }

    /// <summary>Storage details find quoted names in the primary and in an attached database.</summary>
    /// <param name="path">Table path.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("archive.\"order\"")]
    [Arguments("archive.s.\"order\"")]
    [Arguments("archive.\"t t\"")]
    public async Task AttachedStorage(string path)
    {
        var token = CancellationToken.None;
        var attached = new Database();
        await SetupAsync(
            attached,
            """
            CREATE SCHEMA s;
            CREATE TABLE order (i INTEGER);
            CREATE TABLE s.order (i INTEGER);
            CREATE TABLE "t t" (i INTEGER);
            INSERT INTO "order" VALUES (1);
            INSERT INTO s."order" VALUES (1);
            INSERT INTO "t t" VALUES (1);
            """);
        await using var connection = new DatabaseConnection(new Database());
        await connection.AttachAsync("archive", attached, false, token);
        var row = await connection.QuerySql($"SELECT column_name FROM pragma_storage_info('{path}')", token).FirstAsync(token);
        await Assert.That((string?)row["column_name"]).IsEqualTo("i");
        await Assert.That(async () => await connection.QuerySql("SELECT * FROM pragma_storage_info('archive.\"no pe\"')", token).ToArrayAsync(token)).Throws<KeyNotFoundException>();
    }
}
