// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks exact BIGINT computed secondary sort keys across execution modes.</summary>
public sealed class SqlIntegerBatchSecondaryOrderTests
{
    /// <summary>Checks mixed keys, null placement, descending keys, tie breakers and peer-aware fetches.</summary>
    /// <param name="ordering">Sort terms.</param>
    /// <param name="expectedIds">Expected row identifiers.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("grp ASC, amount + 1 ASC NULLS LAST, id DESC", "9,2,3,1,8,5,4,6,7")]
    [Arguments("grp ASC, amount + 1 DESC NULLS FIRST, id ASC", "4,5,8,1,3,2,9,7,6")]
    [Arguments("grp + 1 ASC, amount + 1 ASC NULLS LAST, id DESC", "9,2,3,1,8,5,4,6,7")]
    [Arguments("grp + 1 DESC, amount + 1 DESC NULLS LAST, id ASC", "7,6,8,1,3,2,9,4,5")]
    [Arguments("grp, amount + 1 ASC NULLS FIRST FETCH FIRST 1 ROW WITH TIES", "4,5")]
    [Arguments("grp, amount + 1 ASC NULLS LAST FETCH FIRST 1 ROW WITH TIES", "2,9")]
    public async Task ComputedSecondaryKeysPreserveIntegerPrecision(string ordering, string expectedIds)
    {
        var db = await CreateAsync();
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(
            db,
            $"SELECT id FROM t ORDER BY {ordering}",
            "scan, sort, projection");
        var expected = new StringBuilder();
        foreach (var id in expectedIds.Split(','))
        {
            _ = expected.Append("id=Int32:").Append(id).Append(";\n");
        }

        await Assert.That(result).IsEqualTo(expected.ToString());
    }

    /// <summary>Creates adjacent integers beyond the range where doubles represent every integer.</summary>
    /// <returns>Populated database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, grp INTEGER, amount BIGINT)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t VALUES (1,1,9007199254740993), (2,1,9007199254740992), "
            + "(3,1,9007199254740993), (4,1,NULL), (5,1,NULL), (6,2,9007199254740992), "
            + "(7,2,9007199254740993), (8,1,9007199254740994), (9,1,9007199254740992)",
            CancellationToken.None);
        return db;
    }
}
