// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>IO-11 accepts quoted table and column names in definitions, changes and queries.</summary>
public sealed class SqlQuotedIdentifierTests
{
    /// <summary>Tables whose names need quotes: spaces, dots, keywords, quotes and letters outside ASCII.</summary>
    private const string Setup = """"
        CREATE TABLE "order items" ("item id" INTEGER PRIMARY KEY, "a.b" VARCHAR, "select" INTEGER DEFAULT 4, "Ünï" DOUBLE, "say ""hi""" INTEGER);
        INSERT INTO "order items" VALUES (1, 'x', 4, 1.5, 7), (2, 'y', 5, 2.5, 8);
        CREATE TABLE plain (a INTEGER, b INTEGER);
        INSERT INTO plain VALUES (1, 10), (2, 20), (2, 30);
        """";

    /// <summary>Queries read quoted names in every clause.</summary>
    /// <param name="sql">Query.</param>
    /// <param name="expected">First column of each row.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT \"item id\" FROM \"order items\" ORDER BY \"item id\" DESC", "2,1")]
    [Arguments("SELECT \"ITEM ID\" FROM \"ORDER ITEMS\" WHERE \"a.b\" = 'y'", "2")]
    [Arguments("SELECT o.\"a.b\" FROM \"order items\" o WHERE o.\"select\" = 4", "x")]
    [Arguments("SELECT \"o o\".\"say \"\"hi\"\"\" FROM \"order items\" AS \"o o\" ORDER BY \"o o\".\"item id\"", "7,8")]
    [Arguments("SELECT \"order items\".\"Ünï\" FROM \"order items\" WHERE \"item id\" = 2", "2.5")]
    [Arguments("SELECT p.b FROM plain p JOIN \"order items\" i ON p.a = i.\"item id\" WHERE i.\"a.b\" = 'y' ORDER BY p.b", "20,30")]
    [Arguments("SELECT \"a b\".x FROM (SELECT a AS x FROM plain) AS \"a b\" ORDER BY 1", "1,2,2")]
    [Arguments("SELECT sum(\"select\") FROM \"order items\" GROUP BY \"select\" HAVING sum(\"select\") > 4", "5")]
    [Arguments("WITH \"c t\"(\"n n\") AS (SELECT 3) SELECT \"n n\" FROM \"c t\"", "3")]
    [Arguments("SELECT q.\"count(*)\" FROM (SELECT count(*) FROM plain) q", "3")]
    [Arguments("SELECT \"count(*)\" AS n FROM (SELECT count(*) FROM plain) q ORDER BY \"count(*)\"", "3")]
    [Arguments("SELECT * RENAME (\"item id\" AS \"new id\") FROM \"order items\" ORDER BY \"item id\"", "1,2")]
    [Arguments("SELECT COLUMNS('^item') FROM \"order items\" ORDER BY \"item id\"", "1,2")]
    [Arguments("SELECT COLUMNS(['a.b']) FROM \"order items\" ORDER BY \"item id\"", "x,y")]
    [Arguments("SELECT COLUMNS(c -> c = 'a.b') FROM \"order items\" ORDER BY \"item id\"", "x,y")]
    [Arguments("SELECT n FROM (UNPIVOT \"order items\" ON \"item id\", \"select\" INTO NAME n VALUE v) ORDER BY n", "item id,item id,select,select")]
    [Arguments("SELECT column_name FROM information_schema.columns WHERE table_name = 'order items'", "item id,a.b,select,Ünï,say \"hi\"")]
    [Arguments("SELECT name FROM pragma_table_info('order items')", "item id,a.b,select,Ünï,say \"hi\"")]
    [Arguments("SELECT column_name FROM pragma_storage_info('\"order items\"') WHERE column_id = 1", "a.b")]
    [Arguments("DESCRIBE \"order items\"", "item id,a.b,select,Ünï,say \"hi\"")]
    [Arguments("SUMMARIZE \"order items\"", "item id,a.b,select,Ünï,say \"hi\"")]
    [Arguments("SHOW TABLES", "order items,plain")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Queries(string sql, string expected) => ReadsAsync(Setup, sql, expected);

    /// <summary>Definitions and changes accept quoted names.</summary>
    /// <param name="change">Script.</param>
    /// <param name="sql">Query of the changed state.</param>
    /// <param name="expected">First column of each row.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("UPDATE \"order items\" SET \"a.b\" = 'z' WHERE \"item id\" = 1", "SELECT \"a.b\" FROM \"order items\" ORDER BY \"item id\"", "z,y")]
    [Arguments("DELETE FROM \"order items\" WHERE \"select\" = 4", "SELECT \"item id\" FROM \"order items\"", "2")]
    [Arguments("INSERT INTO \"order items\" (\"item id\") VALUES (3)", "SELECT \"select\" FROM \"order items\" WHERE \"item id\" = 3", "4")]
    [Arguments(
        "INSERT INTO \"order items\" (\"item id\", \"a.b\") VALUES (1, 'n') ON CONFLICT (\"item id\") DO UPDATE SET \"a.b\" = excluded.\"a.b\"",
        "SELECT \"a.b\" FROM \"order items\" ORDER BY \"item id\"",
        "n,y")]
    [Arguments("ALTER TABLE \"order items\" RENAME COLUMN \"a.b\" TO \"c d\"", "SELECT \"c d\" FROM \"order items\" ORDER BY \"item id\"", "x,y")]
    [Arguments("ALTER TABLE \"order items\" ADD COLUMN \"new one\" INTEGER DEFAULT 9", "SELECT \"new one\" FROM \"order items\"", "9,9")]
    [Arguments("ALTER TABLE \"order items\" RENAME TO \"old.items\"", "SELECT \"item id\" FROM \"old.items\"", "1,2")]
    [Arguments("CREATE TABLE \"a.b\" (\"from\" INTEGER); INSERT INTO \"a.b\" VALUES (6)", "SELECT \"from\" FROM \"a.b\"", "6")]
    [Arguments("CREATE TABLE \"a.b\" (\"from\" INTEGER)", "DESCRIBE \"a.b\"", "from")]
    [Arguments("CREATE TABLE \"copy of\" AS SELECT \"item id\" AS \"n n\" FROM \"order items\"", "SELECT \"n n\" FROM \"copy of\"", "1,2")]
    [Arguments("CREATE VIEW \"v w\" (\"c 1\") AS SELECT \"a.b\" FROM \"order items\"", "SELECT \"c 1\" FROM \"v w\" ORDER BY \"c 1\"", "x,y")]
    [Arguments("CREATE VIEW v AS SELECT \"a.b\" FROM \"order items\"", "SELECT \"a.b\" FROM v ORDER BY \"a.b\"", "x,y")]
    [Arguments("CREATE TABLE words (select INTEGER); INSERT INTO words VALUES (9); CREATE VIEW label AS SELECT select AS \"Item ID\" FROM words", "SELECT \"Item ID\" FROM label", "9")]
    [Arguments("CREATE SCHEMA \"my s\"; CREATE TABLE \"my s\".\"t t\" (i INTEGER); INSERT INTO \"my s\".\"t t\" VALUES (8)", "SELECT i FROM \"my s\".\"t t\"", "8")]
    [Arguments("CREATE TEMP TABLE \"t t\" (\"x y\" INTEGER); INSERT INTO \"t t\" VALUES (5)", "SELECT \"x y\" FROM \"t t\"", "5")]
    [Arguments("CREATE INDEX \"ix 1\" ON \"order items\" (\"a.b\")", "SELECT index_name FROM reactivedb_indexes() WHERE index_name = 'ix 1'", "ix 1")]
    [Arguments(
        "CREATE INDEX \"ix 1\" ON \"order items\" (\"a.b\")",
        "SELECT sql FROM reactivedb_indexes() WHERE index_name = 'ix 1'",
        "CREATE INDEX \"ix 1\" ON \"order items\" (\"a.b\")")]
    [Arguments("CREATE INDEX \"ix 1\" ON \"order items\" (\"a.b\"); DROP INDEX \"ix 1\"; DROP TABLE \"order items\"", "SHOW TABLES", "plain")]
    [Arguments("TRUNCATE \"order items\"", "SELECT count(*) FROM \"order items\"", "0")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Changes(string change, string sql, string expected) => ReadsAsync(Setup + change, sql, expected);

    /// <summary>Failures keep their type and name the object as it was written.</summary>
    /// <param name="sql">Failing statement.</param>
    /// <param name="error">Exception type.</param>
    /// <param name="message">Part of the message.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT \"no such\" FROM \"order items\"", typeof(ArgumentException), "'no such'")]
    [Arguments("SELECT 1 FROM \"no.such\"", typeof(KeyNotFoundException), "Unknown table 'no.such'.")]
    [Arguments("DESCRIBE \"main.plain\"", typeof(KeyNotFoundException), "Unknown relation 'main.plain'.")]
    [Arguments("INSERT INTO \"order items\" (\"item id\") VALUES (1)", typeof(InvalidOperationException), "Duplicate primary key.")]
    [Arguments("INSERT INTO \"order items\" (\"no such\") VALUES (1)", typeof(FormatException), "")]
    [Arguments("UPDATE \"order items\" SET \"no such\" = 1", typeof(FormatException), "'no such'")]
    [Arguments("CREATE TABLE \"order items\" (i INTEGER)", typeof(InvalidOperationException), "Table already exists.")]
    [Arguments("CREATE TABLE \"\" (i INTEGER)", typeof(FormatException), "")]
    [Arguments("CREATE TABLE t (\"\" INTEGER)", typeof(FormatException), "")]
    [Arguments("CREATE TABLE \"t (i INTEGER)", typeof(ArgumentException), "Unterminated quoted literal.")]
    [Arguments("CREATE TABLE t (\"a b\" INTEGER, \"A B\" INTEGER)", typeof(FormatException), "")]
    [Arguments("CREATE SEQUENCE \"s s\"", typeof(FormatException), "Sequence names must be ordinary words.")]
    [Arguments("SELECT CAST(1 AS \"no type\")", typeof(FormatException), "'no type'")]
    [Arguments("SELECT 2 AS \"v\"\"", typeof(FormatException), "")]
    public async Task Rejections(string sql, Type error, string message)
    {
        var database = new Database();
        await SetupAsync(database, Setup);
        var before = database.Current.Version;
        var thrown = await Assert.That(async () => await RunAsync(database, sql)).Throws<Exception>();
        await Assert.That(thrown!.GetType()).IsEqualTo(error);
        await Assert.That(thrown.Message).Contains(message);
        await Assert.That(thrown.Message.Contains(SqlQuotedNames.Marker)).IsFalse();
        await Assert.That(database.Current.Version).IsEqualTo(before);
    }

    /// <summary>Constraint failures name both quoted tables.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ForeignKeyNamesBothTables()
    {
        var database = new Database();
        await SetupAsync(database, $"{Setup}CREATE TABLE \"c d\" (\"ref id\" INTEGER REFERENCES \"order items\" (\"item id\")); INSERT INTO \"c d\" VALUES (1)");
        var missing = await Assert.That(async () => await RunAsync(database, "INSERT INTO \"c d\" VALUES (77)")).Throws<InvalidOperationException>();
        await Assert.That(missing!.Message).Contains("'c d'").And.Contains("'order items'");
        var used = await Assert.That(async () => await RunAsync(database, "DELETE FROM \"order items\" WHERE \"item id\" = 1")).Throws<InvalidOperationException>();
        await Assert.That(used!.Message).Contains("'c d'").And.Contains("'order items'");
    }

    /// <summary>Result rows, returned rows and plans use the written names.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ResultsUseWrittenNames()
    {
        var token = CancellationToken.None;
        var database = new Database();
        await SetupAsync(database, Setup);
        var row = await database.Current.QuerySql("SELECT *, \"select\" + 1 FROM \"order items\" WHERE \"item id\" = 1", token).SingleAsync(token);
        await Assert.That(string.Join('|', row.Keys)).IsEqualTo("item id|a.b|select|Ünï|say \"hi\"|\"select\" + 1");
        await Assert.That(row["ITEM ID"]).IsEqualTo(1);
        var returned = await database.ExecuteReturningAsync("UPDATE \"order items\" SET \"select\" = 6 WHERE \"item id\" = 1 RETURNING \"select\", \"a.b\" AS \"x y\"", token);
        await Assert.That(string.Join('|', returned[0].Keys)).IsEqualTo("select|x y");
        await foreach (var step in database.Current.QuerySql("EXPLAIN SELECT \"a.b\" FROM \"order items\" WHERE \"item id\" = 1", token))
        {
            await Assert.That(Convert.ToString(step["explain_value"], System.Globalization.CultureInfo.InvariantCulture)!.Contains(SqlQuotedNames.Marker)).IsFalse();
        }
    }
}
