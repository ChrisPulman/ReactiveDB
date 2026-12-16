// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks when dependent join inputs are evaluated and how they are replayed.</summary>
public sealed class JoinOperandTests
{
    /// <summary>Two qualifying inputs.</summary>
    private const int Two = 2;

    /// <summary>Skips a non-scalar operand when no pair exists.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyCandidates()
    {
        const string sql = "SELECT a.i, b.j FROM range(1) a(i) LEFT JOIN range(0) b(j) ON b.j = (SELECT a.i FROM range(2) c(k))";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["i"]).IsEqualTo(0L);
        await Assert.That(row["j"]).IsNull();
    }

    /// <summary>Resets the left operand for each new dependent input even after multiple matching pairs.</summary>
    /// <param name="condition">Left-only or mixed correlation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("b.j <= (SELECT a.i)")]
    [Arguments("b.j <= (SELECT a.i) AND EXISTS (SELECT 1 FROM range(2) c(k) WHERE c.k = b.j)")]
    public async Task LateralProbe(string condition)
    {
        var sql = $"SELECT a.i, b.j FROM range(2) a(i) JOIN LATERAL (SELECT t.j FROM range(3) t(j) WHERE a.i >= 0) b ON {condition} ORDER BY i, j";
        var query = new Database().Current.QuerySql(sql, CancellationToken.None);
        long[] expected = [0, 0, 1];
        for (var round = 0; round < Two; round++)
        {
            var rows = await query.ToArrayAsync();
            await Assert.That(rows.Length).IsEqualTo(expected.Length);
            for (var index = 0; index < rows.Length; index++)
            {
                await Assert.That(rows[index]["j"]).IsEqualTo(expected[index]);
            }
        }
    }

    /// <summary>Checks a quantified comparison alongside a right-hand operand.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Quantified()
    {
        const string sql = "SELECT a.i, b.j FROM range(3) a(i) JOIN range(3) b(j) ON b.j = ANY (SELECT k FROM range(3) c(k) WHERE c.k = a.i)"
            + " AND EXISTS (SELECT 1 FROM range(2) d(n) WHERE d.n = b.j) ORDER BY i";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Two);
        await Assert.That(rows[0]["i"]).IsEqualTo(0L);
        await Assert.That(rows[1]["j"]).IsEqualTo(1L);
    }

    /// <summary>Tests membership inside an async condition without retaining unmatched left values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StreamMembership()
    {
        int[] keys = [1, 3];
        var allowed = keys.ToAsyncEnumerable();
        var source = new[] { 1, Two }.ToAsyncEnumerable();
        var matches = source.LateralJoin(
            static (x, _) => Enumerable.Range(0, x + 1).ToAsyncEnumerable(),
            (_, y, token) => allowed.ContainsAsync(y, cancellationToken: token),
            (static (x, y) => (x, y), null),
            CancellationToken.None);
        var rows = await matches.ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Two);
        await Assert.That(rows[0]).IsEqualTo((1, 1));
        await Assert.That(rows[1]).IsEqualTo((Two, 1));
    }

    /// <summary>Awaits a fluent condition and projects unmatched left values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AsyncPredicate()
    {
        var left = new[] { 1, Two }.ToAsyncEnumerable();
        var rows = left.LateralJoin(
            static (_, _) => Enumerable.Range(0, Two).ToAsyncEnumerable(),
            static async (x, y, token) =>
            {
                await Task.Yield();
                token.ThrowIfCancellationRequested();
                return x == y;
            },
            (static (x, y) => x + y, static x => -x),
            CancellationToken.None);
        var actual = await rows.ToArrayAsync();
        await Assert.That(actual.Length).IsEqualTo(Two);
        await Assert.That(actual[0]).IsEqualTo(Two);
        await Assert.That(actual[1]).IsEqualTo(-Two);
    }
}
