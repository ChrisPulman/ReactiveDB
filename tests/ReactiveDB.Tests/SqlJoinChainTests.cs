// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Tests multiple joins in one query block.</summary>
public sealed class SqlJoinChainTests
{
    /// <summary>First input column label.</summary>
    private const string FirstId = "first_id";

    /// <summary>Expected identifiers after filtering the first source.</summary>
    private static readonly long[] ExpectedIds = [1, 2];

    /// <summary>Expected left values from a full join followed by a left join.</summary>
    private static readonly int?[] ExpectedLeft = [1, 2, null];

    /// <summary>Expected right values from a full join followed by a left join.</summary>
    private static readonly int?[] ExpectedRight = [null, 2, 3];

    /// <summary>Expected values from the third input.</summary>
    private static readonly int?[] ExpectedThird = [10, 20, 30];

    /// <summary>Checks that a later join can reference the first source.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task LaterConditionCanReferenceFirstSource()
    {
        const string sql = "SELECT a.id AS first_id, b.id AS second_id, c.id AS third_id"
            + " FROM range(3) a(id) JOIN range(3) b(id) ON a.id = b.id"
            + " JOIN range(3) c(id) ON c.id = a.id WHERE c.id > 0 ORDER BY a.id";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(ExpectedIds.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index][FirstId]).IsEqualTo(ExpectedIds[index]);
            await Assert.That(rows[index]["second_id"]).IsEqualTo(ExpectedIds[index]);
            await Assert.That(rows[index]["third_id"]).IsEqualTo(ExpectedIds[index]);
        }
    }

    /// <summary>Preserves unmatched rows across subsequent joins.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task FullJoinCanFeedAnotherOuterJoin()
    {
        const string sql = "SELECT a.id AS left_id, b.id AS right_id, c.val AS third_value"
            + " FROM (VALUES (1), (2)) a(id) FULL JOIN (VALUES (2), (3)) b(id) ON a.id = b.id"
            + " LEFT JOIN (VALUES (1, 10), (2, 20), (3, 30)) c(id, val)"
            + " ON c.id = COALESCE(a.id, b.id) ORDER BY third_value";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(ExpectedThird.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["left_id"]).IsEqualTo(ExpectedLeft[index]);
            await Assert.That(rows[index]["right_id"]).IsEqualTo(ExpectedRight[index]);
            await Assert.That(rows[index]["third_value"]).IsEqualTo(ExpectedThird[index]);
        }
    }

    /// <summary>Checks cross joins, filtering and four distinct input aliases.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task FourInputsMaintainMultiplicity()
    {
        const string sql = "SELECT a.id AS first_id, d.id AS last_id FROM range(2) a(id)"
            + " CROSS JOIN range(2) b(id) JOIN range(2) c(id) ON b.id = c.id"
            + " JOIN range(2) d(id) ON d.id = a.id WHERE c.id = 1 ORDER BY first_id";
        long[] expected = [0, 1];
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index][FirstId]).IsEqualTo(expected[index]);
            await Assert.That(rows[index]["last_id"]).IsEqualTo(expected[index]);
        }
    }

    /// <summary>Checks existence joins over previously joined sources.</summary>
    /// <param name="kind">Existence join type.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("SEMI")]
    [Arguments("ANTI")]
    public async Task ExistenceJoinKeepsPriorSources(string kind)
    {
        var sql = $"SELECT a.id AS first_id, b.id AS second_id FROM range(3) a(id) JOIN range(3) b(id) ON a.id = b.id {kind} JOIN range(2) c(id) ON c.id = a.id ORDER BY first_id";
        const long missing = 2;
        long[] expected = kind == "SEMI" ? [0, 1] : [missing];
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index][FirstId]).IsEqualTo(expected[index]);
            await Assert.That(rows[index]["second_id"]).IsEqualTo(expected[index]);
        }
    }

    /// <summary>Groups a chained join using a qualified input name.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task GroupedResultsUseAllJoinedInputs()
    {
        const string sql = "SELECT a.id AS item, COUNT(*) AS matches, SUM(c.id) AS total"
            + " FROM range(2) a(id) CROSS JOIN range(2) b(id)"
            + " JOIN range(3) c(id) ON c.id >= b.id GROUP BY a.id ORDER BY item";
        const long expectedCount = 5;
        const decimal expectedTotal = 6;
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(ExpectedIds.Length);
        foreach (var row in rows)
        {
            await Assert.That(row["matches"]).IsEqualTo(expectedCount);
            await Assert.That(row["total"]).IsEqualTo(expectedTotal);
        }
    }

    /// <summary>Rejects final clauses inserted between join operands.</summary>
    /// <param name="clause">Misplaced clause.</param>
    /// <returns>Test operation.</returns>
    [Test]
    [Arguments("WHERE a.id > 0")]
    [Arguments("GROUP BY a.id")]
    [Arguments("HAVING TRUE")]
    [Arguments("WINDOW w AS ()")]
    [Arguments("QUALIFY TRUE")]
    [Arguments("ORDER BY a.id")]
    [Arguments("LIMIT 1")]
    [Arguments("OFFSET 1")]
    [Arguments(";")]
    public async Task RejectsPrematureClauses(string clause)
    {
        var sql = $"SELECT a.id FROM range(2) a(id) JOIN range(2) b(id) USING (id) {clause} JOIN range(2) c(id) USING (id)";
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Rejects reuse of an earlier alias.</summary>
    /// <returns>Test operation.</returns>
    [Test]
    public async Task RejectsRepeatedAlias()
    {
        const string sql = "SELECT a.id FROM range(2) a(id) CROSS JOIN range(2) b(id) JOIN range(2) A(id) USING (id)";
        await Assert.That(static async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<ArgumentException>();
    }

    /// <summary>Ensures the next stage sees the left columns of an existence join and unqualified keys.</summary>
    /// <returns>Test operation.</returns>
    [Test]
    public async Task ExistenceJoinCanFeedLaterHashJoin()
    {
        const string sql = "SELECT * FROM range(3) a(x) SEMI JOIN range(2) b(y) ON x = y JOIN range(1) c(z) ON x = z";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["x"]).IsEqualTo(0L);
        await Assert.That(row["z"]).IsEqualTo(0L);
        await Assert.That(row.ContainsKey("y")).IsFalse();
    }
}
