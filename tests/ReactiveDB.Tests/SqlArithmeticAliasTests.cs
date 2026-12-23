// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks arithmetic predicate rewriting against real identifiers and quoted SQL text.</summary>
public sealed class SqlArithmeticAliasTests
{
    /// <summary>Real synthetic-looking columns remain distinct from generated arithmetic slots.</summary>
    /// <param name="predicate">Predicate mixing real fields and computed operands.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("a + 1 > __rx_calc_0")]
    [Arguments("__rx_calc_0 < a + 1")]
    [Arguments("a + 1 > 0 AND __rx_calc_0 = 99")]
    [Arguments("a + 1 = a + 1 AND __rx_calc_1 <> __rx_calc_0")]
    [Arguments("(a + b) >= (a + b) AND __rx_calc_2 = 7")]
    [Arguments("NOT (a + 1 < 0 OR __rx_calc_0 < 0)")]
    [Arguments("a + 1 >= 0 AND s = 'a + 1 > __rx_calc_0'")]
    [Arguments("s = 'a + 1 > __rx_calc_0' OR a * 2 < -2")]
    [Arguments("a - b >= -9 AND s IN ('a + 1 > __rx_calc_0', 'x AND (a / b)')")]
    [Arguments("a + 1 > 0 AND s = 'quote '' + a > __rx_calc_0'")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task GeneratedNamesAndQuotedOperatorsRemainDistinct(string predicate) => CheckAsync(predicate);

    /// <summary>Repeated arithmetic and output aliases do not share mutable predicate state.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task OutputAliasDoesNotCapturePredicateSlot()
    {
        var database = await CreateAsync();
        const string sql = "SELECT COUNT(*) AS __rx_calc_0 FROM t WHERE a + 1 > 0 AND a + 1 <= 4 AND __rx_calc_0 = 99";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, SqlVectorizedFixture.FilteredAggregate);
        await Assert.That(result.StartsWith('!')).IsFalse();
        await Assert.That(result).StartsWith("__rx_calc_0=Int64:2;");
    }

    /// <summary>Requires equivalent successful execution and actual batch lowering.</summary>
    /// <param name="predicate">Arithmetic WHERE expression.</param>
    /// <returns>Verification completion.</returns>
    private static async Task CheckAsync(string predicate)
    {
        var database = await CreateAsync();
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, $"SELECT COUNT(*) AS c FROM t WHERE {predicate}", SqlVectorizedFixture.FilteredAggregate);
        await Assert.That(result.StartsWith('!')).IsFalse();
    }

    /// <summary>Creates deliberately colliding column names and nullable arithmetic inputs.</summary>
    /// <returns>Fixture database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (a INTEGER, b INTEGER, __rx_calc_0 INTEGER, __rx_calc_1 INTEGER, __rx_calc_2 INTEGER, s VARCHAR)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO t VALUES (1,2,99,100,7,'a + 1 > __rx_calc_0'), (3,1,99,0,7,'x AND (a / b)'), "
            + "(-3,2,-1,0,7,'quote '' + a > __rx_calc_0'), (NULL,1,99,100,7,'a + 1 > __rx_calc_0')",
            CancellationToken.None);
        return database;
    }
}
