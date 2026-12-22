// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks pair comparisons composed with membership and logical predicates.</summary>
public sealed class SqlVectorPairLogicTests
{
    /// <summary>Initial rows include duplicate pairs and all combinations of operand validity.</summary>
    private const string Rows =
        "INSERT INTO t VALUES (1, 1, 2), (2, 1, 2), (3, 2, 1), (4, 2, 2), "
        + "(5, 3, 4), (6, 4, 3), (7, NULL, 2), (8, 2, NULL), "
        + "(9, NULL, NULL), (10, 1, 1), (11, 3, 3), (12, 4, 4), "
        + "(13, NULL, 2), (14, 2, NULL), (15, NULL, NULL), (16, NULL, 2), "
        + "(17, 2, NULL), (18, NULL, NULL), (19, NULL, 2), (20, 2, NULL), "
        + "(21, NULL, NULL), (22, NULL, 2), (23, 2, NULL), (24, NULL, NULL)";

    /// <summary>The predicate combines a pair, membership, equality and negation.</summary>
    private const string FirstPredicate = "((a < b AND a IN (1, 3)) OR (a = b AND b = 2)) AND NOT (b = 4)";

    /// <summary>The predicate negates a disjunction before combining two comparisons.</summary>
    private const string SecondPredicate = "NOT (a < b OR a IN (1, 3)) AND (b >= 2 OR a = b)";

    /// <summary>The predicate combines a pair and membership before a negated disjunction.</summary>
    private const string ThirdPredicate = "(a < b OR b IN (1, 2)) AND NOT (a = 3 OR b = 4)";

    /// <summary>Count selected by the first predicate per original input.</summary>
    private const int FirstCount = 3;

    /// <summary>Sum selected by the first predicate per original input.</summary>
    private const int FirstSum = 7;

    /// <summary>Count selected by the second predicate per original input.</summary>
    private const int SecondCount = 3;

    /// <summary>Sum selected by the second predicate per original input.</summary>
    private const int SecondSum = 22;

    /// <summary>Count selected by the third predicate per original input.</summary>
    private const int ThirdCount = 5;

    /// <summary>Sum selected by the third predicate per original input.</summary>
    private const int ThirdSum = 20;

    /// <summary>Checks three-valued logic and duplicate selection across batch boundaries.</summary>
    /// <param name="doublings">Number of times to duplicate the input table.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(9)]
    public async Task PairLogicWithMembershipMatchesRowEngine(int doublings)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, a INTEGER, b INTEGER)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(Rows, CancellationToken.None);
        for (var i = 0; i < doublings; i++)
        {
            _ = await db.ExecuteSqlAsync("INSERT INTO t SELECT id, a, b FROM t", CancellationToken.None);
        }

        var copies = 1 << doublings;
        await CheckAsync(db, FirstPredicate, FirstCount * copies, FirstSum * copies);
        await CheckAsync(db, SecondPredicate, SecondCount * copies, SecondSum * copies);
        await CheckAsync(db, ThirdPredicate, ThirdCount * copies, ThirdSum * copies);
    }

    /// <summary>Checks selected cardinality and ID sum on each execution path.</summary>
    /// <param name="db">Populated database.</param>
    /// <param name="predicate">Filter expression.</param>
    /// <param name="count">Expected selected row count.</param>
    /// <param name="sum">Expected selected ID sum.</param>
    /// <returns>A task representing the asynchronous check.</returns>
    private static async Task CheckAsync(Database db, string predicate, int count, int sum)
    {
        var sql = $"SELECT COUNT(*) AS c, SUM(id) AS s FROM t WHERE {predicate}";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, SqlVectorizedFixture.FilteredAggregate);
        await Assert.That(result).IsEqualTo($"c=Int64:{count};s=Decimal:{sum};\n");
    }
}
