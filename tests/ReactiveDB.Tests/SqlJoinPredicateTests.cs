// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks binding, hashing and right-side match tracking across SQL joins.</summary>
public sealed class SqlJoinPredicateTests
{
    /// <summary>Checks a reversed equality between distinct numeric representations.</summary>
    /// <returns>Test operation.</returns>
    [Test]
    public async Task ReversedEqualityMatchesMixedNumericTypes()
    {
        const string sql = "SELECT * FROM range(3) a(id) JOIN (VALUES (1), (2), (NULL)) b(id) ON b.id = a.id ORDER BY a.id";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        const int count = 2;
        await Assert.That(rows.Length).IsEqualTo(count);
        await Assert.That(rows[0]["id"]).IsEqualTo(1L);
        await Assert.That(rows[0]["id_1"]).IsEqualTo(1);
    }

    /// <summary>Distinguishes unmatched duplicates and null-safe comparisons from ordinary equality.</summary>
    /// <returns>Test operation.</returns>
    [Test]
    public async Task OuterPredicateMarksEachRightRowIndependently()
    {
        const string sql = "SELECT a.k AS left_key, b.n AS item FROM (VALUES (1), (NULL), (3)) a(k)"
            + " FULL OUTER JOIN (VALUES (1, 1), (1, 2), (NULL, 3)) b(k,n)"
            + " ON a.k IS NOT DISTINCT FROM b.k AND b.n <> 2 ORDER BY item";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        int?[] expected = [1, null, null, 3];
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            await Assert.That(rows[index]["left_key"]).IsEqualTo(expected[index]);
        }
    }

    /// <summary>Exercises predicates that cannot use direct key equality.</summary>
    /// <param name="kind">Join type.</param>
    /// <param name="condition">Condition.</param>
    /// <param name="count">Expected number of rows.</param>
    /// <returns>Test operation.</returns>
    [Test]
    [Arguments("SEMI", "a.id < b.id", 2)]
    [Arguments("ANTI", "a.id < b.id", 1)]
    [Arguments("LEFT", "a.id > b.id", 4)]
    [Arguments("RIGHT", "a.id > b.id", 4)]
    [Arguments("INNER", "a.id = a.id", 9)]
    [Arguments("INNER", "b.id = b.id", 9)]
    public async Task JoinPredicatesPreserveMultiplicity(string kind, string condition, int count)
    {
        var sql = $"SELECT a.* FROM range(3) a(id) {kind} JOIN range(3) b(id) ON {condition}";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(count);
        await Assert.That(rows[0].Count).IsEqualTo(1);
    }

    /// <summary>Checks qualified columns in grouping, aggregate inputs, filtering and output ordering.</summary>
    /// <returns>Test operation.</returns>
    [Test]
    public async Task GroupedQualifiedJoinsOrderBySourceColumn()
    {
        const string sql = "SELECT a.id, SUM(b.val) AS amount FROM range(4) a(id) LEFT JOIN range(3) b(val)"
            + " ON a.id >= b.val WHERE a.id > 0 GROUP BY a.id ORDER BY a.id DESC";
        decimal[] totals = [3, 3, 1];
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(totals.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["amount"]).IsEqualTo(totals[index]);
        }
    }

    /// <summary>Checks that non-hash joins cannot expose right-side columns from an anti join.</summary>
    /// <returns>Test operation.</returns>
    [Test]
    public async Task InvalidWildcardsAndHiddenInputsFail()
    {
        const string sql = "SELECT b.* FROM range(3) a(id) ANTI JOIN range(3) b(id) ON a.id > b.id";
        await Assert.That(static async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<ArgumentException>();
    }

    /// <summary>Allows consumers to stop during unmatched right output.</summary>
    /// <returns>Test operation.</returns>
    [Test]
    public async Task StopAfterFirstUnmatchedRightRow()
    {
        const string sql = "SELECT b.id FROM range(0) a(id) RIGHT JOIN range(3) b(id) ON a.id < b.id LIMIT 1";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["id"]).IsEqualTo(0L);
    }

    /// <summary>Closes both input enumerators while a matching probe is still active.</summary>
    /// <returns>Test operation.</returns>
    [Test]
    public async Task StopDuringMatchingProbe()
    {
        const string sql = "SELECT a.id FROM range(3) a(id) CROSS JOIN range(3) b(id) LIMIT 1";
        using var query = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        var row = await new Database().Current.QuerySql(sql, query.Token).SingleAsync(consumer.Token);
        await Assert.That(row["id"]).IsEqualTo(0L);
    }

    /// <summary>Stops while emitting a left-only result.</summary>
    /// <returns>Test operation.</returns>
    [Test]
    public async Task StopDuringUnmatchedProbe()
    {
        const string sql = "SELECT a.id FROM range(3) a(id) LEFT JOIN range(0) b(id) ON a.id < b.id";
        using var query = new CancellationTokenSource();
        var row = await new Database().Current.QuerySql(sql, query.Token).FirstAsync(query.Token);
        await Assert.That(row["id"]).IsEqualTo(0L);
    }

    /// <summary>Propagates evaluation failures and disposes the probe.</summary>
    /// <returns>Test operation.</returns>
    [Test]
    public async Task InvalidPredicateValuesThrow()
    {
        const string sql = "SELECT a.id FROM range(3) a(id) JOIN range(3) b(id) ON a.id < 'value'";
        await Assert.That(static async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<InvalidOperationException>();
    }

    /// <summary>Resolves unique names in either source and keeps literals as predicates.</summary>
    /// <param name="condition">Column or literal comparison.</param>
    /// <param name="expected">Matching pairs.</param>
    /// <returns>Test operation.</returns>
    [Test]
    [Arguments("x = y", 3)]
    [Arguments("y = a.x", 3)]
    [Arguments("x = 1", 3)]
    [Arguments("1 = 1", 9)]
    public async Task UnqualifiedEqualityUsesOnlyUnambiguousColumns(string condition, int expected)
    {
        var sql = $"SELECT x, y FROM range(3) a(x) JOIN range(3) b(y) ON {condition}";
        await Assert.That(await new Database().Current.QuerySql(sql, CancellationToken.None).CountAsync()).IsEqualTo(expected);
    }

    /// <summary>Checks invalid conditions and missing right aliases.</summary>
    /// <param name="join">Malformed join clause.</param>
    /// <returns>Test operation.</returns>
    [Test]
    [Arguments("JOIN range(2) b(id)")]
    [Arguments("CROSS JOIN range(2) b(id) ON a.id = b.id")]
    [Arguments("JOIN range(2) AS")]
    public async Task InvalidJoinThrows(string join)
    {
        var sql = $"SELECT * FROM range(2) a(id) {join}";
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }
}
