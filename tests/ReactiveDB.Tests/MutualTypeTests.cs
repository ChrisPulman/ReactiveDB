// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks type reconciliation across mutually recursive members.</summary>
public sealed class MutualTypeTests
{
    /// <summary>Widened declaration.</summary>
    private const string Wide = "BIGINT";

    /// <summary>Last generation.</summary>
    private const long Two = 2;

    /// <summary>Propagates the wider declaration through three members and converts their rows.</summary>
    /// <param name="token">Timeout cancellation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task ThreeMembersPropagateWidening(CancellationToken token)
    {
        const string sql = "WITH RECURSIVE a(n) AS (SELECT 0::INTEGER UNION ALL SELECT n + 1 FROM b WHERE n < 2), "
            + "b(n) AS (SELECT 0::INTEGER UNION ALL SELECT n + 1 FROM c WHERE n < 2), "
            + "c(n) AS (SELECT 0::BIGINT UNION ALL SELECT n + 1 FROM a WHERE n < 2) "
            + "SELECT typeof(a.n) AS atype, a.n AS av, typeof(b.n) AS btype, b.n AS bv, typeof(c.n) AS ctype, c.n AS cv "
            + "FROM a JOIN b ON a.n = b.n JOIN c ON b.n = c.n WHERE a.n = 2";
        await GroupingAssertions.CheckAsync(sql, [[Wide, Two, Wide, Two, Wide, Two]], token);
    }

    /// <summary>Converts keyed anchors and replacements to the types propagated from the other member.</summary>
    /// <param name="token">Timeout cancellation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task KeyedMembersPropagateWidening(CancellationToken token)
    {
        const string sql = "WITH RECURSIVE a(id, v) USING KEY (id) AS ("
            + "SELECT 1::INTEGER, 0::INTEGER UNION ALL SELECT id, v + 1 FROM b WHERE v < 2), "
            + "b(id, v) USING KEY (id) AS ("
            + "SELECT 1::BIGINT, 0::BIGINT UNION ALL SELECT id, v + 1 FROM a WHERE v < 2) "
            + "SELECT typeof(a.id) AS aidtype, a.id AS aid, typeof(a.v) AS avtype, a.v AS av, typeof(b.id) AS bidtype, b.id AS bid, typeof(b.v) AS bvtype, b.v AS bv FROM a JOIN b ON a.id = b.id";
        await GroupingAssertions.CheckAsync(sql, [[Wide, 1L, Wide, Two, Wide, 1L, Wide, Two]], token);
    }

    /// <summary>Checks conversion after a decimal scale propagates through three members.</summary>
    /// <param name="token">Timeout cancellation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task ThreeMemberAnchorConversionChecksOverflow(CancellationToken token)
    {
        const string sql = "WITH RECURSIVE a(n) AS (SELECT CAST('99999999999999999999999999999999999999' AS DECIMAL(38,0)) "
            + "UNION ALL SELECT n FROM b WHERE FALSE), "
            + "b(n) AS (SELECT CAST(0 AS DECIMAL(38,0)) UNION ALL SELECT n FROM c WHERE FALSE), "
            + "c(n) AS (SELECT CAST(0 AS DECIMAL(38,1)) UNION ALL SELECT n FROM a WHERE FALSE) SELECT n FROM a";
        await Assert.That(async () => await new Database().Current.QuerySql(sql, token).ToArrayAsync(token)).Throws<OverflowException>();
    }

    /// <summary>Checks conversion before a keyed recursive member stores an overflowing anchor.</summary>
    /// <param name="token">Timeout cancellation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task KeyedAnchorConversionChecksOverflow(CancellationToken token)
    {
        const string sql = "WITH RECURSIVE a(id, v) USING KEY (id) AS ("
            + "SELECT 1, CAST('99999999999999999999999999999999999999' AS DECIMAL(38,0)) "
            + "UNION ALL SELECT id, v FROM b WHERE FALSE), "
            + "b(id, v) USING KEY (id) AS (SELECT 1, CAST(0 AS DECIMAL(38,1)) "
            + "UNION ALL SELECT id, v FROM a WHERE FALSE) SELECT id, v FROM a";
        await Assert.That(async () => await new Database().Current.QuerySql(sql, token).ToArrayAsync(token)).Throws<OverflowException>();
    }

    /// <summary>A step can overflow at the receiving member even when both seeds fit.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StepConversionChecksOverflow()
    {
        const string sql = "WITH RECURSIVE a(n) AS (SELECT CAST(0 AS DECIMAL(38,1)) "
            + "UNION ALL SELECT CAST('99999999999999999999999999999999999999' AS DECIMAL(38,0)) FROM b WHERE n = 0), "
            + "b(n) AS (SELECT CAST(0 AS DECIMAL(38,0)) UNION ALL SELECT n FROM a WHERE FALSE) SELECT n FROM a";
        var query = new Database().Current.QuerySql(sql, CancellationToken.None);
        await Assert.That(async () => await query.ToArrayAsync()).Throws<OverflowException>();
    }
}
