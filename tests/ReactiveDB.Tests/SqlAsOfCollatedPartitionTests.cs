// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks collation-aware equality partitions in ASOF joins.</summary>
public sealed class SqlAsOfCollatedPartitionTests
{
    /// <summary>Matched time column.</summary>
    private const string RightTick = "right_tick";

    /// <summary>Number of probe rows.</summary>
    private const int RowCount = 3;

    /// <summary>Closest time in the B partition.</summary>
    private const int Four = 4;

    /// <summary>Closest time in the folded and null partitions.</summary>
    private const int Five = 5;

    /// <summary>Probe rows with a derived collated key.</summary>
    private const string LeftRows = "(SELECT id, symbol COLLATE nocase.noaccent AS symbol, tick FROM (VALUES (1, 'É', 6), (2, 'B', 6), (3, NULL, 6)) x(id,symbol,tick)) a";

    /// <summary>Candidates including later, unrelated and null keys.</summary>
    private const string RightRows = "(SELECT symbol, tick FROM (VALUES ('e', 2), ('E', 5), ('b', 4), ('other', 6), ('e', 7), (NULL, 3), (NULL, 5)) x(symbol,tick)) b";

    /// <summary>Finds the closest eligible time within the folded text partition, regardless of operand order.</summary>
    /// <param name="condition">The equality and ordered comparison used by the join.</param>
    /// <param name="nullMatch">The expected match for the null key.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("a.symbol = b.symbol AND a.tick >= b.tick", null)]
    [Arguments("b.symbol = a.symbol AND b.tick <= a.tick", null)]
    [Arguments("a.symbol IS NOT DISTINCT FROM b.symbol AND a.tick >= b.tick", 5)]
    [Arguments("b.symbol IS NOT DISTINCT FROM a.symbol AND b.tick <= a.tick", 5)]
    public async Task OnPartitionsUseDerivedCollation(string condition, int? nullMatch)
    {
        var sql = $"SELECT a.id, b.tick AS right_tick FROM {LeftRows} ASOF LEFT JOIN {RightRows} ON {condition} ORDER BY a.id";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await Assert.That(rows[0][RightTick]).IsEqualTo(Five);
        await Assert.That(rows[1][RightTick]).IsEqualTo(Four);
        await Assert.That(rows[2][RightTick]).IsEqualTo(nullMatch);
    }

    /// <summary>Uses the derived collation for USING keys and excludes null equality keys.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task UsingPartitionsUseDerivedCollation()
    {
        const string sql = $"SELECT a.id, b.tick AS right_tick FROM {LeftRows} ASOF LEFT JOIN {RightRows} USING (symbol, tick) ORDER BY a.id";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await Assert.That(rows[0][RightTick]).IsEqualTo(Five);
        await Assert.That(rows[1][RightTick]).IsEqualTo(Four);
        await Assert.That(rows[2][RightTick]).IsNull();
    }
}
