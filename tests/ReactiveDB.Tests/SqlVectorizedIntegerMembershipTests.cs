// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks lowered integer membership filters against row execution.</summary>
public sealed class SqlVectorizedIntegerMembershipTests
{
    /// <summary>Lowered filtered projection plan.</summary>
    private const string FilteredProjection = "scan, filter, projection";

    /// <summary>Number of generated rows spanning multiple scan batches.</summary>
    private const int GeneratedRows = 5000;

    /// <summary>Rendered count of zero.</summary>
    private const string Zero = "n=Int64:0;\n";

    /// <summary>Rendered count of two.</summary>
    private const string Two = "n=Int64:2;\n";

    /// <summary>Rendered count of four.</summary>
    private const string Four = "n=Int64:4;\n";

    /// <summary>Counts matches with nulls, duplicate candidates, reversed signs and BIGINT endpoints.</summary>
    /// <param name="predicate">Membership filter.</param>
    /// <param name="expected">Expected rendered count.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("a IN (-2,1,-2)", Four)]
    [Arguments("a IN (1,-2)", Four)]
    [Arguments("a NOT IN (-2,1,-2)", Two)]
    [Arguments("a IN (-2,NULL)", Two)]
    [Arguments("a NOT IN (-2,NULL)", Zero)]
    [Arguments("a IN (NULL,NULL)", Zero)]
    [Arguments("a NOT IN (NULL,NULL)", Zero)]
    [Arguments("b IN (-9223372036854775808,9223372036854775807)", Two)]
    [Arguments("b NOT IN (9223372036854775807,-9223372036854775808)", "n=Int64:3;\n")]
    [Arguments("b IN (1,-1,-1)", Two)]
    [Arguments("a IN (-9223372036854775808,9223372036854775807)", Zero)]
    public async Task SmallInputCounts(string predicate, string expected)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, a INTEGER, b BIGINT)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t VALUES (1,NULL,NULL), (2,-2,-9223372036854775808), (3,0,-1), (4,1,0), "
            + "(5,-2,9223372036854775807), (6,3,1), (7,1,NULL)", CancellationToken.None);
        var actual = await SqlVectorizedFixture.AssertEquivalentAsync(db, $"SELECT COUNT(*) AS n FROM t WHERE {predicate}", SqlVectorizedFixture.FilteredAggregate);
        await Assert.That(actual).IsEqualTo(expected);
    }

    /// <summary>Exercises sparse, populated and empty selections across scan batches.</summary>
    /// <param name="predicate">Membership filter.</param>
    /// <param name="empty">Whether the result must contain no rows.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("a IN (-50,0,50,0)", false)]
    [Arguments("a NOT IN (-50,0,50)", false)]
    [Arguments("a IN (NULL,0)", false)]
    [Arguments("a NOT IN (NULL,0)", true)]
    [Arguments("a IN (NULL,NULL)", true)]
    [Arguments("b IN (9223372036854775807,-9223372036854775807)", false)]
    [Arguments("b NOT IN (-9223372036854775808,9223372036854775807)", false)]
    [Arguments("b NOT IN (NULL,-1)", true)]
    public async Task GeneratedBatches(string predicate, bool empty)
    {
        var db = await SqlVectorizedFixture.CreateAsync(GeneratedRows);
        var actual = await SqlVectorizedFixture.AssertEquivalentAsync(db, $"SELECT a, b FROM t WHERE {predicate}", FilteredProjection);
        await Assert.That(actual.StartsWith('!')).IsFalse();
        await Assert.That(actual.Length == 0).IsEqualTo(empty);
    }
}
