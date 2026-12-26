// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Validates literal catalog table expansion and union binding.</summary>
public sealed class SqlQueryTableTests
{
    /// <summary>Simple catalog input shared by binding tests.</summary>
    private const string CreateInput = "CREATE TABLE a AS SELECT 1 AS x";

    /// <summary>Duplicate list cardinality.</summary>
    private const int DuplicateCount = 2;

    /// <summary>Value of the differently named input.</summary>
    private const int SecondValue = 2;

    /// <summary>Projects and filters scalar and list inputs using aliases.</summary>
    /// <param name="source">Source expression.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("query_table('a')")]
    [Arguments("QuErY_TaBlE('a')")]
    [Arguments("query_table(['a'])")]
    [Arguments("query_table(['a','a'], false)")]
    [Arguments("query_table(['a','a'], by_name:=false)")]
    public async Task Projection(string source)
    {
        var database = new Database();
        await database.ExecuteSqlAsync("CREATE TABLE a AS SELECT i FROM range(3) r(i)", CancellationToken.None);
        var rows = await database.Current.QuerySql($"SELECT q.i AS value FROM {source} q WHERE q.i=1", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(source.Contains(",", StringComparison.Ordinal) ? DuplicateCount : 1);
        await Assert.That(rows[0]["value"]).IsEqualTo(1L);
    }

    /// <summary>Aligns differing schemas, preserves duplicates and binds empty inputs.</summary>
    /// <param name="alignment">Alignment argument.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("true")]
    [Arguments("by_name=true")]
    public async Task Alignment(string alignment)
    {
        var database = new Database();
        await database.ExecuteSqlAsync(CreateInput, CancellationToken.None);
        await database.ExecuteSqlAsync("CREATE TABLE b AS SELECT 2 AS y", CancellationToken.None);
        await database.ExecuteSqlAsync("CREATE TABLE empty AS SELECT i FROM range(0) r(i)", CancellationToken.None);
        var rows = await database.Current.QuerySql($"SELECT * FROM query_table(['a','b','a'], {alignment})", CancellationToken.None).ToArrayAsync();
        const int expected = 3;
        await Assert.That(rows.Length).IsEqualTo(expected);
        await Assert.That(rows[0]["y"]).IsNull();
        await Assert.That(rows[1]["x"]).IsNull();
        await Assert.That(rows[1]["y"]).IsEqualTo(SecondValue);
        await Assert.That(await database.Current.QuerySql("SELECT * FROM query_table('empty')", CancellationToken.None).CountAsync()).IsEqualTo(0);
    }

    /// <summary>Rejects expressions, empty lists, injection and invalid alignment.</summary>
    /// <param name="arguments">Malformed call arguments.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments("NULL")]
    [Arguments("[]")]
    [Arguments("['a', NULL]")]
    [Arguments("'a' || 'b'")]
    [Arguments("'a; SELECT 1'")]
    [Arguments("'a''b'")]
    [Arguments("['a',]")]
    [Arguments("['a'], NULL")]
    [Arguments("'a', true")]
    [Arguments("['a'], true, false")]
    [Arguments("['a'")]
    [Arguments("'a',")]
    public async Task Invalid(string arguments) => await Assert.That(() => SqlQueryTable.Rewrite($"SELECT * FROM query_table({arguments})")).Throws<FormatException>();

    /// <summary>Preserves comments and literal tokens and validates source context.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Scanning()
    {
        const string literal = "SELECT 'query_table(' AS x";
        const string quoted = "SELECT \"query_table\" FROM a";
        await Assert.That(SqlQueryTable.Rewrite(literal)).IsEqualTo(literal);
        await Assert.That(SqlQueryTable.Rewrite(quoted)).IsEqualTo(quoted);
        await Assert.That(SqlQueryTable.Rewrite("SELECT * FROM a")).IsEqualTo("SELECT * FROM a");
        await Assert.That(static () => SqlQueryTable.Rewrite(null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => SqlQueryTable.Rewrite("SELECT query_table('a')")).Throws<FormatException>();
        await Assert.That(static () => SqlQueryTable.Rewrite("SELECT * FROM query_table('a'")).Throws<FormatException>();
        var database = new Database();
        var row = await database.Current.QuerySql("SELECT 'query_table(' AS x /* query_table(NULL) */ -- query_table([])\n", CancellationToken.None).SingleAsync();
        await Assert.That(row["x"]).IsEqualTo("query_table(");
        await database.ExecuteSqlAsync(CreateInput, CancellationToken.None);
        var joined = await database.Current.QuerySql("SELECT l.x FROM query_table('a') l JOIN query_table('a') r ON l.x=r.x", CancellationToken.None).SingleAsync();
        await Assert.That(joined["x"]).IsEqualTo(1);
    }

    /// <summary>Captures all catalog inputs before exposing any row.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task MissingLaterInput()
    {
        var database = new Database();
        await database.ExecuteSqlAsync(CreateInput, CancellationToken.None);
        await Assert.That(() => database.Current.QuerySql("SELECT * FROM query_table(['a','missing'])", CancellationToken.None)).Throws<KeyNotFoundException>();
    }

    /// <summary>Captures the submitted query before expanding a catalog table source.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task CurrentQueryPreservesSourceText()
    {
        const string sql = "SELECT current_query() AS text FROM query_table('a')";
        var database = new Database();
        await database.ExecuteSqlAsync(CreateInput, CancellationToken.None);
        var row = await database.Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["text"]).IsEqualTo(sql);
    }

    /// <summary>Resolves qualified literal names through the ordinary catalog binder.</summary>
    /// <param name="name">Qualified catalog reference.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("reporting.t")]
    [Arguments("reactivedb.reporting.t")]
    [Arguments("\"reporting\".\"t\"")]
    public async Task QualifiedNames(string name)
    {
        var database = new Database();
        await database.ExecuteSqlAsync("CREATE SCHEMA reporting", CancellationToken.None);
        await database.ExecuteSqlAsync("CREATE TABLE reporting.t AS SELECT 1 AS x", CancellationToken.None);
        var row = await database.Current.QuerySql($"SELECT x FROM query_table('{name}')", CancellationToken.None).SingleAsync();
        await Assert.That(row["x"]).IsEqualTo(1);
        await Assert.That(() => database.Current.QuerySql("SELECT * FROM query_table(['reporting.t','missing.t'])", CancellationToken.None)).Throws<KeyNotFoundException>();
    }

    /// <summary>Rejects malformed and overqualified identifiers before expansion.</summary>
    /// <param name="name">Invalid literal catalog reference.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("a.b.c.d")]
    [Arguments("a..b")]
    [Arguments("\"\"")]
    [Arguments("a WHERE true")]
    public async Task InvalidQualifiedNames(string name) =>
        await Assert.That(() => SqlQueryTable.Rewrite($"SELECT * FROM query_table('{name}')")).Throws<FormatException>();
}
