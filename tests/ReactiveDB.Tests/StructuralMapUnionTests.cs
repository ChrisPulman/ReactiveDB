// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks recursive key and decimal value promotion across map set operands.</summary>
public sealed class StructuralMapUnionTests
{
    /// <summary>Map whose keys and values require promotion.</summary>
    private const string Narrow = "SELECT CAST(MAP([1,2],[1.25,NULL]) AS MAP(INTEGER, DECIMAL(8,2))) AS m";

    /// <summary>Map with a wide key and a finer decimal scale.</summary>
    private const string Wide = "SELECT CAST(MAP([2147483648],[2.1250]) AS MAP(BIGINT, DECIMAL(10,4))) AS m";

    /// <summary>Canonical promoted declaration.</summary>
    private const string Promoted = "MAP(BIGINT, DECIMAL(10,4))";

    /// <summary>Expected wide map key.</summary>
    private const long WideKey = 2_147_483_648;

    /// <summary>First operand decimal value.</summary>
    private const decimal NarrowValue = 1.25M;

    /// <summary>Second operand decimal value.</summary>
    private const decimal WideValue = 2.1250M;

    /// <summary>Checks operand-order-independent metadata and actual converted CLR entries.</summary>
    /// <param name="reverse">Whether the wide operand comes first.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task KeysAndDecimalValues(bool reverse)
    {
        const long secondKey = 2L;
        var sql = reverse ? $"{Wide} UNION ALL {Narrow}" : $"{Narrow} UNION ALL {Wide}";
        var database = new Database();
        var schema = await database.Current.QuerySql($"DESCRIBE {sql}", CancellationToken.None).SingleAsync();
        await Assert.That(schema["column_type"]).IsEqualTo(Promoted);
        var rows = await database.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        var narrow = (SqlMap)rows[reverse ? 1 : 0]["m"]!;
        var wide = (SqlMap)rows[reverse ? 0 : 1]["m"]!;
        await Assert.That(narrow[0].Key.GetType()).IsEqualTo(typeof(long));
        await Assert.That(narrow[0].Key).IsEqualTo(1L);
        await Assert.That(narrow[1].Key).IsEqualTo(secondKey);
        await Assert.That(narrow[0].Value!.GetType()).IsEqualTo(typeof(decimal));
        await Assert.That(narrow[0].Value).IsEqualTo(NarrowValue);
        await Assert.That(narrow[1].Value).IsNull();
        await Assert.That(wide[0].Key.GetType()).IsEqualTo(typeof(long));
        await Assert.That(wide[0].Key).IsEqualTo(WideKey);
        await Assert.That(wide[0].Value!.GetType()).IsEqualTo(typeof(decimal));
        await Assert.That(wide[0].Value).IsEqualTo(WideValue);
    }

    /// <summary>Retains promoted schema for empty operands and typed null maps.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyAndNullMaps()
    {
        const string sql = "SELECT CAST(MAP() AS MAP(INTEGER, DECIMAL(8,2))) AS m "
            + "UNION ALL SELECT CAST(NULL AS MAP(BIGINT, DECIMAL(10,4))) AS m";
        var database = new Database();
        var rows = await database.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(((SqlMap)rows[0]["m"]!).Count).IsEqualTo(0);
        await Assert.That(rows[1]["m"]).IsNull();
        _ = await database.ExecuteSqlAsync($"CREATE TABLE retained AS SELECT m FROM ({sql}) t WHERE FALSE", CancellationToken.None);
        var schema = await database.Current.QuerySql("DESCRIBE retained", CancellationToken.None).SingleAsync();
        await Assert.That(schema["column_type"]).IsEqualTo(Promoted);
    }
}
