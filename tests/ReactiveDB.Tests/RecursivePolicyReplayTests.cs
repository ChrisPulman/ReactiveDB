// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks that recursive step collation survives independent enumerations.</summary>
public sealed class RecursivePolicyReplayTests
{
    /// <summary>Replays one bound stream after completion, disposal, and cancellation.</summary>
    /// <param name="keyed">Whether accumulated rows use a key.</param>
    /// <param name="cancellationToken">The test timeout token.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    [Arguments(false)]
    [Arguments(true)]
    public async Task StepPolicySurvivesReplay(bool keyed, CancellationToken cancellationToken)
    {
        var key = keyed ? " USING KEY (n)" : string.Empty;
        var sql = $"WITH RECURSIVE t(n, label){key} AS (SELECT 1, 'A' UNION ALL SELECT n + 1, label COLLATE nocase FROM t WHERE n < 4) SELECT n, label = 'a' AS matches FROM t";
        var query = new Database().Current.QuerySql(sql, cancellationToken);
        await CheckRows(await query.ToArrayAsync(cancellationToken));
        await CheckRows(await query.ToArrayAsync(cancellationToken));

        await using (var partial = query.GetAsyncEnumerator(cancellationToken))
        {
            await Assert.That(await partial.MoveNextAsync()).IsTrue();
            await Assert.That((bool)partial.Current["matches"]!).IsTrue();
        }

        await CheckRows(await query.ToArrayAsync(cancellationToken));
        using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        await cancelled.CancelAsync();
        await using (var cursor = query.GetAsyncEnumerator(cancelled.Token))
        {
            await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
        }

        await CheckRows(await query.ToArrayAsync(cancellationToken));
    }

    /// <summary>Checks bounded recursion and case insensitive output comparisons.</summary>
    /// <param name="rows">Rows from an independent enumeration.</param>
    /// <returns>The assertion task.</returns>
    private static async Task CheckRows(IReadOnlyDictionary<string, object?>[] rows)
    {
        const int count = 4;
        await Assert.That(rows.Length).IsEqualTo(count);
        for (var index = 0; index < count; index++)
        {
            await Assert.That(rows[index]["n"]).IsEqualTo(index + 1);
            await Assert.That((bool)rows[index]["matches"]!).IsTrue();
        }
    }
}
