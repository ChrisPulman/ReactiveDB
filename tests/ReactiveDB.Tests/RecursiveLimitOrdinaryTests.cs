// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks limits for ordinary recursive common table expressions.</summary>
public sealed class RecursiveLimitOrdinaryTests
{
    /// <summary>Number of values in the sequence.</summary>
    private const int SequenceLength = 3;

    /// <summary>Number of copies of each value.</summary>
    private const int Copies = 2;

    /// <summary>Number of values in the duplicate sequence.</summary>
    private const int DuplicateSequenceLength = 6;

    /// <summary>Finite sequence with two productive recursive rounds.</summary>
    private const string Sequence = "WITH RECURSIVE numbers(n) AS (SELECT 0 UNION ALL "
        + "SELECT n + 1 FROM numbers WHERE n < 2) SELECT n FROM numbers ORDER BY n";

    /// <summary>Finite sequence containing duplicate candidates in every round.</summary>
    private const string DuplicateSequence = "WITH RECURSIVE numbers(n) AS (VALUES (0), (0) UNION ALL "
        + "SELECT n + 1 FROM numbers WHERE n < 2) SELECT n FROM numbers ORDER BY n";

    /// <summary>Allows two productive iterations after the anchor and an empty final round.</summary>
    /// <param name="token">Timeout cancellation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task Iterations_ExactLimit_AllowsEmptyFinalRound(CancellationToken token)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("SET recursive_max_iterations = 2", token);
        var rows = await database.Current.QuerySql(Sequence, token).ToArrayAsync(token);
        await Assert.That(rows.Length).IsEqualTo(SequenceLength);
        for (var i = 0; i < rows.Length; i++)
        {
            await Assert.That(rows[i]["n"]).IsEqualTo(i);
        }
    }

    /// <summary>Rejects the first productive round beyond the iteration budget.</summary>
    /// <param name="token">Timeout cancellation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task Iterations_OverLimit_Throws(CancellationToken token)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("SET recursive_max_iterations = 1", token);
        var error = await Assert.That(async () => await database.Current.QuerySql(Sequence, token).ToArrayAsync(token)).Throws<InvalidOperationException>();
        await Assert.That(error?.Message).Contains("recursive_max_iterations");
    }

    /// <summary>Allows all anchor and recursive candidates at the row budget, including duplicates.</summary>
    /// <param name="token">Timeout cancellation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task Rows_ExactLimit_CountsDuplicateCandidates(CancellationToken token)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("SET recursive_max_rows = 6", token);
        var rows = await database.Current.QuerySql(DuplicateSequence, token).ToArrayAsync(token);
        await Assert.That(rows.Length).IsEqualTo(DuplicateSequenceLength);
        for (var i = 0; i < rows.Length; i++)
        {
            await Assert.That(rows[i]["n"]).IsEqualTo(i / Copies);
        }
    }

    /// <summary>Rejects a duplicate candidate that exceeds the row budget.</summary>
    /// <param name="token">Timeout cancellation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task Rows_OverLimit_Throws(CancellationToken token)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("SET recursive_max_rows = 5", token);
        var error = await Assert.That(async () => await database.Current.QuerySql(DuplicateSequence, token).ToArrayAsync(token)).Throws<InvalidOperationException>();
        await Assert.That(error?.Message).Contains("recursive_max_rows");
    }

    /// <summary>Counts duplicate anchor candidates before any recursive round.</summary>
    /// <param name="token">Timeout cancellation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task Rows_AnchorExceedsLimit_Throws(CancellationToken token)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("SET recursive_max_rows = 1", token);
        var error = await Assert.That(async () => await database.Current.QuerySql(DuplicateSequence, token).ToArrayAsync(token)).Throws<InvalidOperationException>();
        await Assert.That(error?.Message).Contains("recursive_max_rows");
    }
}
