// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks quotient and remainder ordering peers on all execution paths.</summary>
public sealed class BatchQuotientTiesTests
{
    /// <summary>The ordered projection plan.</summary>
    private const string Ordered = "scan, sort, projection";

    /// <summary>Stable zero quotient peer rows.</summary>
    private const string ZeroQuotients = "id=Int32:4;\nid=Int32:5;\n";

    /// <summary>Stable zero remainder peer rows.</summary>
    private const string ZeroRemainders = "id=Int32:1;\nid=Int32:3;\nid=Int32:4;\nid=Int32:5;\n";

    /// <summary>Zero divisor and null operand peers.</summary>
    private const string NullPeers = "id=Int32:6;\nid=Int32:7;\nid=Int32:8;\n";

    /// <summary>Checks complete zero and null peer groups under FETCH WITH TIES.</summary>
    /// <param name="expression">Arithmetic ordering expression.</param>
    /// <param name="nullOrder">Null placement in the ordering.</param>
    /// <param name="expected">Expected stable peer rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("a // b", "LAST", ZeroQuotients)]
    [Arguments("a % b", "LAST", ZeroRemainders)]
    [Arguments("a // b", "FIRST", NullPeers)]
    [Arguments("a % b", "FIRST", NullPeers)]
    public async Task ArithmeticPeers(string expression, string nullOrder, string expected)
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, a INTEGER, b INTEGER)", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO t VALUES (1,4,2),(2,5,2),(3,6,2),(4,0,2),(5,0,3),(6,7,0),(7,NULL,2),(8,7,NULL)", token);
        var sql = $"SELECT id FROM t ORDER BY {expression} NULLS {nullOrder} FETCH FIRST 1 ROW WITH TIES";
        var actual = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, Ordered);
        await Assert.That(actual).IsEqualTo(expected);
    }
}
