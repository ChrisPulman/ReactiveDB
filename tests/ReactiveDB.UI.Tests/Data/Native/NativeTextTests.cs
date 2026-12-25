// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Native;

namespace ReactiveDB.UI.Tests.Data.Native;

/// <summary>Checks how statements are rewritten before they run.</summary>
public sealed class NativeTextTests
{
    /// <summary>Rows kept by the caller.</summary>
    private const int Kept = 100;

    /// <summary>Names without a schema refer to the selected schema when a statement runs directly on the database.</summary>
    /// <param name="sql">Statement.</param>
    /// <param name="expected">Statement for the database.</param>
    /// <param name="catalog">Database that it names, or empty text for the selected one.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT * FROM t", "SELECT * FROM k.t AS t", "")]
    [Arguments("SELECT t.a FROM t x JOIN other ON other.a = x.a", "SELECT t.a FROM k.t x JOIN other ON other.a = x.a", "")]
    [Arguments("INSERT INTO t SELECT * FROM range(3)", "INSERT INTO k.t SELECT * FROM range(3)", "")]
    [Arguments("DELETE FROM t WHERE a = 't'", "DELETE FROM k.t WHERE a = 't'", "")]
    [Arguments("WITH t AS (SELECT 1 AS a) SELECT * FROM t", "WITH t AS (SELECT 1 AS a) SELECT * FROM t", "")]
    [Arguments("CREATE TABLE new (a INTEGER)", "CREATE TABLE k.new (a INTEGER)", "")]
    [Arguments("CREATE TEMP TABLE new (a INTEGER)", "CREATE TEMP TABLE new (a INTEGER)", "")]
    [Arguments("CREATE INDEX i ON t (a)", "CREATE INDEX i ON k.t (a)", "")]
    [Arguments("CREATE SEQUENCE s START 5", "CREATE SEQUENCE s START 5", "")]
    [Arguments("SELECT * FROM o.main.x", "SELECT * FROM main.x", "o")]
    [Arguments("UPDATE o.x SET a = 1", "UPDATE x SET a = 1", "o")]
    public async Task QualifiesNames(string sql, string expected, string catalog)
    {
        var scope = NativeScope.Primary with { Schema = "k", Tables = NativeWords.Set("t") };
        var target = NativeNameBinder.Bind(sql, scope, NativeWords.Set("o"))!;
        await Assert.That(target.Sql).IsEqualTo(expected);
        await Assert.That(target.Catalog ?? string.Empty).IsEqualTo(catalog);
    }

    /// <summary>A statement that names several databases cannot run directly on one of them.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RecognizesSeveralDatabases() =>
        await Assert.That(NativeNameBinder.Bind("SELECT * FROM o.x JOIN p.y ON true", NativeScope.Primary, NativeWords.Set("o", "p"))).IsNull();

    /// <summary>Only sorted queries without a limit are limited.</summary>
    /// <param name="sql">Query.</param>
    /// <param name="isLimited">Whether a limit is added.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT * FROM t ORDER BY a", true)]
    [Arguments("SELECT * FROM t ORDER BY a -- last", true)]
    [Arguments("WITH q AS (SELECT * FROM t LIMIT 5) SELECT * FROM q ORDER BY a", true)]
    [Arguments("SELECT a FROM t UNION ALL SELECT a FROM t ORDER BY a", true)]
    [Arguments("SELECT * FROM t", false)]
    [Arguments("SELECT * FROM t ORDER BY a LIMIT 10", false)]
    [Arguments("SELECT * FROM t ORDER BY a FETCH FIRST 5 ROWS ONLY", false)]
    [Arguments("SELECT * FROM t ORDER BY a OFFSET 5", false)]
    [Arguments("SELECT row_number() OVER (ORDER BY a) FROM t", false)]
    [Arguments("(SELECT * FROM t ORDER BY a)", false)]
    [Arguments("DESCRIBE SELECT * FROM t ORDER BY a", false)]
    [Arguments("SELECT 'ORDER BY' FROM t", false)]
    public async Task LimitsSortedQueries(string sql, bool isLimited)
    {
        await Assert.That(RowLimit.Apply(sql, Kept)).IsEqualTo(isLimited ? $"{sql}\nLIMIT {Kept + 1}" : sql);
        await Assert.That(RowLimit.Apply(sql, 0)).IsEqualTo(sql);
    }

    /// <summary>Parameters are found outside quoted text, and their values can be written into a query.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FindsParameters()
    {
        const string named = "SELECT $a, '$b', $a, $day -- $c";
        await Assert.That(string.Join(',', SqlMarkers.Find(named))).IsEqualTo("a,day");
        await Assert.That(string.Join(',', SqlMarkers.Find("SELECT ?, '?', ?"))).IsEqualTo("1,2");
        await Assert.That(SqlMarkers.Find("SELECT 1").Count).IsEqualTo(0);
        var values = new Dictionary<string, object?> { ["a"] = "it's", ["day"] = DateOnly.FromDateTime(DateTime.UnixEpoch), ["1"] = Kept, ["2"] = null };
        await Assert.That(SqlMarkers.Inline(named, values)).IsEqualTo("SELECT 'it''s', '$b', 'it''s', CAST('1970-01-01' AS DATE) -- $c");
        await Assert.That(SqlMarkers.Inline("SELECT ?, '?', ?", values)).IsEqualTo("SELECT 100, '?', NULL");
        await Assert.That(() => SqlMarkers.Inline("SELECT $none", values)).Throws<ArgumentException>().WithMessageContaining("'none'");
    }
}
