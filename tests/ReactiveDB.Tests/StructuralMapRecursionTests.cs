// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks structural map keys during recursive dictionary replacement.</summary>
public sealed class StructuralMapRecursionTests
{
    /// <summary>Recursive payload column.</summary>
    private const string Payload = "v";

    /// <summary>Expected number of distinct structural keys.</summary>
    private const int KeyCount = 2;

    /// <summary>Promoted map declaration.</summary>
    private const string PromotedMap = "MAP(BIGINT, DOUBLE)";

    /// <summary>Equivalent promoted maps replace the existing row despite null-valued entries.</summary>
    /// <param name="token">Timeout cancellation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task PromotedMapKeyReplacesSeed(CancellationToken token)
    {
        const string sql = "WITH RECURSIVE r(k,v) USING KEY(k) AS ("
            + "SELECT CAST(MAP([1,2],[1,NULL]) AS MAP(INTEGER,INTEGER)), 0 UNION ALL "
            + "SELECT CAST(MAP([1,2],[1,NULL]) AS MAP(BIGINT,DOUBLE)), v+1 FROM r WHERE v<1) "
            + "SELECT typeof(k) AS declaration, map_extract_value(k,1) AS first_value, "
            + "map_extract_value(k,2) AS missing, v FROM r";
        var rows = await new Database().Current.QuerySql(sql, token).ToArrayAsync(token);
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["declaration"]).IsEqualTo(PromotedMap);
        await Assert.That(rows[0]["first_value"]).IsEqualTo(1D);
        await Assert.That(rows[0]["missing"]).IsNull();
        await Assert.That(rows[0][Payload]).IsEqualTo(1);
    }

    /// <summary>Null and zero map values remain separate keys while duplicates converge.</summary>
    /// <param name="token">Timeout cancellation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task NullMapEntryDoesNotEqualZero(CancellationToken token)
    {
        const string sql = "WITH RECURSIVE r(k,v) USING KEY(k) AS ("
            + "SELECT CAST(MAP([1],[NULL]) AS MAP(INTEGER,INTEGER)),0 UNION ALL "
            + "SELECT CAST(MAP([1],[0]) AS MAP(INTEGER,INTEGER)),0 UNION ALL "
            + "SELECT CAST(MAP([1],[NULL]) AS MAP(INTEGER,INTEGER)),0 UNION ALL "
            + "SELECT CAST(k AS MAP(BIGINT,DOUBLE)),v+1 FROM r WHERE v<1) "
            + "SELECT map_extract_value(k,1) AS item,v FROM r ORDER BY item NULLS FIRST";
        var rows = await new Database().Current.QuerySql(sql, token).ToArrayAsync(token);
        await Assert.That(rows.Length).IsEqualTo(KeyCount);
        await Assert.That(rows[0]["item"]).IsNull();
        await Assert.That(rows[1]["item"]).IsEqualTo(0D);
        foreach (var row in rows)
        {
            await Assert.That(row[Payload]).IsEqualTo(1);
        }
    }
}
