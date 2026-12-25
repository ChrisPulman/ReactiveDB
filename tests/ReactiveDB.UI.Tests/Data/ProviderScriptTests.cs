// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.Tests.Data;

/// <summary>Checks how scripts are divided and which ones a read-only connection accepts, without a server.</summary>
public sealed class ProviderScriptTests
{
    /// <summary>SQLite statements are divided at semicolons that the engine accepts as an end.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DividesSqlite()
    {
        const string trigger = "CREATE TRIGGER t AFTER INSERT ON a BEGIN DELETE FROM b; DELETE FROM c; END;";
        await Assert.That(Text(ProviderDialect.Sqlite, $"SELECT ';' AS a; /* ; */ {trigger} -- end;\nSELECT 2")).IsEqualTo($"SELECT ';' AS a;|/* ; */ {trigger}|-- end;\nSELECT 2");
        await Assert.That(Text(ProviderDialect.Sqlite, "SELECT 1; SELECT 2")).IsEqualTo("?SELECT 1;|?SELECT 2");
        await Assert.That(Text(ProviderDialect.Sqlite, "; ;-- nothing")).IsEmpty();
    }

    /// <summary>Servers receive whole scripts unless every statement is a query without side effects.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DividesOnlyQueriesForServers()
    {
        foreach (var dialect in new[] { ProviderDialect.PostgreSql, ProviderDialect.MySql })
        {
            await Assert.That(Text(dialect, "SELECT 1; SELECT ';'")).IsEqualTo("?SELECT 1;|?SELECT ';'");
            foreach (var script in new[]
            {
                "SELECT 1; DELETE FROM a",
                "WITH d AS (DELETE FROM a RETURNING *) SELECT * FROM d",
                "SELECT * INTO b FROM a",
                "SELECT setval('s', 1)",
                "SELECT nextval('s')",
                "CALL p()",
                "SELECT $$a; b$$; SELECT 2",
                @"SELECT 'a\'; DELETE FROM a; --'",
                "SELECT 1 /*!50000 ; DELETE FROM a */; SELECT 2",
            })
            {
                await Assert.That(Text(dialect, script)).IsEqualTo(script);
            }
        }

        await Assert.That(Text(ProviderDialect.PostgreSql, "SELECT $1::text")).IsEqualTo("?SELECT $1::text");
    }

    /// <summary>SQL Server batches end at GO lines outside strings, names and comments.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DividesSqlServerBatches()
    {
        const string script = "CREATE TABLE [a\nGO\n](n int)\nGO\nINSERT INTO a VALUES ('\nGO\n''')\n  go 3 \n/* /* x */\nGO\n*/ -- GO\nSELECT 1\nGO\n-- nothing\nGO\nSELECT 2 AS [go]; SELECT 3";
        await Assert.That(Text(ProviderDialect.SqlServer, script))
            .IsEqualTo("CREATE TABLE [a\nGO\n](n int)|INSERT INTO a VALUES ('\nGO\n''') x3|?/* /* x */\nGO\n*/ -- GO\nSELECT 1|?SELECT 2 AS [go];|?SELECT 3");
        await Assert.That(Text(ProviderDialect.SqlServer, "SELECT 1 GO\nSELECT 'x' DELETE FROM a")).IsEqualTo("SELECT 1 GO\nSELECT 'x' DELETE FROM a");
        await Assert.That(Text(ProviderDialect.SqlServer, "SELECT 1 SELECT 2")).IsEqualTo("SELECT 1 SELECT 2");
        await Assert.That(Text(ProviderDialect.SqlServer, "SELECT 1 UNION ALL SELECT 2 ORDER BY 1")).IsEqualTo("?SELECT 1 UNION ALL SELECT 2 ORDER BY 1");
        await Assert.That(Text(ProviderDialect.SqlServer, "WITH a AS (SELECT 1 AS n) SELECT * FROM a WHERE n IN (SELECT 1)")).StartsWith("?WITH");
        await Assert.That(Text(ProviderDialect.SqlServer, "SELECT [insert] FROM [into]")).StartsWith("?");
    }

