// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Checks stored Boolean predicates across row and vector execution.</summary>
public sealed class BooleanPredicateTests
{
    /// <summary>Count of rows in either non-null Boolean state.</summary>
    private const int Two = 2;

    /// <summary>Count of non-null Boolean rows.</summary>
    private const int Four = 4;

    /// <summary>Input size crossing two batches and a tail.</summary>
    private const int MultiBatchRows = 4099;

    /// <summary>Rows for the first residue class in the generated fixture.</summary>
    private const int FirstClass = 1367;

    /// <summary>Rows for each remaining residue class.</summary>
    private const int OtherClass = 1366;

    /// <summary>Direct BOOLEAN and BOOL predicates preserve three-valued SQL filtering.</summary>
    /// <param name="predicate">SQL predicate over stored Boolean columns.</param>
    /// <param name="expected">Expected count.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("b", Two)]
    [Arguments("NOT b", Two)]
    [Arguments("b = TRUE", Two)]
    [Arguments("b = FALSE", Two)]
    [Arguments("TRUE = b", Two)]
    [Arguments("FALSE = b", Two)]
    [Arguments("NOT (b = TRUE)", Two)]
    [Arguments("b IS NULL", Two)]
    [Arguments("b IS NOT NULL", Four)]
    [Arguments("c", Two)]
    [Arguments("NOT c", Two)]
    [Arguments("c = TRUE", Two)]
    [Arguments("c = FALSE", Two)]
    [Arguments("TRUE = c", Two)]
    [Arguments("FALSE = c", Two)]
    [Arguments("c IS NULL", Two)]
    [Arguments("c IS NOT NULL", Four)]
    public async Task DirectPredicatesPreserveNulls(string predicate, int expected)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, b BOOLEAN, c BOOL)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t VALUES (1, TRUE, FALSE), (2, FALSE, TRUE), (3, NULL, NULL), "
            + "(4, TRUE, NULL), (5, FALSE, FALSE), (6, NULL, TRUE)",
            CancellationToken.None);
        await AssertCountAsync(db, predicate, expected);
    }

    /// <summary>Both Boolean spellings preserve their selections across batch boundaries.</summary>
    /// <param name="predicate">SQL predicate.</param>
    /// <param name="expected">Expected count.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("b", FirstClass)]
    [Arguments("NOT b", OtherClass)]
    [Arguments("b IS NULL", OtherClass)]
    [Arguments("TRUE = b", FirstClass)]
    [Arguments("c", OtherClass)]
    [Arguments("FALSE = c", OtherClass)]
    [Arguments("c IS NULL", FirstClass)]
    public async Task DirectPredicatesCrossBatchBoundaries(string predicate, int expected)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (b BOOLEAN, c BOOL)", CancellationToken.None);
        var count = MultiBatchRows.ToString(CultureInfo.InvariantCulture);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t SELECT CASE WHEN i % 3 = 0 THEN TRUE WHEN i % 3 = 1 THEN FALSE ELSE NULL END, "
            + $"CASE WHEN i % 3 = 1 THEN TRUE WHEN i % 3 = 2 THEN FALSE ELSE NULL END FROM range({count}) r(i)",
            CancellationToken.None);
        await AssertCountAsync(db, predicate, expected);
    }

    /// <summary>Checks scalar and vector paths and requires the filtered aggregate plan.</summary>
    /// <param name="db">Populated database.</param>
    /// <param name="predicate">Filter over stored columns.</param>
    /// <param name="expected">Expected selected count.</param>
    /// <returns>Test completion.</returns>
    private static async Task AssertCountAsync(Database db, string predicate, int expected)
    {
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, $"SELECT COUNT(*) AS n FROM t WHERE {predicate}", SqlVectorizedFixture.FilteredAggregate);
        await Assert.That(result.StartsWith('!')).IsFalse();
        await Assert.That(result).IsEqualTo($"n=Int64:{expected.ToString(CultureInfo.InvariantCulture)};\n");
    }
}
