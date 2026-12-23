// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks arithmetic predicates outside the vector compiler's supported domain.</summary>
public sealed class SqlArithmeticFallbackTests
{
    /// <summary>Input spanning complete batches and a tail.</summary>
    private const int RecordCount = 4099;

    /// <summary>Expression depth beyond the vector calculation budget.</summary>
    private const int ExpressionDepth = 70;

    /// <summary>Unsupported operand shapes keep successful scalar predicate semantics.</summary>
    /// <param name="predicate">Predicate requiring scalar evaluation.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("length(s) + 1 > 1")]
    [Arguments("abs(a) + 1 > 2")]
    [Arguments("CAST(s AS INTEGER) + a > 0")]
    [Arguments("amount + 1 > 0")]
    [Arguments("amount * 2 <= 10")]
    [Arguments("CASE WHEN a > 0 THEN a ELSE 0 END + 1 > 2")]
    public async Task UnsupportedOperandsRetainScalarExecution(string predicate)
    {
        var database = await CreateAsync();
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(
            database,
            $"SELECT COUNT(*) AS matched FROM t WHERE {predicate}",
            SqlVectorizedFixture.None);
        await Assert.That(result.StartsWith('!')).IsFalse();
    }

    /// <summary>Exceeding the calculation budget falls back without rejecting a valid expression.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task DeepArithmeticRetainsScalarExecution()
    {
        var database = await CreateAsync();
        var expression = "a";
        for (var index = 0; index < ExpressionDepth; index++)
        {
            expression = $"({expression} + 1)";
        }

        var result = await SqlVectorizedFixture.AssertEquivalentAsync(
            database,
            $"SELECT COUNT(*) AS matched FROM t WHERE {expression} > 0",
            SqlVectorizedFixture.None);
        await Assert.That(result.StartsWith('!')).IsFalse();
    }

    /// <summary>Malformed predicates remain SQL binding errors.</summary>
    /// <param name="predicate">Malformed arithmetic expression.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("a + > 0")]
    [Arguments("(a + 1 > 0")]
    [Arguments("a * ) > 0")]
    [Arguments("unknown(a) + 1 > 0")]
    public async Task InvalidArithmeticFailsBinding(string predicate)
    {
        var database = await CreateAsync();
        await Assert.That(async () => await database.Current.QuerySql(
            $"SELECT COUNT(*) FROM t WHERE {predicate}",
            CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Creates nullable numeric, fixed-point and textual operands.</summary>
    /// <returns>The populated database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (a INTEGER, s VARCHAR, amount DECIMAL(10,2))", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO t SELECT CASE WHEN i % 11 = 0 THEN NULL ELSE i % 19 - 9 END, CAST(i % 5 AS VARCHAR), "
            + $"CASE WHEN i % 13 = 0 THEN NULL ELSE (i % 17) * 0.25 END FROM range({RecordCount}) input(i)",
            CancellationToken.None);
        return database;
    }
}
