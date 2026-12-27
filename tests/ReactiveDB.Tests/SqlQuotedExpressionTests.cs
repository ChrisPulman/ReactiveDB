// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Quoted names in row constructors, pivot labels, errors and column lists are read and reported as written.</summary>
public sealed class SqlQuotedExpressionTests
{
    /// <summary>Table with ordinary and quoted columns.</summary>
    private const string Setup = "CREATE TABLE t (a INTEGER, b VARCHAR, \"x y\" INTEGER); INSERT INTO t VALUES (3, 'x', 5);";

    /// <summary>Expressions with quoted names or implicit aliases.</summary>
    /// <param name="sql">Query.</param>
    /// <param name="expected">Expected values.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT ROW(\"x y\", 1) = ROW(5, 1) FROM t", "True")]
    [Arguments("SELECT ROW(1, t.\"a\") = ROW(1, 3) FROM t", "True")]
    [Arguments("SELECT z FROM (SELECT a ** 2 z FROM t) q", "9")]
    [Arguments("SELECT z FROM (SELECT a * 2 z FROM t) q", "6")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Reads(string sql, string expected) => ReadsAsync(Setup, sql, expected);

    /// <summary>A pivot labels its fields with the written measure alias.</summary>
    /// <param name="sql">Query.</param>
    /// <param name="labels">Expected labels.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("PIVOT t ON b USING sum(a) AS \"left\"", "x y|x_left")]
    [Arguments("PIVOT t ON b USING sum(a) AS \"s s\", max(a) AS m", "x y|x_s s|x_m")]
    [Arguments("PIVOT t USING sum(a) AS \"s s\" GROUP BY b", "b|s s")]
    [Arguments("SELECT \"x_s s\" FROM (PIVOT t ON b USING sum(a) AS \"s s\")", "x_s s")]
    public async Task PivotLabels(string sql, string labels)
    {
        var database = new Database();
        await SetupAsync(database, Setup);
        var rows = await database.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(string.Join('|', rows[0].Keys)).IsEqualTo(labels);
    }

    /// <summary>Errors show written names.</summary>
    /// <param name="sql">Statement.</param>
    /// <param name="message">Expected text of the message.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT \"no fn\"(a) FROM t", "NO FN")]
    [Arguments("SELECT \"no fn\"(a, a, a, a, a) FROM t", "NO FN")]
    [Arguments("CREATE TABLE d (select INTEGER, \"select\" INTEGER)", "Repeated column 'select'")]
    [Arguments("CREATE TABLE d (\"select\" INTEGER, select INTEGER)", "Repeated column 'select'")]
    [Arguments("CREATE TABLE d (\"i i\" INTEGER, \"I I\" INTEGER)", "Repeated column 'I I'")]
    public async Task Rejects(string sql, string message)
    {
        var database = new Database();
        await SetupAsync(database, Setup);
        var error = await Assert.That(async () => await RunAsync(database, sql)).Throws<Exception>();
        await Assert.That(error!.Message).Contains(message);
        await Assert.That(error.Message).DoesNotContain("\u02BA");
    }
}
