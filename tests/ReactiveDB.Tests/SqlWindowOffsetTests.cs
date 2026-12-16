// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises row offsets within SQL window partitions.</summary>
public sealed class SqlWindowOffsetTests
{
    /// <summary>The previous value output column.</summary>
    private const string Previous = "previous";

    /// <summary>The next value output column.</summary>
    private const string Next = "following";

    /// <summary>The third row index.</summary>
    private const int Third = 2;

    /// <summary>The fourth row index.</summary>
    private const int Fourth = 3;

    /// <summary>The number of rows across both partitions.</summary>
    private const int FourRows = 4;

    /// <summary>Orders each partition independently and preserves null input values.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task PartitionedOffsetsPreserveNulls()
    {
        const int ten = 10;
        const int thirty = 30;
        const int forty = 40;
        const string sql = "SELECT g, k, LAG(v) OVER (PARTITION BY g ORDER BY k) AS previous,"
            + " LEAD(v) OVER (PARTITION BY g ORDER BY k) AS following"
            + " FROM (VALUES ('a', 2, NULL), ('b', 2, 40), ('a', 1, 10), ('b', 1, 30)) t(g, k, v) ORDER BY g, k";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(FourRows);
        await Assert.That(rows[0][Previous]).IsNull();
        await Assert.That(rows[0][Next]).IsNull();
        await Assert.That(rows[1][Previous]).IsEqualTo(ten);
        await Assert.That(rows[1][Next]).IsNull();
        await Assert.That(rows[Third][Previous]).IsNull();
        await Assert.That(rows[Third][Next]).IsEqualTo(forty);
        await Assert.That(rows[Fourth][Previous]).IsEqualTo(thirty);
        await Assert.That(rows[Fourth][Next]).IsNull();
    }

    /// <summary>Uses the default only when the target row lies outside the partition.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task DefaultsAndExplicitOffsets()
    {
        const int eleven = 11;
        const int thirtyThree = 33;
        const int fortyFour = 44;
        const string sql = "SELECT k, LAG(v, 2, -1) OVER (ORDER BY k) AS previous,"
            + " LEAD(v, 2, -1) OVER (ORDER BY k) AS following"
            + " FROM (VALUES (1, 11), (2, NULL), (3, 33), (4, 44)) t(k, v) ORDER BY k";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(FourRows);
        await Assert.That(rows[0][Previous]).IsEqualTo(-1);
        await Assert.That(rows[0][Next]).IsEqualTo(thirtyThree);
        await Assert.That(rows[1][Previous]).IsEqualTo(-1);
        await Assert.That(rows[1][Next]).IsEqualTo(fortyFour);
        await Assert.That(rows[Third][Previous]).IsEqualTo(eleven);
        await Assert.That(rows[Third][Next]).IsEqualTo(-1);
        await Assert.That(rows[Fourth][Previous]).IsNull();
        await Assert.That(rows[Fourth][Next]).IsEqualTo(-1);
    }

    /// <summary>Evaluates computed operands and zero offsets at the current row.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ZeroOffsetAndComputedValues()
    {
        const string sql = "SELECT i, LAG(i * 2, 0, -1) OVER (ORDER BY i DESC) AS previous,"
            + " LEAD(i + 1, 0, -1) OVER (ORDER BY i DESC) AS following FROM range(3) t(i) ORDER BY i";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        const int count = 3;
        const long lastDouble = 4L;
        await Assert.That(rows.Length).IsEqualTo(count);
        await Assert.That(rows[0][Previous]).IsEqualTo(0L);
        await Assert.That(rows[0][Next]).IsEqualTo(1L);
        await Assert.That(rows[Third][Previous]).IsEqualTo(lastDouble);
        await Assert.That(rows[Third][Next]).IsEqualTo((long)count);
    }

    /// <summary>Returns no rows for an empty input.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task EmptyInput()
    {
        const string sql = "SELECT LAG(i, 1, 0) OVER (ORDER BY i) AS previous,"
            + " LEAD(i, 1, 0) OVER (ORDER BY i) AS following FROM range(0) t(i)";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(0);
    }

    /// <summary>Windows run after input filtering and before the result limit.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task FilterAndFinalLimit()
    {
        const string sql = "SELECT i, LAG(i) OVER (ORDER BY i) AS previous, LEAD(i) OVER (ORDER BY i) AS following"
            + " FROM range(5) t(i) WHERE i > 0 ORDER BY i DESC LIMIT 1";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        const long expectedPrevious = 3L;
        const long expectedCurrent = 4L;
        await Assert.That(row["i"]).IsEqualTo(expectedCurrent);
        await Assert.That(row[Previous]).IsEqualTo(expectedPrevious);
        await Assert.That(row[Next]).IsNull();
    }
}
