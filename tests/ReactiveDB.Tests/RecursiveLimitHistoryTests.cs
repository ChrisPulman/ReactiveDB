// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises the recursive row budget with keyed history reads.</summary>
public sealed class RecursiveLimitHistoryTests
{
    /// <summary>Final value.</summary>
    private const int FinalValue = 3;

    /// <summary>Query reading accumulated rows.</summary>
    private const string Query = "WITH RECURSIVE t(id, v) USING KEY (id) AS (SELECT 1, 0 UNION ALL "
        + "SELECT d.id, h.v + 1 FROM t d JOIN recurring.t h ON h.id = d.id WHERE d.v < 3) SELECT id, v FROM t";

    /// <summary>Counts each replacement candidate against the row budget, including the seed.</summary>
    /// <param name="cancellationToken">Timeout cancellation.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task KeyedHistoryCandidates_ExceedRowBudget_Throws(CancellationToken cancellationToken)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("SET recursive_max_rows = 3", cancellationToken);

        var error = await Assert.That(async () => await database.Current.QuerySql(Query, cancellationToken).ToArrayAsync(cancellationToken))
            .Throws<InvalidOperationException>();
        await Assert.That(error!.Message).Contains("recursive_max_rows");
    }

    /// <summary>Accepts a budget equal to the seed and all three replacement candidates.</summary>
    /// <param name="cancellationToken">Timeout cancellation.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task KeyedHistoryCandidates_AtRowBudget_ReturnsLastReplacement(CancellationToken cancellationToken)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("SET recursive_max_rows = 4", cancellationToken);

        var rows = await database.Current.QuerySql(Query, cancellationToken).ToArrayAsync(cancellationToken);
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["id"]).IsEqualTo(1);
        await Assert.That(rows[0]["v"]).IsEqualTo(FinalValue);
    }
}
