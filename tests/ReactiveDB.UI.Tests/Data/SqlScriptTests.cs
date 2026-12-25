// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.Tests.Data;

/// <summary>Checks script splitting and classification.</summary>
public sealed class SqlScriptTests
{
    /// <summary>Separators inside quotes and comments do not split a script.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SplitsOnlyAtStatementEnds()
    {
        const string script = "SELECT 'a;b' ; -- one; two\n/* x; y */ INSERT INTO \"t;u\" VALUES ('it''s;');;  ; DELETE FROM t";
        var statements = SqlScript.Split(script);
        await Assert.That(statements[0]).IsEqualTo("SELECT 'a;b'");
        await Assert.That(statements[1]).EndsWith("VALUES ('it''s;')");
        await Assert.That(statements[^1]).IsEqualTo("DELETE FROM t");
        await Assert.That(SqlScript.Split(" -- only a comment\n ;").Count).IsEqualTo(0);
    }

    /// <summary>Statements are classified by the operation that they perform.</summary>
    /// <param name="sql">Statement.</param>
    /// <param name="expected">Expected kind name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("select 1", "Query")]
    [Arguments("/* c */ -- d\n(SELECT 1)", "Query")]
    [Arguments("WITH a AS (SELECT 1) SELECT * FROM a", "Query")]
    [Arguments("WITH a AS (SELECT 1) INSERT INTO b SELECT * FROM a", "Command")]
    [Arguments("WITH a AS (SELECT 1) DELETE FROM b RETURNING id", "Returning")]
    [Arguments("INSERT INTO a VALUES (1) RETURNING *", "Returning")]
    [Arguments("INSERT INTO a VALUES ('returning')", "Command")]
    [Arguments("SELECT nextval('s')", "Returning")]
    [Arguments("SELECT nextval FROM t", "Query")]
    [Arguments("PRAGMA create_fts_index('t', 'id', 'x')", "Command")]
    [Arguments("PRAGMA drop_fts_index('t')", "Command")]
    [Arguments("PRAGMA table_info('t')", "Query")]
    [Arguments("INSERT INTO returning VALUES (1)", "Command")]
    [Arguments("UPDATE t SET returning = 1 WHERE returning > 0", "Command")]
    [Arguments("DELETE FROM t WHERE a = 1 RETURNING a", "Returning")]
    [Arguments("BEGIN; COMMIT", "Transaction")]
    [Arguments("CREATE TABLE a(b INTEGER)", "Command")]
    [Arguments("", "Command")]
    public async Task ClassifiesStatements(string sql, string expected) =>
        await Assert.That(SqlScript.Classify(sql).ToString()).IsEqualTo(expected);

    /// <summary>Only catalog statements request an explorer refresh.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DetectsCatalogChanges()
    {
        await Assert.That(SqlScript.ChangesCatalog("SELECT 1; drop table a")).IsTrue();
        await Assert.That(SqlScript.ChangesCatalog("INSERT INTO a VALUES ('create')")).IsFalse();
        await Assert.That(SqlScript.ChangesCounts("SELECT 1; insert into a VALUES (1)")).IsTrue();
        await Assert.That(SqlScript.ChangesCounts("UPDATE a SET b = 'delete'")).IsFalse();
        await Assert.That(SqlScript.SourceName("SELECT a FROM Sheet1 LIMIT 1")).IsEqualTo("Sheet1");
        await Assert.That(SqlScript.SourceName("SELECT 1")).IsNull();
        await Assert.That(FileFunction.IsUsed("SELECT * FROM read_csv ('a')")).IsTrue();
        await Assert.That(FileFunction.IsUsed("SELECT read_csv, 'glob(' FROM a")).IsFalse();
    }
}
