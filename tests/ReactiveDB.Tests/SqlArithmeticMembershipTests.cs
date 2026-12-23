// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks vectorized predicates with computed arithmetic operands.</summary>
public sealed class SqlArithmeticMembershipTests
{
    /// <summary>Checks SQL null and membership semantics on all three execution paths.</summary>
    /// <param name="predicate">Predicate with a computed left operand.</param>
    /// <param name="expected">Number of matching rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("a + 1 BETWEEN 0 AND 2", 3)]
    [Arguments("a + 1 NOT BETWEEN 0 AND 2", 3)]
    [Arguments("a + 1 IN (0, 2, NULL)", 2)]
    [Arguments("a + 1 NOT IN (0, 2, NULL)", 0)]
    [Arguments("a + 1 NOT IN (0, 2)", 4)]
    [Arguments("a + 1 IS NULL", 1)]
    [Arguments("a + 1 IS NOT NULL", 6)]
    [Arguments("a + 1 IS DISTINCT FROM 2", 6)]
    [Arguments("a + 1 IS NOT DISTINCT FROM 2", 1)]
    [Arguments("a * 2 BETWEEN -2 AND 2", 3)]
    [Arguments("a - 1 IN (-3, 0, 2)", 3)]
    [Arguments("a + b IS NULL", 2)]
    public async Task ComputedPredicates(string predicate, int expected)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (a INTEGER, b INTEGER)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO t VALUES (NULL,1),(-2,1),(-1,1),(0,1),(1,1),(2,1),(3,NULL)", CancellationToken.None);
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, $"SELECT COUNT(*) AS c FROM t WHERE {predicate}", SqlVectorizedFixture.FilteredAggregate);
        var expectedText = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"c=Int64:{expected};\n");
        await Assert.That(result).IsEqualTo(expectedText);
    }

    /// <summary>Checks predicates over several vector batches and mixed nullable expressions.</summary>
    /// <param name="predicate">Predicate with a computed left operand.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("a + 1 BETWEEN -5 AND 5")]
    [Arguments("a - 2 NOT BETWEEN -5 AND 5")]
    [Arguments("a * 2 IN (-4, 0, 4, NULL)")]
    [Arguments("a + 1 NOT IN (0, 2, NULL)")]
    [Arguments("a + k IS NULL")]
    [Arguments("a + k IS DISTINCT FROM 2")]
    public async Task ComputedPredicatesAcrossBatches(string predicate)
    {
        const int count = 4099;
        var db = await SqlVectorizedFixture.CreateAsync(count);
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, $"SELECT COUNT(*) AS c FROM t WHERE {predicate}", SqlVectorizedFixture.FilteredAggregate);
        await Assert.That(result.StartsWith('!')).IsFalse();
    }
}
