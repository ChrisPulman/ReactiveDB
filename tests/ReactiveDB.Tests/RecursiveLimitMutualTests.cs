// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies resource limits shared by mutually recursive members.</summary>
public sealed class RecursiveLimitMutualTests
{
    /// <summary>Member count.</summary>
    private const int MemberCount = 2;

    /// <summary>Counts both members' anchors and recursive rows against one budget.</summary>
    /// <param name="token">Timeout cancellation.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task RowLimitIsSharedAcrossMembers(CancellationToken token)
    {
        const string sql = "WITH RECURSIVE a(n) AS (SELECT 0 UNION ALL SELECT n + 1 FROM b WHERE n < 1), "
            + "b(n) AS (SELECT 0 UNION ALL SELECT n + 1 FROM a WHERE n < 1) SELECT n FROM a ORDER BY n";
        var database = new Database();
        _ = await database.ExecuteSqlAsync("SET recursive_max_rows = 4", token);
        var rows = await database.Current.QuerySql(sql, token).ToArrayAsync(token);
        await Assert.That(rows.Length).IsEqualTo(MemberCount);
        await Assert.That(rows[0]["n"]).IsEqualTo(0);
        await Assert.That(rows[1]["n"]).IsEqualTo(1);

        _ = await database.ExecuteSqlAsync("SET recursive_max_rows = 3", token);
        var error = await Assert.That(async () => await database.Current.QuerySql(sql, token).ToArrayAsync(token)).Throws<InvalidOperationException>();
        await Assert.That(error!.Message).Contains("recursive_max_rows");
    }

    /// <summary>Charges duplicate recursive candidates before UNION discards them.</summary>
    /// <param name="token">Timeout cancellation.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task RowLimitCountsDuplicateCandidatesAcrossMembers(CancellationToken token)
    {
        const string sql = "WITH RECURSIVE a(n) AS (SELECT 0 UNION SELECT n FROM b), "
            + "b(n) AS (SELECT 0 UNION SELECT n FROM a) SELECT n FROM a";
        var database = new Database();
        _ = await database.ExecuteSqlAsync("SET recursive_max_rows = 4", token);
        var rows = await database.Current.QuerySql(sql, token).ToArrayAsync(token);
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["n"]).IsEqualTo(0);

        _ = await database.ExecuteSqlAsync("SET recursive_max_rows = 3", token);
        var error = await Assert.That(async () => await database.Current.QuerySql(sql, token).ToArrayAsync(token)).Throws<InvalidOperationException>();
        await Assert.That(error!.Message).Contains("recursive_max_rows");
    }

    /// <summary>Counts the anchor as iteration zero and shares recursive generations across members.</summary>
    /// <param name="token">Timeout cancellation.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task IterationLimitCountsGenerationsAfterAnchor(CancellationToken token)
    {
        const string oneGeneration = "WITH RECURSIVE a(n) AS (SELECT 0 UNION ALL SELECT n + 1 FROM b WHERE n < 1), "
            + "b(n) AS (SELECT 0 UNION ALL SELECT n + 1 FROM a WHERE n < 1) SELECT n FROM a ORDER BY n";
        const string twoGenerations = "WITH RECURSIVE a(n) AS (SELECT 0 UNION ALL SELECT n + 1 FROM b WHERE n < 2), "
            + "b(n) AS (SELECT 0 UNION ALL SELECT n + 1 FROM a WHERE n < 2) SELECT n FROM a ORDER BY n";
        var database = new Database();
        _ = await database.ExecuteSqlAsync("SET recursive_max_iterations = 1", token);
        var rows = await database.Current.QuerySql(oneGeneration, token).ToArrayAsync(token);
        await Assert.That(rows.Length).IsEqualTo(MemberCount);
        await Assert.That(rows[0]["n"]).IsEqualTo(0);
        await Assert.That(rows[1]["n"]).IsEqualTo(1);

        var error = await Assert.That(async () => await database.Current.QuerySql(twoGenerations, token).ToArrayAsync(token)).Throws<InvalidOperationException>();
        await Assert.That(error!.Message).Contains("recursive_max_iterations");
    }
}
