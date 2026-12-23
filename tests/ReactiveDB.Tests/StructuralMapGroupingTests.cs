// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks promoted ordered maps as grouping and window partition keys.</summary>
public sealed class StructuralMapGroupingTests
{
    /// <summary>Equivalent promoted maps and a differently ordered map.</summary>
    private const string Input = "SELECT 1 AS id, map([1,2],[10,20]) AS m UNION ALL "
        + "SELECT 2, map([1::BIGINT,2::BIGINT],[10::DOUBLE,20::DOUBLE]) UNION ALL "
        + "SELECT 3, map([2::BIGINT,1::BIGINT],[20::DOUBLE,10::DOUBLE])";

    /// <summary>Number of ordered map groups.</summary>
    private const int GroupCount = 2;

    /// <summary>Number of rows sharing the original order.</summary>
    private const long SharedCount = 2;

    /// <summary>Window position projection.</summary>
    private const string PositionColumn = "position";

    /// <summary>Count projection.</summary>
    private const string CountColumn = "members";

    /// <summary>Promotion preserves equality and hashes while reordered maps remain distinct keys.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task PromotedMapsGroupByOrderedEntries()
    {
        var rows = await new Database().Current.QuerySql(
            $"SELECT MIN(id) AS first_id, COUNT(*) AS members FROM ({Input}) source GROUP BY m ORDER BY first_id",
            CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(GroupCount);
        await Assert.That(rows[0][CountColumn]).IsEqualTo(SharedCount);
        await Assert.That(rows[1][CountColumn]).IsEqualTo(1L);
    }

    /// <summary>Window partitions use the same promoted ordered-map identity as grouping.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task PromotedMapsPartitionWindowsByOrderedEntries()
    {
        var rows = await new Database().Current.QuerySql(
            $"SELECT id, COUNT(*) OVER (PARTITION BY m) AS members, ROW_NUMBER() OVER (PARTITION BY m ORDER BY id) AS position FROM ({Input}) source ORDER BY id",
            CancellationToken.None).ToArrayAsync();
        const int inputCount = 3;
        await Assert.That(rows.Length).IsEqualTo(inputCount);
        await Assert.That(rows[0][CountColumn]).IsEqualTo(SharedCount);
        await Assert.That(rows[1][CountColumn]).IsEqualTo(SharedCount);
        await Assert.That(rows[2][CountColumn]).IsEqualTo(1L);
        await Assert.That(rows[0][PositionColumn]).IsEqualTo(1L);
        await Assert.That(rows[1][PositionColumn]).IsEqualTo(SharedCount);
        await Assert.That(rows[2][PositionColumn]).IsEqualTo(1L);
    }

    /// <summary>Nested null values and null maps retain separate structural groups.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task NullMapsAndNullEntriesGroupSeparately()
    {
        const string source = "SELECT CAST(map([1],[NULL]) AS MAP(BIGINT, DOUBLE)) AS m UNION ALL "
            + "SELECT CAST(map([1],[NULL]) AS MAP(INTEGER, INTEGER)) UNION ALL SELECT NULL::MAP(BIGINT, DOUBLE)";
        var rows = await new Database().Current.QuerySql(
            $"SELECT COUNT(*) AS members FROM ({source}) input GROUP BY m ORDER BY members DESC",
            CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(GroupCount);
        await Assert.That(rows[0][CountColumn]).IsEqualTo(SharedCount);
        await Assert.That(rows[1][CountColumn]).IsEqualTo(1L);
    }
}
