// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>IO-11 accepts an alias for the target of each change and for each source.</summary>
public sealed class SqlMutationAliasTests
{
    /// <summary>Two rows with a key.</summary>
    private const string Setup = "CREATE TABLE t (a INTEGER PRIMARY KEY, b INTEGER); INSERT INTO t VALUES (1, 10), (2, 20); CREATE TABLE q (id INTEGER); INSERT INTO q VALUES (1);";

    /// <summary>Aliases with and without AS and quotes select the same target.</summary>
    /// <param name="change">Statement.</param>
    /// <param name="sql">Query of the changed state.</param>
    /// <param name="expected">First column of each row.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("DELETE FROM t x", "SELECT a FROM t", "")]
    [Arguments("DELETE FROM t AS x", "SELECT a FROM t", "")]
    [Arguments("DELETE FROM t w", "SELECT a FROM t", "")]
    [Arguments("DELETE FROM t us", "SELECT a FROM t", "")]
    [Arguments("DELETE FROM t AS wher", "SELECT a FROM t", "")]
    [Arguments("DELETE FROM t USING q AS wher", "SELECT a FROM t", "")]
    [Arguments("DELETE FROM t USING q", "SELECT a FROM t", "")]
    [Arguments("DELETE FROM t USING q x", "SELECT a FROM t", "")]
    [Arguments("DELETE FROM t USING q source_rows", "SELECT a FROM t", "")]
    [Arguments("UPDATE t SET b = 5 FROM q wher WHERE t.a = wher.id", "SELECT b FROM t ORDER BY a", "5,20")]
    [Arguments("UPDATE t SET b = 5 FROM q AS wher", "SELECT b FROM t ORDER BY a", "5,5")]
    [Arguments("DELETE FROM t \"where\"", "SELECT a FROM t", "")]
    [Arguments("DELETE FROM t here WHERE here.a = 1", "SELECT a FROM t", "2")]
    [Arguments("DELETE FROM t sing USING (VALUES (1)) AS s(v) WHERE sing.a = s.v", "SELECT a FROM t", "2")]
    [Arguments("DELETE FROM t \"x y\" WHERE \"x y\".a = 1", "SELECT a FROM t", "2")]
    [Arguments("DELETE FROM t x WHERE x.a = 1", "SELECT a FROM t", "2")]
    [Arguments("INSERT INTO t x VALUES (3, 30)", "SELECT a FROM t ORDER BY a", "1,2,3")]
    [Arguments("INSERT INTO t AS x VALUES (3, 30)", "SELECT a FROM t ORDER BY a", "1,2,3")]
    [Arguments("INSERT INTO t \"x\" (b, a) VALUES (30, 3)", "SELECT a FROM t ORDER BY a", "1,2,3")]
    [Arguments("INSERT INTO t x SELECT 3, 30", "SELECT a FROM t ORDER BY a", "1,2,3")]
    [Arguments("INSERT INTO t x BY NAME SELECT 30 AS b, 3 AS a", "SELECT b FROM t ORDER BY a", "10,20,30")]
    [Arguments("INSERT INTO t x (a, b) VALUES (1, 5) ON CONFLICT (a) DO UPDATE SET b = x.b + excluded.b", "SELECT b FROM t ORDER BY a", "15,20")]
    [Arguments("INSERT INTO t (a, b) VALUES (1, 5) ON CONFLICT (a) DO UPDATE SET b = t.b + excluded.b", "SELECT b FROM t ORDER BY a", "15,20")]
    [Arguments("INSERT OR REPLACE INTO t x VALUES (1, 7)", "SELECT b FROM t ORDER BY a", "7,20")]
    [Arguments("INSERT INTO t FROM (SELECT 3 AS a, 30 AS b)", "SELECT a FROM t ORDER BY a", "1,2,3")]
    [Arguments("UPDATE t x SET b = x.b + 1 WHERE x.a = 1", "SELECT b FROM t ORDER BY a", "11,20")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Targets(string change, string sql, string expected) => ReadsAsync(Setup + change, sql, expected);

    /// <summary>Quoted source aliases qualify columns.</summary>
    /// <param name="sql">Query.</param>
    /// <param name="expected">First column of each row.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT x.a FROM t \"x\" ORDER BY x.a", "1,2")]
    [Arguments("SELECT \"x\".a FROM t x ORDER BY 1", "1,2")]
    [Arguments("SELECT \"x y\".a FROM t \"x y\" JOIN t z ON \"x y\".a = z.a WHERE z.b = 20", "2")]
    [Arguments("SELECT r.\"i i\" FROM range(2) AS r(\"i i\") ORDER BY 1", "0,1")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Sources(string sql, string expected) => ReadsAsync(Setup, sql, expected);

    /// <summary>An insertion separates its target, its alias and its input.</summary>
    /// <param name="sql">Statement.</param>
    /// <param name="returning">Whether changed rows are projected.</param>
    /// <param name="alias">Expected alias, or empty text.</param>
    /// <param name="input">Expected input.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("INSERT INTO t VALUES (1)", false, "", "VALUES (1)")]
    [Arguments("insert or ignore into t values (1)", false, "", "values (1)")]
    [Arguments("INSERT INTO t (a) VALUES (1) RETURNING a", true, "", "VALUES (1)")]
    [Arguments("INSERT INTO t x VALUES (1)", false, "x", "VALUES (1)")]
    [Arguments("INSERT INTO t as x VALUES (1) RETURNING a", true, "x", "VALUES (1)")]
    [Arguments("INSERT OR REPLACE INTO t x VALUES (1) RETURNING a", true, "x", "VALUES (1)")]
    [Arguments("INSERT INTO é VALUES (1)", false, "", "VALUES (1)")]
    [Arguments("INSERT INTO é x VALUES (1)", false, "x", "VALUES (1)")]
    [Arguments("INSERT INTO t é VALUES (1)", false, "é", "VALUES (1)")]
    [Arguments("INSERT INTO t valuesé VALUES (1)", false, "valuesé", "VALUES (1)")]
    [Arguments("INSERT INTO t x", false, "", "AS x")]
    [Arguments("INSERT INTO t x RETURNING a", true, "", "AS x")]
    public async Task InsertionParts(string sql, bool returning, string alias, string input)
    {
        var match = SqlCommand.Parse(sql, returning);
        await Assert.That(match.Groups[nameof(alias)].Value).IsEqualTo(alias);
        await Assert.That(match.Groups[nameof(input)].Value).IsEqualTo(input);
    }

    /// <summary>Text that is not an insertion fails with the statement error.</summary>
    /// <param name="sql">Statement.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("INSERT")]
    [Arguments("INSERT INTO")]
    [Arguments("INSERT INTO t")]
    [Arguments("INSERT t VALUES (1)")]
    [Arguments("INSERT OR REPLACE t VALUES (1)")]
    [Arguments("INSERTS INTO t VALUES (1)")]
    public async Task InsertionErrors(string sql)
    {
        await Assert.That(() => SqlCommand.Parse(sql, returning: false)).Throws<FormatException>();
        await Assert.That(() => SqlCommand.Parse(sql, returning: true)).Throws<FormatException>();
    }

    /// <summary>A malformed alias or a misspelled clause changes no row.</summary>
    /// <param name="sql">Statement.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("DELETE FROM t WHEER")]
    [Arguments("DELETE FROM t usign")]
    [Arguments("DELETE FROM t WHER")]
    [Arguments("DELETE FROM t USING q WHER")]
    [Arguments("DELETE FROM t USING q WHER t.a = q.id")]
    [Arguments("UPDATE t SET b = 0 FROM q wher")]
    [Arguments("DELETE FROM t USING (SELECT id FROM q) WHEER")]
    [Arguments("DELETE FROM t HERE")]
    [Arguments("DELETE FROM t WHERRE;")]
    [Arguments("DELETE FROM t whwre")]
    [Arguments("DELETE FROM t USIN")]
    [Arguments("DELETE FROM t RETURNIN")]
    [Arguments("DELETE FROM t WHER RETURNING a")]
    [Arguments("DELETE FROM t WHERE")]
    [Arguments("DELETE FROM t x y")]
    [Arguments("INSERT INTO t x y VALUES (3, 30)")]
    [Arguments("INSERT INTO t AS VALUES (3, 30)")]
    [Arguments("INSERT INTO t x")]
    public async Task Rejections(string sql)
    {
        var database = new Database();
        await SetupAsync(database, Setup);
        await Assert.That(async () => await database.ExecuteSqlAsync(sql, CancellationToken.None)).Throws<FormatException>();
        await Assert.That(await ReadAsync(database.Current, "SELECT b FROM t ORDER BY a")).IsEqualTo("10,20");
    }

    /// <summary>The error for a probable misspelling names the word and the way to keep it as an alias.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MisspellingMessage()
    {
        var error = await Assert.That(static () => SqlCommand.Parse("DELETE FROM t wher", returning: false)).Throws<FormatException>();
        await Assert.That(static () => SqlCommand.Parse("DELETE FROM t wher RETURNING a", returning: true)).Throws<FormatException>().WithMessageContaining("wher");
        await Assert.That(error!.Message).Contains("'wher' after the DELETE target").And.Contains("write AS before the alias");
    }
}