    /// <summary>Scripts that could open a transaction are recognized, so that its state is read afterwards.</summary>
    /// <param name="sql">Script.</param>
    /// <param name="expected">Whether it could.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("BEGIN TRAN", true)]
    [Arguments("SET IMPLICIT_TRANSACTIONS ON", true)]
    [Arguments("EXEC p", true)]
    [Arguments("/*!50000 START TRANSACTION */", true)]
    [Arguments("SELECT a FROM b; DELETE FROM b", false)]
    public async Task RecognizesTransactions(string sql, bool expected) => await Assert.That(ProviderScript.MentionsTransaction(sql)).IsEqualTo(expected);

    /// <summary>Queries and settings of the connection are accepted on a read-only connection.</summary>
    /// <param name="sql">Script.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT last_update, write FROM a; -- DELETE")]
    [Arguments("WITH a AS (SELECT 1) SELECT 'INSERT' AS b FROM a")]
    [Arguments("BEGIN; SELECT 1; COMMIT")]
    [Arguments("EXPLAIN SELECT 1")]
    [Arguments("SELECT next, value FROM a; FETCH NEXT FROM c")]
    [Arguments("SET @a = 1; SHOW TABLES")]
    [Arguments("")]
    public async Task AcceptsReading(string sql)
    {
        foreach (var dialect in ProviderDialect.Servers)
        {
            await Assert.That(() => ReadOnlyScript.Check(dialect, sql)).ThrowsNothing();
        }
    }

    /// <summary>Changes are refused before anything runs, and the message names the word.</summary>
    /// <param name="sql">Script.</param>
    /// <param name="word">Refused word.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT 1; delete FROM a", "DELETE")]
    [Arguments("WITH d AS (DELETE FROM a RETURNING *) SELECT * FROM d", "DELETE")]
    [Arguments("SELECT * INTO b FROM a", "INTO")]
    [Arguments("SELECT nextval('s')", "NEXTVAL")]
    [Arguments("SELECT next value for s AS n", "NEXT VALUE FOR")]
    [Arguments("SELECT next, NEXT VALUE FOR s FROM t", "NEXT VALUE FOR")]
    [Arguments("CREATE TABLE a(n int)", "CREATE")]
    [Arguments("CALL p()", "CALL")]
    [Arguments("DO $$ BEGIN END $$", "DO")]
    [Arguments("SET TRANSACTION READ WRITE", "WRITE")]
    [Arguments("BEGIN READ WRITE", "WRITE")]
    [Arguments("SET default_transaction_read_only = off", "DEFAULT_TRANSACTION_READ_ONLY")]
    [Arguments("SELECT set_config('a', 'b', false)", "SET_CONFIG")]
    [Arguments(@"SELECT 'a\'; DROP TABLE a; --'", "DROP")]
    [Arguments("SET GLOBAL max_connections = 1", "GLOBAL")]
    public async Task RefusesChanges(string sql, string word)
    {
        foreach (var dialect in new[] { ProviderDialect.PostgreSql, ProviderDialect.MySql })
        {
            var error = await Assert.That(() => ReadOnlyScript.Check(dialect, sql)).Throws<InvalidOperationException>();
            await Assert.That(error!.Message).StartsWith($"'{word}' was not run");
        }
    }

    /// <summary>SQL Server statements are refused even without a semicolon before them.</summary>
    /// <param name="sql">Script.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT 1 DROP TABLE a")]
    [Arguments("SET NOCOUNT ON DELETE FROM a")]
    [Arguments("SELECT 1\nGO\nEXEC p")]
    [Arguments("SELECT 1\nGO\nUPDATE a SET n = 1")]
    [Arguments("EXEC p")]
    public async Task RefusesSqlServerChanges(string sql) => await Assert.That(() => ReadOnlyScript.Check(ProviderDialect.SqlServer, sql)).Throws<InvalidOperationException>();

    /// <summary>Divides a script and joins its parts.</summary>
    /// <param name="dialect">Adapter.</param>
    /// <param name="sql">Script.</param>
    /// <returns>Parts separated by vertical bars. A question mark precedes queries, and a count follows repeated batches.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Text(ProviderDialect dialect, string sql) => string.Join(
        '|',
        ProviderScript.Split(dialect, sql).ConvertAll(static unit => $"{(unit.IsQuery ? "?" : string.Empty)}{unit.Sql}{(unit.Repeat == 1 ? string.Empty : $" x{unit.Repeat}")}"));
}
