// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;

namespace ReactiveDB.Tests;

/// <summary>Checks nullable and nested keys and checked payload conversion in keyed recursion.</summary>
public sealed class QueryKeyTests
{
    /// <summary>Expected number of distinct composite keys.</summary>
    private const int KeyCount = 2;

    /// <summary>Checks nulls in composite keys group and replace independently.</summary>
    /// <param name="cancellationToken">Bounds recursive execution.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task CompositeNullKeys_ReplaceMatchingRows(CancellationToken cancellationToken)
    {
        const string sql = "WITH RECURSIVE r(a, b, v) USING KEY (b, a) AS ("
            + "SELECT a, b, v FROM (VALUES (NULL, 1, 0), (NULL, 2, 0), (NULL, 1, 0)) t(a, b, v) "
            + "UNION ALL SELECT a, b, v + 1 FROM r WHERE v < 1) SELECT a, b, v FROM r ORDER BY b";
        var rows = await new Database().Current.QuerySql(sql, cancellationToken).ToArrayAsync(cancellationToken);
        await Assert.That(rows.Length).IsEqualTo(KeyCount);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["a"]).IsNull();
            await Assert.That(rows[index]["b"]).IsEqualTo(index + 1);
            await Assert.That(rows[index]["v"]).IsEqualTo(1);
        }
    }

    /// <summary>Widens nested key elements before comparing replacements and exposing final rows.</summary>
    /// <param name="cancellationToken">Bounds recursive execution.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task NestedKey_ConvertsAndMatchesEquivalentValue(CancellationToken cancellationToken)
    {
        const string sql = "WITH RECURSIVE r(k, v) USING KEY (k) AS ("
            + "SELECT CAST([[1, NULL], [2]] AS INTEGER[][]), 0 UNION "
            + "SELECT CAST([[1, NULL], [2]] AS BIGINT[][]), v + 1 FROM r WHERE v < 1) SELECT k, v FROM r";
        var rows = await new Database().Current.QuerySql(sql, cancellationToken).ToArrayAsync(cancellationToken);
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["v"]).IsEqualTo(1);
        var outer = (IList)rows[0]["k"]!;
        var first = (IList)outer[0]!;
        var second = (IList)outer[1]!;
        await Assert.That(first[0]).IsEqualTo(1L);
        await Assert.That(first[1]).IsNull();
        await Assert.That(second[0]).IsEqualTo((long)KeyCount);
    }

    /// <summary>Deduplicates equal nested keys without conflating a null element with zero.</summary>
    /// <param name="cancellationToken">Bounds recursive execution.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task NestedKeys_SeparateNullAndZeroAndConverge(CancellationToken cancellationToken)
    {
        const string sql = "WITH RECURSIVE r(k, v) USING KEY (k) AS ("
            + "SELECT k, v FROM (VALUES ([1, NULL], 0), ([1, 0], 0), ([1, NULL], 0)) t(k, v) "
            + "UNION SELECT k, v FROM r) SELECT k, v FROM r";
        var rows = await new Database().Current.QuerySql(sql, cancellationToken).ToArrayAsync(cancellationToken);
        await Assert.That(rows.Length).IsEqualTo(KeyCount);
        var nullCount = 0;
        var zeroCount = 0;
        foreach (var row in rows)
        {
            var key = (IList)row["k"]!;
            await Assert.That(key[0]).IsEqualTo(1);
            if (key[1] is null)
            {
                nullCount++;
            }
            else if (key[1] is 0)
            {
                zeroCount++;
            }
        }

        await Assert.That(nullCount).IsEqualTo(1);
        await Assert.That(zeroCount).IsEqualTo(1);
    }

    /// <summary>Replaces an integer payload with a widened value under the same numeric key.</summary>
    /// <param name="cancellationToken">Bounds recursive execution.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task PayloadAndKey_UseCommonWidenedTypes(CancellationToken cancellationToken)
    {
        const string sql = "WITH RECURSIVE r(k, v) USING KEY (k) AS ("
            + "SELECT CAST(1 AS INTEGER) AS k, CAST(1 AS INTEGER) AS v UNION ALL "
            + "SELECT CAST(k AS BIGINT), CAST(2 AS BIGINT) FROM r WHERE v < 2) SELECT k, v FROM r";
        var rows = await new Database().Current.QuerySql(sql, cancellationToken).ToArrayAsync(cancellationToken);
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["k"]).IsEqualTo(1L);
        await Assert.That(rows[0]["v"]).IsEqualTo((long)KeyCount);
    }

    /// <summary>Rejects a seed payload that cannot fit the reconciled fixed-array width.</summary>
    /// <param name="cancellationToken">Bounds recursive execution.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task PayloadConversion_InvalidFixedWidthFails(CancellationToken cancellationToken)
    {
        const string sql = "WITH RECURSIVE r(k, v) USING KEY (k) AS ("
            + "SELECT 1, CAST([1] AS INTEGER[1]) UNION ALL "
            + "SELECT k, CAST([1, 2] AS BIGINT[2]) FROM r WHERE FALSE) SELECT k, v FROM r";
        await Assert.That(async () => await new Database().Current.QuerySql(sql, cancellationToken).ToArrayAsync(cancellationToken)).Throws<FormatException>();
    }
}
