// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies binding across nested and grouped SQL scopes.</summary>
public sealed class SubqueryScopeTests
{
    /// <summary>Evaluates a single matching row across different query phases.</summary>
    /// <param name="sql">Query with a single matching row.</param>
    /// <returns>Test task.</returns>
    [Test]
    [Arguments("SELECT a.i FROM range(3) a(i) JOIN range(1) b(j) ON a.i = (SELECT 1)")]
    [Arguments("SELECT COUNT(*) AS n FROM range(2) t(i) HAVING COUNT(*) > (SELECT 1)")]
    [Arguments("SELECT ROW_NUMBER() OVER () AS n FROM range(2) t(i) QUALIFY n = (SELECT 1)")]
    [Arguments("SELECT i FROM range(2) t(i) WHERE i IN (VALUES (1), (NULL))")]
    [Arguments("SELECT (SELECT MAX(i) FROM (VALUES (1)) q(i)) AS n FROM (SELECT 1 AS i) t")]
    [Arguments("SELECT 1 WHERE NULL NOT IN (SELECT i FROM range(0) t(i))")]
    public async Task BindsInScope(string sql)
    {
        using var query = new CancellationTokenSource();
        using var reader = new CancellationTokenSource();
        var rows = new Database().Current.QuerySql(sql, query.Token);
        await Assert.That(await rows.CountAsync(reader.Token)).IsEqualTo(1);
        await Assert.That(await rows.CountAsync(reader.Token)).IsEqualTo(1);
    }

    /// <summary>Preserves the expression label and avoids collisions with text literals.</summary>
    /// <returns>Test task.</returns>
    [Test]
    public async Task RestoresLabels()
    {
        const string sql = "SELECT (SELECT 1), '$0$' AS message, 1 IN (SELECT 1)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["(SELECT 1)"]).IsEqualTo(1);
        await Assert.That(row["message"]).IsEqualTo("$0$");
        await Assert.That(row["1 IN (SELECT 1)"] is true).IsTrue();
    }

    /// <summary>Preserves nulls and decisive comparisons with mixed inputs.</summary>
    /// <param name="expression">Quantified expression.</param>
    /// <param name="expected">Expected SQL Boolean.</param>
    /// <returns>Test task.</returns>
    [Test]
    [Arguments("1 >= ANY (VALUES (NULL))", null)]
    [Arguments("1 >= ALL (VALUES (NULL), (0))", null)]
    [Arguments("NULL < ALL (VALUES (1), (2))", null)]
    [Arguments("NULL < ANY (SELECT i FROM range(0) t(i))", false)]
    [Arguments("NULL > ALL (SELECT i FROM range(0) t(i))", true)]
    [Arguments("1 != ALL (VALUES (2), (NULL))", null)]
    [Arguments("1 != ANY (VALUES (1), (2), (NULL))", true)]
    [Arguments("2 = ALL (VALUES (2), (2))", true)]
    [Arguments("2 = ALL (VALUES (3), (2), (1))", false)]
    [Arguments("2 = SOME (VALUES (3), (2), (1))", true)]
    [Arguments("2 <= ALL (VALUES (3), (2), (1))", false)]
    [Arguments("2 <= ANY (VALUES (3), (2), (1))", true)]
    [Arguments("2 NOT IN (VALUES (1), (NULL))", null)]
    public async Task QuantifierTruth(string expression, bool? expected)
    {
        var sql = $"SELECT {expression} AS answer";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["answer"]).IsEqualTo(expected);
    }

    /// <summary>Exercises the documented aggregate and membership query on independent readers.</summary>
    /// <returns>Test task.</returns>
    [Test]
    public async Task IndependentReaders()
    {
        const string sql = """
            WITH scores AS (SELECT i FROM range(5) t(i))
            SELECT i, (SELECT MAX(i) FROM scores) AS best
            FROM scores
            WHERE i > (SELECT AVG(i) FROM scores)
              AND i IN (VALUES (1), (3), (4))
            ORDER BY i
            """;
        const long first = 3;
        const long last = 4;
        var query = new Database().Current.QuerySql(sql, CancellationToken.None);
        using var stop = new CancellationTokenSource();
        await using var cancelled = query.GetAsyncEnumerator(stop.Token);
        await using var reader = query.GetAsyncEnumerator();
        await stop.CancelAsync();
        await Assert.That(async () => await cancelled.MoveNextAsync()).Throws<OperationCanceledException>();
        await Assert.That(await reader.MoveNextAsync()).IsTrue();
        await Assert.That(reader.Current["i"]).IsEqualTo(first);
        await Assert.That(reader.Current["best"]).IsEqualTo(last);
        await Assert.That(await reader.MoveNextAsync()).IsTrue();
        await Assert.That(reader.Current["i"]).IsEqualTo(last);
        await Assert.That(await reader.MoveNextAsync()).IsFalse();
    }

    /// <summary>Rejects duplicate names and unsupported quantifier syntax.</summary>
    /// <param name="sql">Invalid query.</param>
    /// <returns>Test task.</returns>
    [Test]
    [Arguments("SELECT (SELECT 1), (SELECT 1)")]
    [Arguments("SELECT 1 = ANY (1) AS x")]
    public async Task InvalidSubquery(string sql) =>
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
}
