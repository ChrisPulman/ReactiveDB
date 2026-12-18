// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Locks down ASOF comparison grammar and cardinality.</summary>
public sealed class SqlAsOfBindingTests
{
    /// <summary>Rejects predicates that cannot define a single nearest match.</summary>
    /// <param name="condition">Invalid comparison expression.</param>
    /// <returns>The test operation.</returns>
    [Test]
    [Arguments("a.tick = b.tick")]
    [Arguments("a.tick >= b.tick AND a.id < b.id")]
    [Arguments("a.tick >= b.tick OR a.id = b.id")]
    [Arguments("a.tick >= b.tick AND a.id != b.id")]
    [Arguments("a.tick >= a.id")]
    [Arguments("a.tick + b.tick >= b.id")]
    [Arguments("a.tick >= 1")]
    [Arguments("a.tick >= b.tick AND a.id IS DISTINCT FROM b.id")]
    public async Task InvalidConditionsAreRejected(string condition)
    {
        var sql = $"SELECT * FROM (VALUES (1, 2)) a(id,tick) ASOF JOIN (VALUES (1, 2)) b(id,tick) ON {condition}";
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Duplicate times produce one match while null order values remain unmatched.</summary>
    /// <returns>The test operation.</returns>
    [Test]
    public async Task DuplicateAndNullTimesPreserveCardinality()
    {
        const string sql = "SELECT a.id, b.tick AS matched FROM (VALUES (1, 2), (2, NULL)) a(id,tick)"
            + " ASOF LEFT JOIN (VALUES (2), (2), (NULL)) b(tick) ON b.tick <= a.tick ORDER BY a.id";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        const int expectedCount = 2;
        await Assert.That(rows.Length).IsEqualTo(expectedCount);
        await Assert.That(rows[0]["matched"]).IsEqualTo(expectedCount);
        await Assert.That(rows[1]["matched"]).IsNull();
    }
}
