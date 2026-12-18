// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Unbounded SQL pagination.</summary>
public sealed class LimitAllTests
{
    /// <summary>Keeps all rows after the offset and preserves ordering across query stages.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Pages()
    {
        const long two = 2;
        await GroupingAssertions.CheckAsync("SELECT i FROM range(2) t(i) LIMIT ALL", [[0L], [1L]]);
        await GroupingAssertions.CheckAsync("SELECT i FROM range(4) t(i) ORDER BY i DESC LIMIT all OFFSET 1", [[two], [1L], [0L]]);
        await GroupingAssertions.CheckAsync("SELECT 1 AS n UNION SELECT 2 AS n ORDER BY n LIMIT ALL OFFSET 1", [[(int)two]]);
        await GroupingAssertions.CheckAsync("SELECT i%2 AS k,count(*) AS n FROM range(4) t(i) GROUP BY i%2 ORDER BY k LIMIT ALL OFFSET 1", [[1L, two]]);
    }

    /// <summary>Retains the metadata of an empty page from a derived query.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task EmptySchema()
    {
        const string sql = "SELECT i AS n FROM (SELECT i FROM range(2) t(i) LIMIT ALL OFFSET 3) d";
        await GroupingAssertions.CheckAsync(sql, []);

        var schema = await new Database().Current.QuerySql($"DESCRIBE {sql}", CancellationToken.None).SingleAsync();
        await Assert.That(schema["column_name"]).IsEqualTo("n");
        await Assert.That(schema["column_type"]).IsEqualTo("BIGINT");
    }

    /// <summary>Does not bypass binding or accept conflicting or misplaced clauses.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RejectsInvalidQueries()
    {
        var snapshot = new Database().Current;
        await Assert.That(async () => await snapshot.QuerySql("SELECT missing FROM range(2) t(i) LIMIT ALL OFFSET 3", CancellationToken.None).ToArrayAsync())
            .Throws<ArgumentException>();
        await Assert.That(async () => await snapshot.QuerySql("SELECT i FROM range(2) t(i) LIMIT ALL FETCH FIRST 1 ROW ONLY", CancellationToken.None).ToArrayAsync())
            .Throws<FormatException>().WithMessage("FETCH cannot be combined with LIMIT.");
        await Assert.That(async () => await snapshot.QuerySql("SELECT i FROM range(2) t(i) LIMIT ALL ORDER BY i", CancellationToken.None).ToArrayAsync())
            .Throws<FormatException>();
    }
}
