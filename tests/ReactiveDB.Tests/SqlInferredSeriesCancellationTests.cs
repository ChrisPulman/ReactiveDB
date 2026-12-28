// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks streaming lifetime of inferred lateral temporal progressions.</summary>
public sealed class SqlInferredSeriesCancellationTests
{
    /// <summary>The huge inferred lateral progression.</summary>
    private const string Query = "SELECT g.i FROM (VALUES (TIMESTAMP '0001-01-01', TIMESTAMP '9999-12-31', INTERVAL 1 MICROSECOND)) t(a,b,s) CROSS JOIN generate_series(t.a,t.b,t.s) g(i)";

    /// <summary>The bounded number of rows consumed.</summary>
    private const int PrefixLength = 3;

    /// <summary>The maximum wait for an individual row.</summary>
    private const int TimeoutSeconds = TestHangGuard.Seconds;

    /// <summary>Disposes a short prefix and restarts the same huge progression independently.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task EarlyDisposalAllowsIndependentReenumeration()
    {
        var source = new Database().Current.QuerySql(Query, CancellationToken.None);
        await using (var first = source.GetAsyncEnumerator())
        {
            for (var index = 0; index < PrefixLength; index++)
            {
                await Assert.That(await first.MoveNextAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(TimeoutSeconds))).IsTrue();
                await Assert.That(first.Current["i"]).IsEqualTo(DateTime.MinValue.AddTicks(index * TimeSpan.TicksPerMicrosecond));
            }
        }

        await using var restarted = source.GetAsyncEnumerator();
        await Assert.That(await restarted.MoveNextAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(TimeoutSeconds))).IsTrue();
        await Assert.That(restarted.Current["i"]).IsEqualTo(DateTime.MinValue);
    }

    /// <summary>Observes either cancellation token after yielding and preserves a separate enumeration.</summary>
    /// <param name="cancelStatement">Whether to cancel the statement token.</param>
    /// <param name="integral">Whether to run the integer progression.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments(true, true)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(false, false)]
    public async Task MidEnumerationCancellation(bool cancelStatement, bool integral)
    {
        using var statement = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        const string numbers = "SELECT g.i FROM (VALUES (0,1000000,1)) t(a,b,s) CROSS JOIN generate_series(t.a,t.b,t.s) g(i)";
        var source = new Database().Current.QuerySql(integral ? numbers : Query, statement.Token);
        await using var cursor = source.GetAsyncEnumerator(consumer.Token);
        for (var index = 0; index < PrefixLength; index++)
        {
            await Assert.That(await cursor.MoveNextAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(TimeoutSeconds))).IsTrue();
        }

        await (cancelStatement ? statement : consumer).CancelAsync();
        await Assert.That(async () => await cursor.MoveNextAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(TimeoutSeconds))).Throws<OperationCanceledException>();
        if (cancelStatement)
        {
            return;
        }

        await using var independent = source.GetAsyncEnumerator();
        await Assert.That(await independent.MoveNextAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(TimeoutSeconds))).IsTrue();
        object start = integral ? 0L : DateTime.MinValue;
        await Assert.That(independent.Current["i"]).IsEqualTo(start);
    }
}
