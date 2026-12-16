// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises correlated subqueries in join predicates.</summary>
public sealed class CorrelatedOnTests
{
    /// <summary>Left output label.</summary>
    private const string LeftId = "left_id";

    /// <summary>Right output label.</summary>
    private const string RightId = "right_id";

    /// <summary>Third input value.</summary>
    private const int Two = 2;

    /// <summary>Fourth input value.</summary>
    private const int Three = 3;

    /// <summary>Number of rows in the full join result.</summary>
    private const int Five = 5;

    /// <summary>A scalar with no row does not match and the left row is preserved.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ScalarNoRowPreservesLeftRow()
    {
        const string sql = "SELECT a.i AS left_id, b.j AS right_id FROM range(3) a(i) LEFT JOIN range(2) b(j)"
            + " ON b.j = (SELECT c.k FROM range(2) c(k) WHERE c.k = a.i AND c.k = b.j) ORDER BY a.i";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Three);
        await Assert.That(rows[0][RightId]).IsEqualTo(0L);
        await Assert.That(rows[1][RightId]).IsEqualTo(1L);
        await Assert.That(rows[Two][LeftId]).IsEqualTo((long)Two);
        await Assert.That(rows[Two][RightId]).IsNull();
    }

    /// <summary>Evaluates existence against both candidate rows.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ExistsUsesBothJoinInputs()
    {
        const string sql = "SELECT a.i AS left_id, b.j AS right_id FROM range(3) a(i) JOIN range(3) b(j)"
            + " ON EXISTS (SELECT 1 FROM range(2) c(k) WHERE c.k = a.i AND c.k = b.j) ORDER BY a.i";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Two);
        await Assert.That(rows[0][LeftId]).IsEqualTo(0L);
        await Assert.That(rows[0][RightId]).IsEqualTo(0L);
        await Assert.That(rows[1][LeftId]).IsEqualTo(1L);
        await Assert.That(rows[1][RightId]).IsEqualTo(1L);
    }

    /// <summary>Null membership results do not match an outer join.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task InWithNullPreservesUnmatchedRows()
    {
        const string sql = "SELECT a.i AS left_id, b.j AS right_id FROM range(3) a(i) LEFT JOIN range(3) b(j)"
            + " ON b.j IN (SELECT CASE WHEN c.k = 0 THEN NULL ELSE c.k END FROM range(2) c(k) WHERE c.k = a.i) ORDER BY a.i";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Three);
        await Assert.That(rows[0][RightId]).IsNull();
        await Assert.That(rows[1][RightId]).IsEqualTo(1L);
        await Assert.That(rows[Two][RightId]).IsNull();
    }

    /// <summary>Tracks duplicate right rows individually in a full join.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task FullJoinPreservesUnmatchedDuplicates()
    {
        const string sql = "SELECT a.i AS left_id, b.j AS right_id FROM (VALUES (1), (2)) a(i)"
            + " FULL JOIN (VALUES (1), (1), (3), (3)) b(j)"
            + " ON EXISTS (SELECT 1 FROM range(2) c(k) WHERE c.k = a.i AND c.k = b.j)";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Five);
        int?[] left = [1, 1, Two, null, null];
        int?[] right = [1, 1, null, Three, Three];
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index][LeftId]).IsEqualTo(left[index]);
            await Assert.That(rows[index][RightId]).IsEqualTo(right[index]);
        }
    }

    /// <summary>Applies correlated existence to semi and anti joins.</summary>
    /// <param name="kind">The join kind.</param>
    /// <param name="expected">The expected left values.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("SEMI", new[] { 0, 1 })]
    [Arguments("ANTI", new[] { Two })]
    public async Task SemiAndAntiUseCorrelatedPredicate(string kind, int[] expected)
    {
        var sql = $"SELECT a.i FROM range(3) a(i) {kind} JOIN range(3) b(j) ON EXISTS (SELECT 1 FROM range(2) c(k) WHERE c.k = a.i AND c.k = b.j) ORDER BY a.i";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["i"]).IsEqualTo((long)expected[index]);
        }
    }

    /// <summary>Rejects a scalar yielding multiple rows for a candidate pair.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ScalarMultipleRowsThrow()
    {
        const string sql = "SELECT a.i FROM range(3) a(i) JOIN range(3) b(j)"
            + " ON b.j = (SELECT c.k FROM range(3) c(k) WHERE c.k < a.i AND c.k <= b.j)";
        await Assert.That(static async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<InvalidOperationException>();
    }
}
