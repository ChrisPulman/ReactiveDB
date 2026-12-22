// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks bit reduction declarations without non-null values to infer their type.</summary>
public sealed class WideBitSchemaTests
{
    /// <summary>Checks empty and null-only global, grouped and window CTAS projections.</summary>
    /// <param name="type">Declared input type.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("TINYINT")]
    [Arguments("SMALLINT")]
    [Arguments("INTEGER")]
    [Arguments("BIGINT")]
    [Arguments("HUGEINT")]
    [Arguments("UTINYINT")]
    [Arguments("USMALLINT")]
    [Arguments("UINTEGER")]
    [Arguments("UBIGINT")]
    [Arguments("UHUGEINT")]
    [Arguments("BIGNUM")]
    [Arguments("BIT")]
    public async Task NullAndEmptyDeclarations(string type)
    {
        var db = new Database();
        await db.ExecuteSqlAsync($"CREATE TABLE src (g INTEGER, n {type})", CancellationToken.None);
        foreach (var populated in new[] { false, true })
        {
            if (populated)
            {
                await db.ExecuteSqlAsync("INSERT INTO src VALUES (1, NULL), (1, NULL)", CancellationToken.None);
            }

            await CheckProjectionAsync(db, type, populated, "global", string.Empty, string.Empty, 1);
            await CheckProjectionAsync(db, type, populated, "grouped", string.Empty, " GROUP BY g", populated ? 1 : 0);
            const int nullRowCount = 2;
            await CheckProjectionAsync(db, type, populated, "window", " OVER ()", string.Empty, populated ? nullRowCount : 0);
        }
    }

    /// <summary>Checks one independently materialized reduction projection.</summary>
    /// <param name="db">Database containing the source.</param>
    /// <param name="type">Expected declaration.</param>
    /// <param name="populated">Whether the source contains null rows.</param>
    /// <param name="mode">Unique projection name.</param>
    /// <param name="window">Window clause.</param>
    /// <param name="grouping">Grouping clause.</param>
    /// <param name="expectedRows">Expected result cardinality.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckProjectionAsync(Database db, string type, bool populated, string mode, string window, string grouping, int expectedRows)
    {
        var table = $"result_{mode}_{populated}";
        await db.ExecuteSqlAsync(
            $"CREATE TABLE {table} AS SELECT BIT_AND(n){window} AS a, BIT_OR(n){window} AS o, BIT_XOR(n){window} AS x FROM src{grouping}",
            CancellationToken.None);
        var schema = await db.Current.QuerySql(
            $"SELECT string_agg(type, ', ' ORDER BY cid) AS types FROM pragma_table_info('{table}')",
            CancellationToken.None).SingleAsync();
        await Assert.That(schema["types"]).IsEqualTo($"{type}, {type}, {type}");
        var rows = await db.Current.QuerySql($"SELECT * FROM {table}", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expectedRows);
        foreach (var row in rows)
        {
            await Assert.That(row["a"]).IsNull();
            await Assert.That(row["o"]).IsNull();
            await Assert.That(row["x"]).IsNull();
        }
    }
}
