// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks structural map equality after set-operation type promotion.</summary>
public sealed class StructuralMapDistinctTests
{
    /// <summary>Expected number of entries or distinct maps.</summary>
    private const int PairCount = 2;

    /// <summary>Expected non-null map value.</summary>
    private const double Seven = 7;

    /// <summary>Projected map column.</summary>
    private const string ValueColumn = "value";

    /// <summary>Map with integer keys and double values.</summary>
    private const string Left = "CAST(MAP([1, 2], [7, NULL]) AS MAP(INTEGER, DOUBLE))";

    /// <summary>Equivalent map with wide keys and integer values.</summary>
    private const string Right = "CAST(MAP([1, 2], [7, NULL]) AS MAP(BIGINT, INTEGER))";

    /// <summary>First keys for the two differently ordered maps.</summary>
    private static readonly long[] FirstKeys = [1, PairCount];

    /// <summary>Collapses equivalent ordered maps after promoting both key and value types.</summary>
    /// <param name="operation">Distinct or all-preserving union.</param>
    /// <param name="count">Expected row count.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("UNION", 1)]
    [Arguments("UNION ALL", PairCount)]
    public async Task EquivalentMaps_PromoteAndDeduplicate(string operation, int count)
    {
        var database = new Database();
        var sql = $"SELECT {Left} AS value {operation} SELECT {Right} AS value";
        var rows = await database.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(count);
        foreach (var row in rows)
        {
            var map = await Assert.That(row[ValueColumn]).IsTypeOf<SqlMap>();
            ArgumentNullException.ThrowIfNull(map);
            await AssertMapAsync(map, false);
        }

        var schema = await database.Current.QuerySql($"DESCRIBE SELECT value FROM ({sql}) t WHERE FALSE", CancellationToken.None).SingleAsync();
        await Assert.That(schema["column_type"]).IsEqualTo("MAP(BIGINT, DOUBLE)");
    }

    /// <summary>Retains separately ordered maps even when they contain the same key-value pairs.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReorderedEntries_RemainDistinctAndKeepTheirOrder()
    {
        const string reverse = "CAST(MAP([2, 1], [NULL, 7]) AS MAP(BIGINT, INTEGER))";
        const string sql = $"SELECT {Left} AS value UNION SELECT {reverse} AS value";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(PairCount);
        var firstKeys = new HashSet<long>();
        foreach (var row in rows)
        {
            var map = await Assert.That(row[ValueColumn]).IsTypeOf<SqlMap>();
            ArgumentNullException.ThrowIfNull(map);
            var first = await Assert.That(map[0].Key).IsTypeOf<long>();
            _ = firstKeys.Add(first);
            await AssertMapAsync(map, first == PairCount);
        }

        await Assert.That(firstKeys).IsEquivalentTo(FirstKeys);
    }

    /// <summary>Treats a null map value as distinct from a non-null value and equal to another null.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task NullValues_KeepDifferentMapsDistinct()
    {
        const string nonNull = "CAST(MAP([1, 2], [7, 0]) AS MAP(BIGINT, INTEGER))";
        const string sql = $"SELECT {Left} AS value UNION SELECT {Right} AS value UNION SELECT {nonNull} AS value";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(PairCount);
        var nullValues = 0;
        var zeroValues = 0;
        foreach (var row in rows)
        {
            var map = await Assert.That(row[ValueColumn]).IsTypeOf<SqlMap>();
            ArgumentNullException.ThrowIfNull(map);
            await Assert.That(map[0].Key).IsEqualTo(1L);
            await Assert.That(map[1].Key).IsEqualTo((long)PairCount);
            await Assert.That(map[0].Value).IsEqualTo(Seven);
            if (map[1].Value is null)
            {
                nullValues++;
            }
            else if (map[1].Value is double zero && zero == 0D)
            {
                zeroValues++;
            }
        }

        await Assert.That(nullValues).IsEqualTo(1);
        await Assert.That(zeroValues).IsEqualTo(1);
    }

    /// <summary>Deduplicates null maps while retaining the promoted map declaration.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task NullMaps_DeduplicateWithPromotedSchema()
    {
        const string sql = "SELECT CAST(NULL AS MAP(INTEGER, DOUBLE)) AS value UNION SELECT CAST(NULL AS MAP(BIGINT, INTEGER)) AS value";
        var database = new Database();
        var rows = await database.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0][ValueColumn]).IsNull();
        var schema = await database.Current.QuerySql($"DESCRIBE SELECT value FROM ({sql}) t", CancellationToken.None).SingleAsync();
        await Assert.That(schema["column_type"]).IsEqualTo("MAP(BIGINT, DOUBLE)");
    }

    /// <summary>Checks promoted key and value types and insertion order.</summary>
    /// <param name="map">Materialized map.</param>
    /// <param name="reversed">Whether the null entry precedes the non-null entry.</param>
    /// <returns>A task representing the asynchronous assertions.</returns>
    private static async Task AssertMapAsync(SqlMap map, bool reversed)
    {
        await Assert.That(map.Count).IsEqualTo(PairCount);
        var nonNull = map[reversed ? 1 : 0];
        var missing = map[reversed ? 0 : 1];
        await Assert.That(nonNull.Key).IsEqualTo(1L);
        await Assert.That(nonNull.Value).IsEqualTo(Seven);
        await Assert.That(missing.Key).IsEqualTo((long)PairCount);
        await Assert.That(missing.Value).IsNull();
    }
}
