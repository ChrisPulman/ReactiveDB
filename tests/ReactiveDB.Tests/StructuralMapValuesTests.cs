// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks recursive MAP promotion in positional VALUES columns.</summary>
public sealed class StructuralMapValuesTests
{
    /// <summary>Column declaration returned by DESCRIBE.</summary>
    private const string ColumnType = "column_type";

    /// <summary>Canonical common declaration.</summary>
    private const string CommonType = "MAP(BIGINT, DOUBLE)";

    /// <summary>First typed MAP operand.</summary>
    private const string IntegerMap = "CAST(MAP([1],[2]) AS MAP(INTEGER, INTEGER))";

    /// <summary>Wider typed MAP operand.</summary>
    private const string DoubleMap = "CAST(MAP([3],[4.5]) AS MAP(BIGINT, DOUBLE))";

    /// <summary>Expected first widened value.</summary>
    private const double IntegerValue = 2D;

    /// <summary>Expected second widened value.</summary>
    private const double DoubleValue = 4.5D;

    /// <summary>Second key after widening.</summary>
    private const long SecondKey = 3L;

    /// <summary>VALUES promotes both MAP children independently of operand order.</summary>
    /// <param name="reverse">Whether to put the wider map first.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ValuesPromoteMapKeysAndValues(bool reverse)
    {
        var values = reverse ? $"VALUES ({DoubleMap}), ({IntegerMap})" : $"VALUES ({IntegerMap}), ({DoubleMap})";
        var database = new Database();
        var schema = await database.Current.QuerySql($"DESCRIBE SELECT m FROM ({values}) t(m)", CancellationToken.None).SingleAsync();
        await Assert.That(schema[ColumnType]).IsEqualTo(CommonType);
        var rows = await database.Current.QuerySql($"SELECT m FROM ({values}) t(m)", CancellationToken.None).ToArrayAsync();
        const int expectedRows = 2;
        await Assert.That(rows.Length).IsEqualTo(expectedRows);
        var first = (SqlMap)rows[reverse ? 1 : 0]["m"]!;
        var second = (SqlMap)rows[reverse ? 0 : 1]["m"]!;
        await Assert.That(first[0].Key).IsEqualTo((object)1L);
        await Assert.That(first[0].Value).IsEqualTo((object)IntegerValue);
        await Assert.That(second[0].Key).IsEqualTo((object)SecondKey);
        await Assert.That(second[0].Value).IsEqualTo((object)DoubleValue);
    }

    /// <summary>Null rows do not erase a MAP declaration in a positional constructor.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task NullValuesRetainMapDeclaration()
    {
        var database = new Database();
        const string sql = $"SELECT m FROM (VALUES (NULL), ({DoubleMap})) t(m)";
        var schema = await database.Current.QuerySql($"DESCRIBE {sql}", CancellationToken.None).SingleAsync();
        await Assert.That(schema[ColumnType]).IsEqualTo(CommonType);
        var rows = await database.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0]["m"]).IsNull();
        var map = (SqlMap)rows[1]["m"]!;
        await Assert.That(map[0].Value).IsEqualTo((object)DoubleValue);
    }

    /// <summary>Empty typed maps retain declarations that cannot be inferred from entries.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task EmptyTypedMapValuesRetainDeclaration()
    {
        const string sql = "SELECT m FROM (VALUES (CAST(MAP([],[]) AS MAP(INTEGER, INTEGER))), (CAST(MAP([],[]) AS MAP(BIGINT, DOUBLE)))) t(m)";
        var database = new Database();
        var schema = await database.Current.QuerySql($"DESCRIBE {sql}", CancellationToken.None).SingleAsync();
        await Assert.That(schema[ColumnType]).IsEqualTo(CommonType);
        var rows = await database.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        foreach (var row in rows)
        {
            await Assert.That(((SqlMap)row["m"]!).Count).IsEqualTo(0);
        }
    }
}
