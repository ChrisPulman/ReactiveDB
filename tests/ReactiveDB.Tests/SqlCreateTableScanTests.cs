// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks table creation boundaries before the transaction binds a schema or query.</summary>
public sealed class SqlCreateTableScanTests
{
    /// <summary>Preserves quoted punctuation, identifier characters and mode flags.</summary>
    /// <param name="sql">Normalized command.</param>
    /// <param name="name">Bound table.</param>
    /// <param name="body">Expected source.</param>
    /// <param name="query">Whether the source is a query.</param>
    /// <param name="preserve">Whether existing data is preserved.</param>
    /// <param name="replace">Whether replacement was requested.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(" CREATE TABLE entries (id INTEGER PRIMARY KEY); ", "entries", "id INTEGER PRIMARY KEY", false, false, false)]
    [Arguments("CREATE TABLE IF(x TEXT)", "IF", "x TEXT", false, false, false)]
    [Arguments("create\ttable if not exists A\u0301_9 (x TEXT DEFAULT 'a;''b') ;", "A\u0301_9", "x TEXT DEFAULT 'a;''b'", false, true, false)]
    [Arguments("CREATE OR REPLACE TABLE T AS\nSELECT ');(' AS x;", "T", "SELECT ');(' AS x", true, false, true)]
    [Arguments("CREATE TABLE ‿tmp AS SELECT 1", "‿tmp", "SELECT 1", true, false, false)]
    public async Task Captures(string sql, string name, string body, bool query, bool preserve, bool replace)
    {
        var accepted = SqlCreateTable.TryRead(sql, out var parsed);
        await Assert.That(accepted).IsTrue();
        await Assert.That(parsed.Name).IsEqualTo(name);
        await Assert.That(parsed.Source).IsEqualTo(body);
        await Assert.That(parsed.IsQuery).IsEqualTo(query);
        await Assert.That(parsed.Preserve).IsEqualTo(preserve);
        await Assert.That(parsed.Replace).IsEqualTo(replace);
    }

    /// <summary>Malformed or unrelated statements cannot take the creation path.</summary>
    /// <param name="sql">Unrecognized command.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments("CREATE")]
    [Arguments("CREATEVIEW x AS SELECT 1")]
    [Arguments("CREATE TABLE")]
    [Arguments("CREATE OR TABLE x (i INT)")]
    [Arguments("CREATE OR REPLACE VIEW x AS SELECT 1")]
    [Arguments("CREATE TABLE IF NOT x (i INT)")]
    [Arguments("CREATE TABLE IF NOT EXISTS (id INTEGER)")]
    [Arguments("CREATE TABLE ()")]
    [Arguments("CREATE TABLE t")]
    [Arguments("CREATE TABLE t ()")]
    [Arguments("CREATE TABLE t (i INT")]
    [Arguments("CREATE TABLE t AS ;")]
    [Arguments("CREATE TABLE t AS SELECT 1; SELECT 2")]
    [Arguments("CREATE TABLE t (x TEXT DEFAULT 'missing)")]
    [Arguments("CREATE TABLE t (i INT); DROP TABLE t; CREATE TABLE t (i INT)")]
    [Arguments("CREATE TABLE t AS SELECT 'x';;")]
    [Arguments("CREATE TABLE t (x TEXT);;")]
    public async Task Rejects(string sql) =>
        await Assert.That(SqlCreateTable.TryRead(sql, out _)).IsFalse();

    /// <summary>Normalizing comments must leave punctuation in SQL strings intact.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CommentedQuery()
    {
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("CREATE /* mode */ TABLE labels AS SELECT 'a;''b' AS label;", token);
        var row = await database.Current.QuerySql("SELECT label FROM labels", token).SingleAsync();
        await Assert.That(row["label"]).IsEqualTo("a;'b");
        var before = database.Current;
        await Assert.That(async () => await database.ExecuteSqlAsync("CREATE TABLE IF NOT EXISTS labels AS SELECT 1; DROP TABLE labels", token)).Throws<FormatException>();
        await Assert.That(database.Current).IsSameReferenceAs(before);
    }
}
