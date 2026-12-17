// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies summary execution and dynamic schema handling.</summary>
public sealed class SummaryExecutionTests
{
    /// <summary>Projected field label.</summary>
    private const string Label = "column_name";

    /// <summary>Profiles dynamically discovered columns on each enumeration.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PivotSummary()
    {
        const string query = "SUMMARIZE PIVOT (VALUES ('b',1),('a',2)) t(k,n) ON k USING SUM(n)";
        var stream = new Database().Current.QuerySql(query, CancellationToken.None);
        var first = await stream.ToArrayAsync();
        var second = await stream.ToArrayAsync();
        await Assert.That(first[0][Label]).IsEqualTo("a");
        await Assert.That(first[0]["min"]).IsEqualTo("2");
        await Assert.That(second[1][Label]).IsEqualTo("b");
        await Assert.That(second[1]["count"]).IsEqualTo(1L);
        await Assert.That(second[1]["std"]).IsNull();
    }

    /// <summary>Retains the type of an explicit cast on an empty projection.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyCast()
    {
        const string sql = "SUMMARIZE SELECT CAST(i AS DOUBLE) AS reading FROM range(0) t(i)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["column_type"]).IsEqualTo("DOUBLE");
        await Assert.That(row["count"]).IsEqualTo(0L);
    }

    /// <summary>Rejects cancelled enumeration even for a previously constructed stream.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Cancelled()
    {
        var rows = new Database().Current.QuerySql("SUMMARIZE SELECT 1 AS n", CancellationToken.None);
        await Assert.That(async () => await rows.ToArrayAsync(new(true))).Throws<OperationCanceledException>();
    }

    /// <summary>Reads one result before releasing the rest of the summary.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EarlyExit()
    {
        const string sql = "SUMMARIZE SELECT value, value + 1 AS next_value FROM (VALUES (1), (3), (5), (NULL)) t(value)";
        var profile = await new Database().Current.QuerySql(sql, CancellationToken.None).FirstAsync();
        const decimal percent = 25M;
        await Assert.That(profile["avg"]).IsEqualTo("3");
        await Assert.That(profile["null_percentage"]).IsEqualTo(percent);
    }

    /// <summary>Links statement and reader lifetimes and releases them on completion or cancellation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IndependentCancellation()
    {
        using var statement = new CancellationTokenSource();
        using var reader = new CancellationTokenSource();
        var rows = new Database().Current.QuerySql("SUMMARIZE SELECT 1 AS a, 2 AS b", statement.Token);
        var result = await rows.ToArrayAsync(reader.Token);
        await Assert.That(result[1][Label]).IsEqualTo("b");
        await using var cursor = rows.GetAsyncEnumerator(reader.Token);
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await statement.CancelAsync();
        await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
    }

    /// <summary>Nonfinite coordinates are excluded from distribution estimates.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Nonfinite()
    {
        var field = new SqlSummaryColumn("n", "DOUBLE");
        field.Add(double.PositiveInfinity);
        var row = field.Result(1);
        const int mean = 5;
        await Assert.That(row[mean]).IsNull();
    }
}
