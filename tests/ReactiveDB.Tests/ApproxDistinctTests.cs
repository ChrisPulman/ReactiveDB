// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks approximate distinct counts across aggregate contexts.</summary>
public sealed class ApproxDistinctTests
{
    /// <summary>Expected cardinality for two distinct values.</summary>
    private const long Pair = 2L;

    /// <summary>Cardinality of a direct series.</summary>
    private const long SeriesCount = 100_000L;

    /// <summary>Counts non-null distinct values and returns a long for each aggregate form.</summary>
    /// <param name="sql">Query producing a count.</param>
    /// <param name="expected">Expected count for the small input.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT approx_count_distinct(v) AS n FROM (VALUES (1),(1),(2),(NULL)) t(v)", 2L)]
    [Arguments("SELECT approx_count_distinct(v) AS n FROM (VALUES (NULL),(NULL)) t(v)", 0L)]
    [Arguments("SELECT approx_count_distinct(i) AS n FROM range(0) t(i)", 0L)]
    [Arguments("SELECT approx_count_distinct(DISTINCT v) AS n FROM (VALUES (1),(1),(2),(NULL)) t(v)", 2L)]
    [Arguments("SELECT approx_count_distinct(i) FILTER (WHERE i > 1) AS n FROM range(4) t(i)", 2L)]
    [Arguments("SELECT approx_count_distinct(i) FILTER (WHERE FALSE) AS n FROM range(4) t(i)", 0L)]
    [Arguments("SELECT list_approx_count_distinct([1,NULL,1,2]) AS n", 2L)]
    [Arguments("SELECT list_approx_count_distinct([0,4294967297,1,4294967296]) AS n", 4L)]
    [Arguments("SELECT list_approx_count_distinct(['abc','abc','def']) AS n", 2L)]
    [Arguments("SELECT list_approx_count_distinct([1,1.0,2.5,2.50]) AS n", 2L)]
    [Arguments("SELECT list_approx_count_distinct([1,1::HUGEINT,1::DOUBLE,1.0]) AS n", 1L)]
    [Arguments("SELECT list_approx_count_distinct([true,false,true]) AS n", 2L)]
    [Arguments("SELECT list_approx_count_distinct(['1267650600228229401496703205376'::HUGEINT,1.2676506002282294e30]) AS n", 1L)]
    [Arguments("SELECT list_approx_count_distinct([-1e100,1e100]) AS n", 2L)]
    [Arguments("SELECT list_approx_count_distinct([1e100,1e100]) AS n", 1L)]
    [Arguments("SELECT list_approx_count_distinct(['NaN'::DOUBLE,'NaN'::DOUBLE]) AS n", 1L)]
    [Arguments("SELECT list_approx_count_distinct([]) AS n", 0L)]
    [Arguments("SELECT list_approx_count_distinct([NULL,NULL]) AS n", 0L)]
    [Arguments("SELECT list_aggregate([1,NULL,1,2], 'approx_count_distinct') AS n", 2L)]
    [Arguments("SELECT list_aggregate([], 'approx_count_distinct') AS n", 0L)]
    [Arguments("SELECT approx_count_distinct(v) AS n FROM (VALUES (1),(1),(1),(1),(1),(1),(1),(1),(1),(1),(1),(1),(1),(1),(1),(1),(2)) t(v)", 2L)]
    public async Task Counts(string sql, long expected)
    {
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["n"]).IsTypeOf<long>();
        await Assert.That(row["n"]).IsEqualTo(expected);
    }

    /// <summary>Preserves absent lists and separates grouped counts.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task GroupsAndNullLists()
    {
        await GroupingAssertions.CheckAsync("SELECT list_approx_count_distinct(NULL), list_aggregate(NULL, 'approx_count_distinct')", [[null, null]]);
        const string sql = "SELECT g, approx_count_distinct(v), approx_count_distinct(DISTINCT v) FILTER (WHERE v > 1) "
            + "FROM (VALUES ('a',1),('a',1),('a',2),('b',3),('b',NULL)) t(g,v) GROUP BY g ORDER BY g";
        await GroupingAssertions.CheckAsync(sql, [["a", Pair, 1L], ["b", 1L, 1L]]);
    }

    /// <summary>Recomputes a sliding frame as values enter and leave.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Windows()
    {
        const string sql = "SELECT approx_count_distinct(v) OVER (ORDER BY i ROWS BETWEEN 1 PRECEDING AND CURRENT ROW), "
            + "approx_count_distinct(v) OVER (ORDER BY i ROWS BETWEEN 1 PRECEDING AND 1 PRECEDING) "
            + "FROM (VALUES (1,1),(2,2),(3,2),(4,NULL)) t(i,v) ORDER BY i";
        await GroupingAssertions.CheckAsync(sql, [[1L, 0L], [Pair, 1L], [1L, 1L], [1L, 1L]]);
    }

    /// <summary>Estimates cardinalities in both small and large ranges.</summary>
    /// <param name="count">Number of unique inputs.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(500)]
    [Arguments(14_000)]
    [Arguments(100_000)]
    public async Task Accuracy(int count)
    {
        const int copies = 2;
        const double tolerance = 0.1;
        var row = await new Database().Current.QuerySql($"SELECT approx_count_distinct(i % {count}) AS n FROM range({count * copies}) t(i)", CancellationToken.None).SingleAsync();
        await Assert.That(row["n"]).IsTypeOf<long>();
        var estimate = (long)row["n"]!;
        await Assert.That(Math.Abs(estimate - count) <= count * tolerance).IsTrue();
    }

    /// <summary>Checks typed stream reduction with nulls, repeated inputs and cancellation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Streams()
    {
        int?[] values = [1, null, 1, 2];
        var rows = values.ToAsyncEnumerable();
        await Assert.That(await rows.ApproxCountDistinctAsync()).IsEqualTo(Pair);
        await Assert.That(await AsyncEnumerable.Empty<long>().ApproxCountDistinctAsync()).IsEqualTo(0L);
        await Assert.That(await new long[] { 1, 1 }.ToAsyncEnumerable().ApproxCountDistinctAsync()).IsEqualTo(1L);
        await Assert.That(async () => await rows.ApproxCountDistinctAsync(new(true))).Throws<OperationCanceledException>();
    }

    /// <summary>Waits for asynchronous cleanup when cancellation arrives during a pending read.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CancelDuringRead()
    {
        using var cancel = new CancellationTokenSource();
        var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var disposing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var pending = Read().ApproxCountDistinctAsync(cancel.Token).AsTask();
        await cancel.CancelAsync();
        resume.SetResult();
        const int timeoutSeconds = TestHangGuard.Seconds;
        await disposing.Task.WaitAsync(TimeSpan.FromSeconds(timeoutSeconds));
        await Assert.That(pending.IsCompleted).IsFalse();
        finish.SetResult();
        await Assert.That(async () => await pending).Throws<OperationCanceledException>();

        async IAsyncEnumerable<int> Read()
        {
            try
            {
                await resume.Task;
                yield return 1;
            }
            finally
            {
                disposing.SetResult();
                await finish.Task;
            }
        }
    }

    /// <summary>Checks direct range cardinality.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task DirectRange() =>
        GroupingAssertions.CheckAsync("SELECT approx_count_distinct(i) FROM range(100000) t(i)", [[SeriesCount]]);

    /// <summary>Rejects invalid argument counts and wildcard inputs.</summary>
    /// <param name="sql">Invalid query.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT approx_count_distinct() FROM range(1)")]
    [Arguments("SELECT approx_count_distinct(*) FROM range(1)")]
    [Arguments("SELECT approx_count_distinct(i,i) FROM range(1) t(i)")]
    [Arguments("SELECT list_approx_count_distinct()")]
    [Arguments("SELECT list_approx_count_distinct([1],[2])")]
    [Arguments("SELECT list_aggregate([1], 'approx_count_distinct', 1)")]
    public async Task InvalidArity(string sql) =>
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
}
